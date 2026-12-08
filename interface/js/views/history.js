import { h, errorBox, empty, confirmModal, toast } from '../../components/ui.js';
import { call } from '../bridge.js';
import { formatBytes, formatDate, errorText } from '../format.js';

export async function render(root) {
  root.append(h('h1', {}, 'Histórico'), h('p', { class: 'sub' }, 'Registro das operações realizadas. Fica somente neste computador.'));
  const clr = h('button', { class: 'btn small', onclick: async () => { if (!(await confirmModal('Limpar histórico', 'Apagar todo o histórico de operações?', 'Apagar', 'danger'))) return; try { await call('history.clear'); toast('Histórico apagado.', 'ok'); location.reload(); } catch (e) { toast(e.code === 'DECLINED' ? 'Cancelado.' : errorText(e), e.code === 'DECLINED' ? 'info' : 'error'); } } }, 'Limpar histórico');
  root.append(h('div', { class: 'row', style: 'margin-bottom:12px' }, clr));
  try {
    const { entries } = await call('history.list', { limit: 200 });
    root.append(entries.length ? h('div', { class: 'card' }, h('table', {}, h('thead', {}, h('tr', {}, ['Data e hora', 'Operação', 'Categorias', 'Recuperado', 'Resultado', 'Erros'].map((t) => h('th', {}, t)))),
      h('tbody', {}, entries.map((e) => h('tr', {}, h('td', {}, formatDate(e.timestamp)), h('td', {}, e.type), h('td', {}, (e.categories || []).join(', ')), h('td', { class: 'num' }, formatBytes(e.freedBytes)), h('td', {}, e.result), h('td', { class: 'small' }, (e.errors || []).join(' | ') || '—')))))) : empty('Nenhuma operação registrada ainda.'));
  } catch (e) { root.append(errorBox(errorText(e))); }
}
