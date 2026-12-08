import { h, badge, errorBox, empty, modal, toast } from '../../components/ui.js';
import { call } from '../bridge.js';
import { callWithProgress } from '../api.js';
import { formatBytes, riskClass, errorText } from '../format.js';

export async function render(root) {
  root.append(h('h1', {}, 'Limpeza inteligente'), h('p', { class: 'sub' }, 'Analise, escolha as categorias, confira os arquivos e confirme. Nada é apagado sem sua autorização.'));
  const area = h('div'); const prog = h('div');
  const analyze = h('button', { class: 'btn primary' }, 'Analisar');
  root.append(h('div', { class: 'row' }, analyze), prog, area);

  async function load(res) {
    area.replaceChildren();
    const sel = new Set();
    const cats = res.categories;
    const clean = cats.filter((c) => c.cleanable), report = cats.filter((c) => !c.cleanable);
    const total = h('strong', {}, formatBytes(0));
    const act = h('button', { class: 'btn primary', disabled: true }, 'Revisar e limpar selecionadas');
    const upd = () => { total.textContent = formatBytes(clean.filter((c) => sel.has(c.id)).reduce((a, c) => a + c.reclaimableBytes, 0)); act.disabled = sel.size === 0; };
    const boxes = [];
    const rows = clean.map((c) => h('tr', {},
      h('td', {}, boxes[boxes.push(h('input', { type: 'checkbox', 'aria-label': c.name, 'data-id': c.id, disabled: !c.available || c.reclaimableBytes === 0, onchange: (e) => { e.target.checked ? sel.add(c.id) : sel.delete(c.id); upd(); } })) - 1]),
      h('td', {}, h('strong', {}, c.name), h('div', { class: 'muted small' }, c.description), h('div', { class: 'mono muted' }, c.locations.join(' · ')),
        h('div', { class: 'small' }, c.recommendation), c.requiresAdmin ? h('div', { class: 'small b-warn' }, 'Pode exigir administrador; sem ele, itens protegidos são ignorados.') : null),
      h('td', { class: 'num' }, c.fileCount.toLocaleString('pt-BR')), h('td', { class: 'num' }, formatBytes(c.sizeBytes)),
      h('td', { class: 'num' }, formatBytes(c.reclaimableBytes)), h('td', {}, badge(c.risk, riskClass(c.risk)))));
    area.append(h('div', { class: 'card mt scroll', style: 'max-height:none' }, h('table', {}, h('thead', {}, h('tr', {}, h('th'), h('th', {}, 'Categoria'), h('th', { class: 'num' }, 'Arquivos'), h('th', { class: 'num' }, 'Tamanho'), h('th', { class: 'num' }, 'Recuperável'), h('th', {}, 'Risco'))), h('tbody', {}, rows))),
      h('div', { class: 'row spread mt' }, h('div', {}, 'Selecionado: ', total), act));
    const safe = h('button', { class: 'btn small', onclick: () => { sel.clear(); clean.forEach((c, i) => { const ok = c.risk === 'Baixo' && c.available && c.reclaimableBytes > 0; boxes[i].checked = ok; if (ok) sel.add(c.id); }); upd(); } }, 'Marcar todas de risco baixo');
    area.insertBefore(h('div', { class: 'row mt' }, safe), area.firstChild);
    act.onclick = () => preview([...sel]);
    for (const c of report) if (c.files?.length) area.append(downloadsCard(c));
  }

  async function preview(ids) {
    try {
      const { token, analysis } = await callWithProgress(prog, 'Preparando pré-visualização…', 'clean.preview', { categoryIds: ids });
      const body = h('div', {}, h('p', {}, 'Estes são os arquivos que serão excluídos (até 300 maiores por categoria):'),
        h('div', { class: 'scroll' }, analysis.categories.map((c) => h('div', { class: 'mt' }, h('strong', {}, `${c.name} — ${c.fileCount.toLocaleString('pt-BR')} arquivos, ${formatBytes(c.reclaimableBytes)} recuperáveis`),
          c.mode === 'recycle' || c.id === 'recycle' ? h('div', { class: 'muted small' }, 'Todo o conteúdo da Lixeira será removido definitivamente.') : null,
          (c.files || []).slice(0, 300).map((f) => h('div', { class: 'mono' }, `${f.path}  (${formatBytes(f.sizeBytes)})`))))),
        h('p', { class: 'small muted mt' }, 'Depois de confirmar aqui, o Windows exibirá uma segunda confirmação.'));
      modal({ title: 'Confirmar limpeza', body, actions: [{ label: 'Cancelar' }, { label: 'Confirmar limpeza', kind: 'danger', keepOpen: true, onClick: async (close) => { close(); await execute(ids, token); } }] });
    } catch (e) { toast(errorText(e), 'error'); }
  }

  async function execute(ids, token) {
    try {
      const r = await callWithProgress(prog, 'Limpando…', 'clean.execute', { categoryIds: ids, token });
      const body = h('div', {}, h('p', {}, `Espaço recuperado: ${formatBytes(r.freedBytes)}`),
        h('p', { class: 'muted' }, `Livre antes: ${formatBytes(r.freeBeforeBytes)} → depois: ${formatBytes(r.freeAfterBytes)} (recalculado após a limpeza)`),
        r.results.map((x) => h('div', {}, `${x.id}: ` + (x.ok ? `${x.deleted} itens, ${formatBytes(x.freedBytes)}${x.skipped ? `, ${x.skipped} ignorados (em uso/sem permissão)` : ''}${x.note ? ' — ' + x.note : ''}` : 'falhou — ' + x.error))));
      modal({ title: 'Resultado da limpeza', body, actions: [{ label: 'Fechar' }] });
      analyze.click();
    } catch (e) { toast(e.code === 'DECLINED' ? 'Limpeza cancelada.' : errorText(e), e.code === 'DECLINED' ? 'info' : 'error'); }
  }

  function downloadsCard(c) {
    const sel = new Set();
    const btn = h('button', { class: 'btn small', disabled: true }, 'Enviar selecionados à Lixeira');
    btn.onclick = async () => {
      try {
        const r = await call('downloads.recycle', { paths: [...sel] });
        toast(`${r.moved} arquivo(s) enviados à Lixeira (${formatBytes(r.bytes)}).`, 'ok'); analyze.click();
      } catch (e) { toast(errorText(e), e.code === 'DECLINED' ? 'info' : 'error'); }
    };
    return h('div', { class: 'card mt' }, h('h2', {}, c.name), h('p', { class: 'muted' }, 'Somente relatório: nada é apagado sem você marcar o arquivo e confirmar. Itens vão para a Lixeira (reversível).'),
      h('div', { class: 'scroll' }, h('table', {}, c.files.map((f) => h('tr', {}, h('td', {}, h('input', { type: 'checkbox', 'aria-label': f.path, onchange: (e) => { e.target.checked ? sel.add(f.path) : sel.delete(f.path); btn.disabled = sel.size === 0; } })),
        h('td', { class: 'mono' }, f.path), h('td', { class: 'num' }, formatBytes(f.sizeBytes)))))), h('div', { class: 'mt' }, btn));
  }

  analyze.onclick = async () => {
    analyze.disabled = true; area.replaceChildren();
    try { await load(await callWithProgress(prog, 'Analisando…', 'scan.temp')); } catch (e) { area.append(errorBox(errorText(e))); } finally { analyze.disabled = false; }
  };
  try { const last = await call('analysis.last'); last ? await load(last) : area.append(empty('Nenhuma análise ainda. Clique em Analisar.')); } catch (e) { area.append(errorBox(errorText(e))); }
}
