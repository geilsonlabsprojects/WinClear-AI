// Testes da interface (Node 18+): node --test tests/interface
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync, statSync, existsSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..', 'interface');
const imp = (rel, q = '') => import(pathToFileURL(join(root, rel)).href + q);   // URL file:// funciona no Windows e no Linux

test('formatBytes', async () => {
  const { formatBytes } = await imp('js/format.js');
  assert.equal(formatBytes(0), '0 B'); assert.equal(formatBytes(1024), '1,0 KB'); assert.equal(formatBytes(1536 * 1024 * 1024), '1,5 GB');
  assert.equal(formatBytes(null), '—'); assert.equal(formatBytes(-5), '—');
});
test('percent / sortBy', async () => {
  const { percent, sortBy } = await imp('js/format.js');
  assert.equal(percent(50, 200), 25); assert.equal(percent(1, 0), 0); assert.equal(percent(500, 100), 100);
  assert.deepEqual(sortBy([{ n: 'b' }, { n: 'a' }, { n: null }], 'n').map((x) => x.n), ['a', 'b', null]);
});
test('markdown seguro: estrutura e sem HTML', async () => {
  const { parseMarkdownLite } = await imp('js/markdown.js');
  const b = parseMarkdownLite('Olá **mundo**\n- item `x`\n- outro\n```\ncódigo\n```\n<script>alert(1)</script>');
  assert.equal(b[0].type, 'p'); assert.equal(b[0].inline[1].t, 'bold'); assert.equal(b[1].type, 'ul'); assert.equal(b[1].items.length, 2);
  assert.equal(b[2].type, 'code'); assert.equal(b[3].inline[0].v, '<script>alert(1)</script>');   // permanece texto puro
});
test('bridge: resolve, rejeita, progresso e ausência do host', async () => {
  const sent = []; globalThis.window = { chrome: { webview: { postMessage: (m) => sent.push(m), addEventListener() {} } } };
  const bridge = await imp('js/bridge.js', '?host');
  const prog = []; const p = bridge.call('system.info', { a: 1 }, { onProgress: (x, m) => prog.push([x, m]) });
  assert.equal(sent[0].action, 'system.info'); assert.deepEqual(sent[0].params, { a: 1 }); assert.equal(sent[0].id, p.requestId);
  bridge.handleMessage({ id: p.requestId, type: 'progress', percent: 40, message: 'meio' });
  bridge.handleMessage({ id: p.requestId, type: 'result', status: 'ok', result: { x: 1 } });
  assert.deepEqual(await p, { x: 1 }); assert.deepEqual(prog, [[40, 'meio']]); assert.equal(bridge.pendingCount(), 0);
  const q = bridge.call('apps.list'); bridge.handleMessage({ id: q.requestId, status: 'error', error: { code: 'X', message: 'falhou' } });
  await assert.rejects(q, (e) => e.code === 'X' && e.message === 'falhou');
  delete globalThis.window;
  await assert.rejects(bridge.call('x.y'), (e) => e.code === 'NO_HOST');
});
test('interface nunca usa innerHTML/eval/fetch e define CSP restritiva', () => {
  const files = []; const walk = (d) => readdirSync(d).forEach((f) => { const p = join(d, f); statSync(p).isDirectory() ? walk(p) : p.endsWith('.js') && files.push(p); });
  walk(join(root, 'js')); walk(join(root, 'components'));
  for (const f of files) { const s = readFileSync(f, 'utf8'); assert.doesNotMatch(s, /innerHTML|outerHTML|insertAdjacentHTML|eval\(|new Function|document\.write|fetch\(|XMLHttpRequest|child_process/, f); }
  const html = readFileSync(join(root, 'index.html'), 'utf8');
  assert.match(html, /Content-Security-Policy/); assert.match(html, /connect-src 'none'/); assert.doesNotMatch(html, /https?:\/\//);
});
test('toda rota da barra lateral possui uma view', () => {
  const app = readFileSync(join(root, 'js/app.js'), 'utf8');
  for (const m of app.matchAll(/\['([a-z]+)', '/g)) assert.ok(existsSync(join(root, 'js/views', m[1] + '.js')), m[1]);
});
test('toda ação chamada pela interface existe no C#', () => {
  const cs = readFileSync(join(root, '..', 'desktop/WinClear.AI/Services/AppActions.cs'), 'utf8') + readFileSync(join(root, '..', 'desktop/WinClear.AI/Services/Bridge.cs'), 'utf8');
  const used = new Set(); const walk = (d) => readdirSync(d).forEach((f) => { const p = join(d, f); if (statSync(p).isDirectory()) walk(p); else if (p.endsWith('.js')) for (const m of readFileSync(p, 'utf8').matchAll(/call\('([a-z]+\.[A-Za-z]+)'/g)) used.add(m[1]); });
  walk(join(root, 'js'));
  for (const a of used) assert.ok(cs.includes(`"${a}"`), 'ação sem implementação: ' + a);
});
