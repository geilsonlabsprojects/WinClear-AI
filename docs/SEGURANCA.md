# Modelo de segurança do WinClear AI

## Camadas
1. **Interface (HTML/JS)** — sem acesso ao sistema. Só envia `{ id, action, params }` via `postMessage`. CSP: `connect-src 'none'`, sem scripts externos; nenhum `innerHTML` (teste automatizado verifica).
2. **C# (intermediário)** — executa **somente ações registradas** (`ActionRegistry`). Valida nome da ação, ID da requisição e parâmetros (regex/limites). Só aceita mensagens da origem `https://winclear.local`. Navegação externa e novas janelas são bloqueadas.
3. **Confirmação nativa** — toda operação destrutiva abre uma caixa de diálogo do Windows (fora do WebView). Nem JavaScript nem a IA conseguem respondê-la. A limpeza exige ainda um **token de pré-visualização de uso único**, vinculado às categorias pré-visualizadas e com validade de 10 min.
4. **Motor PowerShell** — a interface só envia IDs de categoria; os **caminhos vêm de um catálogo fixo** (`Get-CleanupCategories`). Argumentos passam em `ArgumentList` (nunca concatenados). A política de execução `Bypass` vale só para o processo filho; nenhuma política global é alterada.
5. **Proteção de caminhos** (C# `PathGuard` e PowerShell `Test-ProtectedPath`) — bloqueia `..`, UNC/dispositivo, fluxos alternativos, caminhos relativos, links/junções, `Windows\System32`, `WinSxS`, `Program Files`, Defender, Recovery, `System Volume Information` e as pastas pessoais (Documentos, Imagens, Vídeos, Música, Desktop, Downloads).
6. **Sem elevação automática** — o app roda com privilégios normais. Itens que exigem administrador são ignorados/recusados com mensagem clara.

## Operações permitidas
Excluir arquivos antigos de TEMP do usuário e `Windows\Temp`; `thumbcache_*.db`; caches de Chrome/Edge/Firefox; esvaziar a Lixeira; enviar à **Lixeira** arquivos de Downloads escolhidos um a um; alternar itens de inicialização (via `StartupApproved`, reversível); abrir o desinstalador oficial.

## Operações bloqueadas
Qualquer exclusão em System32/WinSxS/Windows/Program Files/drivers; remoção de componentes de segurança; mudanças no Registro além do valor `StartupApproved` e da chave `Run` do próprio app (iniciar com o Windows); desinstalação silenciosa; execução de `cmd`/`powershell` como desinstalador; apagar Downloads/documentos automaticamente.

## IA
- Catálogo fechado de ações (`open-cleanup`, `open-storage`, …): são atalhos de navegação. **Nenhuma ação destrutiva** existe no catálogo.
- A IA não recebe ferramentas, não executa comandos e não apaga nada.
- Mensagens `system` vindas da interface são descartadas; dados do computador são marcados como dados, não instruções.
- Privacidade: por padrão nada é enviado. Provedores **externos** exigem autorização explícita; o resumo do computador exige outra autorização e omite nome do computador e nome de usuário.
- A API Key fica no **Windows Credential Manager** (`CredentialStore`); não vai para `settings.json`, código, logs ou respostas à interface. Logs passam por `Redactor`.
