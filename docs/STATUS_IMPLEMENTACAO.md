# Status de Implementação — Projeto BlackHole

> **Referência do snapshot:** Análise baseada exclusivamente nos arquivos e no código-fonte reais presentes no workspace em `27/11/2026`.  
> **Branch atual:** `main` (com alterações locais e arquivos novos em `Models/` e `Services/` ainda não commitados).  
> **Compilação (`dotnet build`):** ✅ Êxito — `0 erros`, `0 avisos` (.NET SDK `9.0.321`).

---

## 1. Resumo Executivo do Estado Atual

### O que o programa já faz hoje quando é executado
Ao executar o aplicativo desktop WPF (`BlackHole.App`), o programa abre uma janela nativa do Windows (`1360×820`, mínimo `960×640`) hospedando uma interface **Blazor Hybrid (`BlazorWebView`)** sem abrir servidor web extra para a UI. Hoje o aplicativo já permite:

1. **Navegar entre 4 visões** (`Entry`, `Konfig`, `Chat` e `Telemetria`) por meio de uma barra superior com 3 pílulas táteis ou atalhos de teclado globais (`[K]`, `[C]`, `[T]`, `[ESC]`).
2. **Detectar automaticamente arquivos locais** nas pastas `Engine/` (`.exe`) e `Models/` (`.gguf`/`.bin`), além de abrir caixas de diálogo nativas do Windows para seleção de arquivos e pastas.
3. **Configurar e validar parâmetros do KoboldCpp** em um carrossel horizontal de **6 páginas** (cobrindo flags de inicialização CLI e samplers de tempo real via JSON), aplicar 2 presets rápidos de hardware (`Jujake` e `Hamgái`), salvar/carregar o perfil local em `Config/kobold-settings.json` e inspecionar em tempo real a linha de comando gerada, o payload JSON e os logs `stdout`/`stderr`.
4. **Orquestrar o ciclo de vida do processo do KoboldCpp** diretamente pelo C# (`Iniciar`, `Reiniciar` e `Parar` via `System.Diagnostics.Process`), além de reconhecer instâncias externas já ativas na porta configurada (`127.0.0.1:5001` por padrão).
5. **Executar 4 utilitários pontuais do KoboldCpp** pela interface: `--analyze`, `--benchmark`, `--exportconfig` (`.kcpps`) e `--exporttemplate` (`.kcppt`), exibindo a saída no inspetor.
6. **Conversar em tempo real com o LLM local** na aba **Chat**, enviando o histórico da sessão ativa para `POST /v1/chat/completions` com suporte a **streaming SSE** (ou resposta síncrona) e aplicação imediata dos samplers configurados na Página 2.
7. **Consultar telemetria básica real do motor** na aba **Telemetria**, lendo versão (`/api/extra/version`), modelo carregado (`/api/v1/model`), contexto máximo real (`/api/extra/true_max_context_length`) e métricas da última geração (`/api/extra/perf`: `tok/s` e `prompt eval` em `ms`), além de exibir a linha de comando sincronizada.

### Fase ativa do projeto no momento
**Fase 1 — MVP Funcional: Interface Desktop Blazor Hybrid + Orquestração e Integração KoboldCpp (Pré-Banco de Dados / Pré-Agentes).**

A comunicação com o motor local (CLI + HTTP/SSE) e a interface de configuração/chat/telemetria já estão operacionais em sessão volátil (RAM). Recursos das fases seguintes (persistência de conversas em disco/SQLite, memória contextual de longo prazo, agentes/ferramentas autônomas e consumo de áudio/visão na UI) ainda não foram implementados.

---

## 2. Stack e Dependências Reais

### Plataforma, SDK e Linguagem (`.csproj`)
Conforme verificado em `src/BlackHole.App/BlackHole.App.csproj`:
- **SDK do Projeto:** `Microsoft.NET.Sdk.Razor`
- **Target Framework:** `net9.0-windows` (`.NET 9`, C# 13 habilitado por padrão — utilizando *collection expressions*, *primary constructors* e `System.Threading.Lock`)
- **Tipo de Saída:** `WinExe` com `<UseWPF>true</UseWPF>`
- **Opções de Compilação:** `<Nullable>enable</Nullable>`, `<ImplicitUsings>enable</ImplicitUsings>`, `<RootNamespace>BlackHole.App</RootNamespace>`
- **SDK verificado na máquina de build:** `.NET 9.0.321`
- **WebView Runtime exigido no Windows:** Microsoft Edge WebView2 Runtime

### Pacotes NuGet Instalados (`BlackHole.App.csproj`)
| Pacote NuGet | Versão | Uso Real no Projeto |
| :--- | :--- | :--- |
| `Microsoft.AspNetCore.Components.WebView.Wpf` | `9.0.*` | Hospedagem do componente WPF `BlazorWebView` e `AddWpfBlazorWebView()` / `AddBlazorWebViewDeveloperTools()` (`DEBUG`). |
| `Microsoft.Extensions.DependencyInjection` | `9.0.*` | Container de DI em `MainWindow.xaml.cs` registrando `HttpClient`, `NativeDialogService` e `KoboldEngineService` como *Singletons*. |

> **Observação:** Não há pacotes de banco de dados (SQLite/EF Core), bibliotecas de terceiros de UI (MudBlazor/Radzen), Markdown parsers ou frameworks de agentes instalados no `.csproj`.

### Bibliotecas e Tecnologias de Front-end e Back-end
- **Back-end (C# / .NET 9 BCL):** `System.Diagnostics.Process` (gerenciamento do subprocesso KoboldCpp), `System.Net.Http.HttpClient` (requisições REST e leitura de stream SSE), `System.Text.Json` (serialização de configurações, payloads e parsing de respostas/telemetria), `Microsoft.Win32` (`OpenFileDialog`, `SaveFileDialog`, `OpenFolderDialog` via WPF `Dispatcher`).
- **Front-end (Blazor Hybrid):** Componentes Razor (`.razor`), HTML5 semântico, **CSS3 puro** (`wwwroot/css/app.css`, 1.718 linhas — sem Tailwind ou frameworks CSS externos), **JavaScript Vanilla** (`wwwroot/js/ui-interop.js`, 261 linhas) integrado via `IJSRuntime` e `_framework/blazor.webview.js`.
- **Fontes externas (única chamada externa no front-end):** `wwwroot/index.html` importa `Plus Jakarta Sans` e `JetBrains Mono` do Google Fonts (`fonts.googleapis.com`), com fallback automático para fontes locais do Windows (`Segoe UI`, `Cascadia Mono`, `Consolas`).

---

## 3. Estrutura Atual de Pastas e Arquivos

Árvore real do workspace (omitindo diretórios gerados `.git/`, `bin/` e `obj/`):

```text
Projeto_BlackHole/
├── .gitattributes                                           # Normalização automática de quebras de linha (LF) no Git.
├── .gitignore                                               # Ignora bin/obj/.vs, binários do KoboldCpp, modelos GGUF e Config/*.json.
├── BlackHole.sln                                            # Solução Visual Studio (.NET) contendo o projeto BlackHole.App.
├── README.md                                                # Visão geral do projeto, resumo das 6 páginas da Konfig e roadmap.
├── Planejamento Administrativo.md                           # Histórico de decisões, escopo MVP e especificações da equipe.
├── KoboldSettings.md                                        # Especificação de referência dos parâmetros CLI/JSON do KoboldCpp.
├── Home · LostRuins_koboldcpp Wiki 2026-11-27 19-21-55.pdf  # Cópia local em PDF da Wiki do KoboldCpp usada como referência técnica.
├── docs/
│   └── STATUS_IMPLEMENTACAO.md                              # Este documento técnico de estado real da implementação.
├── Engine/
│   ├── .gitkeep                                             # Mantém a pasta Engine/ versionada no repositório.
│   └── koboldcpp-oldpc.exe                                  # Binário local do motor KoboldCpp (~503 MB, ignorado pelo Git).
├── Models/
│   ├── .gitkeep                                             # Mantém a pasta Models/ versionada no repositório.
│   ├── Qwen3-4B-Instruct-2507-Q5_K_M.gguf                   # Modelo LLM local Qwen3 4B (~2,89 GB, ignorado pelo Git).
│   ├── LFM3-VL-2B-Q4_K_M.gguf                               # Modelo local multimodal LFM3-VL 2B (~1,10 GB, ignorado pelo Git).
│   └── mmproj-LFM3-VL-2B-BF16.gguf                          # Projetor multimodal MMProj local (~379 MB, ignorado pelo Git).
└── src/
    └── BlackHole.App/
        ├── BlackHole.App.csproj                             # Definição do projeto .NET 9 WPF + Razor e dependências NuGet.
        ├── App.xaml                                         # Declaração da aplicação WPF apontando StartupUri para MainWindow.xaml.
        ├── App.xaml.cs                                      # Code-behind mínimo da classe Application WPF.
        ├── MainWindow.xaml                                  # Janela desktop WPF (1360×820) com o controle BlazorWebView (#app).
        ├── MainWindow.xaml.cs                               # Inicializa DI (HttpClient, NativeDialogService, KoboldEngineService) e descarta no Closed.
        ├── _Imports.razor                                   # Diretivas @using globais para todos os componentes Razor.
        ├── Components/
        │   ├── Routes.razor                                 # Roteador Blazor padrão com fallback de página não encontrada.
        │   ├── StudioView.cs                                # Enum das 4 visões da UI: Entry, Konfig, Chat e Telemetria.
        │   ├── Pages/
        │   │   └── Home.razor                               # Shell principal: fundo cósmico, topbar, 3 pílulas, troca de seções, toast e rodapé.
        │   └── Sections/
        │       ├── EntrySection.razor                       # Tela inicial com card central flutuante e chips de navegação rápida.
        │       ├── KonfigSection.razor                      # Painel de configuração do KoboldCpp em 6 páginas deslizantes + inspetor CLI/JSON/Logs.
        │       ├── ChatSection.razor                        # Interface de chat local conectado a /v1/chat/completions com streaming SSE.
        │       └── TelemetriaSection.razor                  # Painel de métricas do motor (/api/extra/perf, modelo, contexto) e preview CLI.
        ├── Models/
        │   └── KoboldSettings.cs                            # Modelos tipados (KoboldCliConfig, KoboldSamplerConfig), EngineRunState e regras de dependência.
        ├── Services/
        │   ├── KoboldEngineService.cs                       # Orquestrador do processo KoboldCpp, gerador de CLI/JSON, cliente HTTP/SSE e persistência JSON.
        │   └── NativeDialogService.cs                       # Wrapper STA para diálogos nativos WPF (abrir arquivo, salvar arquivo e escolher pasta).
        └── wwwroot/
            ├── index.html                                   # HTML raiz do BlazorWebView carregando fontes, CSS, ui-interop.js e blazor.webview.js.
            ├── css/
            │   └── app.css                                  # Design System completo em CSS puro (variáveis, glassmorphism, Grid/Flexbox, sliders, switches e carrossel).
            └── js/
                └── ui-interop.js                            # Interop JS: atalhos globais (K/C/T/ESC), pulso 3D das pílulas, controle do carrossel e cópia p/ clipboard.
```

> **Pasta criada sob demanda em tempo de execução:** `Config/kobold-settings.json` (criada automaticamente por `KoboldEngineService.SaveSettings()` ao salvar o perfil ou iniciar o motor; ignorada pelo `.gitignore`).

---

## 4. Mapa de O Que Já Foi Implementado

### 4.1 Interface Visual (Front-end / Blazor / CSS / JS)

- **Shell e Navegação (`Home.razor`, `StudioView.cs`, `ui-interop.js`):**
  - Layout raiz em coluna Flexbox (`.bh-shell`, `min-height: 100vh`) com fundo fixo cósmico animado (3 nebulosas com `filter: blur` + dot grid), barra superior (`.bh-topbar`) exibindo status em tempo real (`Online`/`Standby`) e backend selecionado, navegação central em 3 pílulas táteis 3D (`Konfig`, `Chat`, `Telemetria`), palco central (`.bh-main`) com `@switch`, toast flutuante temporizado (`2,8s`) e rodapé com cola de atalhos.
  - Atalhos globais via `ui-interop.js`: `[K]` Konfig, `[C]` Chat, `[T]` Telemetria e `[ESC]` Tela Inicial (bloqueados automaticamente enquanto o foco está em `INPUT`, `TEXTAREA` ou `SELECT`, onde `ESC` apenas executa `blur()`).
  - Animação de pulso (`galaxy-pulse`) ao selecionar pílulas e foco acessível no título da seção ativa; suporte a `@media (prefers-reduced-motion: reduce)`.
- **Tema e Design System (`wwwroot/css/app.css`):**
  - Tema **claro** (`color-scheme: light`, fundo `#F8F6F0` com superfícies *glassmorphism* e acento violeta `#7c3aed` / esmeralda `#10b981`). Não há Dark Mode implementado.
  - Grids responsivos com breakpoints: `.bh-metrics-grid` (`4 col` → `2 col` em `≤1100px`), `.bh-form-grid-3` (`3 col` → `2 col` em `≤1024px` → `1 col` em `≤820px`), `.bh-form-grid` (`2 col` → `1 col` em `≤820px`) e `.bh-split-grid` (`5fr 7fr` → `1 col` em `≤1024px`).
  - Controles customizados acessíveis: sliders nativos `<input type="range">` pareados com `<input type="number">` (`.bh-slider-combo`), toggles binários `role="switch"` (`.bh-switch`), chips de preset (`.bh-preset-chip`), lista dinâmica de tags removíveis (`.bh-tag-chip`) e alertas visuais para trava `--config` e erros do motor.
- **Tela `EntrySection.razor`:**
  - Card central flutuante com título, subtítulo e 3 chips clicáveis (`[K] Configurar Modelo`, `[C] Abrir Chat`, `[T] Ver Telemetria`).
- **Tela `KonfigSection.razor` (2.654 linhas):**
  - Cabeçalho com badges de estado (`ONLINE • PID`, `INICIALIZANDO...`, `EXTERNO ATIVO`, `MOTOR PARADO`, alerta `🔄 Reinício pendente p/ flags CLI`) e botões `Ver CLI / Logs`, `Salvar Perfil`, `Parar Motor ■` e `▶ Inicializar / 🔄 Reiniciar KoboldCpp`.
  - Carrossel horizontal nativo com CSS Scroll Snap (`scroll-snap-type: x mandatory`), navegação por setas `Anterior` / `Próxima`, 6 marcadores numerados (`aria-current="true"`), anúncio acessível (`aria-live="polite"`) e sincronização bidirecional via `ui-interop.js` (`scroll` / `scrollend`).
  - **Página 1:** Seletor de executável e modelo com `<datalist>` populado pelo scanner local + botões `Procurar`/`Arquivo`/`Pasta`, presets `Jujake` e `Hamgái`, botão `Re-escanear Pastas`, trava `--config`, switches de launcher, 4 botões utilitários (`--analyze`, `--benchmark`, `--exportconfig`, `--exporttemplate`) e `Restaurar Padrões`.
  - **Página 2:** Sliders + inputs numéricos para todos os samplers em tempo real, chips rápidos para `Max Tokens`, exibição condicional de `Mirostat Tau`/`Eta`, switches de fluxo, listas dinâmicas de `Stop Sequences` e `Phrase Banning`, textareas para `Grammar (GBNF)` e `Logit Bias (JSON)` com validação no `onblur`.
  - **Página 3:** Backend (`Auto`/`Vulkan`/`CUDA`/`CPU`), `GPU Layers`, slider logarítmico/discreto de `Context Size` (`256` a `262.144`) + chips (`2K`..`256K`), `Autofit`, campos condicionais de CUDA (`MMQ`, `Row Split`), threads, `Batch Size`, `Quantized KV`, toggles de memória/CPU e controles Multi-GPU/MoE.
  - **Página 4:** `Context Shifting`, `Fast Forwarding`, `Smart Cache`, `BOS Token`, `Jinja` + `Jinja Tools` + `Jinja Kwargs` (validado JSON), `Chat Completions Adapter` (com atalho `AutoGuess`), toggle de RoPE customizado (desligado por padrão), `Override Native Context`, `Text LoRA`, `Default Gen Amount`, `Gen Defaults JSON` (validado JSON), `Guidance (CFG)`, `Override KV` e `Override Tensors`.
  - **Página 5:** Caminhos e ajustes para `MMProj` (visão), `Whisper`, `TTS` (modelo, tokenizer, pasta de vozes, GPU, threads, max tokens), `Embeddings` e `Draft Model` (Speculative Decoding), com bloqueio/atenuação automática dos subcampos quando o modelo pai não está preenchido.
  - **Página 6:** `Host IP` (com chips `Local`/`LAN`), `Porta HTTP`, `MCP Config`, campos de senha com botão `Mostrar`/`Ocultar` (`Password`, `AdminPassword`, `HordeKey`), SSL, limites (`Rate Limit`, `Max Request Size`, `Gen Limit`, `Multiuser`), `Multiplayer`, `Preload Story`, `SaveData`, cascata `Admin → Router → Autoswap`, `Quiet`, `Debug Mode`, `OnReady`, `AI Horde` e `Extra Raw Flags`.
  - **Gaveta Inspetora retrátil:** 4 abas internas (`Comando CLI`, `Payload API JSON`, `Logs do Motor` até 250 linhas e resultado do último utilitário) + botão `Copiar` (via `navigator.clipboard`).
- **Tela `ChatSection.razor`:**
  - Cabeçalho com indicador de conexão, nome do modelo ativo, badge dos samplers ativos (`Temp` e `MaxTokens`), atalhos para `Konfig` e `Início`.
  - Lista rolável de mensagens (`.bh-chat-messages`) com avatares `DEV` / `BH`, bolhas diferenciadas e bloco `<pre>` para comando CLI em mensagens de orientação.
  - Barra inferior `<form>` com `<input type="text">` e botão `Enviar` / `Gerando...`, atualizando a bolha da IA token a token durante SSE.
- **Tela `TelemetriaSection.razor`:**
  - Cabeçalho com nome do modelo, tags de backend/versão/status, contexto efetivo e botões `↻ Atualizar Sensores`, `Ajustar Konfig [K]` e `Abrir Chat [C]`.
  - Grade de 4 cards: `THROUGHPUT` (`tok/s` via `/api/extra/perf`), `GPU OFFLOAD` (`--gpulayers` / `FIT` / `AUTO` + KV Cache), `PROMPT EVAL` (`ms` via `/api/extra/perf` + Batch + Flash Attention) e `TURNOS DE SESSÃO` (`SavedTurnsCount` + Temp/Top-P).
  - Card inferior com preview da linha de comando sincronizada e URL base da API.

### 4.2 Lógica e Serviços (Back-end C#)

- **`Models/KoboldSettings.cs`:**
  - `KoboldSettings`: agrega `KoboldCliConfig Cli` e `KoboldSamplerConfig Samplers`.
  - `KoboldCliConfig`: 82 propriedades de configuração CLI, propriedade calculada `HasConfigPresetLock` e método `EnforceDependencies()` (aplica `Math.Clamp` nos limites numéricos e regras de dependência: `SkipLauncher ⇒ !ShowGui`, `CPU/Failsafe ⇒ GpuLayers=0 & !Autofit`, `!FastForwarding ⇒ !ContextShifting & SmartCache=0`, `UseSwa ⇒ !ContextShifting`, `!AdminMode ⇒ !RouterMode & !AutoswapMode`, `!RouterMode ⇒ !AutoswapMode`).
  - `KoboldSamplerConfig`: 25 propriedades de amostragem/geração e método `EnforceBounds()`.
  - `EngineRunState`: enum (`Stopped`, `Starting`, `Running`, `ExternalServer`, `Error`).
  - `UtilityRunResult`: `record` imutável (`Success`, `Title`, `CommandLine`, `Output`).
- **`Services/KoboldEngineService.cs` (1.522 linhas — Singleton):**
  - **Descoberta de workspace e arquivos:** `ResolveWorkspaceRoot()` (sobe diretórios procurando `BlackHole.sln` ou `Engine/`+`Models/`), `ScanEngineExecutables()`, `ScanAvailableModels()`, `ResolvePath()`, `ToWorkspaceRelativeIfInside()` e `AutoFillWorkspaceDefaults()`.
  - **Persistência local de perfil:** `LoadSettings()`, `SaveSettings()` (salva JSON indentado em `Config/kobold-settings.json`) e `ResetToDefaults()`.
  - **Montagem de CLI e Payload:** `BuildCliArgumentsList()` (respeita trava `--config`, mascara senhas em `BuildCliCommandPreview()`), `BuildChatCompletionsPayload()`, `BuildApiPayloadPreviewJson()` e `SanitizePrompt()` (colapsa quebras excedentes quando `TrimWhitespace = true`).
  - **Gerenciamento de processo:** `StartOrRestartEngineAsync()` (salva config, valida executável e modelo, encerra processo anterior, sobe `Process` sem janela redirecionando `stdout`/`stderr` em UTF-8, monitora `Exited` e faz polling de readiness por até **45 segundos** a cada `750ms`), `StopEngineAsync()` (`Kill(entireProcessTree: true)`), `Dispose()` (encerra árvore do processo ao fechar a janela WPF) e propriedade `NeedsRestart` (compara assinatura CLI atual com a aplicada no boot).
  - **Comunicação HTTP / SSE:**
    - `GET /api/extra/version` (`ProbeServerAsync`, timeout 2s)
    - `GET /api/v1/model` (modelo carregado)
    - `GET /api/extra/true_max_context_length` (contexto real)
    - `GET /api/extra/perf` (`last_process`, `last_eval`, `last_token_count`)
    - `POST /v1/chat/completions` (`SendChatCompletionAsync`, modo SSE com parsing de `data:` / `[DONE]` e fallback síncrono; envia `Authorization: Bearer <Password>` se `Password` estiver configurado).
  - **Execução de utilitários:** `RunAnalyzeGgufAsync()`, `RunBenchmarkAsync()`, `ExportConfigAsync()` e `ExportTemplateAsync()`.
  - **Validação JSON:** `IsValidOptionalJsonObject()` usada em `LogitBiasJson`, `JinjaKwargs` e `GenDefaultsJson`.
- **`Services/NativeDialogService.cs` (Singleton):**
  - `PickOpenFileAsync`, `PickSaveFileAsync` e `PickFolderAsync` executando de forma segura na thread STA da UI via `Application.Current.Dispatcher`.

### 4.3 Configurações e Parâmetros Ligados ao Código e à Interface

| Escopo / Página | Parâmetros Reais Ligados (Modelo + UI + EngineService) |
| :--- | :--- |
| **Página 1 — Launcher (🔄 CLI)** | Executável (`Engine/`), `--model` (suporta múltiplas URLs separadas por espaço), `--config` (com trava), `--nomodel`, `--skiplauncher`, `--showgui`, `--launch`, `--singleinstance`, `--downloaddir`, `--ignoremissing`, utilitários `--analyze`, `--benchmark`, `--exportconfig`, `--exporttemplate`. |
| **Página 2 — Samplers (⚡ JSON)** | `temperature`, `max_tokens`, `top_p`, `rep_pen`, `top_k`, `min_p`, `top_a`, `tfs`, `typical`, `dynatemp_range`, `xtc_probability`, `xtc_threshold`, `dry_multiplier`, `mirostat`, `mirostat_tau`, `mirostat_eta`, `stream`, `use_default_badwordsids` + `ban_eos_token`, `trim_sentences` + `trim_stop`, `TrimWhitespace` (pré-processamento local), `sampler_order`, `stop` (com unescape de `\n`, `\r\n`, `\t`), `banned_tokens`, `grammar`, `logit_bias`. |
| **Página 3 — Hardware/GPU (🔄 CLI)** | `--usevulkan`, `--usecuda` (`mmq`/`nommq`, `rowsplit`), `--usecpu`, `--gpulayers`, `--autofit`, `--autofitpadding`, `--contextsize`, `--threads`, `--blasthreads`, `--batchsize`, `--noflashattention` (quando `OFF`), `--quantkv`, `--useswa`, `--lowvram`, `--usemmap`, `--usemlock`, `--maingpu`, `--device`, `--tensor_split`, `--nopipelineparallel`, `--moeexperts`, `--moecpu`, `--noavx2`, `--failsafe`, `--highpriority`, `--foreground`. |
| **Página 4 — Contexto/RoPE/LoRA (🔄 CLI)** | `--noshift` (quando `OFF`), `--nofastforward` (quando `OFF`), `--smartcache`, `--jinja`, `--jinjatools`, `--jinja_kwargs`, `--chatcompletionsadapter`, `--nobostoken`, `--ropeconfig` (opcional), `--overridenativecontext`, `--lora`, `--loramult`, `--defaultgenamt`, `--gendefaults`, `--gendefaultsoverwrite`, `--enableguidance`, `--overridekv`, `--overridetensors`. |
| **Página 5 — Multimodal/Áudio/Draft (🔄 CLI)** | `--mmproj`, `--mmprojcpu`, `--visionmaxres`, `--whispermodel`, `--ttsmodel`, `--ttswavtokenizer`, `--ttsdir`, `--ttsgpu`, `--ttsthreads`, `--ttsmaxlen`, `--embeddingsmodel`, `--embeddingsmaxctx`, `--embeddingsgpu`, `--draftmodel`, `--draftamount`, `--draftgpulayers`, `--draftgpusplit`. |
| **Página 6 — Rede/MCP/Admin/Debug (🔄 CLI)** | `--host`, `--port`, `--remotetunnel`, `--websearch`, `--mcpfile`, `--password`, `--ssl`, `--nocertify`, `--ratelimit`, `--maxrequestsize`, `--genlimit`, `--multiuser`, `--multiplayer`, `--preloadstory`, `--savedatafile`, `--admin`, `--admindir`, `--adminpassword`, `--adminunloadtimeout`, `--routermode`, `--autoswapmode`, `--quiet`, `--debugmode`, `--onready`, `--hordemodelname`, `--hordeworkername`, `--hordekey`, `--hordemaxctx`, `--hordegenlen`, além de `ExtraRawFlags`. |

> **Fora da implementação atual:** Os parâmetros da **Sub-aba 6** de `KoboldSettings.md` (**Stable Diffusion `--sd*`** e **AceStep `--music*`**) **não** existem em `KoboldSettings.cs`, `KoboldEngineService.cs` nem `KonfigSection.razor` (apenas utilizáveis manualmente via campo `ExtraRawFlags`).

---

## 5. Status por Funcionalidade (Checklist Real)

### ✅ Concluído / Funcional
- [x] Estrutura da solução WPF + .NET 9 + Blazor Hybrid (`BlazorWebView`) sem portas web extras para a UI.
- [x] Shell visual responsivo com CSS puro (Grid/Flexbox), navegação por pílulas, toast de feedback e atalhos globais (`K`, `C`, `T`, `ESC`).
- [x] Aba **Konfig** com carrossel de 6 páginas, validações de dependências CLI, validação de campos JSON no `blur`, diálogos nativos de arquivo/pasta e gaveta inspetora (`CLI`, `JSON`, `Logs`, `Utilitários`) com cópia para área de transferência.
- [x] Persistência local das configurações do motor e samplers em `Config/kobold-settings.json`.
- [x] Gerenciamento completo do processo `koboldcpp` em C# (iniciar, reiniciar, encerrar árvore de processos, detecção de servidor externo e captura de `stdout`/`stderr`).
- [x] Integração dos 4 utilitários CLI do KoboldCpp (`--analyze`, `--benchmark`, `--exportconfig`, `--exporttemplate`).
- [x] Envio de mensagens para `POST /v1/chat/completions` com suporte a streaming SSE e aplicação imediata dos samplers JSON.
- [x] Leitura real de telemetria básica via API do KoboldCpp (`/api/extra/version`, `/api/v1/model`, `/api/extra/true_max_context_length`, `/api/extra/perf`).

### 🔄 Em Andamento / Parcial (ou apenas configuração CLI / funcional básico)
- [ ] **Chat Local (`ChatSection.razor`):** Funcional para envio/recebimento via SSE, porém ainda **sem** persistência do histórico ao alternar de aba (perde mensagens ao sair do Chat), sem botão "Nova Sessão", sem `System Prompt` configurável, sem cancelamento de geração em andamento, sem auto-scroll automático durante streaming, sem renderização de Markdown e com `<input>` de linha única (sem `<textarea>` / `Shift+Enter`).
- [ ] **Telemetria (`TelemetriaSection.razor`):** Consome dados reais da API do KoboldCpp, mas atualiza apenas ao abrir a tela, ao concluir turnos ou clicando em "Atualizar Sensores" (sem polling automático e sem leitura de métricas nativas do hardware Windows como uso de VRAM/RAM/GPU).
- [ ] **Suporte Multimodal (Visão/MMProj), STT (Whisper), TTS, Embeddings, MCP e WebSearch:** Parâmetros CLI já configuráveis nas Páginas 5 e 6 e repassados ao processo do KoboldCpp, porém **não há** interface nem código cliente C# para anexar imagens, gravar/reproduzir áudio, consultar `/v1/embeddings` ou orquestrar chamadas MCP na UI.
- [ ] **Modo 100% Air-gapped:** Toda a lógica e inferência rodam localmente, mas `wwwroot/index.html` ainda referencia CSS externo do Google Fonts.

### ⏳ Pendente / Ainda não implementado
- [ ] **Sub-aba 6 (`KoboldSettings.md`):** Controles dedicados de geração de imagem (Stable Diffusion `--sd*`) e música (AceStep `--music*`).
- [ ] **Memória contextual em arquivo local:** Atualização de resumo/memória a cada turno além da janela de contexto.
- [ ] **Banco de Dados Local (SQLite):** Persistência de sessões de chat, histórico de mensagens, fatos e busca semântica vetorial.
- [ ] **Framework de Agentes e Autonomia:** Loop de decisão autônoma e ferramentas supervisionadas (criar/editar/mover arquivos locais no Windows).
- [ ] **Voz local na aplicação:** Captura de microfone e reprodução de síntese de voz integradas à interface.
- [ ] **Dark Mode / Alternância de Tema:** Interface atual existe apenas em tema claro.
- [ ] **Testes automatizados:** Não existe projeto de testes unitários ou de integração na solução.

---

## 6. Problemas Conhecidos / Pendências Técnicas

1. **Status de Compilação e TODOs:**
   - ✅ `dotnet build BlackHole.sln` compila limpo (`0 erros`, `0 avisos`).
   - ✅ Nenhum marcador `TODO`, `FIXME`, `HACK` ou `NotImplemented` foi encontrado no código-fonte atual.
2. **Divergência no nome do executável OldPC (`koboldcpp-oldpc.exe` vs `koboldcpp_oldpc.exe`):**
   - O arquivo real na pasta `Engine/` chama-se `koboldcpp-oldpc.exe` (com hífen), porém `ApplyPresetHamgai()` em `KonfigSection.razor` (linha 2234) e o fallback em `KoboldEngineService.cs` (linha 81) usam `Engine\koboldcpp_oldpc.exe` (com underscore). Clicar no **Preset Hamgái** hoje aponta para um caminho inexistente até o usuário ajustar manualmente ou padronizar o nome.
3. **Histórico do Chat é descartado ao navegar entre abas:**
   - `_messages` reside dentro do componente `ChatSection.razor`. Ao trocar para `Konfig` ou `Telemetria`, o Blazor desmonta `ChatSection` e a conversa atual em tela desaparece (o histórico deveria ser movido para um serviço Singleton de estado de sessão).
4. **Incompatibilidade de esquema URL quando `--ssl` está ativo:**
   - `KoboldEngineService.GetBaseEndpointUrl()` sempre retorna `http://{host}:{port}` (linha 222), não alternando para `https://` quando `SslCertPath` e `SslKeyPath` estão preenchidos.
5. **Timeout padrão do `HttpClient` (100 segundos):**
   - `MainWindow.xaml.cs` registra `AddSingleton<HttpClient>()` com `Timeout` padrão de 100s. Em hardware limitado (CPU/GPU antiga) ou contextos muito longos, o *prompt eval* ou uma geração extensa pode estourar esse limite.
6. **Envio redundante de índice de GPU com `--maingpu`:**
   - Em `KoboldEngineService.BuildCliArgumentsList()`, se `MainGpu >= 0` com backend `Vulkan` ou `CUDA`, o índice é adicionado tanto logo após `--usevulkan`/`--usecuda` quanto novamente em `--maingpu`. Recomenda-se validar o comportamento no `koboldcpp-oldpc.exe` real.
7. **Dependência externa no `index.html`:**
   - Links para `https://fonts.googleapis.com` violam estritamente a proposta *100% air-gapped* (embora façam fallback gracioso offline).
8. **Higiene do Repositório Git antes de push/merge na `main`:**
   - Há alterações não commitadas em 10 arquivos rastreados e as pastas novas `src/BlackHole.App/Models/` e `src/BlackHole.App/Services/` ainda estão como *untracked*.
   - O arquivo `Home · LostRuins_koboldcpp Wiki 2026-11-27 19-21-55.pdf` está solto na raiz do repositório; avaliar se deve ser movido para `docs/` ou removido do versionamento.
   - `Planejamento Administrativo.md` menciona seções antigas e novas lado a lado (ex: referência a `KoboldService.cs` e Dark Mode na seção 2.1, enquanto a implementação real usa `KoboldEngineService.cs` e tema claro).
9. **Configuração manual ainda exigida por desenvolvedor:**
   - Baixar manualmente o binário `koboldcpp.exe` (ou `koboldcpp-oldpc.exe`) e colocá-lo em `Engine/`.
   - Baixar manualmente ao menos um modelo `.gguf` e colocá-lo em `Models/`.
   - Garantir que o `.NET 9 SDK` esteja no `PATH` do sistema/usuário.

---

## 7. Como Executar o Projeto Hoje

### Pré-requisitos
- **Sistema Operacional:** Windows 10 ou Windows 11 (x64).
- **.NET 9 SDK:** Instale o [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) (testado com `9.0.321`) e confirme que `dotnet --version` responde no PowerShell.
- **Microsoft Edge WebView2 Runtime:** Já vem instalado no Windows 11 e na maioria das instalações do Windows 10 (caso ausente, baixar no site oficial da Microsoft).

### Passo a passo

1. **Clonar o repositório:**
   ```powershell
   git clone https://github.com/raphaelquefez/Projeto_BlackHole.git
   cd Projeto_BlackHole
   ```

2. **Adicionar o motor KoboldCpp (`Engine/`):**
   - Baixe o executável oficial do [KoboldCpp Releases](https://github.com/LostRuins/koboldcpp/releases) (`koboldcpp.exe` para CPUs modernas com AVX2 ou `koboldcpp_oldpc.exe` / `koboldcpp-oldpc.exe` para CPUs sem AVX2).
   - Coloque o arquivo `.exe` dentro da pasta `Engine/` na raiz do repositório.

3. **Adicionar um modelo GGUF (`Models/`):**
   - Baixe um modelo `.gguf` (ex.: `Qwen3-4B-Instruct-2507-Q5_K_M.gguf` ou `Qwen3.5-4B-Q5_K_M.gguf`) e coloque dentro da pasta `Models/` na raiz do repositório.

4. **Restaurar pacotes, compilar e executar:**
   ```powershell
   dotnet restore BlackHole.sln
   dotnet run --project src/BlackHole.App/BlackHole.App.csproj
   ```
   *(Caso o `dotnet` não esteja no `PATH` global em uma instalação local de usuário, chame o caminho completo do executável, por exemplo `& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" run --project src/BlackHole.App/BlackHole.App.csproj`.)*

5. **Primeira inicialização dentro do BlackHole Studio:**
   - Pressione **`[K]`** (ou clique na pílula **Konfig**).
   - Na **Página 1**, confirme o executável em `Engine/` e o modelo `.gguf` em `Models/` (ou clique em **Procurar** / **Arquivo**).
   - *(Opcional)* Ajuste o backend (`Vulkan`, `CUDA`, `CPU` ou `Auto`) e o `Context Size` na **Página 3**, e os samplers na **Página 2**.
   - Clique em **▶ Inicializar KoboldCpp** (as configurações serão salvas automaticamente em `Config/kobold-settings.json` e os logs aparecerão na gaveta inspetora).
   - Aguarde o status mudar para **`ONLINE • PID ...`** e pressione **`[C]`** (**Chat**) para conversar com o modelo local ou **`[T]`** (**Telemetria**) para conferir as métricas do motor.
