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
  
   
