# SOBRE A UTILIZAÇÃO DESTE ARQUIVO;
1. SEMPRE COLOCAR A DATA DA IDEIA/PLANEJAMENTO/BRAINSTORM
2. NÃO EXCLUIR NENHUM CONTEÚDO PRÉVIO, APENAS REVISAR SE ESTÁ IMPLEMENTADO, DEPRECADO OU NÃO UTILIZADO.
3. ESTE ARQUIVO SERVE PARA A ADMINISTRAÇÃO E PLANEJAMENTO DO PROJETO BLACK HOLE.


   ## RESPOSTAS ÁS QUESTÕES INICIAIS. 27/11/2026

# Prompt & Especificação Técnica — MVP LocalAI (Pré-Banco de Dados)

> **Objetivo deste documento:** Servir como guia oficial no GitHub e prompt de contexto para geração de código na IDE (AntiGravity), definindo a estrutura da interface visual e os parâmetros/argumentos de execução e integração com o KoboldCpp.

----------------- **Hamgai**

## 1. Contexto e Restrições do Projeto (Fase MVP)
Atue como um Engenheiro de Software Sênior especialista em **.NET 9, C#, WPF Blazor Hybrid e IA Local**.

- **Linguagem Principal:** C# (.NET 9)
- **Hospedagem Desktop:** WPF (`net9.0-windows`) com `BlazorWebView` (zero portas extras para a UI)
- **Interface Visual:** Blazor Hybrid (HTML5 + CSS3 puro com Flexbox/Grid + C# Razor)
- **Motor de IA:** KoboldCpp rodando localmente em `http://127.0.0.1:5001`
- **Escopo Atual (O que NÃO implementar agora):**
  - ❌ Não implementar banco de dados (SQLite/EF Core) nesta etapa.
  - ❌ Não implementar framework de agentes ou execução de ferramentas ainda.
  - ✅ Focar 100% em: **Interface responsiva + Comunicação estável com KoboldCpp + Memória temporária em RAM (sessão atual).**

  ### PONTOS ESPECÍFICOS
  1. O PROJETO INICIAL CONTARÁ JÁ COM UMA VERSÃO PARA SUBIR NO GITHUB SEMPRE QUE HOUVER A FINALIZAÇÃO DE UMA ETAPA DE DESENVOLVIMENTO PARA QUE OS DESENVOLVEDORES TENHAM ACESSO ÀS MAIS RECENTES ALTERAÇÕES.
  2. O PROJETO SERÁ FEITO VIA NO-CODE/LOW-CODE NA INTERFACE IDE ANTIGRAVITY.

## ATUALIZAÇÃO - STACK DE DESENVOLVIMENTO IMPLEMENTADA 27/11/2026

O que foi preparado

Runtime & SDK (.NET 9 + WebView2):

.NET 9 SDK (9.0.321) instalado em C:\Users\Raphael\AppData\Local\Microsoft\dotnet e registrado permanentemente nas variáveis de usuário (DOTNET_ROOT e Path). (Terminais já abertos podem precisar ser reabertos para recarregar o PATH).
Microsoft Edge WebView2 Runtime (158.0.4370.45) verificado e ativo no sistema.

Repositório Git e Proteção de Arquivos:

Branch main sincronizada (fast-forward) com origin/main preservando integralmente seus arquivos locais (Planejamento Administrativo.md e o PDF da Wiki).
.gitignore configurado para ignorar artefatos de compilação (bin/, obj/, .vs/) e arquivos pesados locais (Engine/*, Models/*, *.gguf, koboldcpp*.exe, *.kcpps), mantendo apenas os .gitkeep.

Pastas para o Motor Local e Modelos:

Engine/ (.gitkeep) — pronta para receber o seu koboldcpp-oldpc.exe.
Models/ (.gitkeep) — pronta para receber o modelo .gguf (Qwen3-4B-Instruct-2507-Q5_K_M).

Projeto Base C# + .NET 9 + Blazor Hybrid (WPF):
Solution: BlackHole.sln
Projeto: BlackHole.App.csproj (net9.0-windows, Microsoft.NET.Sdk.Razor, UseWPF, Microsoft.AspNetCore.Components.WebView.Wpf)
Bootstrap mínimo sem estrutura de negócio/UI: MainWindow.xaml, MainWindow.xaml.cs, index.html, Routes.razor e Home.razor.

------------- **JUJAKE**

## 2. Implementação da Estrutura de Interface (Blazor Hybrid + CSS Grid/Flexbox)

> Ainda a ser analisada essa arquitetura e comparada com a arquitetura gerada pelo antigravity

### 2.1 Arquitetura de Arquivos da UI
- `MainWindow.xaml` / `MainWindow.xaml.cs`: Janela nativa WPF contendo o controle `BlazorWebView` e injeção de dependência (`KoboldService`).
- `wwwroot/index.html`: Ponto de entrada carregando `_framework/blazor.webview.js` e `css/app.css`.
- `wwwroot/css/app.css`: Estilização Dark Mode, variáveis CSS, CSS Grid e Flexbox.
- `Components/Chat.razor`: Componente principal de interação com o usuário.

------------ Hamgái

### 2.2 Arquitetura de Arquivos da UI (src/BlackHole.App) - Antigravity versão Atual - IMPLEMENTADA 27/11/2026

A interface está dividida em 3 camadas desacopladas (sem dependência de Tailwind CDN, funcionando 100% offline):

src/BlackHole.App/
├── MainWindow.xaml(.cs)             # Host nativo WPF (janela Windows + BlazorWebView)
├── _Imports.razor                   # Namespaces globais do Razor
├── Components/
│   ├── Routes.razor                 # Roteador base Blazor
│   ├── StudioView.cs                # Enum de navegação (Entry, Konfig, Chat, Telemetria)
│   ├── Pages/
│   │   └── Home.razor               # Shell principal (fundo cósmico, topbar, 3 pílulas, palco central e rodapé)
│   └── Sections/
│       ├── EntrySection.razor       # Tela de Entrada (card central flutuante)
│       ├── KonfigSection.razor      # Painel de argumentos do KoboldCpp / GGUF
│       ├── ChatSection.razor        # Painel de Chat local
│       └── TelemetriaSection.razor  # Painel de Telemetria / visão geral
└── wwwroot/
    ├── index.html                   # Bootstrap HTML + fontes + scripts
    ├── css/app.css                  # Design System completo em CSS puro (Flexbox/Grid/Glassmorphism)
    └── js/ui-interop.js             # Atalhos globais (K, C, T, ESC), pulso 3D das pílulas e foco acessível

    Comunicação entre componentes: Home.razor controla _currentView (StudioView) e alterna as seções via @switch, recebendo eventos dos filhos por EventCallback<StudioView> OnNavigate e EventCallback<string> OnNotify (para o toast flutuante).

### 2.3 Regras de Layout e Responsividade - **EM ANÁLISE PRIORIDADE 2**

> Verificar e analisar os pontos abaixo para selecionar pontos chaves na UI para adicionar ao design já existente. 

1. **Esqueleto Principal (`CSS Grid`):**
   - Dividir a tela em 2 colunas:
     - **Coluna 1 (Sidebar - `250px`):** Nome do projeto, botão "Nova Sessão" (limpa a RAM), controles rápidos de parâmetros (ex: Temperatura) e botão de testar conexão.
     - **Coluna 2 (Área Principal - `1fr`):** Ocupa todo o espaço restante.
   - **Media Query (`@media (max-width: 720px)`):** Recolher ou ocultar a sidebar automaticamente para que o chat funcione perfeitamente em janelas estreitas.
2. **Estrutura Interna do Chat (`Flexbox`):**
   - `flex-direction: column` ocupando `100vh`.
   - **Header (`flex-shrink: 0`):** Exibe título da sessão atual e badge de status (`Online` / `Offline`).
   - **Área de Mensagens (`flex: 1; overflow-y: auto`):** Cresce dinamicamente e cria barra de rolagem apenas na área de mensagens. Mensagens do usuário alinhadas à direita (`align-self: flex-end`) e da IA à esquerda (`align-self: flex-start`).
   - **Barra de Input (`display: flex`):** Campo de texto com `flex: 1` para esticar automaticamente + botão Enviar fixo à direita.
3. **Estados Visuais Obrigatórios na UI:**
   - Indicador de carregamento ("Pensando...") enquanto aguarda resposta do KoboldCpp.
   - Bloqueio do botão Enviar quando o campo estiver vazio ou durante uma geração ativa.
   - Suporte ao envio com a tecla `Enter` (e quebra de linha com `Shift + Enter`, se usar `<textarea>`).

---------- Hamgái

### 2.4 Regras de Layout e responsividade criadas pelo antigravity - IMPLEMENTADO 27/11/2026

Regras de Layout e Responsividade (Flexbox + CSS Grid)

Todas as regras ficam centralizadas em app.css:

Shell Principal em Coluna Flex (.bh-shell):
Usa min-height: 100vh; display: flex; flex-direction: column; justify-content: space-between.
Mantém .bh-topbar fixo no topo, .bh-nav-wrapper (as 3 pílulas 3D) centralizado logo abaixo, .bh-main com flex: 1 ocupando e centralizando vertical/horizontalmente o espaço útil (limitado a max-width: 82rem), e .bh-footer ancorado na base.
Camada Cósmica Isolada (.bh-cosmic-backdrop):
position: fixed; inset: 0; pointer-events: none; z-index: 0 — as nebulosas animadas (nebula-blob-1/2/3) flutuam fora das bordas sem gerar barras de rolagem nem interceptar cliques.
Larguras Elásticas dos Cards:
Entrada (.bh-entry-wrap): width: 100%; max-width: 29rem.
Konfig & Chat (.bh-panel-medium): width: 100%; max-width: 58rem.
Telemetria (.bh-panel-wide): width: 100% (até 82rem).
Grids e Breakpoints Responsivos:
Métricas da Telemetria (app.css): repeat(4, minmax(0, 1fr)) → reduz para 2 colunas em max-width: 1100px.
Painel Dividido da Telemetria (app.css): proporção 5fr 7fr → empilha em 1 coluna (1fr) em max-width: 1024px.
Formulário Konfig (app.css): 2 colunas → empilha em 1 coluna em max-width: 820px.
Janela Desktop (MainWindow.xaml): Inicia em 1360×820 centralizada, com trava mínima em 960×640 e cabeçalhos/rodapés com flex-wrap: wrap.

## 3. Estrutura Interna do Chat - IMPLEMENTADO 27/11/2026

strutura Interna do Chat (ChatSection.razor)

O painel do chat usa a classe .bh-chat-panel (app.css), um container flex-direction: column com altura responsiva controlada (height: min(62vh, 540px); min-height: 420px), dividido em 3 blocos internos:

Header do Chat (.bh-panel-header): Fixo no topo do card, exibe o ponto de status, título, tags (Qwen3-4B • GGUF, Memória Contextual) e o botão Voltar ao Início ✕.
Área de Mensagens Rolável (.bh-chat-messages.bh-scroll):
Usa flex: 1; overflow-y: auto — apenas a lista de mensagens rola internamente, mantendo cabeçalho e barra de digitação sempre visíveis.
Cada turno (.bh-msg-row) é uma linha Flex contendo:
Avatar (.bh-avatar-user "DEV" ou .bh-avatar-ai "BH" em gradiente cósmico).
Bolha (.bh-bubble-user ou .bh-bubble-ai com max-width: 44rem), já com suporte a renderizar blocos escuros para comandos/código abaixo do texto.
Composer / Barra de Envio (<form class="bh-chat-composer">):
Fixo no rodapé do card (display: flex; gap: 0.75rem), com <input> ligado a _draftPrompt e envio por Enter ou clique em Enviar ↵ (@onsubmit:preventDefault).
Os atalhos globais (K, C, T) em ui-interop.js são automaticamente ignorados enquanto o cursor está dentro do <input> (e pressionar ESC ali apenas tira o foco do campo).

## 4. Argumentos e Integração do KoboldCpp - PARCIALMENTE IMPLEMENTADO

### 4.1 Argumentos de Linha de Comando (Inicialização do Motor `koboldcpp.exe`)
Ao iniciar o KoboldCpp (manualmente no MVP ou via script/processo C# no futuro), utilizar os seguintes argumentos padrão para manter o sistema leve, local e sem janelas extras:

- `--model <caminho_do_modelo.gguf>`: Define o modelo local carregado.
- `--host 127.0.0.1`: Restringe a API exclusivamente à máquina local (segurança).
- `--port 5001`: Porta única padrão do motor LLM.
- `--contextsize 4096`: Tamanho inicial da janela de contexto (ajustável para `8192` conforme RAM/VRAM disponível).
- `--gpulayers <N>`: Quantidade de camadas enviadas para a placa de vídeo (ex: `99` para tentar rodar tudo na GPU, ou `0` para modo somente CPU).
- `--threads <N>`: Quantidade de threads da CPU utilizadas (recomendado: número de núcleos físicos).
- `--usevulkan` ou `--usecublas`: Aceleração de GPU (`--usecublas` para NVIDIA CUDA; `--usevulkan` para AMD/Intel ou compatibilidade geral).
- `--flashattention`: Reduz consumo de memória em contextos maiores (quando suportado pelo hardware).
- `--nobrowser`: Impede que o KoboldCpp abra a interface web padrão no navegador (pois usaremos nossa interface Blazor Hybrid).
- `--skiplauncher`: Inicia o servidor diretamente sem abrir a janela de configuração inicial (útil para automação).

### 4.2 Parâmetros da API no C# (`KoboldService.cs`)
A comunicação deve ser feita via `HttpClient` usando o endpoint compatível com OpenAI do KoboldCpp:
- **Health Check:** `GET http://127.0.0.1:5001/api/v1/model`
- **Geração de Resposta:** `POST http://127.0.0.1:5001/v1/chat/completions`

**Payload JSON Padrão:**
```json
{
  "model": "local-model",
  "messages": [
    { "role": "system", "content": "Prompt de sistema configurável" },
    { "role": "user", "content": "Mensagem do usuário" }
  ],
  "temperature": 0.7,
  "top_p": 0.9,
  "max_tokens": 512,
  "stream": false
}
```

------------ Jujake

### 5  Módulo de Configurações do Motor (KoboldCpp Settings) — Estruturado Implementado

- **Base de Conhecimento:** Mapeamento completo realizado a partir da documentação oficial (Wiki do KoboldCpp), utilizando exclusivamente parâmetros e flags ativos.
- **Separação de Escopo (UI ↔ Motor):**
  - **Parâmetros em Tempo Real (API JSON):** Samplers e regras de geração enviados por requisição (`/v1/chat/completions`), com aplicação imediata sem reiniciar o motor.
  - **Argumentos de Inicialização (CLI):** Flags passadas diretamente ao executável `koboldcpp.exe` gerenciado em segundo plano pelo C# (`--skiplauncher`), com aplicação mediante reinício controlado do processo.
- **Estrutura da Aba de Configurações (Controles Interativos):**
  - Organização em **7 sub-abas** utilizando **Toggles**, **Deslizadores (Sliders com min/max/step/padrão da Wiki)**, **Selects** e **Seletores de Arquivo/Pasta**:
    1. *Samplers e Geração (API):* Temperature, Max Tokens, Top-P/K, Min-P, Top-A, TFS, Typical, DynaTemp, XTC, DRY, Mirostat, Streaming, EOS Ban, Grammar (GBNF) e Stop/Ban.
    2. *Modelo e Launcher (CLI):* Seleção de `.gguf`, `.kcpps`, `--skiplauncher` e diretórios.
    3. *Hardware, Memória e GPU (CLI):* Backend (Auto/CUDA/Vulkan/CPU), GPU Layers, Autofit, Context Size, Threads, Batch Size, Flash Attention, KV Quantization, SWA, MMAP/MLOCK e MoE.
    4. *Contexto, Templates, RoPE e LoRA (CLI):* Context Shifting, Fast Forwarding, Smart Cache, Jinja/JinjaTools, Adapters, RoPE Scaling e LoRA de texto.
    5. *Multimodal, Áudio, Embeddings e Draft (CLI):* `mmproj` (Visão/Áudio), Whisper (STT), TTS (Kokoro/Qwen3TTS/OuteTTS), Embeddings e Speculative Decoding.
    6. *Imagem e Música (CLI):* Parâmetros Stable Diffusion (`--sd*`) e AceStep (`--music*`).
    7. *Rede, Segurança, MCP, Admin e Debug (CLI):* Host/Port, Senha, SSL, Rate/Gen Limit, `mcp.json`, WebSearch, Admin/Router/Autoswap Mode, Logs e Horde.
- **Validação e Geração Automática:**
  - Implementação de validador de regras e conflitos da Wiki (ex.: `Autofit` vs `TensorSplit`/`MoECPU`, `SWA` vs `ContextShift`, `RouterMode` vs `AdminMode`, `Mirostat` vs samplers clássicos).
  - Construtor automático de argumentos CLI (`KoboldArgumentBuilder`) ligado diretamente aos estados da interface Blazor.
- **Artefatos Gerados:**
  - `docs/KOBOLD_SETTINGS_SPEC.md` (especificação completa dos controles e regras).
  - `Configuration/KoboldConfiguration.cs` (modelos tipados `KoboldSamplerOptions`, `KoboldCliOptions`, `KoboldSettingsValidator` e `KoboldArgumentBuilder`).
- **Status:** Especificação e estrutura C# concluídas; pendente apenas integração nos componentes visuais da interface e persistência local (sem banco de dados nesta etapa).

---

## 6. ATUALIZAÇÃO DE UI, CHAT E TOOLTIPS — IMPLEMENTADO 28/11/2026

- **Janela & Shell (`MainWindow.xaml`, `Home.razor`, `app.css`):**
  - Aplicativo configurado para abrir maximizado (`WindowState="Maximized"`), com altura travada em `100vh` sem rolagem externa.
  - Removidos a barra superior (`bh-topbar`), o rodapé (`bh-footer`) e todos os emojis da interface; as 3 pílulas principais (`Konfig`, `Chat`, `Telemetria`) ficam ocultas no topo e aparecem suavemente no *hover*.
- **Aba Konfig (`KonfigSection.razor`, `app.css`, `ui-interop.js`):**
  - Removidos subtítulos de página, badges rosas de flags (`.bh-flag-pill`) e descrições embaixo das opções nos 6 módulos; títulos das abas centralizados e rodapé simplificado com setas `<` / `>` e pílulas sem numeração.
  - **Launcher:** dividido em 2 colunas (executável/pesos empilhados à esquerda e comportamento do launcher à direita) + barra compacta de ações utilitárias.
  - **Samplers, Hardware, Contexto/RoPE, Multimodal e Rede/MCP:** reorganizados em layout compacto de **3 colunas** (`.bh-samplers-split` e `.bh-modules-3col`) para caber na tela inteira.
  - **Sliders:** corrigido o bug de arraste aleatório com `@bind:culture="CultureInfo.InvariantCulture"`, `@bind:event="onchange"` e sincronização visual em tempo real via JS.
  - **Tooltips `?`:** adicionado ícone `?` ao lado de todas as **129 opções** com tooltip flutuante no *hover*/foco explicando cada argumento/função com base na Wiki oficial do KoboldCpp.
- **Aba Chat (`ChatSection.razor`, `app.css`):**
  - Removidos título, badges e botões do cabeçalho; adicionado menu lateral esquerdo sutil (`.bh-chat-sidebar`) com lista de sessões abertas, botão `+ Novo Chat`, alternância e exclusão de chats.
- **Status:** Implementado e compilado com sucesso (`dotnet build BlackHole.sln --no-restore` — 0 avisos, 0 erros).
