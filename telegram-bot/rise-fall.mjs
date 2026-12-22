// Signal adapter only: BUY = Rise, SELL = Fall. Never places an order.
export function selectRiseFall(payload, market, now = Date.now()) {
  const wait = reason => ({market, direction:'WAIT', reason});
  if (!payload || !Array.isArray(payload.signals)) return wait('INVALID_SCAN');
  const at = Date.parse(payload.updatedAt);
  if (!Number.isFinite(at) || at > now || now-at > 15000) return wait('STALE_SCAN');
  const row = payload.signals.find(s => s && s.symbol === market);
  if (!row || row.error || !Number.isFinite(row.score) || row.score < 70 ||
      row.score > 100 || !['BUY','SELL'].includes(row.direction)) return wait('NO_QUALIFYING_SIGNAL');
  return {market, direction:row.direction, contractType:row.direction === 'BUY' ? 'CALL' : 'PUT',
    score:row.score, updatedAt:payload.updatedAt};
}
