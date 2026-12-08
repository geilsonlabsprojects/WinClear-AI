// Ponte JS <-> C# via WebView2. A interface NUNCA executa comandos: apenas envia { id, action, params }.
const pending = new Map();
let seq = 0;

export class BridgeError extends Error {
  constructor(code, message) { super(message); this.code = code; }
}
export const inHost = () => typeof window !== 'undefined' && !!(window.chrome && window.chrome.webview);

export function handleMessage(msg) {
  if (!msg || typeof msg !== 'object') return;
  const p = pending.get(msg.id);
  if (!p) return;
  if (msg.type === 'progress') { if (p.onProgress) p.onProgress(msg.percent ?? 0, msg.message ?? ''); return; }
  pending.delete(msg.id);
  if (msg.status === 'ok') p.resolve(msg.result);
  else p.reject(new BridgeError(msg.error?.code ?? 'ERROR', msg.error?.message ?? 'Erro desconhecido.'));
}

export function call(action, params = {}, opts = {}) {
  const id = `r${Date.now().toString(36)}${++seq}`;
  const promise = new Promise((resolve, reject) => {
    if (!inHost()) return reject(new BridgeError('NO_HOST', 'Abra o WinClear AI pelo aplicativo desktop: esta tela precisa do motor do Windows.'));
    pending.set(id, { resolve, reject, onProgress: opts.onProgress });
    window.chrome.webview.postMessage({ id, action, params });
  });
  promise.requestId = id;
  return promise;
}
export const cancel = (targetId) => call('operation.cancel', { targetId });
export function pendingCount() { return pending.size; }

if (inHost()) window.chrome.webview.addEventListener('message', (e) => handleMessage(e.data));
