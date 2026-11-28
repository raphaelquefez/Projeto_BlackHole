# Especificação Completa — Aba de Configurações (Projeto BlackHole / KoboldCpp)

## 1. Escopo de Execução
- **⚡ Tempo Real (API JSON):** Aplicado imediatamente a cada requisição em `/v1/chat/completions` ou `/api/v1/generate` (sem reiniciar o motor).
- **🔄 Inicialização (CLI Flags):** Aplicado nos argumentos de execução do `koboldcpp.exe` (exige reiniciar o processo pelo C#).

---

## 2. Mapeamento de Controles da Interface

### Sub-aba 1: Samplers e Geração (⚡ Tempo Real — API JSON)
| Controle | Tipo UI | Min / Max / Step / Padrão | Campo JSON | Regra / Dependência |
| :--- | :--- | :--- | :--- | :--- |
| Temperature | Deslizador | `0.0` / `2.0` / `0.05` / `0.70` | `temperature` | Aleatoriedade da escolha de tokens. |
| Max Tokens | Deslizador | `16` / `8192` / `16` / `512` | `max_tokens` | Limite de saída por turno. |
| Top-P | Deslizador | `0.0` / `1.0` / `0.01` / `0.92` | `top_p` | `1.0` desativa. Ignorado se `mirostat > 0`. |
| Repetition Penalty | Deslizador | `1.0` / `3.0` / `0.05` / `1.10` | `rep_pen` | `1.0` desativa. |
| Top-K | Deslizador | `0` / `200` / `1` / `0` | `top_k` | `0` desativa. Ignorado se `mirostat > 0`. |
| Min-P | Deslizador | `0.0` / `1.0` / `0.01` / `0.00` | `min_p` | `0.0` desativa. |
| Top-A | Deslizador | `0.0` / `1.0` / `0.01` / `0.00` | `top_a` | `0.0` desativa. |
| TFS | Deslizador | `0.0` / `1.0` / `0.01` / `1.00` | `tfs` | `1.0` desativa. |
| Typical | Deslizador | `0.0` / `1.0` / `0.01` / `1.00` | `typical` | `1.0` desativa. |
| DynaTemp Range | Deslizador | `0.0` / `1.0` / `0.05` / `0.00` | `dynatemp_range` | `0.0` desativa (`Temp ± Range`). |
| XTC Threshold | Deslizador | `0.0` / `0.5` / `0.01` / `0.15` | `xtc_threshold` | Atua apenas se `xtc_probability > 0`. |
| XTC Probability | Deslizador | `0.0` / `1.0` / `0.05` / `0.00` | `xtc_probability` | `0.0` desativa. |
| DRY Multiplier | Deslizador | `0.0` / `3.0` / `0.1` / `0.0` | `dry_multiplier` | `0.0` desativa. |
| Mirostat Modo | Select | `0 (Off)`, `1 (v1)`, `2 (v2)` / `0` | `mirostat` | Se `> 0`, substitui Top-P/Top-K. |
| Mirostat Tau | Deslizador | `0.0` / `10.0` / `0.5` / `5.0` | `mirostat_tau` | Visível se `mirostat > 0`. |
| Mirostat Eta | Deslizador | `0.01` / `1.0` / `0.01` / `0.10` | `mirostat_eta` | Visível se `mirostat > 0`. |
| Token Streaming | Toggle | `ON` | `stream` | Streaming SSE em tempo real. |
| EOS Token Ban | Select | `Auto`, `Unban`, `Ban` / `Auto` | `use_default_badwordsids` | `Unban` envia `false` (recomendado p/ Instruct). |
| Trim Sentences | Toggle | `OFF` | `trim_sentences` | Corta na última frase completa. |
| Trim Whitespace | Toggle | `ON` | *(local)* | Limpa espaços/quebras finais. |
| Sampler Order | Lista/Texto | `[6,0,1,3,4,2,5]` | `sampler_order` | Manter padrão salvo ajuste avançado. |
| Stop Sequences | Tags | Lista (ex: `\n\n`) | `stop` | Tokens de parada. |
| Phrase Banning | Tags | Lista de strings | `banned_tokens` | Backtracking em frases/símbolos banidos. |
| Grammar (GBNF) | Texto | Sintaxe GBNF | `grammar` | Restrição sintática da saída. |
| Logit Bias | JSON | `{tokenId: peso}` | `logit_bias` | Viés direto por token ID. |

---

### Sub-aba 2: Modelo Principal e Launcher (🔄 CLI)
| Controle | Tipo UI | Padrão / Opções | Flag CLI | Regra |
| :--- | :--- | :--- | :--- | :--- |
| Modelo Principal | Arquivo/URL | `.gguf` / `.bin` | `--model` | Aceita múltiplos caminhos se URLs. |
| Config Preset | Arquivo | `.kcpps` | `--config` | **Trava:** Se preenchido, ignora demais flags CLI. |
| Sem Modelo (UI Only) | Toggle | `OFF` | `--nomodel` | Sobe sem carregar modelo. |
| Ocultar Launcher | Toggle | `ON` | `--skiplauncher` | Oculta janela Tkinter do KoboldCpp. |
| Mostrar GUI Launcher | Toggle | `OFF` | `--showgui` | Ignorado se `skiplauncher = ON`. |
| Abrir Navegador | Toggle | `OFF` | `--launch` | Abre `localhost:port` ao iniciar. |
| Instância Única | Toggle | `ON` | `--singleinstance` | Encerra instância anterior na mesma porta. |
| Pasta Downloads | Pasta | Caminho | `--downloaddir` | Destino de modelos baixados por URL. |
| Ignorar Ausentes | Toggle | `OFF` | `--ignoremissing` | Ignora arquivos não essenciais ausentes. |

---

### Sub-aba 3: Hardware, Memória e GPU (🔄 CLI)
| Controle | Tipo UI | Min / Max / Step / Padrão | Flag CLI | Regra |
| :--- | :--- | :--- | :--- | :--- |
| Backend | Select | `Auto`, `CUDA`, `Vulkan`, `CPU` / `Auto` | `--usecuda` / `--usevulkan` / `--usecpu` | Se `CPU`, força `gpulayers = 0`. |
| GPU Layers | Deslizador | `-1` / `128` / `1` / `-1` | `--gpulayers` | `-1` = Autodetect/Autofit; `0` = CPU. |
| Autofit | Toggle | `OFF` | `--autofit` | **Conflita** com `tensor_split`, `overridetensors`, `moecpu`. |
| Autofit Padding | Deslizador | `0` / `4096` / `64` / `0` MB | `--autofitpadding` | Margem livre reservada na VRAM. |
| Context Size | Deslizador | `256` / `262144` / `256` / `8192` | `--contextsize` | Padrão atual: `8192`. |
| CPU Threads | Deslizador | `0` / `64` / `1` / `0` | `--threads` | `0` = automático (núcleos físicos). |
| BLAS Threads | Deslizador | `0` / `64` / `1` / `0` | `--blasthreads` | `0` = igual a `--threads`. |
| Batch Size | Select | `-1, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096` / `512` | `--batchsize` | Reduzir p/ `128` em pouca RAM. |
| Flash Attention | Toggle | `ON` | `--noflashattention` *(se OFF)* | Envia flag somente quando desligado. |
| Quantized KV Cache | Select | `0 (F16)`, `1 (Q8)`, `2 (Q4)`, `3 (BF16)` / `0` | `--quantkv` | Exige `Flash Attention = ON` para efeito completo (K+V). |
| Sliding Window (SWA) | Toggle | `OFF` | `--useswa` | **Incompatível** com `Context Shifting`. |
| Low VRAM | Toggle | `OFF` | `--lowvram` | Impede offload de KV para GPU. |
| Use MMAP | Toggle | `OFF` | `--usemmap` | Carregamento sob demanda via disco. |
| Use MLOCK | Toggle | `OFF` | `--usemlock` | Fixa pesos na RAM (evita swap). |
| CUDA MMQ | Select | `Padrão`, `mmq`, `nommq` | `--usecuda [id] [mmq\|nommq]` | Visível se `Backend = CUDA`. |
| CUDA Row Split | Toggle | `OFF` | `--usecuda ... rowsplit` | Multi-GPU CUDA. |
| Main GPU ID | Deslizador | `0` / `7` / `1` / `0` | `--maingpu` | Índice da GPU principal. |
| Device Override | Texto | ex: `Vulkan0,Vulkan1` | `--device` | Lista de dispositivos Vulkan/llama.cpp. |
| Tensor Split | Texto | ex: `7 3` | `--tensor_split` | Bloqueado se `Autofit = ON`. |
| No Pipeline Parallel | Toggle | `OFF` | `--nopipelineparallel` | Multi-GPU. |
| MoE Experts | Deslizador | `0` / `64` / `1` / `0` | `--moeexperts` | `0` segue GGUF. |
| MoE CPU Layers | Deslizador | `0` / `999` / `1` / `0` | `--moecpu` | Conflita com `Autofit`. |
| No AVX2 | Toggle | `OFF` | `--noavx2` | CPUs antigas (AVX1, sem GPU). |
| Failsafe | Toggle | `OFF` | `--failsafe` | Sem intrínsecos de CPU/GPU. |
| High Priority | Toggle | `OFF` | `--highpriority` | Prioridade de processo no SO. |
| Foreground | Toggle | `OFF` | `--foreground` | Windows: evita slowdown em idle. |

---

### Sub-aba 4: Contexto, Templates, RoPE e LoRA (🔄 CLI)
| Controle | Tipo UI | Min / Max / Step / Padrão | Flag CLI | Regra |
| :--- | :--- | :--- | :--- | :--- |
| Context Shifting | Toggle | `ON` | `--noshift` *(se OFF)* | Envia flag somente quando desligado. |
| Fast Forwarding | Toggle | `ON` | `--nofastforward` *(se OFF)* | Se OFF, desativa Context Shifting. |
| Smart Cache (Slots) | Deslizador | `0` / `16` / `1` / `0` | `--smartcache` | Exige `Fast Forwarding = ON`. |
| Jinja Template | Toggle | `OFF` | `--jinja` | Template Jinja em Chat Completions. |
| Jinja Tool Calling | Toggle | `OFF` | `--jinjatools` | Substitui tool calling universal pelo Jinja. |
| Jinja Kwargs | Texto JSON | `{}` | `--jinja_kwargs` | Objeto JSON válido. |
| Chat Completions Adapter | Arquivo | `.json` (ex: `AutoGuess.json`) | `--chatcompletionsadapter` | Tags instruct customizadas. |
| Remover BOS Token | Toggle | `OFF` | `--nobostoken` | Útil em famílias como Qwen. |
| RoPE Freq Scale | Deslizador | `0.1` / `2.0` / `0.05` / `1.0` | `--ropeconfig` | Escala linear (param 1). |
| RoPE Freq Base | Deslizador | `1000` / `1000000` / `1000` / `10000` | `--ropeconfig` | Escala NTK-Aware (param 2). |
| Override Native Context | Deslizador | `0` / `262144` / `512` / `0` | `--overridenativecontext` | Sobrescreve contexto nativo do modelo. |
| Text LoRA | Arquivo | `.gguf` | `--lora` | Adaptador LoRA de texto. |
| Text LoRA Mult | Deslizador | `0.0` / `2.0` / `0.05` / `1.0` | `--loramult` | Ativo se `Text LoRA` preenchido. |
| Default Gen Amount | Deslizador | `0` / `8192` / `64` / `0` | `--defaultgenamt` | Fallback se API omitir `max_tokens`. |
| Gen Defaults JSON | Texto JSON | `{}` | `--gendefaults` | Parâmetros padrão no backend. |
| Sobrescrever Payload | Toggle | `OFF` | `--gendefaultsoverwrite` | Força `Gen Defaults` sobre a API. |
| Guidance (CFG) | Toggle | `OFF` | `--enableguidance` | Dobra uso de KV e reduz velocidade pela metade. |
| Override KV | Texto | `key=type:value` | `--overridekv` | Metadados GGUF. |
| Override Tensors | Texto | `pattern=buffertype` | `--overridetensors` | Conflita com `Autofit`. |

---

### Sub-aba 5: Multimodal, Áudio, Embeddings e Draft (🔄 CLI)
| Controle | Tipo UI | Min / Max / Step / Padrão | Flag CLI |
| :--- | :--- | :--- | :--- |
| MMProj (Visão/Áudio) | Arquivo | `.gguf` | `--mmproj` |
| MMProj na CPU | Toggle | `OFF` | `--mmprojcpu` |
| Vision Max Res | Deslizador | `512` / `2048` / `64` / `1024` | `--visionmaxres` |
| Whisper Model | Arquivo | `.bin` | `--whispermodel` |
| TTS Model | Arquivo | `.gguf` (Kokoro/Qwen3TTS/OuteTTS) | `--ttsmodel` |
| TTS WavTokenizer | Arquivo | `.gguf` | `--ttswavtokenizer` |
| TTS Voices Dir | Pasta | Pasta `.wav` (5–10s) | `--ttsdir` |
| TTS na GPU | Toggle | `OFF` | `--ttsgpu` |
| TTS Threads | Deslizador | `0` / `32` / `1` / `0` | `--ttsthreads` |
| TTS Max Audio Tokens | Deslizador | `256` / `8192` / `128` / `4096` | `--ttsmaxlen` |
| Embeddings Model | Arquivo | `.gguf` | `--embeddingsmodel` |
| Embeddings Max Ctx | Deslizador | `0` / `8192` / `128` / `0` | `--embeddingsmaxctx` |
| Embeddings na GPU | Toggle | `OFF` | `--embeddingsgpu` |
| Draft Model | Arquivo | `.gguf` | `--draftmodel` |
| Draft Amount | Deslizador | `1` / `32` / `1` / `8` | `--draftamount` |
| Draft GPU Layers | Deslizador | `-1` / `128` / `1` / `-1` | `--draftgpulayers` |
| Draft GPU Split | Texto | ex: `7 3` | `--draftgpusplit` |

---

### Sub-aba 6: Imagem (SD) e Música (AceStep) (🔄 CLI)
| Controle | Tipo UI | Min / Max / Step / Padrão | Flag CLI |
| :--- | :--- | :--- | :--- |
| SD Model | Arquivo | `.safetensors` / `.gguf` | `--sdmodel` |
| SD Quant | Select | `0 (Off)`, `1 (Q8)`, `2 (Q4)` / `0` | `--sdquant` |
| SD Threads | Deslizador | `0` / `64` / `1` / `0` | `--sdthreads` |
| SD Clamped | Deslizador | `0` / `2048` / `64` / `0` (min `512` se `> 0`) | `--sdclamped` |
| SD Clamped Soft | Deslizador | `0` / `2048` / `64` / `0` | `--sdclampedsoft` |
| SD T5-XXL / Clip1 / Clip2 | Arquivos | `.safetensors` | `--sdt5xxl`, `--sdclip1`, `--sdclip2` |
| SD VAE | Arquivo | `.safetensors` | `--sdvae` |
| SD VAE Auto (TAESD) | Toggle | `OFF` | `--sdvaeauto` |
| SD Tiled VAE | Deslizador | `0` / `2048` / `64` / `768` | `--sdtiledvae` |
| SD Flash Attention | Toggle | `OFF` | `--sdflashattention` |
| SD Offload CPU | Toggle | `OFF` | `--sdoffloadcpu` |
| SD VAE na CPU | Toggle | `OFF` | `--sdvaecpu` |
| SD CLIP/T5 na GPU | Toggle | `OFF` | `--sdclipgpu` |
| SD Conv2D Direct | Select | `off`, `vaeonly`, `full` / `off` | `--sdconvdirect` |
| SD PhotoMaker / Upscaler | Arquivos | `.safetensors` / `.pth` | `--sdphotomaker`, `--sdupscaler` |
| SD LoRAs / Multipliers | Lista / Texto | Caminhos e pesos | `--sdlora`, `--sdloramult` |
| SD Main GPU | Deslizador | `0` / `7` / `1` / `0` | `--sdmaingpu` |
| Music LLM / Embed / DiT / VAE | 4 Arquivos | AceStep 1.5 | `--musicllm`, `--musicembeddings`, `--musicdiffusion`, `--musicvae` |
| Music Low VRAM | Toggle | `OFF` | `--musiclowvram` |

---

### Sub-aba 7: Rede, Segurança, MCP, Admin e Debug (🔄 CLI)
| Controle | Tipo UI | Min / Max / Step / Padrão | Flag CLI | Regra |
| :--- | :--- | :--- | :--- | :--- |
| Host IP | Texto | `127.0.0.1` | `--host` | `127.0.0.1` local; `0.0.0.0` LAN. |
| Porta | Deslizador/Num | `1024` / `65535` / `1` / `5001` | `--port` | Porta padrão `5001`. |
| Remote Tunnel | Toggle | `OFF` | `--remotetunnel` | Túnel Cloudflare. |
| WebSearch | Toggle | `OFF` | `--websearch` | Proxy DuckDuckGo (`/api/extra/websearch`). |
| MCP Config (`mcp.json`) | Arquivo | `.json` | `--mcpfile` | Servidores STDIO/HTTP MCP. |
| Senha / API Key | Senha | Texto | `--password` | Protege endpoints de texto. |
| SSL Cert / Key | 2 Arquivos | `.pem` (sem senha) | `--ssl` | Requer ambos preenchidos. |
| SSL NoCertify | Toggle | `OFF` | `--nocertify` | Ignora verificação SSL no worker. |
| Rate Limit (s) | Deslizador | `0` / `60` / `1` / `0` | `--ratelimit` | `0` desativa. |
| Max Request Size (MB) | Deslizador | `0` / `512` / `8` / `0` | `--maxrequestsize` | `0` usa padrão. |
| Gen Limit (Tokens) | Deslizador | `0` / `16384` / `128` / `0` | `--genlimit` | Teto máximo de geração via API. |
| Multiuser Limit | Deslizador | `0` / `64` / `1` / `0` | `--multiuser` | `0` desativa fila multiusuário. |
| Multiplayer | Toggle | `OFF` | `--multiplayer` | Sessão compartilhada. |
| Preload Story / SaveData | 2 Arquivos | `.json` / `.db` | `--preloadstory`, `--savedatafile` | Persistência remota no servidor. |
| Admin Mode | Toggle | `OFF` | `--admin` | Permite troca de modelo/config em runtime. |
| Admin Dir | Pasta | Pasta de `.kcpps` | `--admindir` | Ativo se `Admin = ON`. |
| Admin Password | Senha | Texto | `--adminpassword` | Ativo se `Admin = ON`. |
| Admin Idle Unload (s) | Deslizador | `0` / `3600` / `30` / `0` | `--adminunloadtimeout` | Descarrega modelo após ociosidade. |
| Router Mode | Toggle | `OFF` | `--routermode` | **Exige** `Admin = ON`. |
| Autoswap Mode | Toggle | `OFF` | `--autoswapmode` | **Exige** `Admin = ON` e `Router = ON`. |
| Quiet Mode | Toggle | `OFF` | `--quiet` | Oculta prompts/respostas no terminal. |
| Debug Mode | Deslizador | `0` / `3` / `1` / `0` | `--debugmode` | Logs detalhados. |
| OnReady Command | Texto | Comando shell | `--onready` | Executado após carga do modelo. |
| Horde (Model/Worker/Key) | 3 Textos | Opcional | `--hordemodelname`, `--hordeworkername`, `--hordekey` | Worker só inicia se preenchido. |
| Horde Max Ctx / Gen Len | 2 Deslizadores | `512`–`32768` / `64`–`2048` | `--hordemaxctx`, `--hordegenlen` | Limites do worker Horde. |
| Extra Raw Flags | Texto | Livre | *(anexado ao fim)* | Escape para flags adicionais. |

## 3. Ações Utilitárias Pontuais (Botões)
- `koboldcpp.exe --analyze "<arquivo.gguf>"`: Exibe metadados e tensores do GGUF.
- `koboldcpp.exe <flags> --benchmark "<resultado.csv>"`: Executa benchmark de hardware.
- `koboldcpp.exe <flags> --exportconfig "<perfil.kcpps>"`: Exporta perfil nativo.
- `koboldcpp.exe <flags> --exporttemplate "<template.kcppt>"`: Exporta template compartilhável (sem GPU local).