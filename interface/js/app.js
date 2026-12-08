import { h, clear, errorBox } from '../components/ui.js';
import { call, inHost } from './bridge.js';
import { errorText } from './format.js';

const ROUTES = [
  ['overview', '🏠', 'Visão geral'], ['cleanup', '🧹', 'Limpeza inteligente'], ['storage', '📊', 'Análise de armazenamento'],
  ['apps', '📦', 'Aplicativos instalados'], ['startup', '⚡', 'Inicialização do Windows'], ['assistant', '🤖', 'Assistente de IA'],
  ['history', '🕘', 'Histórico'], ['settings', '⚙️', 'Configurações'],
];
const view = document.getElementById('view');
const ctx = { navigate: (r) => { location.hash = r; }, applyTheme };

function applyTheme(theme) {
  const dark = theme === 'dark' || (theme !== 'light' && matchMedia('(prefers-color-scheme: dark)').matches);
  document.documentElement.dataset.theme = dark ? 'dark' : 'light';
}

function drawSidebar(active) {
  const sb = document.getElementById('sidebar'); clear(sb);
  sb.append(h('div', { class: 'brand' }, h('i'), h('span', {}, 'WinClear AI')),
    ...ROUTES.map(([id, ic, label]) => h('button', { class: `nav${id === active ? ' active' : ''}`, onclick: () => ctx.navigate(id), 'aria-current': id === active ? 'page' : null }, h('span', { class: 'ic' }, ic), h('span', { class: 't' }, label))));
}

let token = 0;
async function route() {
  const id = ROUTES.some(([r]) => r === location.hash.slice(1)) ? location.hash.slice(1) : 'overview';
  const mine = ++token;
  drawSidebar(id); clear(view);
  try {
    const mod = await import(`./views/${id}.js`);
    if (mine === token) await mod.render(view, ctx);
  } catch (e) { view.append(errorBox(errorText(e))); }
}

window.addEventListener('hashchange', route);
(async () => {
  applyTheme('system');
  if (inHost()) { try { const st = await call('settings.get'); applyTheme(st.theme); } catch { /* usa o tema do sistema */ } }
  route();
})();
