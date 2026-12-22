// Browser-side read-only controller. onIntent is a review callback, NOT an order.
export const scannerUrl = 'https://goldfinch-ranked-scanner.kipkiruibrian102198.workers.dev/signals';
export function validateRisk({stake, stopLoss, takeProfit}) {
  const values = [stake, stopLoss, takeProfit].map(v => typeof v === 'string' && !v.trim() ? NaN : Number(v));
  if (values.some(v => !Number.isFinite(v) || v <= 0)) throw Error('Enter positive stake, stop loss and take profit.');
  return {stake:values[0], stopLoss:values[1], takeProfit:values[2]};
}
export function reviewIntent(payload, market, risk, now = Date.now()) {
  const at = Date.parse(payload?.updatedAt);
  if (!Number.isFinite(at) || at > now || now-at > 15000 || !Array.isArray(payload?.signals)) throw Error('Scan unavailable or stale');
  const row = payload.signals.find(s => s?.symbol === market);
  if (!row || row.error || !Number.isFinite(row.score) || row.score < 70 || row.score > 100 || !['BUY','SELL'].includes(row.direction)) throw Error('WAIT: no qualifying signal');
  return {market, contractType:row.direction === 'BUY' ? 'CALL' : 'PUT', score:row.score, updatedAt:payload.updatedAt, risk:validateRisk(risk), mode:'DEMO', requiresServerValidation:true};
}
export function startScanner(onUpdate, onError) {
  let stopped = false, busy = false, latest = null;
  async function refresh() {
    if (busy || stopped) return;
    busy = true;
    try {
      const response = await fetch(scannerUrl, {cache:'no-store', signal:AbortSignal.timeout(20000)});
      if (!response.ok) throw Error('Scanner unavailable');
      const data = await response.json();
      if (!Array.isArray(data.signals)) throw Error('Invalid scanner response');
      if (!stopped) { latest = data; onUpdate(data); }
    } catch (e) { latest = null; if (!stopped) onError(e); }
    finally { busy = false; }
  }
  refresh();
  const timer = setInterval(refresh, 5000);
  return {review:(market,risk) => reviewIntent(latest,market,risk), stop:() => {stopped=true; latest=null; clearInterval(timer);}};
}
