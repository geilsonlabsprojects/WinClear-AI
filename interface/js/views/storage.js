import { h, errorBox, empty } from '../../components/ui.js';
import { callWithProgress } from '../api.js';
import { formatBytes, formatDate, percent, errorText } from '../format.js';

export async function render(root) {
  root.append(h('h1', {}, 'Análise de armazenamento'), h('p', { class: 'sub' }, 'Descubra quais pastas ocupam mais espaço. A varredura é limitada para não sobrecarregar o computador.'));
  const scope = h('select', { 'aria-label': 'Escopo' }, h('option', { value: 'profile' }, 'Minha pasta de usuário'), h('option', { value: 'drive' }, 'Unidade do Windows (pastas principais)'));
  const btn = h('button', { class: 'btn primary' }, 'Analisar'); const prog = h('div'); const out = h('div', { class: 'mt' });
  root.append(h('div', { class: 'row' }, h('div', { style: 'width:320px' }, scope), btn), prog, out);
  btn.onclick = async () => {
    btn.disabled = true; out.replaceChildren();
    try {
      const r = await callWithProgress(prog, 'Medindo pastas…', 'storage.scan', { scope: scope.value });
      const max = Math.max(1, ...r.folders.map((f) => f.sizeBytes));
      out.append(h('p', { class: 'muted' }, `${r.root} — ${r.scannedFiles.toLocaleString('pt-BR')} arquivos lidos em ${formatDate(r.scannedAt)}` + (r.partial ? ' (resultado parcial: limite de varredura atingido)' : '')),
        h('div', { class: 'card' }, r.folders.length ? r.folders.map((f) => h('div', { style: 'margin-bottom:12px' },
          h('div', { class: 'row spread' }, h('strong', {}, f.name), h('span', {}, formatBytes(f.sizeBytes))),
          h('div', { class: 'bar' }, h('i', { style: `width:${percent(f.sizeBytes, max)}%` })), f.purpose ? h('div', { class: 'muted small' }, f.purpose) : null)) : empty('Nada encontrado.')),
        h('div', { class: 'card mt' }, h('h2', {}, 'Maiores arquivos (acima de 50 MB)'), r.largeFiles.length ? r.largeFiles.map((f) => h('div', { class: 'row spread' }, h('span', { class: 'mono' }, f.path), h('span', {}, formatBytes(f.sizeBytes)))) : h('span', { class: 'muted' }, 'Nenhum arquivo grande encontrado.')));
    } catch (e) { out.append(errorBox(errorText(e))); } finally { btn.disabled = false; }
  };
}
