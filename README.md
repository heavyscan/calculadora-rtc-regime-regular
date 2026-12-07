# 📊 Calculadora RTC — Regime Regular (NF-e / NFC-e)

<p align="center">
  <img src="Logo.jpeg" alt="HeavyScan — Calculadora RTC Regime Regular" width="320" />
</p>

![Platform](https://img.shields.io/badge/Platform-Windows_x64_Portable_%7C_Python_3-0f2942?style=for-the-badge&logo=windows&logoColor=white)
![Language](https://img.shields.io/badge/Stack-C%23_WinForms_(csc.exe)_%2B_Python_3-1e40af?style=for-the-badge&logo=dotnet&logoColor=white)
![Standard](https://img.shields.io/badge/Regime_Regular-LC_214%2F2025_%7C_IT_2025.002_v1.71-0369a1?style=for-the-badge)
![Database](https://img.shields.io/badge/SQLite_RTC-Base_Oficial_V0074_(15.162_NCMs)-059669?style=for-the-badge&logo=sqlite&logoColor=white)
![Exports](https://img.shields.io/badge/Exports-Excel_Sim._RT_(.XLSX)_%7C_CSV_%7C_CLI-6d28d9?style=for-the-badge)
![License](https://img.shields.io/badge/License-MIT-0b132b?style=for-the-badge)

Aplicação desktop portátil **zero-instalação** para **Windows x64** (acompanhada também de motor multiplataforma equivalente em **Python 3**) baseada nas especificações e métricas oficiais do repositório [`ReceitaFederal/calculadora-rtc-regime-regular`](https://github.com/ReceitaFederal/calculadora-rtc-regime-regular) (**Lei Complementar 214/2025 — Informe Técnico 2025.002 v1.71 e ADR003**).

Importa em lote arquivos `.XML`, pacotes `.ZIP` e pastas inteiras de **NF-e (modelo 55)** e **NFC-e (modelo 65)** no **Regime Regular**, desonera automaticamente os tributos atuais embutidos no preço (`ICMS`, `PIS`, `COFINS`, `FCP` e `ISSQN`) para compor a **Base de Cálculo Unificada da Reforma Tributária**, aplica reduções automáticas por **NCM / `cClassTrib`** utilizando a base oficial embarcada **`V0074`** (`15.162` NCMs), consolida tudo em **SQLite acumulativo** e exporta planilhas executivas **Excel (`.xlsx`)** no leiaute **`Sim. RT`** com fórmulas dinâmicas.

> 📦 **Executável Portátil Pronto para Uso:** baixe `CalculadoraRTC.exe` (ou `.zip`) diretamente na seção **[Releases](../../releases)** — não requer instalação de runtime externo, drivers ou bibliotecas adicionais no Windows 10/11.

---

## 🖼️ Demonstração Visual (Exemplos)

### 1. Painel Principal — Desoneração da Base Unificada RTC, KPIs e Recálculo Instantâneo 2027
![Painel Principal Regime Regular](docs/images/01_painel_regime_regular.png)

### 2. Resumo Consolidado por NF-e — Comparativo Carga Atual × Transição 2027 × Preço Líquido
![Resumo Consolidado por NF-e](docs/images/02_resumo_consolidado_nfe.png)

### 3. Catálogo Oficial Embarcado `cClassTrib` × `15.162 NCMs` (Base Normativa Receita Federal `V0074`)
![Catálogo Oficial cClassTrib e NCM](docs/images/03_catalogo_cclasstrib_ncm.png)

### 4. Automação Headless via CLI (`--cli`) e Planilha Executiva `Sim. RT` Multi-Abas (`.XLSX`)
![CLI e Planilha Sim. RT](docs/images/04_cli_e_planilha_sim_rt.png)

---

## 🚀 Principais Recursos & Módulos

- **Base Normativa Oficial Embarcada (`calculadora-pro.db.gz` — `V0074`):**
  - Contém offline todas as tabelas oficiais da Receita Federal (`15.162` NCMs, `CLASSIFICACAO_TRIBUTARIA`, `PERCENTUAL_REDUCAO`, `NCM_APLICAVEL`, `EXCECAO_NCM_APLICAVEL`, `ALIQUOTA_PADRAO` e `FUNDAMENTACAO_LEGAL`).
  - Auto-detecção opcional de reduções legais da **LC 214/2025** por NCM (ex.: **100% Alíquota Zero / Cesta Básica Nacional**, **60% Saúde, Medicamentos, Dispositivos Médicos, Educação e Insumos Agropecuários**).
- **Base de Cálculo Unificada & Desoneração Automática (`MotorOficialRtc.cs` / `src/base_calculo_unificada.py`):**
  - Extrai de cada item do XML os tributos atuais destacados (`ICMS`, `PIS`, `COFINS`, `FCP` e `ISSQN`) para revelar o **Preço Líquido Base Oficial RTC**, evitando bitributação ("imposto por dentro" vs. incidência transparente "por fora" de CBS e IBS).
  - Calcula simultaneamente dois cenários de precificação B2B/B2C para 2027: **Regime de Transição 2027 (com ICMS residual)** e **Preço Líquido Desonerado + CBS/IBS**.
- **Política Numérica Estrita (`ADR003` — ABNT NBR 5891:2014):**
  - Arredondamento bancário/estatístico **`ROUND_HALF_EVEN`** em toda a cadeia aritmética, com valores monetários a **2 casas decimais** e alíquotas efetivas a **4 casas decimais**.
- **Dupla Implementação (C# WinForms Nativo + Python 3 Multiplataforma):**
  - `app_csharp/`: executável Windows `x64` standalone ultrarrápido com P/Invoke direto na `winsqlite3.dll` do sistema operacional.
  - `main.py` + `src/`: implementação modular completa em Python 3 (`sqlite3`, `tkinter`, `openpyxl` / exportador `.xlsx` e parser XML NF-e/NFC-e).
- **Exportação Excel (`.xlsx`) `Sim. RT` de 3 Abas com Fórmulas Dinâmicas:**
  - Gera planilhas `.xlsx` com as abas **`Sim. RT`** (fórmulas dinâmicas auditáveis), **`Banco de Dados Consolidado`** e **`Resumo por NF-e`**, além de exportação `.csv`.

---

## 🏗️ Arquitetura do Projeto

```text
calculadora-rtc-regime-regular/
├── compilar_exe.bat                                # Script de compilação nativa Windows x64 via csc.exe (.NET 4.x)
├── main.py                                         # Entrypoint multiplataforma Python 3 (GUI Tkinter + CLI)
├── Logo.jpeg                                       # Emblema institucional embarcado na aba Sobre
├── .gitignore                                      # Proteção contra versionamento de XMLs, XLSX, CSVs, DBs e binários fiscais
├── LICENSE                                         # Licença MIT
├── app_csharp/
│   ├── JanelaPrincipalProgram.cs                   # Interface WinForms nativa (4 abas, 6 KPIs) + Entrypoint CLI (--cli)
│   ├── MotorOficialRtc.cs                          # Motor fiscal LC 214/2025 (IT 2025.002 v1.71, NCM/cClassTrib, ADR003)
│   ├── RepositorioExportador.cs                    # Persistência SQLite acumulativa + Exportador OpenXML (.xlsx Sim. RT)
│   ├── WinsqliteInterop.cs                         # Wrapper P/Invoke nativo para winsqlite3.dll do Windows 10/11
│   ├── app_icon.ico                                # Ícone Win32 do executável portátil
│   └── calculadora-pro.db.gz                       # Base normativa oficial Receita Federal V0074 compactada (GZip)
├── src/
│   ├── __init__.py
│   ├── arredondamento.py                           # Implementação ADR003 (ROUND_HALF_EVEN — ABNT NBR 5891)
│   ├── avaliador_expressao.py                      # Avaliador seguro de fórmulas normativas da base oficial
│   ├── base_calculo_unificada.py                   # Desoneração de ICMS/PIS/COFINS/FCP/ISSQN e composição da BC RTC
│   ├── exportador_excel.py                         # Gerador de planilhas executivas .xlsx (layout Sim. RT de 3 abas)
│   ├── interface_gui.py                            # Interface desktop Python Tkinter
│   ├── motor_rtc.py                                # Motor Python de simulação CBS / IBS UF / IBS Mun (V0074)
│   ├── repositorio_resultados.py                   # Repositório SQLite acumulativo multi-sessão em Python
│   └── xml_nfe_parser.py                           # Parser resiliente de XMLs NF-e (mod. 55), NFC-e (mod. 65) e pacotes .zip
└── docs/
    └── images/                                     # Capturas de tela reais sanitizadas (1366x960)
        ├── 01_painel_regime_regular.png
        ├── 02_resumo_consolidado_nfe.png
        ├── 03_catalogo_cclasstrib_ncm.png
        └── 04_cli_e_planilha_sim_rt.png
```

---

## 💻 Requisitos de Sistema / System Requirements

### 🇧🇷 Português (BR) — Configuração Mínima & Recomendada

A **Calculadora RTC — Regime Regular** opera com baixíssimo consumo de memória tanto na versão executável nativa Windows (`CalculadoraRTC.exe`) quanto no motor Python 3 (`main.py`):

| Recurso | 🟢 Mínimo (Analista Fiscal / Simulação Local) | 🟡 Intermediário ( Indústria & Varejo / Lotes Mensais) | 🔵 Recomendado (Auditoria Tributária Massiva / ERP Batch) |
| :--- | :--- | :--- | :--- |
| **CPU** | **1 vCPU / Dual-Core** (`x86_64` 1.6 GHz+) | **2 a 4 vCPUs** (`x86_64`) | **4+ vCPUs** (`x86_64` / `arm64` para milhares de NF-e/NFC-e) |
| **Memória RAM** | **512 MB livres** (consumo do app ~45–90 MB) | **2 GB a 4 GB RAM** | **8 GB+ RAM** |
| **Armazenamento (SSD)** | **50 MB livres** (executável ~1,9 MB + banco SQLite) | **1 GB livre** (bancos `.db` por filial e relatórios `.xlsx`) | **5 GB+ SSD NVMe** (histórico anual completo de XMLs/itens) |
| **GPU (Opcional)** | Não necessária | Não necessária | Não necessária (100% CPU-bound) |
| **Sistema Operacional** | Windows 10/11 `x64` (`.exe`) ou Linux/macOS (via `Python 3`) | Windows 10/11 `x64`, Windows Server 2019+ ou Ubuntu 22.04+ | Windows 11 `x64` / Windows Server 2022+ ou Ubuntu 24.04 LTS |

#### 📦 Consumo por Componente da Arquitetura
- **Aplicação Nativa Windows (`CalculadoraRTC.exe` — WinForms + Catálogo `V0074` de `15.162` NCMs):** ~45 MB a 90 MB de RAM em uso interativo.
- **Banco SQLite Nativo (`WinsqliteInterop.cs` via `winsqlite3.dll`):** < 15 MB de memória com escrita transacional em lote.
- **Exportador OpenXML Nativo (`RepositorioExportador.cs`):** geração direta do arquivo `.xlsx` de 3 abas (~15 MB a 40 MB para milhares de linhas).
- **Motor Python Multiplataforma (`main.py` + `src/*`):** ~35 MB a 75 MB de RAM em execução CLI ou GUI.

#### 🛠️ Dependências de Software
- **Execução do Binário Portátil Windows (`CalculadoraRTC.exe`):** **Zero instalação externa** — utiliza exclusivamente o `.NET Framework 4.x` e a `winsqlite3.dll` já embutidos no Windows 10/11 e Windows Server 2019+.
- **Compilação Nativa Windows (`compilar_exe.bat`):** `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` (incluso no Windows).
- **Execução Alternativa Multiplataforma (Python):** `Python >= 3.10` (`sqlite3`, `decimal`, `xml.etree.ElementTree`, `zipfile` nativos; `openpyxl` opcional para exportação `.xlsx` via Python).

### 🇺🇸 English — Minimum & Recommended Configuration

Providing both a zero-dependency native Windows `x64` portable executable (`CalculadoraRTC.exe`) and a cross-platform Python 3 engine (`main.py`), **Calculadora RTC — Regime Regular** scales across three hardware tiers:

| Resource | 🟢 Minimum (Tax Analyst / Single Workstation) | 🟡 Intermediate (Corporate Accounting / Monthly Batches) | 🔵 Recommended (Enterprise ERP Batch & Mass XML Audits) |
| :--- | :--- | :--- | :--- |
| **CPU** | **1 vCPU / Dual-Core** (`x86_64` 1.6 GHz+) | **2 to 4 vCPUs** (`x86_64`) | **4+ vCPUs** (`x86_64` / `arm64` for large NF-e archives) |
| **RAM** | **512 MB free** (app footprint ~45–90 MB) | **2 GB to 4 GB RAM** | **8 GB+ RAM** |
| **Storage (SSD)** | **50 MB free** (~1.9 MB `.exe` + local SQLite DB) | **1 GB free** (multi-branch `.db` stores & `.xlsx` workbooks) | **5 GB+ NVMe SSD** (full annual item-level tax datasets) |
| **GPU (Optional)** | Not required | Not required | Not required (100% CPU-bound) |
| **Operating System** | Windows 10/11 `x64` (`.exe`) or Linux/macOS (`Python 3`) | Windows 10/11 `x64`, Windows Server 2019+, or Ubuntu 22.04+ | Windows 11 `x64` / Windows Server 2022+ or Ubuntu 24.04 LTS |

#### 📦 Resource Usage by Architecture Component
- **Native Windows Executable (`CalculadoraRTC.exe` — WinForms + `15,162` NCM `V0074` Catalog):** ~45 MB to 90 MB RAM steady state.
- **OS-Native SQLite Storage (`WinsqliteInterop.cs` via `winsqlite3.dll`):** < 15 MB page cache with batched `BEGIN/COMMIT` transactions.
- **Native OpenXML Workbook Writer (`RepositorioExportador.cs`):** ~15 MB to 40 MB transient memory when exporting 3-sheet `.xlsx` reports.
- **Cross-Platform Python Engine (`main.py` + `src/*`):** ~35 MB to 75 MB RAM.

#### 🛠️ Software Dependencies
- **Portable Windows Binary (`CalculadoraRTC.exe`):** **Zero external dependencies** — relies only on built-in Windows `.NET Framework 4.x` and `C:\Windows\System32\winsqlite3.dll`.
- **Windows Source Compilation (`compilar_exe.bat`):** Windows built-in C# compiler (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`).
- **Cross-Platform Python Runner (Optional):** `Python >= 3.10` (`sqlite3`, `decimal`, `xml.etree.ElementTree`, `zipfile` standard library; `openpyxl` optional for Python `.xlsx` export).

---

## ⚡ Instalação, Compilação e Execução

### Opção 1 — Uso Direto no Windows (Executável Portátil)
1. Baixe `CalculadoraRTC.exe` na seção **[Releases](../../releases)**.
2. Execute `CalculadoraRTC.exe` em qualquer diretório local (o banco `banco_reforma_tributaria.db` será inicializado automaticamente).
3. Envie seus arquivos `.XML`, pacotes `.ZIP` ou pastas de NF-e/NFC-e, escolha as alíquotas nominais de 2027 (ou use os presets **RFB** / **Planilha**) e clique em **`Exportar Excel (.XLSX - Layout Sim. RT + Base)`**.

### Opção 2 — Clonar e Compilar Nativamente no Windows (`csc.exe`)

```bat
git clone https://github.com/heavyscan/calculadora-rtc-regime-regular.git
cd calculadora-rtc-regime-regular
compilar_exe.bat
CalculadoraRTC.exe
```

### Opção 3 — Executar via Motor Python 3

```bash
git clone https://github.com/heavyscan/calculadora-rtc-regime-regular.git
cd calculadora-rtc-regime-regular
python3 main.py --help
```

---

## 🖥️ Uso via CLI & Automação em Lote

Processe pacotes `.zip` ou pastas inteiras de NF-e/NFC-e via linha de comando gerando o banco SQLite consolidado e a planilha executiva `.xlsx` em um único passo:

```powershell
.\CalculadoraRTC.exe --cli "C:\Fiscal\Notas_NFe_2026.zip" `
  --db "banco_reforma_tributaria.db" `
  --xlsx "Resultado_Sim_RT.xlsx" `
  --cbs 8.80 `
  --ibs-uf 0.05 `
  --ibs-mun 0.05
```

| Parâmetro CLI | Descrição |
| :--- | :--- |
| `--cli <caminho>` | Arquivo `.xml`, pacote `.zip` ou pasta contendo XMLs de NF-e (mod. 55) ou NFC-e (mod. 65) |
| `--db <arquivo.db>` | Caminho do banco SQLite acumulativo de destino |
| `--xlsx <arquivo.xlsx>` | Exporta a planilha executiva OpenXML com 3 abas (`Sim. RT`, `Banco de Dados Consolidado` e `Resumo por NF-e`) |
| `--cbs <percentual>` | Alíquota nominal da CBS para simulação (ex.: `8.80` ou `11.34`) |
| `--ibs-uf <percentual>` | Alíquota nominal do IBS Estadual (ex.: `0.05`) |
| `--ibs-mun <percentual>` | Alíquota nominal do IBS Municipal (ex.: `0.05`) |

---

## 📄 Licença

Distribuído sob a licença **MIT**. Consulte o arquivo [LICENSE](LICENSE) para mais detalhes.
