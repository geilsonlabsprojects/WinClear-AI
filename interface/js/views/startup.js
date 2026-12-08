import { h, badge, errorBox, toast, empty } from '../../components/ui.js';
import { call } from '../bridge.js';
import { errorText } from '../format.js';

export async function render(root) {
  root.append(h('h1', {}, 'Inicialização do Windows'), h('p', { class: 'sub' }, 'Habilitar/desabilitar é reversível. Itens de segurança do Windows ficam bloqueados.'));
  const out = h('div', { class: 'card mt' }); root.append(out);
  async function load() {
    try {
      const r = await call('startup.list');
      out.replaceChildren(r.items.length ? h('table', {}, h('thead', {}, h('tr', {}, ['Nome', 'Origem', 'Estado', 'Comando', ''].map((t) => h('th', {}, t)))),
        h('tbody', {}, r.items.map((i) => h('tr', {}, h('td', {}, h('strong', {}, i.name), i.description ? h('div', { class: 'muted small' }, i.description) : null),
          h('td', {}, i.location), h('td', {}, badge(i.state, i.state === 'Habilitado' ? 'b-ok' : 'b-warn')), h('td', { class: 'mono' }, i.command),
          h('td', {}, i.protected ? h('span', { class: 'muted small' }, 'Protegido') : h('button', { class: 'btn small', onclick: async () => {
            try { await call('startup.set', { id: i.id, enabled: i.state !== 'Habilitado' }); toast('Alteração aplicada. Você pode reverter quando quiser.', 'ok'); load(); }
            catch (e) { toast(errorText(e), e.code === 'DECLINED' ? 'info' : 'error'); }
          } }, i.state === 'Habilitado' ? 'Desabilitar' : 'Habilitar')))))) : empty('Nenhum item de inicialização encontrado.'));
    } catch (e) { out.replaceChildren(errorBox(errorText(e))); }
  }
  load();
}
