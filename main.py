# -*- coding: utf-8 -*-
"""
Ponto de entrada da aplicação Calculadora RTC - Reforma Tributária (Regime Regular).
Suporta:
1. Execução com Interface Gráfica Desktop (duplo-clique no `.exe` sem argumentos)
2. Execução via Linha de Comando (CLI) para automações em lote:
   `CalculadoraRTC.exe --cli <xml_ou_pasta...> [--db banco.db] [--xlsx saida.xlsx] [--cbs 11.34] [--ibs-uf 0.05] [--ibs-mun 0.05]`
"""

from __future__ import annotations

import argparse
import sys
from typing import List

from src.arredondamento import to_decimal
from src.exportador_excel import exportar_para_xlsx
from src.motor_rtc import MotorCalculadoraRTC, ParametrosSimulacaoRTC
from src.repositorio_resultados import RepositorioResultadosDB, caminho_padrao_banco_resultados
from src.xml_nfe_parser import coletar_fontes_xml


def executar_cli(argv: List[str]) -> int:
    parser = argparse.ArgumentParser(
        description="Calculadora RTC (LC 214/2025) - Processador em lote de XMLs NF-e/NFC-e para SQLite e Excel."
    )
    parser.add_argument("--cli", action="store_true", help="Executa em modo linha de comando sem abrir janela.")
    parser.add_argument("entradas", nargs="*", help="Arquivos .xml, .zip ou pastas com XMLs.")
    parser.add_argument("--db", default=caminho_padrao_banco_resultados(), help="Caminho do banco SQLite de saída.")
    parser.add_argument("--xlsx", default="", help="Caminho opcional para exportar planilha .xlsx (Sim. RT).")
    parser.add_argument("--data", default="2027-01-01", help="Data do fato gerador simulada (ex: 2027-01-01).")
    parser.add_argument("--cbs", default="11.34", help="Alíquota nominal CBS 2027 em %% (padrão: 11.34).")
    parser.add_argument("--ibs-uf", default="0.05", help="Alíquota nominal IBS Estadual em %% (padrão: 0.05).")
    parser.add_argument("--ibs-mun", default="0.05", help="Alíquota nominal IBS Municipal em %% (padrão: 0.05).")
    parser.add_argument("--cclasstrib", default="000001", help="cClassTrib padrão quando ausente no XML.")

    args = parser.parse_args(argv)
    if not args.entradas:
        print("Informe ao menos um arquivo .xml/.zip ou pasta.", file=sys.stderr)
        return 1

    params = ParametrosSimulacaoRTC(
        data_fato_gerador=args.data,
        aliquota_cbs_nominal=to_decimal(args.cbs) or ParametrosSimulacaoRTC.aliquota_cbs_nominal,
        aliquota_ibs_uf_nominal=to_decimal(args.ibs_uf) or ParametrosSimulacaoRTC.aliquota_ibs_uf_nominal,
        aliquota_ibs_mun_nominal=to_decimal(args.ibs_mun) or ParametrosSimulacaoRTC.aliquota_ibs_mun_nominal,
        cclasstrib_padrao=args.cclasstrib.zfill(6),
        cst_padrao=args.cclasstrib.zfill(6)[:3],
    )

    itens_xml, erros = coletar_fontes_xml(args.entradas)
    for err in erros:
        print(f"[AVISO] {err}", file=sys.stderr)

    motor = MotorCalculadoraRTC()
    repo = RepositorioResultadosDB(args.db)
    try:
        pares = [(it, motor.processar_item(it, params)) for it in itens_xml]
        novos, atual = repo.salvar_lote(pares)
        repo.salvar_parametros(params)
        print(f"Processados {len(pares)} itens ({novos} novos, {atual} atualizados) -> {args.db}")
        if args.xlsx:
            exportar_para_xlsx(args.xlsx, repo.listar_itens(), repo.listar_resumo_por_nfe())
            print(f"Planilha Excel gerada -> {args.xlsx}")
    finally:
        repo.fechar()
        motor.fechar()
    return 0


def main() -> None:
    import os
    if sys.stdout is None:
        sys.stdout = open(os.devnull, "w", encoding="utf-8")
    if sys.stderr is None:
        sys.stderr = open(os.devnull, "w", encoding="utf-8")
    if "--cli" in sys.argv:
        sys.exit(executar_cli(sys.argv[1:]))
    from src.interface_gui import iniciar_aplicacao

    iniciar_aplicacao()


if __name__ == "__main__":
    main()
