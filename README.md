# CrashDoctor — Diagnostico Avancado de Crashes & Hardware para Windows

Aplicativo nativo Windows (**.NET 8 Self-Contained, WPF + CLI**, x64) executado com privilegios de Administrador para investigar crashes de PC, reinicios subitos (`Kernel-Power 41`), telas azuis (BSOD), falhas de driver de video (TDR), instabilidade de RAM/CPU/NVMe e problemas de tensao na fonte de alimentacao (PSU).

## Principais Recursos

- **Varredura Pos-Crash Offline-First**:
  - **Event Logs & WER**: `Kernel-Power 41` (diferenciando corte subito real de botao Power/BSOD), `BugCheck 1001`, `WHEA-Logger` (17/18/19/20/46/47), `Display 4101` (TDR de GPU), `Disk`/`stornvme`/`NTFS`, `Application Error 1000`, `Hang 1002` e `Report.wer`.
  - **Parser Offline de Minidumps**: leitura direta em C# de `C:\Windows\Minidump\*.dmp`, cabecalho de `MEMORY.DMP` e `LiveKernelReports\WATCHDOG\*.dmp` (camada opt-in para simbolos PDB via `cdb.exe`).
  - **Auditoria de Configuracoes & Hardware**: MPO (`OverlayTestMode`), `TdrDelay`, AMD ULPS, HAGS, PCIe ASPM, Fast Startup, configuracao de Pagefile/Minidump, modulos RAM/SMBIOS, saude SMART/NVMe e deteccao de drivers sensiveis a anti-cheat.
- **Modo Caixa-Preta (Crash-Safe)**:
  - Gravacao continua (padrao `1s`) em **SQLite WAL (`synchronous = FULL`)** com verificacao `PRAGMA quick_check` e quarentena automatica caso um corte de energia corrompa paginas.
  - Suporta minimizacao na bandeja do sistema (tray) ou Tarefa Agendada opcional no logon (`CrashDoctor_BlackBox`).
- **Analise de Fonte (PSU) & Verificador Ativo Sob Carga**:
  - Correlaciona `Kernel-Power 41` sem BugCheck, conformidade ATX ±5% (`+12V`, `+5V`, `+3.3V`), entrada 12V da GPU e *voltage droop* > 3,5% entre Idle e Carga.
  - Perfis de teste controlados em user-mode (**CPU**, **RAM**, **GPU D3D11 Compute** e **Combinado PSU**) protegidos por um **Watchdog** de corte imediato (padrao: CPU >= 92°C, GPU Edge >= 88°C, Hotspot >= 102°C, VRM >= 100°C, `+12V` < 11.45V).
- **Correcoes Assistidas com Rollback em 1 Clique**:
  - Catalogo externo (`fixes/catalog.json`) com preview transparente do script/registro, backup exato em `rollback/*.json`, criacao de Ponto de Restauracao do Windows e reversao imediata.
- **Exportacao de Laudos**:
  - Gera relatorios em **HTML** (autocontido com grafico SVG inline), **Markdown** e **JSON**.

## Convivencia com Riot Vanguard e FACEIT Anti-Cheat

O **CrashDoctor** foi projetado em **100% User-Mode (Zero Driver de Kernel)**:
- **Nao** instala, carrega nem empacota `WinRing0.sys`, `PawnIO.sys` ou qualquer arquivo `.sys`.
- **Nao** realiza hooks, injecao de DLL nem abre handles (`OpenProcess`) sobre processos de jogos ou servicos como `vgc`, `vgtray` e `FACEITService`.
- Para ler sensores completos da placa-mae (`+12V`, `+5V`, `+3.3V`, VRM), utiliza leitura passiva e somente-leitura da Memória Compartilhada do **HWiNFO64** (`Global\HWiNFO_SENS_SM2`, em modo *Somente Sensores* com *Shared Memory Support* ativado) ou importacao direta de **arquivos CSV do HWiNFO64**.

## Uso via Linha de Comando (CLI)

```powershell
# Abre a interface grafica (WPF)
.\CrashDoctor.exe

# Executa varredura completa e exporta HTML, Markdown e JSON
.\CrashDoctor.exe scan --export html,json,md --out .\laudo --days 14

# Importa um log CSV do HWiNFO64 para correlacao na Caixa-Preta
.\CrashDoctor.exe import-hwinfo C:\logs\hwinfo.csv

# Gerencia a Caixa-Preta via CLI
.\CrashDoctor.exe recorder status
.\CrashDoctor.exe recorder start
.\CrashDoctor.exe recorder register
.\CrashDoctor.exe recorder unregister
```

## Compilacao, Testes e Publicacao Portatil (`win-x64`)

Requer **.NET 8 SDK** na maquina de desenvolvimento (o pacote publicado e *Self-Contained* e nao requer .NET instalado nos PCs de destino):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

O pacote portatil final sera gerado em `publish\CrashDoctor-win-x64\`.
