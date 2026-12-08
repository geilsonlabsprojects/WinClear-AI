// Funções puras de formatação (testadas em tests/interface).
export function formatBytes(n) {
  if (n == null || !Number.isFinite(Number(n)) || n < 0) return '—';
  n = Number(n);
  if (n < 1024) return `${n} B`;
  const u = ['KB', 'MB', 'GB', 'TB']; let i = -1;
  do { n /= 1024; i++; } while (n >= 1024 && i < u.length - 1);
  return `${n >= 100 ? n.toFixed(0) : n.toFixed(1)} ${u[i]}`.replace('.', ',');
}
export function formatDate(iso) {
  if (!iso) return 'Nunca';
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? '—' : d.toLocaleString('pt-BR');
}
export function riskClass(r) { return 'b-' + String(r || '').toLowerCase(); }
export function percent(part, total) { return total > 0 ? Math.min(100, Math.max(0, (part / total) * 100)) : 0; }
export function sortBy(list, key, dir = 1) {
  return [...list].sort((a, b) => {
    const x = a[key], y = b[key];
    if (x == null && y == null) return 0; if (x == null) return 1; if (y == null) return -1;
    return (typeof x === 'string' ? x.localeCompare(y, 'pt-BR') : x - y) * dir;
  });
}
export function errorText(e) { return e && e.message ? e.message : 'Erro desconhecido.'; }
