# WinClear AI

Otimizador de armazenamento para Windows 10/11 com assistente de IA. Interface HTML/CSS/JS em **WebView2**, intermediário **C# (.NET 8)**, motor **PowerShell** e IA com provedores configuráveis (padrão OpenAI).
A ferramenta **explica** o que acontece e **você decide**: nada é apagado sem análise, pré-visualização e confirmação.

> **Estado desta entrega:** código-fonte completo + scripts de build. **Não há executável pré-compilado**: o ambiente em que o projeto foi gerado não é Windows. Veja "Limitações conhecidas" e "Status dos testes".

## Requisitos
- Windows 10 (1809+) ou Windows 11, x64
- [.NET 8 SDK](https://dotnet.microsoft.com/download) (para compilar) — ou .NET 8 *Desktop Runtime* (para executar)
- [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (já vem no Windows 11 e no Edge atual)
- Windows PowerShell 5.1 (já incluído no Windows)
- Opcional: Node.js 18+ (testes da interface) e Pester 5 (testes do motor)

## Instalar / compilar
```bat
installer\instalar.bat    :: TUDO EM UM: instala pré-requisitos, compila, testa, publica e gera installer\relatorio-instalacao.txt
installer\build.bat      :: só compila e roda os testes (pré-requisitos já instalados)
installer\publish.bat    :: gera dist\WinClear-AI\WinClear.AI.exe e dist\WinClear-AI-win-x64.zip
```
Copie a pasta `dist\WinClear-AI` para onde quiser e abra `WinClear.AI.exe`. Dados e logs ficam em `%LOCALAPPDATA%\WinClear AI` (settings.json, history.jsonl, app.log).

## Executar em desenvolvimento
```bat
installer\run-dev.bat
```
Em Debug as DevTools do WebView2 ficam habilitadas. Abrir `interface\index.html` direto no navegador **não** funciona: a interface exige o motor do aplicativo e mostra um erro claro em vez de dados falsos.

## Estrutura
```
desktop/  WinClear.AI.sln + app C# (WinForms + WebView2): Program, WebView, Services, Security, Models
interface/ index.html, css/, js/ (+views), components/
engine/   scripts PowerShell (+ lib/Common.ps1)
ai/       biblioteca de IA: Providers/, Services/, Models/
tests/    desktop (xUnit), engine (Pester), interface (node:test)
installer/ build.bat, publish.bat, run-dev.bat      docs/ segurança e exemplo de configuração
```

## Como usar cada módulo
- **Visão geral** — dados reais do PC (nome, Windows, CPU, RAM, disco), **Analisar computador** e **recomendações locais** (regras sobre seus dados reais, sem IA: pouco espaço, Lixeira grande, Downloads pesados, muitos itens na inicialização…).
- **Limpeza inteligente** — analisar → marcar categorias → *Revisar e limpar* (lista dos arquivos) → confirmar na tela → confirmar no diálogo do Windows → resultado com espaço livre recalculado. Há o atalho *Marcar todas de risco baixo*. Downloads grandes só vão à **Lixeira** e um a um.
- **Análise de armazenamento** — pastas que mais ocupam espaço (usuário ou unidade) e maiores arquivos; varredura limitada (300 mil arquivos).
- **Aplicativos instalados** — pesquisa, ordenação e abertura do desinstalador oficial (nunca silencioso). O tamanho é o *estimado pelo instalador*, quando existe.
- **Inicialização** — habilitar/desabilitar de forma reversível; itens de segurança são protegidos.
- **Assistente de IA** — veja abaixo. **Histórico** — operações, espaço recuperado, erros (com opção de limpar, com confirmação). **Configurações** — tema, iniciar com o Windows, notificações, privacidade, IA, atualizações.

## Configurar a IA
Configurações → *Assistente de IA*: nome, endpoint, modelo, API Key, temperatura, máximo de tokens → **Salvar** → **Testar conexão**.
- OpenAI: `https://api.openai.com/v1`, modelo à sua escolha. Outros serviços compatíveis (OpenRouter etc.) funcionam do mesmo jeito.
- 100% local (Ollama/LM Studio): `http://localhost:11434/v1` (sem API Key; os dados não saem do PC).
- A API Key vai para o **Gerenciador de Credenciais do Windows**. Provedores externos exigem autorização em *Privacidade*; o resumo do computador exige outra autorização.
- A IA só sugere abrir telas; **não executa comandos nem apaga arquivos**. Exemplo de configuração: `docs/settings.example.json` (sem segredos). Mais detalhes: `docs/SEGURANCA.md`.
- Para outro tipo de provedor, implemente `IAiProvider` e registre em `ProviderFactory`.

## Testes
| Suíte | Comando | Observação |
|---|---|---|
| C# (xUnit) | `dotnet test tests\desktop` | protocolo JS↔C#, argumentos C#→PowerShell, confirmação/token, validação de caminhos, histórico, segredos, IA |
| Motor (Pester) | `Invoke-Pester tests\engine` | usa **apenas** pastas temporárias criadas pelo teste |
| Interface | `node --test tests/interface/interface.test.mjs` | formatação, ponte, markdown seguro, ausência de `innerHTML`, CSP, ações existentes no C# |

## Limitações conhecidas
- Sem executável pré-compilado; o instalador (MSI/MSIX) não foi criado — `publish.bat` gera uma pasta/zip portátil.
- Idioma: apenas português (BR); textos estão no código (sem arquivos de tradução ainda).
- Verificação de atualizações exige que você informe a URL de um feed JSON `{ "version": "x.y.z" }`; não há servidor oficial.
- Cache de navegadores: apenas perfil padrão de Chrome/Edge e perfis do Firefox. Feche o navegador antes de limpar.
- `Windows\Temp` exige administrador; sem ele itens protegidos são ignorados (o app nunca se eleva sozinho).
- Tamanho de aplicativos é estimativa do instalador; apps da Microsoft Store (MSIX) não são listados.
- Varredura de armazenamento limitada em arquivos; resultados podem ser marcados como "parciais".
- A caixa de confirmação nativa usa `MessageBox` do Windows.

## Solução de problemas
- **`NU1100` / `NU1301` ao compilar** — o .NET não conseguiu baixar pacotes. O arquivo `NuGet.Config` do projeto já fixa a fonte oficial; verifique internet/proxy/antivírus (api.nuget.org).
- **"WebView2 Runtime não está instalado"** — instale o runtime pelo link acima.
- **Tela com "Abra o WinClear AI pelo aplicativo desktop"** — a interface foi aberta fora do app.
- **Erro ao iniciar o PowerShell / `ENGINE_START_FAILED`** — verifique se `powershell.exe` existe e não está bloqueado por política da empresa.
- **`ACCESS_DENIED` em inicialização/Windows Temp** — o item exige administrador; abra o app como administrador *somente* se quiser alterá-lo.
- **Arquivos "ignorados"** — estavam em uso; feche os programas e analise de novo.
- **`AI_CONSENT_REQUIRED`** — autorize provedores externos em Configurações → Privacidade, ou use um provedor local.
- **Logs** — `%LOCALAPPDATA%\WinClear AI\app.log`.
