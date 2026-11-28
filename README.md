# 🕳️ Projeto BlackHole

Inteligência Artificial Local e Autônoma desenvolvida para Windows com foco em leveza, privacidade (100% offline) e arquitetura limpa sem proliferação de portas de rede.

> Projeto desenvolvido por estudantes de Análise e Desenvolvimento de Sistemas (ADS).

---

## 🛠️ Stack Tecnológica

- **Linguagem & Core:** C# (.NET 9)
- **Interface Visual (UI):** Blazor Hybrid (WPF `BlazorWebView` + HTML5 + CSS3 com Flexbox/Grid)
- **Motor LLM Local:** KoboldCpp (`http://127.0.0.1:5001`)
- **Arquitetura de Rede:** Monolito local (apenas 1 porta aberta para inferência no KoboldCpp; demais módulos rodando *in-process*)

---

## 🗺️ Roadmap de Desenvolvimento

### Fase 1: MVP Viável (Em andamento 🔄)
- [ ] Estrutura base do projeto em C# + .NET 9 (WPF Blazor Hybrid)
- [ ] Interface responsiva (Dark Mode + CSS Grid & Flexbox)
- [ ] Comunicação HTTP com a API do KoboldCpp (`localhost:5001`)
- [ ] Chat funcional com histórico em memória RAM (sessão atual)

### Fase 2: Banco de Dados e Memória (Pendente ⏳)
- [ ] Persistência local em SQLite (arquivo único, sem servidor externo)
- [ ] Memória de fatos e busca semântica vetorial

### Fase 3: Framework de Agentes e Autonomia (Pendente ⏳)
- [ ] Loop de decisão autônoma e execução de ferramentas no Windows
- [ ] Integração de voz local (*in-process*, sem portas extras)

---

## 🚀 Como executar (MVP)
1. Inicie o **KoboldCpp** com seu modelo `.gguf` na porta `5001`.
2. Clone este repositório:
   ```bash
   git clone https://github.com/raphaelquefez/Projeto_BlackHole.git
   cd Projeto_BlackHole
