import test from 'node:test';
import assert from 'node:assert/strict';
import {rankSignals} from './ranking.mjs';
test('qualifying signals first, descending, weak signals wait', () => {
 const r=rankSignals([{symbol:'A',score:55,direction:'BUY'},{symbol:'B',score:90,direction:'SELL'},{symbol:'C',score:80,direction:'BUY'}]);
 assert.deepEqual(r.map(x=>[x.symbol,x.direction]),[['B','SELL'],['C','BUY'],['A','WAIT']]);
});
test('invalid scores excluded and unknown direction waits',()=>{
 assert.deepEqual(rankSignals([{symbol:'X',score:101},{symbol:'Y',score:90}]).map(x=>x.direction),['WAIT']);
 assert.throws(()=>rankSignals([],101),RangeError);
});
