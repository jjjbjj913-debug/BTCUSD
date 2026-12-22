// Public market data only; no account credentials or order endpoints.
const symbols=['R_10','R_25','R_50','R_75','R_100','1HZ10V','1HZ25V','1HZ50V','1HZ75V','1HZ100V'];
async function candles(symbol) {
 const r=await fetch('https://ws.derivws.com/websockets/v3?app_id=1089',{headers:{Upgrade:'websocket'}});
 if(!r.webSocket) throw Error('WebSocket unavailable');
 const ws=r.webSocket; ws.accept();
 return await new Promise((resolve,reject)=>{
  const timer=setTimeout(()=>{ws.close();reject(Error('timeout'));},10000);
  ws.addEventListener('message',e=>{let d;try{d=JSON.parse(e.data)}catch{return}
   clearTimeout(timer);ws.close(); if(d.error)reject(Error(d.error.message));else resolve(d.candles||[]);
  });
  ws.addEventListener('error',()=>{clearTimeout(timer);reject(Error('socket error'));});
  ws.send(JSON.stringify({ticks_history:symbol,style:'candles',granularity:60,count:100,end:'latest'}));
 });
}
function score(symbol,c){
 if(c.length<30)return {symbol,score:0,direction:'WAIT'};
 const p=c.map(x=>Number(x.close)); if(p.some(x=>!Number.isFinite(x)))return {symbol,score:0,direction:'WAIT'};
 const avg=a=>a.reduce((s,x)=>s+x,0)/a.length;
 const fast=avg(p.slice(-5)),slow=avg(p.slice(-20));
 const scale=avg(p.slice(-20).map((x,i)=>Math.abs(x-p[p.length-21+i])));
 const strength=scale>0?Math.min(100,Math.round(50+25*Math.abs(fast-slow)/scale)):0;
 return {symbol,score:strength,direction:strength>=70?(fast>slow?'BUY':'SELL'):'WAIT'};
}
export default {async fetch(req){
 if(req.method!=='GET')return new Response('Method not allowed',{status:405});
 if(new URL(req.url).pathname!=='/signals')return new Response('Goldfinch signal scanner. GET /signals');
 const results=await Promise.all(symbols.map(async symbol=>{try{return score(symbol,await candles(symbol))}catch{return {symbol,score:0,direction:'WAIT',error:true}}}));
 results.sort((a,b)=>Number(b.direction!=='WAIT')-Number(a.direction!=='WAIT')||b.score-a.score||a.symbol.localeCompare(b.symbol));
 return Response.json({updatedAt:new Date().toISOString(),signals:results,mode:'READ_ONLY'},{headers:{'cache-control':'no-store','access-control-allow-origin':'https://goldfinch-telegram-miniapp.vercel.app'}});
}};