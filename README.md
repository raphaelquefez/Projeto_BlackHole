# 🕳️ Projeto BlackHole

Inteligência Artificial Local e Autônoma desenvolvida para Windows com foco em leveza, privacidade (**100% offline / air-gapped**) e arquitetura limpa sem proliferação de portas de rede.

> Projeto desenvolvido por estudantes de Análise e Desenvolvimento de Sistemas (ADS).

---

## 🛠️ Stack Tecnológica

- **Linguagem & Core:** C# (.NET 9 Desktop Windows)
- **Interface Visual (UI):** Blazor Hybrid (WPF `BlazorWebView` + HTML5 + CSS3 com Flexbox, Grid & Scroll Snap)
- **Motor LLM Local:** KoboldCpp (`http://127.0.0.1:5001` — aceleração **Vulkan** / **CUDA** / **CPU**)
- **Modelos Base Homologados:**
  - `Qwen3.5-4B-Q5_K_M.gguf` (~2.92 GB • Perfil RX 6600 8 GB VRAM)
  - `Qwen3-4B-Instruct-2507-Q5_K_M.gguf` (~2.80 GB • Perfil GTX 1060 6 GB VRAM / `koboldcpp_oldpc.exe`)
- **Arquitetura de Rede:** Monolito local (apenas 1 porta local aberta para o motor KoboldCpp; orquestração, UI e serviços rodando *in-process*)

---

## ⚙️ Aba Konfig — Orquestração Completa do KoboldCpp

A aba **Konfig** organiza todos os parâmetros oficiais do KoboldCpp em **6 páginas roláveis horizontalmente** (navegação por setas **`<` / `>`**, pílulas diretas de módulo ou gestos de rolagem lateral), com janela maximizada, barra de navegação superior oculta (revelada no *hover*), layout compacto em **2 colunas** no Launcher e **3 colunas** nos demais módulos, além de **tooltips `?` em todas as 129 opções** baseados na Wiki oficial do KoboldCpp, divididos em dois escopos de execução:

- **Inicialização (CLI Flags):** Argumentos montados pelo `KoboldEngineService` ao iniciar/reiniciar o processo `koboldcpp.exe`.
- **Tempo Real (API JSON):** Aplicado instantaneamente a cada requisição em `/v1/chat/completions` sem reiniciar o motor.

| Página | Seção | Escopo | Principais Controles |
| :---: | :--- | :---: | :--- |
| **1** | **Modelo Principal e Launcher** | 🔄 CLI | Seletor de executável (`Engine/`), `--model` (`Models/`), trava `--config` (`.kcpps`), `--nomodel`, `--skiplauncher`, `--showgui`, `--launch`, `--singleinstance`, `--downloaddir`, `--ignoremissing`, presets rápidos e **4 utilitários** (`--analyze`, `--benchmark`, `--exportconfig`, `--exporttemplate`). |
| **2** | **Samplers e Geração** | ⚡ API JSON | `temperature`, `max_tokens`, `top_p`, `rep_pen`, `top_k`, `min_p`, `top_a`, `tfs`, `typical`, `dynatemp_range`, `xtc_probability`/`xtc_threshold`, `dry_multiplier`, `mirostat` (`v1`/`v2`, `tau`, `eta`), `stream` (SSE), `EOS Token Ban`, `trim_sentences`, `Trim Whitespace`, `sampler_order`, `stop`, `banned_tokens`, `grammar` (GBNF) e `logit_bias`. |
| **3** | **Hardware, Memória e GPU** | 🔄 CLI | Backend (`Auto`, `Vulkan`, `CUDA`, `CPU`), `--gpulayers`, `--autofit` / `--autofitpadding`, `--contextsize` (`256`–`262,144`), `--threads`, `--blasthreads`, `--batchsize`, Flash Attention, `--quantkv` (`F16`/`Q8`/`Q4`/`BF16`), `--useswa`, `--lowvram`, `--usemmap`, `--usemlock`, Multi-GPU (`--maingpu`, `--device`, `--tensor_split`), MoE (`--moeexperts`, `--moecpu`), `--noavx2`, `--failsafe`, `--highpriority` e `--foreground`. |
| **4** | **Contexto, Templates, RoPE e LoRA** | 🔄 CLI | Context Shifting (`--noshift`), Fast Forwarding (`--nofastforward`), `--smartcache`, `--jinja` / `--jinjatools` / `--jinja_kwargs`, `--chatcompletionsadapter` (`AutoGuess.json`), `--nobostoken`, `--ropeconfig` opcional (preserva RoPE nativo do GGUF por padrão), `--overridenativecontext`, `--lora` / `--loramult`, `--defaultgenamt`, `--gendefaults`, `--enableguidance`, `--overridekv` e `--overridetensors`. |
| **5** | **Multimodal, Áudio, Embeddings e Draft** | 🔄 CLI | Visão/Áudio (`--mmproj`, `--mmprojcpu`, `--visionmaxres`), STT (`--whispermodel`), TTS (`--ttsmodel`, `--ttswavtokenizer`, `--ttsdir`, `--ttsgpu`, `--ttsthreads`, `--ttsmaxlen`), Embeddings (`--embeddingsmodel`, `--embeddingsmaxctx`, `--embeddingsgpu`) e Speculative Decoding (`--draftmodel`, `--draftamount`, `--draftgpulayers`, `--draftgpusplit`). |
| **6** | **Rede, Segurança, MCP, Admin e Debug** | 🔄 CLI | `--host`, `--port`, `--remotetunnel`, `--websearch`, `--mcpfile` (`mcp.json`), `--password`, `--ssl`, `--nocertify`, `--ratelimit`, `--maxrequestsize`, `--genlimit`, `--multiuser`, `--multiplayer`, `--preloadstory`, `--savedatafile`, `--admin` → `--routermode` → `--autoswapmode`, `--quiet`, `--debugmode`, `--onready`, Worker AI Horde e flags CLI extras. |

---

## 📂 Estrutura do Repositório

```text
Projeto_BlackHole/
├── arquiteturaimagens/          # Diagramas visuais evolutivos da arquitetura do projeto (.png)
├── Engine/                      # Coloque aqui koboldcpp.exe ou koboldcpp_oldpc.exe (ignorado pelo Git)
├── Models/                      # Coloque aqui os modelos .gguf / .bin / .onnx (ignorado pelo Git)
├── Config/                      # Perfil local persistido automaticamente (kobold-settings.json)
├── src/
│   └── BlackHole.App/
│       ├── Components/
│       │   ├── Pages/           # Shell principal (Home.razor: fundo cósmico, dock hover-reveal e palco 100vh)
│       │   └── Sections/        # Entry, Konfig (6 módulos compactos + tooltips Wiki), Chat (sessões + SSE) e Telemetria
│       ├── Models/              # Modelos tipados e regras de dependência (KoboldSettings.cs)
│       ├── Services/            # Orquestrador KoboldEngineService e diálogos nativos WPF
│       └── wwwroot/             # Design System CSS (app.css) e JS Interop (ui-interop.js)
└── BlackHole.sln
```

---

## 🗺️ Roadmap de Desenvolvimento

### Fase 1: MVP Viável (Em andamento 🔄)
- [x] Estrutura base do projeto em C# + .NET 9 (WPF `BlazorWebView` Hybrid)
- [x] Interface responsiva com Design System próprio (CSS Grid, Flexbox e atalhos `[K]`, `[C]`, `[T]`, `[ESC]`)
- [x] Aba **Konfig** com 6 seções deslizantes em layout compacto (2 e 3 colunas), validação de dependências, sliders corrigidos (`InvariantCulture`), tooltips `?` da Wiki em todas as 129 opções e integração direta com flags CLI e JSON do KoboldCpp
- [x] Inicialização/controle de processo do `koboldcpp.exe`, comunicação HTTP/SSE (`127.0.0.1:5001`), Chat em streaming com gerenciamento de múltiplas sessões (criar/alternar/excluir) e Telemetria (`/api/extra/perf`)
- [ ] Arquivo local de memória contextual atualizado a cada turno (continuidade além do limite da janela de contexto)
- [ ] Primeira missão autônoma do agente: criar, editar e mover arquivos locais

### Fase 1.5: Módulo de Voz Desacoplado — Whisper & Kokoro (Implementado ✅)
- [x] **4ª Pílula `[V] Voz` & Serviços Singleton Independentes:** `WhisperService` (`.bin` Vulkan/CPU/NoAvx: `Small` em Standby + `Large-v3-Turbo` em Efêmero), `KokoroService` (`FP32` `.onnx` DirectML via `KokoroSharp.DirectML` com `SessionOptions` cirúrgico + reprodução controlada via `NAudio`), `GlobalHotkeyService` (Win32 preservando `Clipboard`), `VramGuardService` (sensor DXGI real + RAM + coordenação `RouterMode`) e `VoiceHistoryLogger` (2 arquivos *append-only* separados em `Logs/`)
- [x] **Voz Global no Windows & no Chat:** Ditado global colando no cursor ativo, leitura global de textos selecionados, *Push-to-Talk* e botão *Escutar* com mini-barra de parada (sem descartar o texto), ícone na Bandeja do Sistema (`SystemTrayService`) e mini-pílula flutuante `Topmost` sem roubar foco (`FloatingVoicePillWindow`)
- [ ] **Evolução do Indicador Flutuante (Futuro):** Sistema customizável de **Mascotes Animados via Sprite Sheets** (*Ouvindo*, *Transcrevendo*, *Falando* e movimentação na tela)

### Fase 2: Banco de Dados e Memória (Pendente ⏳)
- [ ] Persistência local em SQLite (arquivo único, sem servidor externo)
- [ ] Memória de fatos e busca semântica vetorial

### Fase 3: Framework de Agentes, Visão (VLMs) e Autonomia (Pendente ⏳)
- [ ] Loop de decisão autônoma e execução supervisionada de ferramentas no Windows
- [ ] Troca dinâmica para VLMs locais (leitura de imagem via `RouterMode` + `MMAP` + `VramGuardService`)
- [ ] Sistema customizável de **Mascotes Flutuantes por Sprite Sheets** para feedback visual de estados de voz e agente

---

## 🚀 Como Executar

1. **Pré-requisitos:** [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) no Windows 10/11 (com WebView2 Runtime, já incluso no Windows).
2. **Motor KoboldCpp:** Baixe o `koboldcpp.exe` (ou `koboldcpp_oldpc.exe` para CPUs sem AVX2) e coloque dentro da pasta `Engine/`.
3. **Modelo GGUF:** Coloque o arquivo `.gguf` desejado dentro da pasta `Models/`.
4. **Compilar e iniciar:**
   ```powershell
   dotnet run --project src/BlackHole.App/BlackHole.App.csproj
   ```
5. Na interface, pressione **`[K]`** (aba **Konfig**), selecione o modelo ou um dos presets na **Página 1**, clique em **▶ Inicializar KoboldCpp** e acesse **`[C]`** (**Chat**) para interagir em tempo real.
