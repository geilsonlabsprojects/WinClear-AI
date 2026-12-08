import { h, renderMarkdown, confirmModal, toast } from '../../components/ui.js';
import { call } from '../bridge.js';
import { errorText } from '../format.js';

const SUGGESTIONS = ['Meu computador está com pouco espaço. O que você recomenda?', 'O que está ocupando mais armazenamento?', 'O que posso otimizar com segurança?', 'Quais aplicativos ocupam mais espaço?'];
const NAV = { 'open-cleanup': 'cleanup', 'open-storage': 'storage', 'open-apps': 'apps', 'open-startup': 'startup', 'open-history': 'history', 'run-analysis': 'overview' };

export async function render(root, ctx) {
  root.append(h('h1', {}, 'Assistente de IA'), h('p', { class: 'sub' }, 'Explica e recomenda com base nos dados reais. O assistente não executa nada: só sugere telas, e você decide.'));
  const log = h('div', { class: 'chat card' }); const history = [];
  const ctxBox = h('input', { type: 'checkbox', id: 'ctx' });
  const input = h('textarea', { rows: 2, placeholder: 'Pergunte algo sobre o seu computador…', 'aria-label': 'Mensagem' });
  const send = h('button', { class: 'btn primary' }, 'Enviar');
  const info = h('div', { class: 'muted small' });
  root.append(log, h('div', { class: 'row mt' }, SUGGESTIONS.map((s) => h('button', { class: 'chip', onclick: () => { input.value = s; input.focus(); } }, s))),
    h('div', { class: 'row mt' }, h('div', { class: 'grow' }, input), send),
    h('label', { class: 'row small muted mt' }, ctxBox, 'Incluir resumo do computador (somente dados já analisados; sem nome do computador e sem seu nome de usuário)'), info);

  try {
    const [cfg, st] = await Promise.all([call('ai.getConfig'), call('settings.get')]);
    const p = cfg.providers.find((x) => x.name === cfg.active);
    info.textContent = p ? `Provedor: ${p.name} (${p.model}) — ${p.isLocal ? 'local: os dados ficam no computador' : 'externo: exige autorização de privacidade'}` : 'Nenhum provedor configurado. Vá em Configurações → Assistente de IA.';
    ctxBox.checked = !!st.shareContextWithAi; ctxBox.disabled = !st.shareContextWithAi;
    if (!st.shareContextWithAi) info.textContent += ' O envio de resumo está desativado em Configurações → Privacidade.';
  } catch (e) { info.textContent = errorText(e); }

  const add = (role, content, actions = []) => {
    const m = h('div', { class: `msg ${role}` }, role === 'user' ? h('p', {}, content) : renderMarkdown(content));
    if (actions.length) m.append(h('div', { class: 'row mt' }, actions.map((a) => h('button', { class: 'chip', onclick: () => { if (NAV[a.id]) ctx.navigate(NAV[a.id]); } }, a.label))));
    log.append(m); log.scrollTop = log.scrollHeight; return m;
  };
  add('assistant', 'Olá! Posso explicar o que ocupa espaço e o que é seguro revisar. Rode "Analisar computador" na Visão geral e marque o envio do resumo para respostas baseadas nos seus dados reais.');
  try {
    const { insights } = await call('insights.get');
    const real = insights.filter((i) => i.title !== 'Ainda sem dados');
    if (real.length) add('assistant', '**Recomendações locais (calculadas sem IA, com seus dados reais):**\n' + real.map((i) => `- **${i.title}.** ${i.text}`).join('\n'),
      [...new Set(real.map((i) => i.route))].filter((r) => r && r !== 'overview').map((r) => ({ id: 'open-' + r, label: { cleanup: 'Abrir Limpeza', storage: 'Abrir Armazenamento', apps: 'Abrir Aplicativos', startup: 'Abrir Inicialização' }[r] || 'Abrir' })));
  } catch { /* sem dados ainda */ }

  async function ask() {
    const text = input.value.trim(); if (!text) return;
    input.value = ''; history.push({ role: 'user', content: text }); add('user', text); send.disabled = true;
    const wait = add('assistant', 'Pensando…');
    try {
      const r = await call('ai.chat', { messages: history, includeContext: ctxBox.checked });
      history.push({ role: 'assistant', content: r.text }); wait.remove(); add('assistant', r.text, r.suggestedActions);
    } catch (e) {
      wait.remove(); history.pop();
      if (e.code === 'AI_CONSENT_REQUIRED') {
        if (await confirmModal('Enviar dados a um provedor externo?', 'Suas perguntas (e o resumo, se marcado) serão enviados ao provedor externo configurado. Por padrão tudo fica no computador.', 'Autorizar')) { await call('settings.save', { aiConsentExternal: true }); input.value = text; toast('Autorização registrada. Envie novamente.', 'ok'); }
      } else add('assistant', 'Erro: ' + errorText(e));
    } finally { send.disabled = false; }
  }
  send.onclick = ask; input.onkeydown = (e) => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); ask(); } };
}
