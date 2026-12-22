// Pure signal ranking; scores are heuristics, not win probabilities.
export function rankSignals(signals, minScore = 70) {
  if (!Array.isArray(signals)) throw new TypeError('signals must be an array');
  if (!Number.isFinite(minScore) || minScore < 0 || minScore > 100) throw new RangeError('invalid threshold');
  return signals.filter(s => s && typeof s.symbol === 'string' &&
    Number.isFinite(s.score) && s.score >= 0 && s.score <= 100)
    .map(s => ({...s, direction: s.score >= minScore && ['BUY','SELL'].includes(s.direction) ? s.direction : 'WAIT'}))
    .sort((a,b) => Number(b.direction !== 'WAIT') - Number(a.direction !== 'WAIT') ||
      b.score - a.score || a.symbol.localeCompare(b.symbol));
}
