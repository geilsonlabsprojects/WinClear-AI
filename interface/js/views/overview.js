import { h, stat, donut, errorBox, toast, insightList } from '../../components/ui.js';
import { call } from '../bridge.js';
import { callWithProgress } from '../api.js';
import { formatBytes, formatDate, percent, errorText } from '../format.js';

export async function render(root, ctx) {
  root.append(h('h1', {}, 'Visão geral'), h('p', { class: 'sub' }, 'Informações reais do seu computador e oportunidades de liberar espaço.'));
  const body = h('div'); const recs = h('div', { class: 'mt' }); root.append(body, recs);
  const loadRecs = async () => { try { const r = await call('insights.get'); recs.replaceChildren(h('h2', {}, 'Recomendações (calculadas localmente, sem IA)'), insightList(r.insights, ctx.navigate)); } catch { recs.replaceChildren(); } };
  const draw = (sys, last) => {
    body.replaceChildren();
    if (sys) {
      const d = sys.drive, pct = percent(d.usedBytes, d.totalBytes);
      body.append(h('div', { class: 'grid g4' }, stat('Computador', sys.computerName), stat('Windows', `${sys.windows.caption} (${sys.windows.version})`),
        stat('Processador', sys.cpu.name), stat('Memória RAM', formatBytes(sys.ramBytes))),
        h('div', { class: 'card mt donutwrap' }, donut(pct, `${pct.toFixed(0)}%`),
          h('div', { class: 'grow' }, h('h2', {}, `Unidade principal (${d.letter})`),
            h('div', { class: 'grid g3' }, stat('Espaço total', formatBytes(d.totalBytes)), stat('Utilizado', formatBytes(d.usedBytes)), stat('Disponível', formatBytes(d.freeBytes))))));
    }
    const t = last?.totals;
    body.append(h('div', { class: 'grid g3 mt' }, stat('Arquivos temporários identificados', t ? t.fileCount.toLocaleString('pt-BR') : 'Execute a análise'),
      stat('Espaço potencialmente recuperável', t ? formatBytes(t.reclaimableBytes) : '—'), stat('Última análise', formatDate(last?.scannedAt))));
    if (t) body.append(h('div', { class: 'row mt' }, h('button', { class: 'btn', onclick: () => ctx.navigate('cleanup') }, 'Revisar limpeza →')));
  };
  const btn = h('button', { class: 'btn primary' }, 'Analisar computador');
  const status = h('div', { class: 'mt' });
  btn.onclick = async () => {
    btn.disabled = true; status.replaceChildren();
    try {
      const sys = await callWithProgress(status, 'Lendo informações do sistema…', 'system.info');
      const last = await callWithProgress(status, 'Analisando arquivos temporários…', 'scan.temp');
      draw(sys, last); await loadRecs(); toast('Análise concluída.', 'ok');
    } catch (e) { status.append(errorBox(errorText(e))); } finally { btn.disabled = false; }
  };
  root.firstChild.after(h('div', { class: 'row', style: 'margin-bottom:16px' }, btn));
  root.append(status);
  try { const [sys, last] = await Promise.all([call('system.info'), call('analysis.last')]); draw(sys, last); await loadRecs(); }
  catch (e) { body.append(errorBox(errorText(e))); }
}
