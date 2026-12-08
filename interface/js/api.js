import { call } from './bridge.js';
import { withProgress } from '../components/ui.js';
// Chamada com barra de progresso e cancelamento.
export const callWithProgress = (container, label, action, params = {}) =>
  withProgress(container, label, ({ onProgress, setId }) => { const p = call(action, params, { onProgress }); setId(p.requestId); return p; });
