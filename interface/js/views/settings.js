import { h, toast, errorBox } from '../../components/ui.js';
import { call } from '../bridge.js';
import { errorText } from '../format.js';

export async function render(root, ctx) {
  root.append(h('h1', {}, 'Configurações'));
  let st, cfg, info;
  try { [st, cfg, info] = await Promise.all([call('settings.get'), call('ai.getConfig'), call('app.info')]); } catch (e) { root.append(errorBox(errorText(e))); return; }
  const save = async (patch) => { try { st = await call('settings.save', patch); if (patch.theme) ctx.applyTheme(st.theme); toast('Configuração salva.', 'ok'); } catch (e) { toast(errorText(e), 'error'); } };
  const toggle = (label, key, hint) => h('label', { class: 'row', style: 'margin-bottom:10px' }, h('input', { type: 'checkbox', style: 'width:auto', checked: !!st[key], onchange: (e) => save({ [key]: e.target.checked }) }), h('span', {}, label, hint ? h('div', { class: 'muted small' }, hint) : null));

  root.append(h('div', { class: 'grid g2' },
    h('div', { class: 'card' }, h('h2', {}, 'Aparência e sistema'),
      h('label', { class: 'f' }, h('span', {}, 'Tema'), h('select', { onchange: (e) => save({ theme: e.target.value }) }, [['system', 'Seguir o Windows'], ['light', 'Claro'], ['dark', 'Escuro']].map(([v, l]) => h('option', { value: v, selected: st.theme === v }, l)))),
      h('label', { class: 'f' }, h('span', {}, 'Idioma'), h('select', { disabled: true }, h('option', {}, 'Português (Brasil)'))),
      toggle('Iniciar com o Windows', 'startWithWindows'), toggle('Notificações', 'notifications')),
    h('div', { class: 'card' }, h('h2', {}, 'Privacidade'),
      toggle('Permitir enviar um resumo do computador à IA', 'shareContextWithAi', 'Desativado por padrão. O resumo não inclui nome do computador nem nome de usuário.'),
      toggle('Autorizar provedores de IA externos', 'aiConsentExternal', 'Necessário para usar provedores que não estejam neste computador. Provedores locais (localhost) não precisam.'))));

  // Provedores de IA
  const p0 = cfg.providers.find((p) => p.name === cfg.active) || { name: '', endpoint: 'https://api.openai.com/v1', model: '', temperature: 0.3, maxTokens: 700 };
  const f = { name: h('input', { value: p0.name, placeholder: 'Ex.: OpenAI, Ollama local' }), endpoint: h('input', { value: p0.endpoint }), model: h('input', { value: p0.model, placeholder: 'Ex.: gpt-4o-mini' }),
    key: h('input', { type: 'password', autocomplete: 'off', placeholder: p0.hasKey ? 'Chave salva no Windows (deixe em branco para manter)' : 'Cole a API Key' }),
    temp: h('input', { type: 'number', step: '0.1', min: '0', max: '2', value: p0.temperature }), max: h('input', { type: 'number', min: '16', max: '8000', value: p0.maxTokens }) };
  const read = () => ({ name: f.name.value.trim(), endpoint: f.endpoint.value.trim(), model: f.model.value.trim(), apiKey: f.key.value, temperature: Number(f.temp.value), maxTokens: Number(f.max.value) });
  const field = (l, el) => h('label', { class: 'f' }, h('span', {}, l), el);
  const result = h('div', { class: 'small muted' });
  root.append(h('div', { class: 'card mt' }, h('h2', {}, 'Assistente de IA — provedor (padrão OpenAI)'),
    h('p', { class: 'muted small' }, 'A API Key é guardada no Gerenciador de Credenciais do Windows, nunca em arquivos ou logs. Para IA 100% local use um endpoint como http://localhost:11434/v1 (Ollama).'),
    h('div', { class: 'grid g2' }, field('Nome do provedor', f.name), field('Endpoint', f.endpoint), field('Modelo', f.model), field('API Key', f.key), field('Temperatura', f.temp), field('Máximo de tokens', f.max)),
    h('div', { class: 'row' },
      h('button', { class: 'btn primary', onclick: async () => { try { await call('ai.saveConfig', read()); f.key.value = ''; toast('Provedor salvo.', 'ok'); } catch (e) { toast(errorText(e), 'error'); } } }, 'Salvar provedor'),
      h('button', { class: 'btn', onclick: async () => { result.textContent = 'Testando…'; try { const r = await call('ai.test', read()); result.textContent = `${r.ok ? '✔' : '✖'} ${r.message} (${r.latencyMs} ms)`; } catch (e) { result.textContent = errorText(e); } } }, 'Testar conexão'),
      h('button', { class: 'btn', onclick: async () => { try { await call('ai.deleteKey', { name: f.name.value.trim() }); toast('API Key removida.', 'ok'); } catch (e) { toast(errorText(e), 'error'); } } }, 'Remover chave'),
      result)));

  const upd = h('div', { class: 'small muted' });
  root.append(h('div', { class: 'card mt' }, h('h2', {}, 'Atualizações e informações'), toggle('Verificar atualizações', 'checkUpdates', 'Requer um endereço de feed (JSON com "version") configurado abaixo.'),
    h('div', { class: 'row' }, h('input', { value: st.updateFeedUrl, placeholder: 'https://exemplo.com/winclear/version.json', onchange: (e) => save({ updateFeedUrl: e.target.value.trim() }) }),
      h('button', { class: 'btn', onclick: async () => { try { const r = await call('app.checkUpdates'); upd.textContent = r.status === 'not_configured' ? r.message : r.status === 'update_available' ? `Nova versão disponível: ${r.latest}` : 'Você está na versão mais recente.'; } catch (e) { upd.textContent = errorText(e); } } }, 'Verificar agora')), upd,
    h('p', { class: 'small muted mt' }, `WinClear AI ${info.version} · ${info.os} · .NET ${info.runtime} · Dados em ${info.dataDir}`)));
}
