# SOBRE A UTILIZAÇÃO DESTE ARQUIVO;
1. SEMPRE COLOCAR A DATA DA IDEIA/PLANEJAMENTO/BRAINSTORM
2. NÃO EXCLUIR NENHUM CONTEÚDO PRÉVIO, APENAS REVISAR SE ESTÁ IMPLEMENTADO, DEPRECADO OU NÃO UTILIZADO.
3. ESTE ARQUIVO SERVE PARA A ADMINISTRAÇÃO E PLANEJAMENTO DO PROJETO BLACK HOLE.

   ## QUESTÕES INICIAIS SOBRE O PROJETO 27/11/2026
   1. Definir o Escopo do MVP **(Produto Mínimo Viável)**: Qual é a primeira missão que essa IA vai cumprir sozinha?
   2. Mapear o Hardware: Como a IA é local, o tamanho do modelo no KoboldCPP vai depender da placa de vídeo (VRAM) e memória RAM dos computadores,
   3. A Stack de Desenvolvimento; qual vai ser a:
   4. 1A. Linguagem Principal
   5. 2B. Motor de IA Local:
   6. 3C. Framework de Agentes (O Orquestrador);
   7. 4D. Banco de Dados e Memória
   8. 5E. Interface Visual.

   ## RESPOSTAS ÁS QUESTÕES INICIAIS. 27/11/2026
   1. O **MVP** segue as seguintes características; A estrutura da interface; Opções onde poderemos alterar os argumentos utilizados pelo KoboldCPP para termos controle; Ter um arquivo onde a I.A vai salvar a cada turno a memória atualizada do contexto para que quando a janela dentro do programa se estourar, ela possa recordar de momentos passados utilizando o arquivo de memória do chat. E a primeira missão que a IA vai cumprir sozinha, vai ser a de criar, editar e mover arquivos.
   2. Mapeamento de Hardware; Desenvolvedor Jujake conta com Hardware 16GB RAM 2400MHZ, RX 6600 8VRAM, AMD RYZEN 5500X3D. Desenvolvedor Hamgái conta com Hardware 16GB 2400MHZ, GTX 1060 6GB, Core i5 3470.
   2.1 IA Local base a ser utilizada no projeto pelo Hamgai será a Qwen3-4B-Instruct-2507-Q5_K_M 2.8GB. E para o Desenvolvedor Jujake Qwen3.5-4B-Q5_K_M 2.92GB
   3. KoboldCPP atualizado para o Desenvolvedor Jujake. Koboldcpp_oldpc (NOAVX2) para Desenvolvedor Hamgái. Ambos rodando Vulkan.
   4. Stack de Desenvolvimento C# + .NET 9 - sendo utilizada pela proximidade às ferramentas do Windows, automação e nativa, integração nativo ONNX e .exe + PowerShell e comunicação simples com o KoboldCPP.
   5. Interface Visual; Blazor Hybrid (HTML + CSS + C#) Maleabilidade e Beleza com liberdade total com CSS. Responsividade automática com Flexbox/Grid. Facilidade na IDE AntiGravity, muito fácil de criar e editar.
   6. FRAMEWORK DE AGENTES (PENDENTE ATÉ A CONCLUSÃO DA IMPLEMENTAÇÃO VIÁVEL DA STACK, INTERFACE E **MVP**)
   7. BANCO DE DADOS E MEMÓRIA (PENDENTE ATÉ A CONCLUSÃO DA IMPLEMENTAÇÃO VIÁVEL DA STACK, INTERFACE E **MVP**)

  ### PONTOS ESPECÍFICOS
  1. O PROJETO INICIAL CONTARÁ JÁ COM UMA VERSÃO PARA SUBIR NO GITHUB SEMPRE QUE HOUVER A FINALIZAÇÃO DE UMA ETAPA DE DESENVOLVIMENTO PARA QUE OS DESENVOLVEDORES TENHAM ACESSO ÀS MAIS RECENTES ALTERAÇÕES.
  2. O PROJETO SERÁ FEITO VIA NO-CODE/LOW-CODE NA INTERFACE IDE ANTIGRAVITY.
  3. 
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

-------------

 # Prompt & Especificação Técnica — MVP LocalAI (Pré-Banco de Dados)

> **Objetivo deste documento:** Servir como guia oficial no GitHub e prompt de contexto para geração de código na IDE (AntiGravity), definindo a estrutura da interface visual e os parâmetros/argumentos de execução e integração com o KoboldCpp.

---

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

---

## 2. Implementação da Estrutura de Interface (Blazor Hybrid + CSS Grid/Flexbox)

### 2.1 Arquitetura de Arquivos da UI
- `MainWindow.xaml` / `MainWindow.xaml.cs`: Janela nativa WPF contendo o controle `BlazorWebView` e injeção de dependência (`KoboldService`).
- `wwwroot/index.html`: Ponto de entrada carregando `_framework/blazor.webview.js` e `css/app.css`.
- `wwwroot/css/app.css`: Estilização Dark Mode, variáveis CSS, CSS Grid e Flexbox.
- `Components/Chat.razor`: Componente principal de interação com o usuário.

### 2.2 Regras de Layout e Responsividade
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

---

## 3. Argumentos e Integração do KoboldCpp

### 3.1 Argumentos de Linha de Comando (Inicialização do Motor `koboldcpp.exe`)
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

### 3.2 Parâmetros da API no C# (`KoboldService.cs`)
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
   
