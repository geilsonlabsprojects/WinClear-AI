import { h, errorBox, confirmModal, toast } from '../../components/ui.js';
import { call } from '../bridge.js';
import { callWithProgress } from '../api.js';
import { formatBytes, sortBy, errorText } from '../format.js';

export async function render(root) {
  root.append(h('h1', {}, 'Aplicativos instalados'), h('p', { class: 'sub' }, 'A desinstalação abre o desinstalador oficial do aplicativo, sem execução silenciosa.'));
  const search = h('input', { type: 'search', placeholder: 'Pesquisar por nome ou fabricante…', 'aria-label': 'Pesquisar' });
  const prog = h('div'); const out = h('div', { class: 'card mt scroll', style: 'max-height:none' });
  root.append(search, prog, out);
  let apps = [], key = 'name', dir = 1;
  const draw = () => {
    const q = search.value.trim().toLowerCase();
    const list = sortBy(apps.filter((a) => !q || a.name.toLowerCase().includes(q) || (a.publisher || '').toLowerCase().includes(q)), key, dir);
    const th = (k, label, cls = '') => h('th', { class: `sort ${cls}`, onclick: () => { dir = key === k ? -dir : 1; key = k; draw(); } }, label + (key === k ? (dir > 0 ? ' ▲' : ' ▼') : ''));
    out.replaceChildren(h('div', { class: 'muted small' }, `${list.length} de ${apps.length} aplicativos`), h('table', {}, h('thead', {}, h('tr', {}, th('name', 'Nome'), th('publisher', 'Fabricante'), th('version', 'Versão'), th('sizeBytes', 'Tamanho estimado', 'num'), h('th', {}, 'Instalação'), h('th'))),
      h('tbody', {}, list.map((a) => h('tr', {}, h('td', {}, a.name), h('td', {}, a.publisher || '—'), h('td', {}, a.version || '—'), h('td', { class: 'num' }, a.sizeBytes ? formatBytes(a.sizeBytes) : '—'),
        h('td', { class: 'mono' }, a.installLocation || '—'),
        h('td', {}, h('button', { class: 'btn small', disabled: !a.canUninstall, onclick: async () => {
          if (!(await confirmModal('Desinstalar aplicativo', `Abrir o desinstalador oficial de "${a.name}"?`, 'Continuar', 'danger'))) return;
          try { await call('apps.uninstall', { id: a.id }); toast('Desinstalador aberto. Siga as instruções dele.', 'ok'); } catch (e) { toast(errorText(e), e.code === 'DECLINED' ? 'info' : 'error'); }
        } }, 'Desinstalar')))))));
  };
  search.oninput = draw;
  try { const r = await callWithProgress(prog, 'Lendo aplicativos instalados…', 'apps.list'); apps = r.apps; draw(); } catch (e) { out.replaceChildren(errorBox(errorText(e))); }
}
