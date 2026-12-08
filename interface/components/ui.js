// Componentes reutilizáveis. Todo conteúdo dinâmico entra via textContent (nunca HTML montado como texto).
import { parseMarkdownLite } from '../js/markdown.js';

export function h(tag, attrs = {}, ...children) {
  const el = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs || {})) {
    if (v == null || v === false) continue;
    if (k === 'class') el.className = v;
    else if (k.startsWith('on') && typeof v === 'function') el.addEventListener(k.slice(2).toLowerCase(), v);
    else if (k === 'checked' || k === 'disabled' || k === 'value' || k === 'selected') el[k] = v;
    else el.setAttribute(k, v === true ? '' : String(v));
  }
  for (const c of children.flat()) { if (c == null || c === false) continue; el.append(c instanceof Node ? c : document.createTextNode(String(c))); }
  return el;
}
export const clear = (el) => { while (el.firstChild) el.removeChild(el.firstChild); return el; };

export function toast(message, kind = 'info', ms = 5000) {
  const t = h('div', { class: `toast ${kind}` }, message);
  document.getElementById('toasts').append(t);
  setTimeout(() => t.remove(), ms);
}
export function badge(text, cls = '') { return h('span', { class: `badge ${cls}` }, text); }
export function stat(label, value) { return h('div', { class: 'card stat' }, h('div', { class: 'l' }, label), h('div', { class: 'v' }, value ?? '—')); }
export function bar(pct, indeterminate = false) {
  const i = h('i'); if (!indeterminate) i.style.width = `${pct}%`;
  const b = h('div', { class: `bar${indeterminate ? ' ind' : ''}` }, i);
  b.set = (p, ind) => { b.classList.toggle('ind', !!ind); i.style.width = ind ? '' : `${p}%`; };
  return b;
}
export function errorBox(message) { return h('div', { class: 'card err' }, h('strong', {}, 'Não foi possível concluir. '), message); }
export function empty(message) { return h('div', { class: 'card muted' }, message); }

export function donut(usedPct, label) {
  const r = 52, c = 2 * Math.PI * r, ns = 'http://www.w3.org/2000/svg';
  const svg = document.createElementNS(ns, 'svg'); svg.setAttribute('viewBox', '0 0 140 140'); svg.setAttribute('width', '150'); svg.setAttribute('height', '150');
  const mk = (stroke, dash) => { const e = document.createElementNS(ns, 'circle'); for (const [k, v] of Object.entries({ cx: 70, cy: 70, r, fill: 'none', 'stroke-width': 16, stroke, 'stroke-dasharray': dash, transform: 'rotate(-90 70 70)', 'stroke-linecap': 'round' })) e.setAttribute(k, v); return e; };
  svg.append(mk('var(--panel2)', `${c} ${c}`), mk('var(--accent)', `${(c * usedPct) / 100} ${c}`));
  const t = document.createElementNS(ns, 'text'); t.setAttribute('x', 70); t.setAttribute('y', 76); t.setAttribute('text-anchor', 'middle'); t.setAttribute('fill', 'var(--text)'); t.setAttribute('font-size', '22'); t.setAttribute('font-weight', '700'); t.textContent = label;
  svg.append(t); return svg;
}

export function modal({ title, body, actions = [] }) {
  const root = document.getElementById('modal-root');
  const close = () => clear(root);
  const box = h('div', { class: 'modal', role: 'dialog', 'aria-modal': 'true' }, h('h2', {}, title), body,
    h('div', { class: 'row mt', style: 'justify-content:flex-end' }, actions.map((a) => h('button', { class: `btn ${a.kind || ''}`, onclick: async () => { if (a.onClick) await a.onClick(close); if (!a.keepOpen) close(); } }, a.label))));
  clear(root).append(h('div', { class: 'overlay' }, box));
  return close;
}
export function confirmModal(title, body, confirmLabel, kind = 'primary') {
  return new Promise((resolve) => modal({ title, body: typeof body === 'string' ? h('p', {}, body) : body,
    actions: [{ label: 'Cancelar', onClick: () => resolve(false) }, { label: confirmLabel, kind, onClick: () => resolve(true) }] }));
}

export function renderMarkdown(text) {
  const wrap = h('div');
  for (const b of parseMarkdownLite(text)) {
    const inl = (arr) => arr.map((x) => x.t === 'bold' ? h('strong', {}, x.v) : x.t === 'code' ? h('code', {}, x.v) : x.v);
    if (b.type === 'p') wrap.append(h('p', {}, inl(b.inline)));
    else if (b.type === 'ul') wrap.append(h('ul', {}, b.items.map((i) => h('li', {}, inl(i)))));
    else wrap.append(h('pre', {}, b.text));
  }
  return wrap;
}

// Executa uma chamada longa com barra de progresso e botão cancelar.
export async function withProgress(container, label, runner) {
  const b = bar(0, true); const msg = h('span', { class: 'muted small' }, label);
  let reqId = null;
  const cancelBtn = h('button', { class: 'btn small', onclick: async () => { const { cancel } = await import('../js/bridge.js'); if (reqId) cancel(reqId); } }, 'Cancelar');
  const box = h('div', { class: 'card' }, h('div', { class: 'row spread' }, msg, cancelBtn), h('div', { class: 'mt' }, b));
  container.prepend(box);
  try {
    return await runner({ onProgress: (p, m) => { b.set(p, false); msg.textContent = m || label; }, setId: (id) => { reqId = id; } });
  } finally { box.remove(); }
}

// Lista de recomendações locais (sem IA). onOpen(route) navega para a tela sugerida.
export function insightList(insights, onOpen) {
  return h('div', {}, insights.map((i) => h('div', { class: `ins ${i.severity}` }, h('div', { class: 't' }, i.title), h('div', { class: 'x' }, i.text),
    i.route && i.route !== 'overview' ? h('button', { class: 'btn small', onclick: () => onOpen(i.route) }, 'Abrir') : null)));
}
