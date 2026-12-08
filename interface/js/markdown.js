// Interpretador de Markdown mínimo e SEGURO: devolve uma estrutura de dados; a renderização usa createElement (sem montar HTML a partir de texto).
export function parseInline(text) {
  const out = []; const re = /(\*\*[^*]+\*\*|`[^`]+`)/g; let last = 0, m;
  while ((m = re.exec(text))) {
    if (m.index > last) out.push({ t: 'text', v: text.slice(last, m.index) });
    out.push(m[0].startsWith('**') ? { t: 'bold', v: m[0].slice(2, -2) } : { t: 'code', v: m[0].slice(1, -1) });
    last = m.index + m[0].length;
  }
  if (last < text.length) out.push({ t: 'text', v: text.slice(last) });
  return out;
}
export function parseMarkdownLite(src) {
  const blocks = []; let list = null, code = null;
  for (const line of String(src ?? '').split(/\r?\n/)) {
    if (line.trim().startsWith('```')) { if (code) { blocks.push({ type: 'code', text: code.join('\n') }); code = null; } else code = []; continue; }
    if (code) { code.push(line); continue; }
    const li = line.match(/^\s*[-*•]\s+(.*)$/) || line.match(/^\s*\d+[.)]\s+(.*)$/);
    if (li) { if (!list) { list = { type: 'ul', items: [] }; blocks.push(list); } list.items.push(parseInline(li[1])); continue; }
    list = null;
    if (line.trim()) blocks.push({ type: 'p', inline: parseInline(line.replace(/^#+\s*/, '')) });
  }
  if (code) blocks.push({ type: 'code', text: code.join('\n') });
  return blocks;
}
