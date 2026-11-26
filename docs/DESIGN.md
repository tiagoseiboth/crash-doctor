# CrashDoctor — Design e Especificação de Arquitetura

- **Data:** 2026-11-26
- **Status:** Design Validado (Brainstorming Concluído)
- **Stack:** C# / .NET 8 Self-Contained (`net8.0-windows`, `win-x64`, WPF + CLI)

---

## 1. Resumo do Entendimento (Understanding Summary)

- **O que será construído:** Um executável Windows nativo (com elevação UAC / Administrador) para diagnóstico automatizado de crashes de PC, reunindo **análise pós-crash** (logs do Windows, minidumps, logs de GPU/drivers, configurações do sistema e sensores), **modo "Caixa-Preta"** (gravação contínua crash-safe de sensores e tensões em disco) e **verificador ativo sob carga** (testes controlados para detectar quedas de tensão da fonte e anomalias térmicas), além de **correções assistidas por script com rollback**.
- **Por que existe:** Eliminar a abordagem de tentativa e erro na investigação de BSODs, reinícios súbitos (`Kernel-Power 41`), travamentos de driver de vídeo (TDR), instabilidades de CPU/RAM/NVMe e suspeitas de fonte de alimentação (PSU) com problemas de tensão.
- **Público-alvo:** Uso próprio, técnicos de suporte e entusiastas em qualquer PC Windows (hardware genérico AMD, NVIDIA e Intel).
- **Interface e entrega:** Aplicativo **híbrido** com interface gráfica desktop (**WPF**) e modo linha de comando (**CLI**) no mesmo executável, com exportação de relatórios técnicos em **HTML (autocontido), JSON e Markdown**.
- **Restrições principais:**
  - **Offline-first e determinístico:** 100% funcional sem acesso à internet e inclusive em Modo de Segurança; recursos online como download de símbolos PDB da Microsoft ocorrem apenas por *opt-in* explícito.
  - **C# / .NET 8 Self-Contained (`win-x64`):** zero necessidade de instalar runtimes ou interpretadores adicionais nos computadores de destino.
  - **100% User-Mode (Zero Driver de Kernel próprio):** convivência total com anti-cheats invasivos (**Riot Vanguard** e **FACEIT Anti-Cheat**), sem instalar ou carregar `WinRing0.sys`, `PawnIO.sys` ou qualquer driver `.sys` próprio.
  - **Segurança nas correções:** toda correção exige preview transparente do script e chaves alteradas, backup exato do estado anterior + Ponto de Restauração do Windows, confirmação individual por item e rollback em 1 clique.
- **Não-objetivos explícitos (Non-Goals):**
  - Não altera BIOS/UEFI nem aplica overclock/undervolt automático (apenas diagnostica indícios de XMP/EXPO/PBO/OC instável e apresenta orientações manuais).
  - Não substitui instrumentos físicos de bancada (multímetro/osciloscópio) nem suítes extremas de *burn-in* sem proteções.
  - Não é uma plataforma SaaS/nuvem de monitoramento multi-PC nem realiza remoção invasiva de drivers em modo kernel (estilo DDU).

---

## 2. Premissas e Requisitos Não-Funcionais (Assumptions & NFRs)

- **Sistema alvo:** Windows 10 e Windows 11 (x64), executado com elevação UAC (`requireAdministrator`).
- **Desempenho:**
  - Varredura pós-crash padrão concluída em até ~10–15 segundos.
  - Modo Caixa-Preta leve (< 1–2% de CPU e < 60 MB de RAM), com retenção circular limitada em disco (padrão: 48 horas ou 150 MB).
- **Confiabilidade:**
  - Caixa-Preta persistida em SQLite no modo WAL com `synchronous = FULL`, executando `PRAGMA quick_check` na inicialização e movendo arquivos corrompidos por corte brusco de energia para quarentena automática antes de recriar um banco limpo.
  - Coletores executam em paralelo com *timeout* individual e degradação graciosa (`Ok | Partial | Unavailable`), de modo que a falha de uma fonte nunca interrompe a varredura.
- **Segurança e Privacidade:**
  - Zero telemetria externa; nenhuma chamada de rede sem ação explícita do usuário (opt-in para símbolos PDB).
  - Zero drivers `.sys`, zero hooks/injeção de código, e proibição estrita de chamar `OpenProcess` em processos de jogos ou serviços protegidos de anti-cheat (`vgc`, `vgtray`, `FACEITService`).
- **Distribuição e Manutenção:**
  - Pacote portátil Self-Contained (~70–90 MB) com catálogos declarativos externos (`rules/` e `fixes/`) atualizáveis sem recompilar o binário.
- **Pré-requisito de desenvolvimento:**
  - É necessário instalar o **.NET 8 SDK** na máquina de desenvolvimento antes de iniciar a implementação (atualmente ausente neste ambiente, onde apenas o compilador `csc.exe` do .NET Framework 4.8 está presente).
- **Limitação física de sensores de fonte (PSU):**
  - A leitura por software das trilhas `+12V`, `+5V` e `+3.3V` depende de sensores Super I/O da placa-mãe (expostos via HWiNFO64) e das trilhas de entrada da GPU. O motor de diagnóstico sempre exibe grau de confiança explícito e alerta quando a cobertura de tensão estiver indisponível.

---

## 3. Decision Log Completo

| # | Decisão | Alternativas Consideradas | Justificativa |
|---|---|---|---|
| **D1** | Ferramenta independente e genérica para qualquer PC Windows (AMD/NVIDIA/Intel), voltada a uso próprio e técnico | Módulo dentro do `pc-monitor`; ferramenta exclusiva do PC local; produto simplificado para usuários leigos | Máxima utilidade e portabilidade em diferentes máquinas sem acoplamento ao hardware atual |
| **D2** | Coleta híbrida completa: análise pós-crash + Caixa-Preta contínua + verificador ativo sob carga | Apenas análise pós-crash; análise pós-crash + Caixa-Preta | Diagnóstico de fonte (PSU) e superaquecimento súbito exige telemetria pré-corte e correlação sob carga controlada |
| **D3** | Correções assistidas com backup, Ponto de Restauração, preview do script, confirmação por item e rollback em 1 clique | Apenas gerador de scripts manuais; aplicação semiautomática por nível de risco | Segurança operacional ao rodar como Administrador sem sacrificar agilidade |
| **D4** | Interface híbrida (GUI WPF + CLI no mesmo `.exe`) com exportação HTML/JSON/Markdown | Somente GUI; Wizard passo-a-passo; somente CLI | Atende investigação visual interativa, automação por linha de comando e geração de laudos |
| **D5** | Modelo offline-first determinístico + recursos online apenas opt-in (ex.: símbolos PDB da Microsoft) | 100% air-gapped estrito; camada de IA/LLM para interpretação | Funciona em PCs instáveis, sem rede ou em Modo de Segurança com diagnóstico auditável e reproduzível |
| **D6** | Linguagem C#/.NET nativa para Windows sem exigir interpretadores/runtimes nos PCs de destino | Rust, Python empacotado, C++ | Integração direta com APIs Win32/WMI/EventLog/WPF e execução nativa no Windows |
| **D7** | Arquitetura 100% User-Mode (Zero Driver de Kernel próprio — proibindo `WinRing0.sys` e `PawnIO.sys`) | Embutir LibreHardwareMonitor com `WinRing0.sys` ou `PawnIO.sys` | FACEIT AC bloqueia `PawnIO.sys` como *Forbidden Driver* e Riot Vanguard/HVCI bloqueiam `WinRing0.sys` |
| **D8** | Stack `.NET 8` Self-Contained (`net8.0-windows`, C# 12, NuGet, `xUnit`) | `.NET Framework 4.8` nativo (`csc.exe` / C# 5); arquitetura em dois processos com Windows Service | Ergonomia moderna (C# 12, `System.Text.Json`, SQLite WAL, `xUnit`) mantendo portabilidade zero-install via Self-Contained |
| **D9** | Solução modular em 8 projetos (`Core`, `Collectors`, `Engine`, `Recorder`, `Stress`, `Remediation`, `Reports`, `App`) + `rules/` e `fixes/` externos | Monólito único sem separação de camadas; regras embutidas em código compilado | Testabilidade determinística das regras e atualização de assinaturas/correções sem recompilar |
| **D10** | Caixa-Preta em SQLite modo WAL (`synchronous = FULL`), operando na bandeja (tray) ou via Tarefa Agendada opcional | Windows Service rodando como `SYSTEM` + IPC por Named Pipes | Preserva a portabilidade ("copiou, rodou") e evita atrito adicional com antivírus/EDR |
| **D11** | Telemetria de sensores em 100% User-Mode via DLLs oficiais de GPU (`nvml.dll`, `atiadlxx.dll`/`amdadlx64.dll`, Intel IGCL/DXGI) + WMI/ACPI/SMART + consumo passivo de **HWiNFO64 Shared Memory (`Global\HWiNFO_SENS_SM2`)** e importação de **CSV do HWiNFO** | Driver próprio de leitura Super I/O; leitura exclusiva via WMI | Combina cobertura ampla de sensores com driver WHQL amplamente aceito por anti-cheats (HWiNFO) sem carregar drivers próprios |
| **D12** | Diagnóstico multi-sinal de PSU (`Kernel-Power 41` com `BugcheckCode == 0` e `PowerButtonTimestamp == 0` + tolerância ATX ±5% + *voltage droop* > 3,5% + transparência de cobertura) combinado a Verificador Sob Carga com Watchdog independente | Heurística baseada apenas em `Kernel-Power 41`; stress test sem corte automático | Reduz falsos positivos de fonte e garante proteção térmica/elétrica durante testes sob carga |
| **D13** | Estratégia de testes determinísticos com `xUnit` (fixtures de EventLog, cabeçalhos `.dmp`, CSVs do HWiNFO, testes de rollback em `HKCU\Software\CrashDoctorTest` e simulação de Watchdog/WAL) | Testes apenas manuais em máquina real | Permite validar regressões do motor de diagnóstico e segurança de rollback sem depender de crashes reais |

---

## 4. Design Final Detalhado

### 4.1 Arquitetura Geral e Estrutura da Solução

O executável **`CrashDoctor.exe`** concentra GUI (WPF / MVVM) e CLI no mesmo binário `net8.0-windows` (`win-x64`, `PublishSingleFile` ou pasta portátil Self-Contained), solicitando elevação administrativa no manifesto (`requireAdministrator`). Quando iniciado sem argumentos, abre a interface gráfica; quando invocado com subcomandos (`scan`, `import-hwinfo`, `recorder`), opera em modo console com códigos de saída padronizados.

```text
CrashDoctor/
├── src/
│   ├── CrashDoctor.Core/          # Modelos (CrashEvent, TelemetrySample, Diagnosis, FixAction) e interfaces
│   ├── CrashDoctor.Collectors/    # Logs Windows/WER, Minidumps, Auditoria Config/WMI/SMART, Sensores User-Mode e HWiNFO
│   ├── CrashDoctor.Engine/        # Linha do tempo unificada, motor declarativo de regras e detector de PSU
│   ├── CrashDoctor.Recorder/      # Modo Caixa-Preta (gravação contínua crash-safe em SQLite WAL + tray/tarefa)
│   ├── CrashDoctor.Stress/        # Verificador ativo sob carga (CPU/RAM/GPU/PSU) + Watchdog de segurança
│   ├── CrashDoctor.Remediation/   # Preview, Snapshot JSON, Ponto de Restauração, execução PowerShell/Reg e Rollback
│   ├── CrashDoctor.Reports/       # Exportação HTML (autocontido), Markdown e JSON
│   └── CrashDoctor.App/           # Interface WPF (MVVM) + roteador CLI no mesmo executável
├── rules/                         # Base declarativa JSON de assinaturas de crash, pesos e correlações
├── fixes/                         # Catálogo externo versionado de correções + templates de reversão
└── tests/                         # Suíte xUnit (fixtures de logs, dumps, CSVs de tensão, Watchdog, WAL e rollback)
```

**Responsabilidades por camada:**
- `CrashDoctor.Core`: contratos (`ICollector`, `ISensorProvider`, `IRuleEvaluator`), modelos de domínio, enumeração de severidade/confiança e estados de disponibilidade (`Ok | Partial | Unavailable`).
- `CrashDoctor.Collectors`: leitura paralela e isolada por *timeout* de fontes do sistema operacional, dumps, registro, WMI/CIM e sensores.
- `CrashDoctor.Engine`: normalização temporal, agrupamento por janelas de crash e cálculo de pontuação ponderada sobre `rules/*.json`.
- `CrashDoctor.Recorder`: amostragem periódica em SQLite WAL, retenção circular e recuperação automática pós-corte de energia.
- `CrashDoctor.Stress`: geradores de carga controlados em user-mode monitorados por watchdog independente.
- `CrashDoctor.Remediation`: pipeline transacional de aplicação de scripts e restauração de estado anterior.
- `CrashDoctor.Reports`: renderização determinística offline de relatórios para compartilhamento ou arquivo técnico.
- `CrashDoctor.App`: shell WPF em tema escuro técnico e parser de comandos CLI.

---

### 4.2 Coletores de Evidências e Modo Caixa-Preta

Todos os coletores implementam `ICollector` e executam em paralelo com *timeout* individual, retornando dados + status (`Ok`, `Partial`, `Unavailable`) com justificativa técnica quando algum recurso estiver inacessível.

1. **Logs do Windows (`EventLogReader` + WER):**
   - **Log `System`:**
     - `Kernel-Power 41`: extração de `BugcheckCode`, `PowerButtonTimestamp` e `SleepInProgress` para diferenciar BSOD mascarado, desligamento forçado no botão e corte súbito de energia.
     - `BugCheck 1001`: código Stop, parâmetros e caminho do dump gerado.
     - `WHEA-Logger` (IDs `17`, `18`, `19`, `20`, `46`, `47`): diferenciação entre erro de núcleo/cache de CPU, memória RAM e barramento PCIe/NVMe.
     - `Display 4101`: eventos de TDR (*Timeout Detection and Recovery*) de GPU (`nvlddmkm`, `amdkmdag`, `igdkmd`).
     - Armazenamento: `Disk`, `stornvme`, `NTFS`, `volmgr` (reset de controlador, setores defeituosos, falhas de I/O).
   - **Log `Application` e WER (`Report.wer`):**
     - `Application Error 1000`, `Application Hang 1002` e arquivos `Report.wer` para identificar falhas recorrentes de aplicações, DirectX 12, drivers de usuário ou bibliotecas de runtime.

2. **Minidumps e LiveKernelReports:**
   - **Parser nativo offline em C#:** leitura direta de `C:\Windows\Minidump\*.dmp`, cabeçalho de `C:\Windows\MEMORY.DMP` e `C:\Windows\LiveKernelReports\WATCHDOG\*.dmp`, extraindo código BugCheck, os 4 parâmetros, timestamp e lista de drivers carregados.
   - **Camada opt-in online:** resolução opcional de *stack trace* via `DbgHelp` / `DbgEng` com cache local de símbolos PDB da Microsoft para identificar com maior precisão o módulo/driver envolvido.

3. **Auditoria de Configurações e Hardware (WMI/CIM + Registro):**
   - **Vídeo/Gráficos:** `TdrDelay`, `TdrLevel`, MPO (`OverlayTestMode`), ULPS (AMD), HAGS (`HwSchMode`), versões de driver de GPU.
   - **Energia e Sistema:** PCIe ASPM, Inicialização Rápida (*Fast Startup*), plano de energia ativo, Pagefile e configuração de geração de dump (`CrashDumpEnabled`).
   - **Hardware e Segurança:** dados SMBIOS/RAM (perfil XMP/EXPO ativo, frequências, módulos mistos), saúde SMART/NVMe (`MSFT_StorageReliabilityCounter`), versão de BIOS, status HVCI/VBS, dispositivos com erro (`Win32_PnPEntity`) e detecção passiva de drivers problemáticos conhecidos (`WinRing0`, `PawnIO`).

4. **Sensores (100% User-Mode) e Caixa-Preta:**
   - **Provedores User-Mode:** DLLs oficiais de GPU (`nvml.dll`, `atiadlxx.dll`/`amdadlx64.dll`, Intel IGCL/DXGI), WMI/ACPI/SMART e leitura **passiva somente-leitura** da Memória Compartilhada do **HWiNFO64 (`Global\HWiNFO_SENS_SM2`)** + importador de arquivos **CSV do HWiNFO**.
   - **Caixa-Preta (`CrashDoctor.Recorder`):** grava amostras em intervalo configurável (padrão: `1s`) em **SQLite modo WAL (`synchronous = FULL`)**, com limpeza rotativa automática (teto padrão: `48h` ou `150 MB`). Pode rodar na bandeja do sistema (tray) ou via Tarefa Agendada opcional para iniciar com o Windows e capturar os segundos finais antes de um corte de energia.

---

### 4.3 Fluxo de Dados, Motor de Diagnóstico, Análise de Fonte (PSU) e Verificador Sob Carga

```mermaid
flowchart TD
    A["Coletores Paralelos (Logs, Dumps, Config)"] --> D["Linha do Tempo Unificada (Janelas +-60s)"]
    B["Caixa-Preta (SQLite WAL)"] --> D
    C["Importacao Opcional (CSV HWiNFO)"] --> D
    D --> E["Motor de Regras (rules/*.json) + Correlacionador"]
    E --> F["Hipoteses Ranqueadas (Causa + Confianca 0-100% + Evidencias)"]
    F --> G["Verificador Ativo Sob Carga + Watchdog"]
    G --> F
    F --> H["Correcoes Assistidas (fixes/ + Rollback)"]
    F --> I["Exportacao de Relatorios (HTML, JSON, Markdown)"]
```

#### Categorias de Hipótese e Pontuação
Cada hipótese gerada pertence a uma de sete categorias: **Fonte/Tensão**, **GPU/Driver**, **CPU/OC/WHEA**, **Memória RAM**, **Armazenamento/NVMe**, **Térmico/VRM** ou **Configuração/SO**. O motor aplica pontuação ponderada por evidências concordantes dentro de janelas temporais (`±60s` em torno de cada crash), impedindo que um evento isolado produza um veredito de alta confiança sem corroboração.

#### Detecção Específica de Fonte (PSU) e Problemas de Tensão
O detector de fonte combina quatro sinais objetivos:
1. **Assinatura de corte súbito:** `Kernel-Power 41` com `BugcheckCode == 0` e `PowerButtonTimestamp == 0` coincidindo com pico de carga/potência (CPU + GPU) nos últimos 5–10 segundos registrados na Caixa-Preta.
2. **Conformidade ATX (±5%):** validação contínua de `+12V` (`11.40V–12.60V`), `+5V` (`4.75V–5.25V`) e `+3.3V` (`3.135V–3.465V`), além de trilhas `12V` de entrada da GPU (PCIe slot, 8-pin, 12VHPWR) quando expostas por HWiNFO/NVML/ADL.
3. **Queda relativa (*Voltage Droop*):** sinaliza anomalia mesmo dentro da faixa nominal caso a linha `+12V` sofra queda superior a `3,5%` entre *Idle* e *Carga* ou oscilações bruscas sob transiente.
4. **Transparência de cobertura:** caso sensores Super I/O não estejam disponíveis (ex.: HWiNFO64 fechado), o motor limita o teto de confiança da hipótese de PSU e informa explicitamente qual telemetria está ausente.

#### Verificador Ativo Sob Carga (Com Watchdog de Segurança)
Disponibiliza 4 perfis curtos e controlados em 100% user-mode: **CPU**, **RAM**, **GPU (Direct3D 11 / Compute)** e **Combinado PSU (CPU + GPU)** para medir *Idle → Pico* (queda de tensão e rampa térmica). Um **Watchdog independente** monitora as leituras e aborta o teste imediatamente caso qualquer limite configurável seja atingido:
- **Limites padrão seguros:** CPU `>= 92°C`, GPU Edge `>= 88°C`, GPU Hotspot `>= 102°C`, VRM `>= 100°C` ou linha `+12V < 11.45V`.

---

### 4.4 Correções Assistidas (`fixes/`), Rollback e Interface Híbrida

#### Catálogo Inicial de Correções e Orientações
Cada item em `fixes/` é versionado e classificado por impacto (**Baixo**, **Médio**, **Requer Reinício**):
- **GPU/Vídeo:** desativar MPO (*Multi-Plane Overlay*), ajustar `TdrDelay`, desativar ULPS (AMD), limpar caches de shader (DirectX/NVIDIA/AMD) e alternar HAGS.
- **Energia/PCIe:** desativar *PCIe Link State Power Management* (ASPM), desativar Inicialização Rápida (*Fast Startup*) e corrigir políticas de suspensão/energia instáveis.
- **Sistema Operacional/Dumps:** configurar *Small Memory Dump* + Pagefile mínimo (quando o sistema trava sem gerar `.dmp`) e executar reparo assistido `DISM` + `SFC /scannow`.
- **Hardware/BIOS (somente orientação):** recomendações objetivas quando a evidência aponta causa física ou de firmware (desativar XMP/EXPO temporariamente para isolamento, utilizar cabos PCIe dedicados sem *daisy-chain* na fonte, verificar encaixe de 12VHPWR, atualizar BIOS/AGESA).

#### Pipeline Transacional de Aplicação e Rollback
1. **Preview transparente:** exibe exatamente o script PowerShell e/ou chaves de Registro que serão modificados, com explicação técnica do motivo.
2. **Snapshot + Ponto de Restauração:** grava os valores originais exatos em `rollback/<timestamp>_<fixId>.json` e cria um Ponto de Restauração do Windows (habilitado por padrão).
3. **Confirmação individual + Execução auditada:** exige confirmação por correção selecionada e registra toda a saída padrão/erro em log local.
4. **Rollback em 1 clique:** aba dedicada lista todas as correções aplicadas e permite restaurar qualquer item ao estado exato anterior.

#### Interface Híbrida (GUI WPF + CLI)
- **GUI WPF (tema escuro técnico):** organizada em 6 abas:
  1. *Visão Geral & Diagnóstico*
  2. *Linha do Tempo & Evidências*
  3. *Fonte & Verificador Sob Carga*
  4. *Caixa-Preta*
  5. *Correções & Rollback*
  6. *Configurações / Exportação*
- **CLI no mesmo executável:**
  - `CrashDoctor.exe scan --export html,json,md --out .\laudo`
  - `CrashDoctor.exe import-hwinfo caminho\log.csv`
  - `CrashDoctor.exe recorder start|stop|status`

---

### 4.5 Casos de Borda, Blindagem Anti-Cheat e Riscos Reconhecidos

#### Riscos, Casos de Borda e Mitigações

| Cenário / Risco | Impacto | Mitigação Definida |
|---|---|---|
| Execução em Modo de Segurança ou serviços parados (WMI/GPU) | Falha parcial na coleta | Cada coletor retorna `Ok | Partial | Unavailable` com timeout isolado; falha parcial não aborta o diagnóstico |
| Minidumps ausentes após BSOD/travamento | Perda de stack trace e código Stop | Auditoria detecta Pagefile desativado ou `CrashDumpEnabled = 0`, alerta o usuário e sugere correção assistida |
| Corte súbito de energia durante gravação da Caixa-Preta | Possível corrupção de páginas SQLite | SQLite WAL com `synchronous = FULL`; `PRAGMA quick_check` no boot move banco corrompido para quarentena e inicia novo banco limpo |
| Sistemas com múltiplas GPUs (iGPU + dGPU) | Confusão de sensores ou TDR | Indexação explícita por `PCI Bus / LUID` separando GPU integrada e dedicada |
| Placa-mãe sem sensores Super I/O acessíveis (ou HWiNFO fechado) | Impossibilidade de ler +12V/+5V/+3.3V | Exibe *"Cobertura de trilhas ATX: Indisponível"*, limita confiança de PSU e orienta uso do HWiNFO64/importação CSV |
| Limite de frequência (24h) do Ponto de Restauração do Windows | Falha ao criar novo Ponto de Restauração | Registra o aviso no log sem bloquear a correção, mantendo sempre o backup exato em `rollback/*.json` |
| Conflito com Riot Vanguard / FACEIT Anti-Cheat | Bloqueio de execução ou falso positivo | Arquitetura 100% User-Mode sem drivers `.sys`, sem hooks e sem `OpenProcess` em processos protegidos |
| Ausência do `.NET 8 SDK` na máquina de desenvolvimento atual | Impedimento temporário de compilação local | Documentado como pré-requisito explícito antes da fase de implementação |

#### Checklist de Blindagem Anti-Cheat (Riot Vanguard / FACEIT AC)
- **Zero drivers de kernel (`.sys`)** instalados ou carregados pelo executável.
- **Zero hooks, injeção de DLL ou leitura de memória de processos externos.**
- **Proibição de `OpenProcess`** sobre processos de jogos ou serviços de anti-cheat (`vgc`, `vgtray`, `FACEITService`).
- **Detecção passiva de incompatibilidades:** apenas via leitura de metadados do sistema, alerta o usuário caso `WinRing0` ou `PawnIO` estejam instalados no sistema.
- **Proteção durante o Verificador Sob Carga:** verifica passivamente se há jogos em execução antes de iniciar o teste de GPU/PSU e exibe aviso ao usuário para evitar disputa de recursos.

---

### 4.6 Estratégia de Testes (`xUnit`)

- **Testes Unitários Determinísticos (Offline):**
  - *Fixtures* simulando cenários reais: `Kernel-Power 41` (`BugcheckCode == 0`) + CSV do HWiNFO com queda de `+12V`, eventos `WHEA-Logger 18`, `Display 4101` (TDR) e cabeçalhos `.dmp` binários sintéticos, validando classificação, pontuação e ranqueamento de hipóteses.
- **Testes de Remediação e Rollback:**
  - Execução automatizada contra chave isolada de registro (`HKCU\Software\CrashDoctorTest`) e scripts em modo *dry-run*, comprovando geração de snapshot JSON, aplicação e reversão fiel ao estado original.
- **Testes de Watchdog e Caixa-Preta:**
  - Provedores de sensores simulados injetando pico térmico e queda de `+12V` abaixo de `11.45V` para comprovar disparo imediato do corte de segurança do Watchdog, além de testes de recuperação e quarentena de banco SQLite WAL.
