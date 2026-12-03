# -*- coding: utf-8 -*-
"""
Exportador profissional para Excel (`.xlsx`) e CSV.
Gera um arquivo `.xlsx` com 3 abas completas:
1. `Sim. RT`: Layout fiel ao arquivo de exemplo padrão `Sim. RT` (com os 3 blocos:
   REGIME ATUAL, REGIME 2027 - REFORMA TRIBUTÁRIA e REGIME 2027 - REFORMA TRIBUTÁRIA - PREÇO LÍQUIDO,
   fórmulas vivas do Excel, formatação contábil R$ e percentual, e linha de totais).
2. `Banco de Dados Consolidado`: Tabela plana completa enriquecida com todos os dados da NF-e,
   emitente, destinatário, NCM, cClassTrib oficial, memória de cálculo RTC e indicadores.
3. `Resumo por NF-e`: Visão executiva consolidada por Nota Fiscal.
"""

from __future__ import annotations

import csv
from typing import Dict, List

import openpyxl
from openpyxl.styles import Alignment, Border, Font, PatternFill, Side
from openpyxl.utils import get_column_letter

FMT_MOEDA = '_-"R$"\\ * #,##0.00_-;\\-"R$"\\ * #,##0.00_-;_-"R$"\\ * "-"??_-;_-@_-'
FMT_PCT = "0.00%"
FMT_PCT_4 = "0.0000%"
FMT_QTD = "#,##0.00"


def exportar_para_xlsx(
    caminho_saida: str,
    itens: List[Dict[str, object]],
    resumos_nfe: List[Dict[str, object]],
) -> None:
    wb = openpyxl.Workbook()

    # Estilos reutilizáveis
    borda_fina = Border(
        left=Side(style="thin", color="D0D7DE"),
        right=Side(style="thin", color="D0D7DE"),
        top=Side(style="thin", color="D0D7DE"),
        bottom=Side(style="thin", color="D0D7DE"),
    )
    borda_total = Border(
        top=Side(style="medium", color="1F2937"),
        bottom=Side(style="double", color="1F2937"),
        left=Side(style="thin", color="D0D7DE"),
        right=Side(style="thin", color="D0D7DE"),
    )

    fill_bloco_atual = PatternFill("solid", fgColor="1E3A5F")
    fill_bloco_2027 = PatternFill("solid", fgColor="0F5132")
    fill_bloco_2027_liq = PatternFill("solid", fgColor="3B2F63")

    fill_sub_atual = PatternFill("solid", fgColor="D9E6F2")
    fill_sub_2027 = PatternFill("solid", fgColor="D1E7DD")
    fill_sub_2027_liq = PatternFill("solid", fgColor="E2D9F3")
    fill_zebra = PatternFill("solid", fgColor="F8FAFC")
    fill_total = PatternFill("solid", fgColor="EEF2F6")

    font_titulo_bloco = Font(name="Segoe UI", size=11, bold=True, color="FFFFFF")
    font_header = Font(name="Segoe UI", size=10, bold=True, color="111827")
    font_dados = Font(name="Segoe UI", size=10, bold=False, color="111827")
    font_total = Font(name="Segoe UI", size=10, bold=True, color="111827")

    align_centro = Alignment(horizontal="center", vertical="center", wrap_text=True)
    align_esq = Alignment(horizontal="left", vertical="center")
    align_dir = Alignment(horizontal="right", vertical="center")

    # =========================================================================
    # ABA 1: "Sim. RT" (Idêntica ao layout da planilha de exemplo do usuário)
    # =========================================================================
    ws_sim = wb.active
    ws_sim.title = "Sim. RT"
    ws_sim.views.sheetView[0].showGridLines = True

    ws_sim.merge_cells("A1:O1")
    ws_sim["A1"] = "REGIME ATUAL"
    ws_sim.merge_cells("Q1:AB1")
    ws_sim["Q1"] = "REGIME 2027 - REFORMA TRIBUTÁRIA"
    ws_sim.merge_cells("AD1:AN1")
    ws_sim["AD1"] = "REGIME 2027 - REFORMA TRIBUTÁRIA - PREÇO LÍQUIDO"

    for col_idx in range(1, 16):
        c = ws_sim.cell(1, col_idx)
        c.fill = fill_bloco_atual
        c.font = font_titulo_bloco
        c.alignment = align_centro
    for col_idx in range(17, 29):
        c = ws_sim.cell(1, col_idx)
        c.fill = fill_bloco_2027
        c.font = font_titulo_bloco
        c.alignment = align_centro
    for col_idx in range(30, 41):
        c = ws_sim.cell(1, col_idx)
        c.fill = fill_bloco_2027_liq
        c.font = font_titulo_bloco
        c.alignment = align_centro

    headers_sim = {
        1: "Item",
        2: "NCM",
        3: "CST",
        4: "Preço Líquido",
        5: "Qtde",
        6: "Preço Bruto",
        7: "Aliq. ICMS",
        8: "VL ICMS",
        9: "Aliq. IPI",
        10: "VL IPI",
        11: "Aliq. PIS",
        12: "VL Pis",
        13: "Aliq. Cofins",
        14: "Vl Cofins",
        15: "Preço Total",
        # 16 (P): separador em branco
        17: "Preço Líquido",
        18: "Preço com ICMS",
        19: "Qtde",
        20: "Aliq. ICMS",
        21: "VL ICMS",
        22: "Aliq. IPI",
        23: "VL IPI",
        24: "Aliq.CBS",
        25: "CSB",
        26: "Aliq.IBS",
        27: "IBS",
        28: "Preço Total",
        # 29 (AC): separador em branco
        30: "Preço Líquido",
        31: "Qtde",
        32: "Aliq. ICMS",
        33: "VL ICMS",
        34: "Aliq. IPI",
        35: "VL IPI",
        36: "Aliq.CBS",
        37: "CSB",
        38: "Aliq.IBS",
        39: "IBS",
        40: "Preço Total",
    }

    for col_idx, titulo in headers_sim.items():
        c = ws_sim.cell(2, col_idx, titulo)
        c.font = font_header
        c.alignment = align_centro
        c.border = borda_fina
        if col_idx <= 15:
            c.fill = fill_sub_atual
        elif 17 <= col_idx <= 28:
            c.fill = fill_sub_2027
        else:
            c.fill = fill_sub_2027_liq

    ws_sim.row_dimensions[1].height = 26
    ws_sim.row_dimensions[2].height = 24

    cols_moeda_sim = {4, 6, 8, 10, 12, 14, 15, 17, 18, 21, 23, 25, 27, 28, 30, 33, 35, 37, 39, 40}
    cols_pct_sim = {7, 9, 11, 13, 20, 22, 24, 26, 32, 34, 36, 38}

    for i, it in enumerate(itens):
        r = i + 3
        # Bloco 1: Regime Atual (valores extraídos do XML + Base Oficial RTC em D)
        ws_sim.cell(r, 1, it["item_codigo_sim"])
        ws_sim.cell(r, 2, int(it["ncm"]) if str(it["ncm"]).isdigit() else it["ncm"])
        ws_sim.cell(r, 3, int(it["cst_icms_sim"]) if str(it["cst_icms_sim"]).isdigit() else it["cst_icms_sim"])
        ws_sim.cell(r, 4, round(float(it["atual_preco_liquido"]), 2))
        ws_sim.cell(r, 5, float(it["atual_qtde"]))
        ws_sim.cell(r, 6, round(float(it["atual_preco_bruto"]), 2))
        ws_sim.cell(r, 7, float(it["atual_aliq_icms"]))
        ws_sim.cell(r, 8, round(float(it["atual_vl_icms"]), 2))
        ws_sim.cell(r, 9, float(it["atual_aliq_ipi"]))
        ws_sim.cell(r, 10, round(float(it["atual_vl_ipi"]), 2))
        ws_sim.cell(r, 11, float(it["atual_aliq_pis"]))
        ws_sim.cell(r, 12, round(float(it["atual_vl_pis"]), 2))
        ws_sim.cell(r, 13, float(it["atual_aliq_cofins"]))
        ws_sim.cell(r, 14, round(float(it["atual_vl_cofins"]), 2))
        ws_sim.cell(r, 15, f"=ROUND((D{r}+J{r})*E{r}, 2)")

        # Bloco 2: Regime 2027 - Reforma Tributária (com ICMS e fórmulas dinâmicas + arredondamento oficial)
        ws_sim.cell(r, 17, f"=D{r}")
        ws_sim.cell(r, 18, f"=IF(T{r}<1, ROUND(Q{r}/(1-T{r}), 2), Q{r})")
        ws_sim.cell(r, 19, float(it["r27_qtde"]))
        ws_sim.cell(r, 20, float(it["r27_aliq_icms"]))
        ws_sim.cell(r, 21, f"=ROUND((R{r}+W{r}+Y{r}+AA{r})*T{r}, 2)")
        ws_sim.cell(r, 22, float(it["r27_aliq_ipi"]))
        ws_sim.cell(r, 23, f"=ROUND(Q{r}*V{r}, 2)")
        ws_sim.cell(r, 24, float(it["r27_aliq_cbs"]))
        ws_sim.cell(r, 25, round(float(it["r27_vl_cbs"]), 2))
        ws_sim.cell(r, 26, float(it["r27_aliq_ibs"]))
        ws_sim.cell(r, 27, round(float(it["r27_vl_ibs"]), 2))
        ws_sim.cell(r, 28, f"=ROUND((R{r}+W{r}+Y{r}+AA{r})*S{r}, 2)")

        # Bloco 3: Regime 2027 - Reforma Tributária - Preço Líquido
        ws_sim.cell(r, 30, f"=D{r}")
        ws_sim.cell(r, 31, float(it["r27_liq_qtde"]))
        ws_sim.cell(r, 32, float(it["r27_liq_aliq_icms"]))
        ws_sim.cell(r, 33, f"=ROUND((AD{r}+AI{r}+AK{r}+AM{r})*AF{r}, 2)")
        ws_sim.cell(r, 34, float(it["r27_liq_aliq_ipi"]))
        ws_sim.cell(r, 35, f"=ROUND(AD{r}*AH{r}, 2)")
        ws_sim.cell(r, 36, float(it["r27_liq_aliq_cbs"]))
        ws_sim.cell(r, 37, round(float(it["r27_liq_vl_cbs"]), 2))
        ws_sim.cell(r, 38, float(it["r27_liq_aliq_ibs"]))
        ws_sim.cell(r, 39, round(float(it["r27_liq_vl_ibs"]), 2))
        ws_sim.cell(r, 40, f"=ROUND(AD{r}+AI{r}+AK{r}+AM{r}, 2)")

        zebra = i % 2 == 1
        for col_idx in headers_sim:
            cell = ws_sim.cell(r, col_idx)
            cell.font = font_dados
            cell.border = borda_fina
            if zebra:
                cell.fill = fill_zebra
            if col_idx in cols_moeda_sim:
                cell.number_format = FMT_MOEDA
            elif col_idx in cols_pct_sim:
                cell.number_format = FMT_PCT
            elif col_idx in (1,):
                cell.alignment = align_esq
            else:
                cell.alignment = align_centro

    # Linha de Totais em Sim. RT
    if itens:
        r_fim = len(itens) + 2
        r_tot = r_fim + 1
        ws_sim.cell(r_tot, 1, "TOTAL GERAL")
        for col_idx in headers_sim:
            cell = ws_sim.cell(r_tot, col_idx)
            cell.font = font_total
            cell.fill = fill_total
            cell.border = borda_total
            if col_idx in cols_moeda_sim:
                col_letra = get_column_letter(col_idx)
                cell.value = f"=SUM({col_letra}3:{col_letra}{r_fim})"
                cell.number_format = FMT_MOEDA

    ws_sim.column_dimensions["P"].width = 3
    ws_sim.column_dimensions["AC"].width = 3
    for col_idx in headers_sim:
        col_letra = get_column_letter(col_idx)
        if col_idx == 1:
            ws_sim.column_dimensions[col_letra].width = 20
        elif col_idx in cols_moeda_sim:
            ws_sim.column_dimensions[col_letra].width = 16
        elif col_idx in cols_pct_sim:
            ws_sim.column_dimensions[col_letra].width = 12
        else:
            ws_sim.column_dimensions[col_letra].width = 12
    ws_sim.freeze_panes = "D3"

    # =========================================================================
    # ABA 2: "Banco de Dados Consolidado" (Tabela plana enriquecida NF-e + RTC)
    # =========================================================================
    ws_db = wb.create_sheet("Banco de Dados Consolidado")

    definicao_colunas_db = [
        ("Número NF", "numero_nf", "texto", 13),
        ("Série", "serie", "texto", 8),
        ("Data Emissão", "data_emissao", "texto", 13),
        ("Chave NF-e", "chave_nfe", "texto", 46),
        ("CNPJ/CPF Emitente", "emit_cnpj_cpf", "texto", 18),
        ("Emitente", "emit_nome", "texto", 30),
        ("UF Emit.", "emit_uf", "texto", 9),
        ("CNPJ/CPF Destinatário", "dest_cnpj_cpf", "texto", 18),
        ("Destinatário", "dest_nome", "texto", 34),
        ("UF Dest.", "dest_uf", "texto", 9),
        ("Município Dest.", "dest_municipio", "texto", 20),
        ("Nº Item", "n_item", "inteiro", 9),
        ("Cód. Produto (cProd)", "c_prod", "texto", 16),
        ("Item / Descrição (xProd)", "x_prod", "texto", 24),
        ("NCM", "ncm", "texto", 12),
        ("Descrição NCM (RFB)", "ncm_descricao_rfb", "texto", 28),
        ("CFOP", "cfop", "texto", 8),
        ("Unid.", "u_com", "texto", 8),
        ("Qtde XML", "q_com_xml", "qtd", 12),
        ("Vl. Unitário XML", "v_un_com_xml", "moeda", 16),
        ("CST ICMS", "cst_icms_sim", "texto", 10),
        ("CST IBS/CBS", "cst_rtc", "texto", 12),
        ("cClassTrib", "cclasstrib_rtc", "texto", 12),
        ("Descrição cClassTrib (RFB)", "cclasstrib_descricao", "texto", 34),
        ("Fundamentação Legal", "fundamentacao_legal", "texto", 22),
        ("Preço Bruto Atual", "atual_preco_bruto", "moeda", 16),
        ("Aliq. ICMS Atual", "atual_aliq_icms", "pct", 14),
        ("VL ICMS Atual", "atual_vl_icms", "moeda", 15),
        ("Aliq. IPI Atual", "atual_aliq_ipi", "pct", 13),
        ("VL IPI Atual", "atual_vl_ipi", "moeda", 14),
        ("Aliq. PIS Atual", "atual_aliq_pis", "pct", 13),
        ("VL PIS Atual", "atual_vl_pis", "moeda", 14),
        ("Aliq. COFINS Atual", "atual_aliq_cofins", "pct", 15),
        ("VL COFINS Atual", "atual_vl_cofins", "moeda", 15),
        ("Valor Total NF Item", "atual_valor_total_nf_item", "moeda", 17),
        ("Base Oficial RTC (Preço Líquido)", "atual_preco_liquido", "moeda", 20),
        ("Redução CBS (%)", "rtc_p_red_cbs_pct", "pct_cem", 14),
        ("Aliq. Efetiva CBS 2027", "r27_aliq_cbs", "pct_4", 16),
        ("VL CBS 2027", "r27_vl_cbs", "moeda", 15),
        ("Aliq. Efetiva IBS 2027", "r27_aliq_ibs", "pct_4", 16),
        ("VL IBS UF 2027", "rtc_v_ibs_uf", "moeda", 15),
        ("VL IBS Mun 2027", "rtc_v_ibs_mun", "moeda", 15),
        ("VL IBS Total 2027", "r27_vl_ibs", "moeda", 15),
        ("VL Imposto Seletivo 2027", "rtc_v_is", "moeda", 16),
        ("2027 Preço c/ ICMS", "r27_preco_com_icms", "moeda", 17),
        ("2027 VL ICMS", "r27_vl_icms", "moeda", 15),
        ("2027 Preço Total (c/ ICMS)", "r27_preco_total", "moeda", 19),
        ("2027 Preço Total (Líquido)", "r27_liq_preco_total", "moeda", 19),
        ("Diferença 2027 vs Atual (R$)", "variacao_r27_vs_bruto_rs", "moeda", 19),
        ("Diferença 2027 vs Atual (%)", "variacao_r27_vs_bruto_pct", "pct", 17),
        ("XML 2026 vBC Destacado", "xml_vbc_ibscbs_2026", "moeda", 17),
        ("XML 2026 vCBS Destacado", "xml_vcbs_2026", "moeda", 17),
        ("XML 2026 vIBS Destacado", "xml_vibs_2026", "moeda", 17),
        ("Status RTC", "estado_calculo_rtc", "texto", 18),
        ("Benefícios NCM Disponíveis (RFB)", "sugestoes_cclasstrib_ncm", "texto", 40),
        ("Avisos Validação RTC", "avisos_rtc", "texto", 35),
        ("Memória de Cálculo Oficial RTC", "memoria_calculo_rtc", "texto", 55),
        ("Inf. Adicional Produto", "inf_ad_prod", "texto", 42),
        ("Arquivo XML Origem", "arquivo_origem", "texto", 24),
    ]

    ws_db.row_dimensions[1].height = 26
    for c_idx, (titulo, _, _, larg) in enumerate(definicao_colunas_db, start=1):
        cell = ws_db.cell(1, c_idx, titulo)
        cell.font = font_titulo_bloco
        cell.fill = fill_bloco_atual
        cell.alignment = align_centro
        cell.border = borda_fina
        ws_db.column_dimensions[get_column_letter(c_idx)].width = larg

    for i, it in enumerate(itens):
        r = i + 2
        zebra = i % 2 == 1
        for c_idx, (_, campo, tipo, _) in enumerate(definicao_colunas_db, start=1):
            bruto = it.get(campo)
            if tipo == "pct_cem" and bruto is not None:
                valor_cel = float(bruto) / 100.0
            elif tipo in ("moeda", "pct", "pct_4", "qtd") and bruto is not None:
                valor_cel = float(bruto)
            else:
                valor_cel = bruto

            cell = ws_db.cell(r, c_idx, valor_cel)
            cell.font = font_dados
            cell.border = borda_fina
            if zebra:
                cell.fill = fill_zebra

            if tipo == "moeda":
                cell.number_format = FMT_MOEDA
            elif tipo in ("pct", "pct_cem"):
                cell.number_format = FMT_PCT
            elif tipo == "pct_4":
                cell.number_format = FMT_PCT_4
            elif tipo == "qtd":
                cell.number_format = FMT_QTD
            elif tipo == "inteiro":
                cell.alignment = align_centro
            else:
                cell.alignment = align_esq

    if itens:
        ultima_letra = get_column_letter(len(definicao_colunas_db))
        ws_db.auto_filter.ref = f"A1:{ultima_letra}{len(itens) + 1}"
    ws_db.freeze_panes = "D2"

    # =========================================================================
    # ABA 3: "Resumo por NF-e"
    # =========================================================================
    ws_nf = wb.create_sheet("Resumo por NF-e")
    cols_nf = [
        ("Número NF", "numero_nf", "texto", 14),
        ("Série", "serie", "texto", 8),
        ("Data Emissão", "data_emissao", "texto", 14),
        ("CNPJ Emitente", "emit_cnpj_cpf", "texto", 18),
        ("Emitente", "emit_nome", "texto", 32),
        ("UF Emit.", "emit_uf", "texto", 9),
        ("CNPJ Destinatário", "dest_cnpj_cpf", "texto", 18),
        ("Destinatário", "dest_nome", "texto", 34),
        ("UF Dest.", "dest_uf", "texto", 9),
        ("Qtd. Itens", "qtd_itens", "inteiro", 11),
        ("Total NF Atual", "total_atual_nf", "moeda", 17),
        ("Base Oficial RTC", "total_base_oficial_rtc", "moeda", 17),
        ("ICMS Atual", "total_icms_atual", "moeda", 16),
        ("PIS + COFINS Atual", "total_pis_cofins_atual", "moeda", 17),
        ("Total CBS 2027", "total_cbs_2027", "moeda", 16),
        ("Total IBS 2027", "total_ibs_2027", "moeda", 16),
        ("Total 2027 (c/ ICMS)", "total_2027_com_icms", "moeda", 19),
        ("Total 2027 (Preço Líquido)", "total_2027_preco_liquido", "moeda", 21),
        ("Diferença 2027 vs Atual (R$)", "diferenca_2027_vs_atual_rs", "moeda", 20),
        ("Chave NF-e", "chave_nfe", "texto", 46),
    ]

    ws_nf.row_dimensions[1].height = 26
    for c_idx, (titulo, _, _, larg) in enumerate(cols_nf, start=1):
        cell = ws_nf.cell(1, c_idx, titulo)
        cell.font = font_titulo_bloco
        cell.fill = fill_bloco_2027
        cell.alignment = align_centro
        cell.border = borda_fina
        ws_nf.column_dimensions[get_column_letter(c_idx)].width = larg

    for i, nf in enumerate(resumos_nfe):
        r = i + 2
        zebra = i % 2 == 1
        for c_idx, (_, campo, tipo, _) in enumerate(cols_nf, start=1):
            val = nf.get(campo)
            if tipo == "moeda" and val is not None:
                val = float(val)
            cell = ws_nf.cell(r, c_idx, val)
            cell.font = font_dados
            cell.border = borda_fina
            if zebra:
                cell.fill = fill_zebra
            if tipo == "moeda":
                cell.number_format = FMT_MOEDA
            elif tipo == "inteiro":
                cell.alignment = align_centro
            else:
                cell.alignment = align_esq

    if resumos_nfe:
        ws_nf.auto_filter.ref = f"A1:{get_column_letter(len(cols_nf))}{len(resumos_nfe) + 1}"
    ws_nf.freeze_panes = "C2"

    wb.save(caminho_saida)


def exportar_para_csv(caminho_saida: str, itens: List[Dict[str, object]]) -> None:
    """Exporta todos os campos consolidados em CSV UTF-8 com BOM (abre direto no Excel BR com `;`)."""
    if not itens:
        with open(caminho_saida, "w", encoding="utf-8-sig", newline="") as fh:
            fh.write("Sem registros\n")
        return

    colunas = [k for k in itens[0].keys() if k != "payload_xml_json"]
    with open(caminho_saida, "w", encoding="utf-8-sig", newline="") as fh:
        writer = csv.DictWriter(fh, fieldnames=colunas, delimiter=";", extrasaction="ignore")
        writer.writeheader()
        for it in itens:
            linha = {}
            for k in colunas:
                v = it.get(k)
                if isinstance(v, float):
                    linha[k] = f"{v:.4f}".replace(".", ",")
                else:
                    linha[k] = v
            writer.writerow(linha)
