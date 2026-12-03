# Calculadora RTC — Regime Regular (NF-e / NFC-e)

Aplicação desktop portátil para Windows x64 (**sem necessidade de instalação**) baseada nas métricas oficiais do repositório [`ReceitaFederal/calculadora-rtc-regime-regular`](https://github.com/ReceitaFederal/calculadora-rtc-regime-regular) (**LC 214/2025 — IT 2025.002 v1.71**).

Permite enviar múltiplos arquivos `.XML` (ou pacotes `.ZIP` e pastas inteiras) de **NF-e (modelo 55)** e **NFC-e (modelo 65)**, consolidando um **banco de dados SQLite acumulativo** local e exportando relatórios em **Excel (`.xlsx`)** no layout **`Sim. RT`**.

## Download (Executável Portátil)

Baixe o executável pronto (`CalculadoraRTC.exe` ou `CalculadoraRTC.zip`) na seção **[Releases](../../releases)** — não requer instalação. Ao executar, ele cria automaticamente o banco local `banco_reforma_tributaria.db`.

## Recursos Principais

- **Base Oficial Embarcada (`calculadora-pro.db` — `V0074`)**: todas as tabelas normativas de NCM, `cClassTrib`, percentuais de redução e expressões oficiais da Receita Federal.
- **Política Numérica Oficial (`ADR003`)**: arredondamento `ROUND_HALF_EVEN` (ABNT NBR 5891:2014), valores fiscais a 2 casas e alíquotas efetivas a 4 casas.
- **Base de Cálculo Unificada**: desonera automaticamente ICMS, PIS, COFINS, FCP e ISSQN destacados no XML para compor o preço líquido base da Reforma Tributária.
- **Recálculo Instantâneo**: altere alíquotas nominais de 2027 (CBS / IBS UF / IBS Mun) e recalcule todo o banco sem reenviar XMLs.
- **Exportação Excel (`.xlsx`) Nativa**: 3 abas (`Sim. RT` com fórmulas dinâmicas, `Banco de Dados Consolidado` e `Resumo por NF-e`) + exportação `.CSV`.
- **Uso via CLI**:
  ```powershell
  .\CalculadoraRTC.exe --cli "caminho\nota.xml" --db "banco_reforma_tributaria.db" --xlsx "Resultado_Sim_RT.xlsx" --cbs 11.34 --ibs-uf 0.05 --ibs-mun 0.05
  ```

## Compilação Nativa (Windows x64)

Requer apenas o .NET Framework 4.x nativo do Windows (`csc.exe`):
```bat
compilar_exe.bat
```

## Autor

- **Desenvolvedor:** Luiz Eduardo E. de Souza
- **Contato:** luizeduardoesouza@gmail.com
- **Licença:** MIT
