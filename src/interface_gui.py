# -*- coding: utf-8 -*-
"""
Interface Gráfica Desktop (Tkinter/TTK com High-DPI nativo no Windows) para a
Calculadora RTC - Reforma Tributária & Recálculo de Preços (LC 214/2025).
"""

from __future__ import annotations

import ctypes
import os
import queue
import threading
import tkinter as tk
from decimal import Decimal
from tkinter import filedialog, messagebox, ttk
from typing import Dict, List, Optional, Tuple

from .arredondamento import ZERO, formatar_moeda_br, formatar_percentual_br, to_decimal
from .exportador_excel import exportar_para_csv, exportar_para_xlsx
from .motor_rtc import MotorCalculadoraRTC, ParametrosSimulacaoRTC
from .repositorio_resultados import RepositorioResultadosDB, caminho_padrao_banco_resultados
from .xml_nfe_parser import coletar_fontes_xml


def _ativar_dpi_windows() -> None:
    try:
        ctypes.windll.shcore.SetProcessDpiAwareness(1)
    except Exception:
        try:
            ctypes.windll.user32.SetProcessDPIAware()
        except Exception:
            pass


def _fmt_rs(val: object) -> str:
    return f"R$ {formatar_moeda_br(to_decimal(val, ZERO))}"


def _fmt_pct_frac(val: object) -> str:
    d = (to_decimal(val, ZERO) or ZERO) * Decimal("100")
    return f"{formatar_percentual_br(d)}%"


class AplicativoCalculadoraRTC(tk.Tk):
    def __init__(self) -> None:
        _ativar_dpi_windows()
        super().__init__()

        self.title("Calculadora RTC — Reforma Tributária & Recálculo de Preços (Receita Federal)")
        self.geometry("1420x840")
        self.minsize(1160, 700)
        self.configure(bg="#F1F5F9")

        self.fila_eventos: "queue.Queue[Tuple[str, object]]" = queue.Queue()
        self.motor = MotorCalculadoraRTC()
        self.repo = RepositorioResultadosDB(caminho_padrao_banco_resultados())
        self.params = self.repo.carregar_parametros()

        self._mapa_linhas_atuais: Dict[str, Dict[str, object]] = {}
        self._catalogo_cclasstrib: List[Dict[str, object]] = []
        self._ordem_reversa: Dict[str, bool] = {}

        self._configurar_estilos()
        self._construir_layout()
        self._carregar_valores_parametros_na_tela()
        self._carregar_catalogo_oficial()
        self.atualizar_dados_tela()

        self.protocol("WM_DELETE_WINDOW", self._ao_fechar)
        self.after(120, self._processar_fila_eventos)

    def _configurar_estilos(self) -> None:
        style = ttk.Style(self)
        temas = style.theme_names()
        if "vista" in temas:
            style.theme_use("vista")
        elif "clam" in temas:
            style.theme_use("clam")

        style.configure("Treeview", font=("Segoe UI", 9), rowheight=26)
        style.configure("Treeview.Heading", font=("Segoe UI", 9, "bold"))
        style.configure("TNotebook.Tab", font=("Segoe UI", 10, "bold"), padding=(14, 6))

    def _construir_layout(self) -> None:
        # 1. Cabeçalho Superior
        header = tk.Frame(self, bg="#0F2942", padx=18, pady=12)
        header.pack(fill="x")

        bloco_esq = tk.Frame(header, bg="#0F2942")
        bloco_esq.pack(side="left", fill="x", expand=True)

        tk.Label(
            bloco_esq,
            text="Calculadora RTC — Reforma Tributária & Simulador de Preços (LC 214/2025)",
            font=("Segoe UI", 14, "bold"),
            fg="#FFFFFF",
            bg="#0F2942",
            anchor="w",
        ).pack(anchor="w")

        versao_rfb = self.motor.obter_versao_base_oficial()
        tk.Label(
            bloco_esq,
            text=f"Métricas Oficiais: ReceitaFederal/calculadora-rtc-regime-regular • Base SQLite Embarcada: {versao_rfb}",
            font=("Segoe UI", 9),
            fg="#CBD5E1",
            bg="#0F2942",
            anchor="w",
        ).pack(anchor="w", pady=(2, 0))

        bloco_dir = tk.Frame(header, bg="#0F2942")
        bloco_dir.pack(side="right")

        self.lbl_caminho_db = tk.Label(
            bloco_dir,
            text=f"Banco SQLite: {os.path.basename(self.repo.caminho_db)}",
            font=("Segoe UI", 9, "bold"),
            fg="#93C5FD",
            bg="#0F2942",
        )
        self.lbl_caminho_db.pack(anchor="e")

        frame_btns_db = tk.Frame(bloco_dir, bg="#0F2942")
        frame_btns_db.pack(anchor="e", pady=(4, 0))

        tk.Button(
            frame_btns_db,
            text="Selecionar/Criar Outro Banco (.db)",
            command=self._acao_trocar_banco,
            font=("Segoe UI", 8, "bold"),
            bg="#1E40AF",
            fg="#FFFFFF",
            activebackground="#1D4ED8",
            activeforeground="#FFFFFF",
            relief="flat",
            padx=10,
            pady=4,
            cursor="hand2",
        ).pack(side="left", padx=(0, 6))

        tk.Button(
            frame_btns_db,
            text="Abrir Pasta do Banco",
            command=self._acao_abrir_pasta_banco,
            font=("Segoe UI", 8),
            bg="#334155",
            fg="#FFFFFF",
            activebackground="#475569",
            activeforeground="#FFFFFF",
            relief="flat",
            padx=10,
            pady=4,
            cursor="hand2",
        ).pack(side="left")

        # 2. Barra de Ações e Parâmetros 2027
        painel_topo = tk.Frame(self, bg="#FFFFFF", bd=1, relief="solid", padx=14, pady=10)
        painel_topo.pack(fill="x", padx=12, pady=(10, 6))

        # Linha 1: Botões principais de XML e Exportação
        linha_acoes = tk.Frame(painel_topo, bg="#FFFFFF")
        linha_acoes.pack(fill="x", pady=(0, 8))

        self.btn_importar_xml = tk.Button(
            linha_acoes,
            text="＋ Enviar Arquivos .XML / .ZIP",
            command=self._acao_enviar_arquivos_xml,
            font=("Segoe UI", 10, "bold"),
            bg="#15803D",
            fg="#FFFFFF",
            activebackground="#166534",
            activeforeground="#FFFFFF",
            relief="flat",
            padx=14,
            pady=6,
            cursor="hand2",
        )
        self.btn_importar_xml.pack(side="left", padx=(0, 8))

        self.btn_importar_pasta = tk.Button(
            linha_acoes,
            text="📁 Enviar Pasta com XMLs",
            command=self._acao_enviar_pasta_xml,
            font=("Segoe UI", 10, "bold"),
            bg="#0F766E",
            fg="#FFFFFF",
            activebackground="#115E59",
            activeforeground="#FFFFFF",
            relief="flat",
            padx=14,
            pady=6,
            cursor="hand2",
        )
        self.btn_importar_pasta.pack(side="left", padx=(0, 14))

        tk.Button(
            linha_acoes,
            text="📊 Exportar Excel (.XLSX - Layout Sim. RT + Base)",
            command=self._acao_exportar_xlsx,
            font=("Segoe UI", 10, "bold"),
            bg="#1D4ED8",
            fg="#FFFFFF",
            activebackground="#1E40AF",
            activeforeground="#FFFFFF",
            relief="flat",
            padx=14,
            pady=6,
            cursor="hand2",
        ).pack(side="left", padx=(0, 8))

        tk.Button(
            linha_acoes,
            text="📄 Exportar .CSV",
            command=self._acao_exportar_csv,
            font=("Segoe UI", 9, "bold"),
            bg="#475569",
            fg="#FFFFFF",
            activebackground="#334155",
            activeforeground="#FFFFFF",
            relief="flat",
            padx=12,
            pady=6,
            cursor="hand2",
        ).pack(side="left")

        # Presets rápidos à direita
        bloco_presets = tk.Frame(linha_acoes, bg="#FFFFFF")
        bloco_presets.pack(side="right")

        tk.Label(bloco_presets, text="Presets 2027:", font=("Segoe UI", 9, "bold"), bg="#FFFFFF", fg="#475569").pack(
            side="left", padx=(0, 6)
        )
        tk.Button(
            bloco_presets,
            text="Planilha Exemplo (CBS 11,34% | IBS 0,10%)",
            command=lambda: self._aplicar_preset("11.34", "0.05", "0.05"),
            font=("Segoe UI", 8, "bold"),
            bg="#E0F2FE",
            fg="#0369A1",
            relief="flat",
            padx=8,
            pady=4,
            cursor="hand2",
        ).pack(side="left", padx=(0, 6))
        tk.Button(
            bloco_presets,
            text="Referência RFB (CBS 8,80% | IBS 0,10%)",
            command=lambda: self._aplicar_preset("8.80", "0.05", "0.05"),
            font=("Segoe UI", 8, "bold"),
            bg="#DCFCE7",
            fg="#15803D",
            relief="flat",
            padx=8,
            pady=4,
            cursor="hand2",
        ).pack(side="left")

        # Separador fino
        ttk.Separator(painel_topo, orient="horizontal").pack(fill="x", pady=6)

        # Linha 2: Campos de Parâmetros Nominais 2027
        linha_params = tk.Frame(painel_topo, bg="#FFFFFF")
        linha_params.pack(fill="x")

        self.var_data_fg = tk.StringVar()
        self.var_aliq_cbs = tk.StringVar()
        self.var_aliq_ibs_uf = tk.StringVar()
        self.var_aliq_ibs_mun = tk.StringVar()
        self.var_cclasstrib = tk.StringVar()
        self.var_usar_xml_cclass = tk.BooleanVar(value=True)
        self.var_auto_beneficio_ncm = tk.BooleanVar(value=False)

        self._criar_campo_param(linha_params, "Data Simulação:", self.var_data_fg, 11)
        self._criar_campo_param(linha_params, "CBS Nominal (%):", self.var_aliq_cbs, 7)
        self._criar_campo_param(linha_params, "IBS UF (%):", self.var_aliq_ibs_uf, 6)
        self._criar_campo_param(linha_params, "IBS Mun (%):", self.var_aliq_ibs_mun, 6)
        self._criar_campo_param(linha_params, "cClassTrib Padrão:", self.var_cclasstrib, 8)

        tk.Checkbutton(
            linha_params,
            text="Priorizar cClassTrib do XML",
            variable=self.var_usar_xml_cclass,
            bg="#FFFFFF",
            font=("Segoe UI", 9),
        ).pack(side="left", padx=(8, 4))

        tk.Checkbutton(
            linha_params,
            text="Auto-aplicar redução NCM (LC 214)",
            variable=self.var_auto_beneficio_ncm,
            bg="#FFFFFF",
            font=("Segoe UI", 9),
        ).pack(side="left", padx=(4, 10))

        tk.Button(
            linha_params,
            text="↻ Salvar e Recalcular Banco",
            command=self._acao_recalcular_banco,
            font=("Segoe UI", 9, "bold"),
            bg="#7C3AED",
            fg="#FFFFFF",
            activebackground="#6D28D9",
            activeforeground="#FFFFFF",
            relief="flat",
            padx=12,
            pady=4,
            cursor="hand2",
        ).pack(side="right")

        # 3. Cards de Resumo (KPIs)
        frame_kpis = tk.Frame(self, bg="#F1F5F9")
        frame_kpis.pack(fill="x", padx=12, pady=(2, 6))
        for idx in range(6):
            frame_kpis.columnconfigure(idx, weight=1)

        self.lbl_kpi_qtd = self._criar_card_kpi(frame_kpis, 0, "NOTAS / ITENS NO BANCO", "0 NF-e • 0 Itens", "#0F172A")
        self.lbl_kpi_bruto = self._criar_card_kpi(frame_kpis, 1, "PREÇO TOTAL ATUAL (NF-e)", "R$ 0,00", "#1E3A8A")
        self.lbl_kpi_base_rtc = self._criar_card_kpi(frame_kpis, 2, "BASE OFICIAL RTC (LÍQUIDO)", "R$ 0,00", "#0369A1")
        self.lbl_kpi_cbs_ibs = self._criar_card_kpi(frame_kpis, 3, "TOTAL CBS + IBS (2027)", "R$ 0,00", "#6D28D9")
        self.lbl_kpi_r27_icms = self._criar_card_kpi(frame_kpis, 4, "REGIME 2027 (C/ ICMS)", "R$ 0,00", "#15803D")
        self.lbl_kpi_r27_liq = self._criar_card_kpi(frame_kpis, 5, "REGIME 2027 (PREÇO LÍQUIDO)", "R$ 0,00", "#4338CA")

        # 4. Abas Principais (Notebook)
        self.notebook = ttk.Notebook(self)
        self.notebook.pack(fill="both", expand=True, padx=12, pady=(2, 6))

        self._construir_aba_itens()
        self._construir_aba_resumo_nfe()
        self._construir_aba_catalogo_rfb()

        # 5. Rodapé de Status + Progresso
        rodape = tk.Frame(self, bg="#E2E8F0", padx=12, pady=5)
        rodape.pack(fill="x", side="bottom")

        self.var_status = tk.StringVar(value="Pronto. Envie arquivos .XML ou uma pasta para alimentar o banco de dados.")
        tk.Label(
            rodape,
            textvariable=self.var_status,
            font=("Segoe UI", 9),
            bg="#E2E8F0",
            fg="#1E293B",
            anchor="w",
        ).pack(side="left", fill="x", expand=True)

        self.progresso = ttk.Progressbar(rodape, orient="horizontal", length=220, mode="determinate")
        self.progresso.pack(side="right", padx=(10, 0))

    def _criar_campo_param(self, parent: tk.Widget, rotulo: str, variavel: tk.StringVar, largura: int) -> None:
        tk.Label(parent, text=rotulo, font=("Segoe UI", 9, "bold"), bg="#FFFFFF", fg="#334155").pack(
            side="left", padx=(0, 4)
        )
        ent = ttk.Entry(parent, textvariable=variavel, width=largura, font=("Segoe UI", 9))
        ent.pack(side="left", padx=(0, 10))

    def _criar_card_kpi(self, parent: tk.Frame, coluna: int, titulo: str, valor_ini: str, cor_valor: str) -> tk.Label:
        card = tk.Frame(parent, bg="#FFFFFF", bd=1, relief="solid", padx=10, pady=7)
        card.grid(row=0, column=coluna, sticky="nsew", padx=3)
        tk.Label(card, text=titulo, font=("Segoe UI", 8, "bold"), fg="#64748B", bg="#FFFFFF", anchor="w").pack(
            fill="x"
        )
        lbl_val = tk.Label(card, text=valor_ini, font=("Segoe UI", 12, "bold"), fg=cor_valor, bg="#FFFFFF", anchor="w")
        lbl_val.pack(fill="x", pady=(2, 0))
        return lbl_val

    def _construir_aba_itens(self) -> None:
        aba = tk.Frame(self.notebook, bg="#FFFFFF", padx=8, pady=8)
        self.notebook.add(aba, text="  📋 Sim. RT — Banco de Dados de Itens  ")

        barra_filtro = tk.Frame(aba, bg="#FFFFFF")
        barra_filtro.pack(fill="x", pady=(0, 6))

        tk.Label(barra_filtro, text="🔍 Buscar:", font=("Segoe UI", 9, "bold"), bg="#FFFFFF").pack(side="left")
        self.var_busca = tk.StringVar()
        self.var_busca.trace_add("write", lambda *_: self.atualizar_dados_tela())
        ent_busca = ttk.Entry(barra_filtro, textvariable=self.var_busca, width=52, font=("Segoe UI", 9))
        ent_busca.pack(side="left", padx=6)

        tk.Button(
            barra_filtro,
            text="Limpar Filtro",
            command=lambda: self.var_busca.set(""),
            font=("Segoe UI", 8),
            bg="#F1F5F9",
            relief="flat",
            padx=8,
            pady=3,
        ).pack(side="left", padx=(0, 12))

        tk.Button(
            barra_filtro,
            text="🗑 Limpar Todo o Banco",
            command=self._acao_limpar_banco,
            font=("Segoe UI", 8, "bold"),
            bg="#FEE2E2",
            fg="#B91C1C",
            relief="flat",
            padx=10,
            pady=4,
            cursor="hand2",
        ).pack(side="right")

        tk.Button(
            barra_filtro,
            text="Excluir Selecionados",
            command=self._acao_excluir_selecionados,
            font=("Segoe UI", 8, "bold"),
            bg="#FEF3C7",
            fg="#92400E",
            relief="flat",
            padx=10,
            pady=4,
            cursor="hand2",
        ).pack(side="right", padx=(0, 8))

        # Tabela principal de itens (Colunas da NF-e + 3 blocos do Sim. RT)
        frame_tree = tk.Frame(aba, bg="#FFFFFF")
        frame_tree.pack(fill="both", expand=True)

        colunas = (
            "numero_nf",
            "data_emissao",
            "emit_nome",
            "dest_nome",
            "n_item",
            "item_codigo_sim",
            "ncm",
            "cst_icms_sim",
            "cclasstrib_rtc",
            "atual_preco_bruto",
            "atual_preco_liquido",
            "atual_aliq_icms",
            "atual_vl_icms",
            "atual_vl_pis",
            "atual_vl_cofins",
            "r27_preco_com_icms",
            "r27_aliq_cbs",
            "r27_vl_cbs",
            "r27_aliq_ibs",
            "r27_vl_ibs",
            "r27_vl_icms",
            "r27_preco_total",
            "r27_liq_preco_total",
            "variacao_r27_vs_bruto_rs",
        )

        self.tree_itens = ttk.Treeview(frame_tree, columns=colunas, show="headings", selectmode="extended")

        config_cols = [
            ("numero_nf", "Nº NF", 75, "center"),
            ("data_emissao", "Emissão", 85, "center"),
            ("emit_nome", "Emitente", 155, "w"),
            ("dest_nome", "Destinatário", 165, "w"),
            ("n_item", "Item", 45, "center"),
            ("item_codigo_sim", "Código / Produto", 130, "w"),
            ("ncm", "NCM", 80, "center"),
            ("cst_icms_sim", "CST", 55, "center"),
            ("cclasstrib_rtc", "cClassTrib", 80, "center"),
            ("atual_preco_bruto", "Preço Bruto Atual", 118, "e"),
            ("atual_preco_liquido", "Base Oficial RTC", 118, "e"),
            ("atual_aliq_icms", "ICMS %", 68, "e"),
            ("atual_vl_icms", "VL ICMS Atual", 105, "e"),
            ("atual_vl_pis", "VL PIS", 90, "e"),
            ("atual_vl_cofins", "VL COFINS", 95, "e"),
            ("r27_preco_com_icms", "2027 Preço c/ ICMS", 125, "e"),
            ("r27_aliq_cbs", "Aliq.CBS", 75, "e"),
            ("r27_vl_cbs", "CBS 2027", 105, "e"),
            ("r27_aliq_ibs", "Aliq.IBS", 72, "e"),
            ("r27_vl_ibs", "IBS 2027", 95, "e"),
            ("r27_vl_icms", "2027 VL ICMS", 108, "e"),
            ("r27_preco_total", "2027 Total (c/ ICMS)", 132, "e"),
            ("r27_liq_preco_total", "2027 Total (Líquido)", 132, "e"),
            ("variacao_r27_vs_bruto_rs", "Dif. 2027 x Atual", 118, "e"),
        ]

        for col_id, titulo, larg, anc in config_cols:
            self.tree_itens.heading(
                col_id,
                text=titulo,
                command=lambda c=col_id: self._ordenar_treeview(self.tree_itens, c),
            )
            self.tree_itens.column(col_id, width=larg, minwidth=45, anchor=anc, stretch=False)

        self.tree_itens.tag_configure("par", background="#FFFFFF")
        self.tree_itens.tag_configure("impar", background="#F8FAFC")
        self.tree_itens.tag_configure("alerta", background="#FEF2F2")

        vsb = ttk.Scrollbar(frame_tree, orient="vertical", command=self.tree_itens.yview)
        hsb = ttk.Scrollbar(frame_tree, orient="horizontal", command=self.tree_itens.xview)
        self.tree_itens.configure(yscrollcommand=vsb.set, xscrollcommand=hsb.set)

        self.tree_itens.grid(row=0, column=0, sticky="nsew")
        vsb.grid(row=0, column=1, sticky="ns")
        hsb.grid(row=1, column=0, sticky="ew")
        frame_tree.rowconfigure(0, weight=1)
        frame_tree.columnconfigure(0, weight=1)

        self.tree_itens.bind("<<TreeviewSelect>>", self._ao_selecionar_item)

        # Painel inferior de Memória de Cálculo e Diagnóstico Oficial RTC
        quadro_det = tk.LabelFrame(
            aba,
            text=" Memória de Cálculo Oficial RTC & Diagnóstico do Item Selecionado ",
            font=("Segoe UI", 9, "bold"),
            bg="#F8FAFC",
            fg="#0F2942",
            padx=8,
            pady=6,
        )
        quadro_det.pack(fill="x", pady=(8, 0))

        self.txt_detalhe_item = tk.Text(
            quadro_det,
            height=4,
            font=("Segoe UI", 9),
            bg="#F8FAFC",
            fg="#1E293B",
            relief="flat",
            wrap="word",
            state="disabled",
        )
        self.txt_detalhe_item.pack(fill="x")

    def _construir_aba_resumo_nfe(self) -> None:
        aba = tk.Frame(self.notebook, bg="#FFFFFF", padx=8, pady=8)
        self.notebook.add(aba, text="  🧾 Resumo Consolidado por NF-e  ")

        colunas_nf = (
            "numero_nf",
            "serie",
            "data_emissao",
            "emit_nome",
            "dest_nome",
            "dest_uf",
            "qtd_itens",
            "total_atual_nf",
            "total_base_oficial_rtc",
            "total_icms_atual",
            "total_pis_cofins_atual",
            "total_cbs_2027",
            "total_ibs_2027",
            "total_2027_com_icms",
            "total_2027_preco_liquido",
            "diferenca_2027_vs_atual_rs",
            "chave_nfe",
        )
        self.tree_nfe = ttk.Treeview(aba, columns=colunas_nf, show="headings")
        cfg_nf = [
            ("numero_nf", "Nº NF", 85, "center"),
            ("serie", "Série", 55, "center"),
            ("data_emissao", "Emissão", 90, "center"),
            ("emit_nome", "Emitente", 185, "w"),
            ("dest_nome", "Destinatário", 200, "w"),
            ("dest_uf", "UF", 48, "center"),
            ("qtd_itens", "Itens", 55, "center"),
            ("total_atual_nf", "Total NF Atual", 120, "e"),
            ("total_base_oficial_rtc", "Base Oficial RTC", 120, "e"),
            ("total_icms_atual", "ICMS Atual", 110, "e"),
            ("total_pis_cofins_atual", "PIS+COFINS Atual", 120, "e"),
            ("total_cbs_2027", "Total CBS 2027", 115, "e"),
            ("total_ibs_2027", "Total IBS 2027", 110, "e"),
            ("total_2027_com_icms", "Total 2027 (c/ ICMS)", 135, "e"),
            ("total_2027_preco_liquido", "Total 2027 (Líquido)", 135, "e"),
            ("diferenca_2027_vs_atual_rs", "Diferença R$", 115, "e"),
            ("chave_nfe", "Chave de Acesso NF-e", 310, "w"),
        ]
        for col_id, titulo, larg, anc in cfg_nf:
            self.tree_nfe.heading(col_id, text=titulo, command=lambda c=col_id: self._ordenar_treeview(self.tree_nfe, c))
            self.tree_nfe.column(col_id, width=larg, minwidth=45, anchor=anc, stretch=False)

        vsb = ttk.Scrollbar(aba, orient="vertical", command=self.tree_nfe.yview)
        hsb = ttk.Scrollbar(aba, orient="horizontal", command=self.tree_nfe.xview)
        self.tree_nfe.configure(yscrollcommand=vsb.set, xscrollcommand=hsb.set)
        self.tree_nfe.grid(row=0, column=0, sticky="nsew")
        vsb.grid(row=0, column=1, sticky="ns")
        hsb.grid(row=1, column=0, sticky="ew")
        aba.rowconfigure(0, weight=1)
        aba.columnconfigure(0, weight=1)

    def _construir_aba_catalogo_rfb(self) -> None:
        aba = tk.Frame(self.notebook, bg="#FFFFFF", padx=8, pady=8)
        self.notebook.add(aba, text="  🏛 Catálogo Oficial cClassTrib (Receita Federal)  ")

        topo_cat = tk.Frame(aba, bg="#FFFFFF")
        topo_cat.pack(fill="x", pady=(0, 6))

        tk.Label(topo_cat, text="🔍 Filtrar cClassTrib / Descrição:", font=("Segoe UI", 9, "bold"), bg="#FFFFFF").pack(
            side="left"
        )
        self.var_busca_cat = tk.StringVar()
        self.var_busca_cat.trace_add("write", lambda *_: self._filtrar_catalogo_oficial())
        ttk.Entry(topo_cat, textvariable=self.var_busca_cat, width=45, font=("Segoe UI", 9)).pack(side="left", padx=6)

        tk.Label(
            topo_cat,
            text="💡 Dica: Dê duplo-clique em uma linha para usá-la como 'cClassTrib Padrão' nos parâmetros acima.",
            font=("Segoe UI", 9),
            fg="#0369A1",
            bg="#FFFFFF",
        ).pack(side="right")

        frame_t = tk.Frame(aba, bg="#FFFFFF")
        frame_t.pack(fill="both", expand=True)

        cols_cat = ("cclasstrib", "cst", "red_cbs", "red_ibs", "tipo_aliquota", "tratamento", "descricao")
        self.tree_cat = ttk.Treeview(frame_t, columns=cols_cat, show="headings")
        cfg_cat = [
            ("cclasstrib", "cClassTrib", 90, "center"),
            ("cst", "CST", 65, "center"),
            ("red_cbs", "Redução CBS", 100, "e"),
            ("red_ibs", "Redução IBS", 100, "e"),
            ("tipo_aliquota", "Tipo de Alíquota", 180, "w"),
            ("tratamento", "Tratamento Tributário Oficial", 250, "w"),
            ("descricao", "Descrição Oficial (LC 214/2025)", 560, "w"),
        ]
        for col_id, titulo, larg, anc in cfg_cat:
            self.tree_cat.heading(col_id, text=titulo)
            self.tree_cat.column(col_id, width=larg, anchor=anc, stretch=(col_id == "descricao"))

        vsb = ttk.Scrollbar(frame_t, orient="vertical", command=self.tree_cat.yview)
        self.tree_cat.configure(yscrollcommand=vsb.set)
        self.tree_cat.pack(side="left", fill="both", expand=True)
        vsb.pack(side="right", fill="y")

        self.tree_cat.bind("<Double-1>", self._ao_duplo_clique_catalogo)

    def _carregar_valores_parametros_na_tela(self) -> None:
        self.var_data_fg.set(self.params.data_fato_gerador)
        self.var_aliq_cbs.set(formatar_percentual_br(self.params.aliquota_cbs_nominal))
        self.var_aliq_ibs_uf.set(formatar_percentual_br(self.params.aliquota_ibs_uf_nominal))
        self.var_aliq_ibs_mun.set(formatar_percentual_br(self.params.aliquota_ibs_mun_nominal))
        self.var_cclasstrib.set(self.params.cclasstrib_padrao)
        self.var_usar_xml_cclass.set(self.params.usar_cclasstrib_do_xml)
        self.var_auto_beneficio_ncm.set(self.params.aplicar_beneficio_ncm_automatico)

    def _ler_parametros_da_tela(self) -> Optional[ParametrosSimulacaoRTC]:
        try:
            cbs = to_decimal(self.var_aliq_cbs.get(), None)
            ibs_uf = to_decimal(self.var_aliq_ibs_uf.get(), None)
            ibs_mun = to_decimal(self.var_aliq_ibs_mun.get(), None)
            if cbs is None or ibs_uf is None or ibs_mun is None or cbs < ZERO or ibs_uf < ZERO or ibs_mun < ZERO:
                raise ValueError("Informe alíquotas válidas e não negativas.")
            data_fg = self.var_data_fg.get().strip() or "2027-01-01"
            cclass = "".join(ch for ch in self.var_cclasstrib.get().strip() if ch.isdigit()).zfill(6) or "000001"
            return ParametrosSimulacaoRTC(
                data_fato_gerador=data_fg,
                aliquota_cbs_nominal=cbs,
                aliquota_ibs_uf_nominal=ibs_uf,
                aliquota_ibs_mun_nominal=ibs_mun,
                cst_padrao=cclass[:3],
                cclasstrib_padrao=cclass,
                usar_cclasstrib_do_xml=bool(self.var_usar_xml_cclass.get()),
                aplicar_beneficio_ncm_automatico=bool(self.var_auto_beneficio_ncm.get()),
            )
        except Exception as exc:
            messagebox.showerror("Parâmetros Inválidos", f"Verifique os parâmetros de simulação:\n{exc}")
            return None

    def _aplicar_preset(self, cbs: str, ibs_uf: str, ibs_mun: str) -> None:
        self.var_aliq_cbs.set(cbs.replace(".", ","))
        self.var_aliq_ibs_uf.set(ibs_uf.replace(".", ","))
        self.var_aliq_ibs_mun.set(ibs_mun.replace(".", ","))
        self._acao_recalcular_banco()

    def _carregar_catalogo_oficial(self) -> None:
        self._catalogo_cclasstrib = self.motor.listar_classificacoes_cbs_ibs("2027-01-01")
        self._filtrar_catalogo_oficial()

    def _filtrar_catalogo_oficial(self) -> None:
        termo = (self.var_busca_cat.get() or "").strip().lower()
        self.tree_cat.delete(*self.tree_cat.get_children())
        for row in self._catalogo_cclasstrib:
            texto_busca = f"{row['cclasstrib']} {row['cst']} {row['tratamento']} {row['descricao']}".lower()
            if termo and termo not in texto_busca:
                continue
            self.tree_cat.insert(
                "",
                "end",
                values=(
                    row["cclasstrib"],
                    row["cst"],
                    f"{formatar_percentual_br(to_decimal(row['red_cbs']))}%",
                    f"{formatar_percentual_br(to_decimal(row['red_ibs']))}%",
                    row["tipo_aliquota"],
                    row["tratamento"],
                    row["descricao"],
                ),
            )

    def _ao_duplo_clique_catalogo(self, _event: object) -> None:
        sel = self.tree_cat.selection()
        if not sel:
            return
        vals = self.tree_cat.item(sel[0], "values")
        if vals:
            self.var_cclasstrib.set(str(vals[0]))
            self.var_usar_xml_cclass.set(False)
            messagebox.showinfo(
                "cClassTrib Selecionado",
                f"Classificação '{vals[0]} - {vals[6][:70]}' definida como padrão.\n"
                "Desmarcamos 'Priorizar cClassTrib do XML' para aplicá-la nas simulações. "
                "Clique em 'Salvar e Recalcular Banco' para recalcular os itens atuais.",
            )

    def atualizar_dados_tela(self) -> None:
        termo = self.var_busca.get() if hasattr(self, "var_busca") else ""
        itens = self.repo.listar_itens(termo)
        resumos = self.repo.listar_resumo_por_nfe()
        totais = self.repo.obter_totais_gerais()

        # KPIs
        qtd_notas = int(totais.get("total_notas", 0) or 0)
        qtd_itens = int(totais.get("total_itens", 0) or 0)
        self.lbl_kpi_qtd.config(text=f"{qtd_notas} NF-e • {qtd_itens} Itens")
        self.lbl_kpi_bruto.config(text=_fmt_rs(totais.get("soma_bruto_atual", 0)))
        self.lbl_kpi_base_rtc.config(text=_fmt_rs(totais.get("soma_base_rtc", 0)))
        soma_cbs_ibs = float(totais.get("soma_cbs_2027", 0) or 0) + float(totais.get("soma_ibs_2027", 0) or 0)
        self.lbl_kpi_cbs_ibs.config(text=_fmt_rs(soma_cbs_ibs))
        self.lbl_kpi_r27_icms.config(text=_fmt_rs(totais.get("soma_total_2027_icms", 0)))
        self.lbl_kpi_r27_liq.config(text=_fmt_rs(totais.get("soma_total_2027_liq", 0)))

        # Tabela de Itens
        self.tree_itens.delete(*self.tree_itens.get_children())
        self._mapa_linhas_atuais.clear()

        for idx, it in enumerate(itens):
            iid = str(it["chave_unica_item"])
            self._mapa_linhas_atuais[iid] = it
            tag = "alerta" if it.get("estado_calculo_rtc") == "ALERTA_VINCULO_NCM" else ("impar" if idx % 2 else "par")
            self.tree_itens.insert(
                "",
                "end",
                iid=iid,
                tags=(tag,),
                values=(
                    it["numero_nf"],
                    it["data_emissao"],
                    it["emit_nome"],
                    it["dest_nome"],
                    it["n_item"],
                    it["item_codigo_sim"],
                    it["ncm"],
                    it["cst_icms_sim"],
                    it["cclasstrib_rtc"],
                    _fmt_rs(it["atual_preco_bruto"]),
                    _fmt_rs(it["atual_preco_liquido"]),
                    _fmt_pct_frac(it["atual_aliq_icms"]),
                    _fmt_rs(it["atual_vl_icms"]),
                    _fmt_rs(it["atual_vl_pis"]),
                    _fmt_rs(it["atual_vl_cofins"]),
                    _fmt_rs(it["r27_preco_com_icms"]),
                    _fmt_pct_frac(it["r27_aliq_cbs"]),
                    _fmt_rs(it["r27_vl_cbs"]),
                    _fmt_pct_frac(it["r27_aliq_ibs"]),
                    _fmt_rs(it["r27_vl_ibs"]),
                    _fmt_rs(it["r27_vl_icms"]),
                    _fmt_rs(it["r27_preco_total"]),
                    _fmt_rs(it["r27_liq_preco_total"]),
                    _fmt_rs(it["variacao_r27_vs_bruto_rs"]),
                ),
            )

        # Tabela Resumo NF-e
        self.tree_nfe.delete(*self.tree_nfe.get_children())
        for nf in resumos:
            self.tree_nfe.insert(
                "",
                "end",
                values=(
                    nf["numero_nf"],
                    nf["serie"],
                    nf["data_emissao"],
                    nf["emit_nome"],
                    nf["dest_nome"],
                    nf["dest_uf"],
                    nf["qtd_itens"],
                    _fmt_rs(nf["total_atual_nf"]),
                    _fmt_rs(nf["total_base_oficial_rtc"]),
                    _fmt_rs(nf["total_icms_atual"]),
                    _fmt_rs(nf["total_pis_cofins_atual"]),
                    _fmt_rs(nf["total_cbs_2027"]),
                    _fmt_rs(nf["total_ibs_2027"]),
                    _fmt_rs(nf["total_2027_com_icms"]),
                    _fmt_rs(nf["total_2027_preco_liquido"]),
                    _fmt_rs(nf["diferenca_2027_vs_atual_rs"]),
                    nf["chave_nfe"],
                ),
            )

    def _ao_selecionar_item(self, _event: object) -> None:
        sel = self.tree_itens.selection()
        if not sel:
            return
        it = self._mapa_linhas_atuais.get(sel[0])
        if not it:
            return

        linhas = [
            f"NF-e {it['numero_nf']} (Série {it['serie']}) • Chave: {it['chave_nfe']} • Produto XML: cProd={it['c_prod']} | xProd={it['x_prod']} | Qtde XML={it['q_com_xml']} {it['u_com']} x {_fmt_rs(it['v_un_com_xml'])}",
            f"NCM {it['ncm']} ({it['ncm_descricao_rfb']}) • Enquadramento RTC: CST {it['cst_rtc']} / cClassTrib {it['cclasstrib_rtc']} — {it['cclasstrib_descricao']} [{it['fundamentacao_legal']}]",
            f"Memória Oficial RTC: {it['memoria_calculo_rtc']}",
        ]
        if it.get("xml_vbc_ibscbs_2026"):
            linhas.append(
                f"Destaque RTC 2026 já presente no XML: vBC = {_fmt_rs(it['xml_vbc_ibscbs_2026'])} | vCBS = {_fmt_rs(it['xml_vcbs_2026'])} | vIBS = {_fmt_rs(it['xml_vibs_2026'])}"
            )
        if it.get("sugestoes_cclasstrib_ncm"):
            linhas.append(f"Enquadramentos especiais disponíveis para esta NCM na LC 214/2025: {it['sugestoes_cclasstrib_ncm']}")
        if it.get("avisos_rtc"):
            linhas.append(f"Avisos: {it['avisos_rtc']}")

        self.txt_detalhe_item.configure(state="normal")
        self.txt_detalhe_item.delete("1.0", "end")
        self.txt_detalhe_item.insert("1.0", "\n".join(linhas))
        self.txt_detalhe_item.configure(state="disabled")

    def _ordenar_treeview(self, tree: ttk.Treeview, col: str) -> None:
        reverso = self._ordem_reversa.get(col, False)
        dados = []
        for k in tree.get_children(""):
            val_txt = str(tree.set(k, col))
            limpo = val_txt.replace("R$", "").replace("%", "").replace(".", "").replace(",", ".").strip()
            try:
                chave_ord: object = float(limpo)
            except ValueError:
                chave_ord = val_txt.lower()
            dados.append((chave_ord, k))

        dados.sort(key=lambda t: t[0], reverse=reverso)
        for indice, (_, k) in enumerate(dados):
            tree.move(k, "", indice)
        self._ordem_reversa[col] = not reverso

    # =========================================================================
    # AÇÕES ASSÍNCRONAS E COMANDOS DO USUÁRIO
    # =========================================================================
    def _acao_enviar_arquivos_xml(self) -> None:
        arquivos = filedialog.askopenfilenames(
            title="Selecione um ou mais arquivos XML de NF-e/NFC-e (ou pacotes .ZIP)",
            filetypes=[("Arquivos XML e ZIP", "*.xml *.XML *.zip *.ZIP"), ("Todos os arquivos", "*.*")],
        )
        if arquivos:
            self._iniciar_importacao_em_background(list(arquivos))

    def _acao_enviar_pasta_xml(self) -> None:
        pasta = filedialog.askdirectory(title="Selecione a pasta contendo os arquivos .XML")
        if pasta:
            self._iniciar_importacao_em_background([pasta])

    def _iniciar_importacao_em_background(self, caminhos: List[str]) -> None:
        params = self._ler_parametros_da_tela()
        if params is None:
            return
        self.params = params
        self.repo.salvar_parametros(params)

        self.btn_importar_xml.configure(state="disabled")
        self.btn_importar_pasta.configure(state="disabled")
        self.progresso["value"] = 0
        self.var_status.set("Lendo arquivos XML...")

        def _worker() -> None:
            try:
                itens_xml, erros = coletar_fontes_xml(caminhos)
                total = len(itens_xml)
                if total == 0:
                    self.fila_eventos.put(("concluido_importacao", (0, 0, erros)))
                    return

                pares = []
                for i, item in enumerate(itens_xml, start=1):
                    calc = self.motor.processar_item(item, params)
                    pares.append((item, calc))
                    if i % 10 == 0 or i == total:
                        pct = int((i / total) * 100)
                        self.fila_eventos.put(("progresso", (pct, f"Calculando métricas RTC: {i}/{total} itens...")))

                novos, atualizados = self.repo.salvar_lote(pares)
                self.fila_eventos.put(("concluido_importacao", (novos, atualizados, erros)))
            except Exception as exc:
                self.fila_eventos.put(("erro_fatal", str(exc)))

        threading.Thread(target=_worker, daemon=True).start()

    def _processar_fila_eventos(self) -> None:
        try:
            while True:
                tipo, payload = self.fila_eventos.get_nowait()
                if tipo == "progresso":
                    pct, msg = payload  # type: ignore[misc]
                    self.progresso["value"] = pct
                    self.var_status.set(msg)
                elif tipo == "concluido_importacao":
                    novos, atualizados, erros = payload  # type: ignore[misc]
                    self.btn_importar_xml.configure(state="normal")
                    self.btn_importar_pasta.configure(state="normal")
                    self.progresso["value"] = 100
                    self.atualizar_dados_tela()
                    resumo_msg = (
                        f"Processamento concluído: {novos} item(ns) novo(s) inserido(s), "
                        f"{atualizados} atualizado(s) em '{os.path.basename(self.repo.caminho_db)}'."
                    )
                    self.var_status.set(resumo_msg)
                    if erros:
                        resumo_erros = "\n".join(erros[:10])
                        if len(erros) > 10:
                            resumo_erros += f"\n... e mais {len(erros) - 10} aviso(s)."
                        messagebox.showwarning("Importação Concluída com Avisos", f"{resumo_msg}\n\nAvisos:\n{resumo_erros}")
                    elif novos == 0 and atualizados == 0:
                        messagebox.showinfo("Nenhum Item", "Nenhum item de NF-e/NFC-e foi encontrado nos arquivos selecionados.")
                elif tipo == "erro_fatal":
                    self.btn_importar_xml.configure(state="normal")
                    self.btn_importar_pasta.configure(state="normal")
                    self.progresso["value"] = 0
                    self.var_status.set("Falha ao processar lote.")
                    messagebox.showerror("Erro no Processamento", str(payload))
        except queue.Empty:
            pass
        finally:
            self.after(100, self._processar_fila_eventos)

    def _acao_recalcular_banco(self) -> None:
        params = self._ler_parametros_da_tela()
        if params is None:
            return
        self.params = params
        qtd = self.repo.recalcular_todos_os_itens(self.motor, params)
        self.atualizar_dados_tela()
        self.var_status.set(
            f"Parâmetros salvos e {qtd} item(ns) recalculado(s) com CBS={formatar_percentual_br(params.aliquota_cbs_nominal)}% | "
            f"IBS UF={formatar_percentual_br(params.aliquota_ibs_uf_nominal)}% | IBS Mun={formatar_percentual_br(params.aliquota_ibs_mun_nominal)}%."
        )

    def _acao_exportar_xlsx(self) -> None:
        itens = self.repo.listar_itens(self.var_busca.get())
        if not itens:
            messagebox.showinfo("Banco Vazio", "Não há itens para exportar. Importe arquivos .XML primeiro.")
            return
        caminho = filedialog.asksaveasfilename(
            title="Exportar Planilha Reforma Tributária (.xlsx)",
            defaultextension=".xlsx",
            initialfile="Banco_Simulacao_Reforma_Tributaria.xlsx",
            filetypes=[("Planilha Excel (.xlsx)", "*.xlsx")],
        )
        if not caminho:
            return
        try:
            resumos = self.repo.listar_resumo_por_nfe()
            exportar_para_xlsx(caminho, itens, resumos)
            self.var_status.set(f"Excel exportado com sucesso: {caminho}")
            if messagebox.askyesno(
                "Exportação Concluída",
                f"Arquivo Excel gerado com sucesso (abas 'Sim. RT', 'Banco de Dados Consolidado' e 'Resumo por NF-e'):\n\n{caminho}\n\nDeseja abrir o arquivo agora?",
            ):
                os.startfile(caminho)
        except Exception as exc:
            messagebox.showerror("Erro ao Exportar Excel", f"Não foi possível salvar o arquivo (verifique se ele não está aberto no Excel):\n{exc}")

    def _acao_exportar_csv(self) -> None:
        itens = self.repo.listar_itens(self.var_busca.get())
        if not itens:
            messagebox.showinfo("Banco Vazio", "Não há itens para exportar.")
            return
        caminho = filedialog.asksaveasfilename(
            title="Exportar Base Consolidada (.csv)",
            defaultextension=".csv",
            initialfile="Banco_Simulacao_Reforma_Tributaria.csv",
            filetypes=[("Arquivo CSV (.csv)", "*.csv")],
        )
        if not caminho:
            return
        try:
            exportar_para_csv(caminho, itens)
            self.var_status.set(f"CSV exportado com sucesso: {caminho}")
            messagebox.showinfo("CSV Exportado", f"Arquivo CSV salvo em:\n{caminho}")
        except Exception as exc:
            messagebox.showerror("Erro ao Exportar CSV", str(exc))

    def _acao_trocar_banco(self) -> None:
        caminho = filedialog.asksaveasfilename(
            title="Selecionar ou Criar Arquivo de Banco SQLite (.db)",
            defaultextension=".db",
            initialfile=os.path.basename(self.repo.caminho_db),
            filetypes=[("Banco de Dados SQLite (.db)", "*.db *.sqlite")],
            confirmoverwrite=False,
        )
        if not caminho:
            return
        self.repo.fechar()
        self.repo = RepositorioResultadosDB(caminho)
        self.params = self.repo.carregar_parametros()
        self._carregar_valores_parametros_na_tela()
        self.lbl_caminho_db.config(text=f"Banco SQLite: {os.path.basename(caminho)}")
        self.atualizar_dados_tela()
        self.var_status.set(f"Banco SQLite ativo alterado para: {caminho}")

    def _acao_abrir_pasta_banco(self) -> None:
        pasta = os.path.dirname(os.path.abspath(self.repo.caminho_db))
        if os.path.isdir(pasta):
            os.startfile(pasta)

    def _acao_excluir_selecionados(self) -> None:
        sel = list(self.tree_itens.selection())
        if not sel:
            messagebox.showinfo("Seleção Vazia", "Selecione um ou mais itens na tabela para excluir.")
            return
        if messagebox.askyesno("Confirmar Exclusão", f"Deseja excluir {len(sel)} item(ns) selecionado(s) do banco SQLite?"):
            removidos = self.repo.excluir_itens(sel)
            self.atualizar_dados_tela()
            self.var_status.set(f"{removidos} item(ns) excluído(s) do banco.")

    def _acao_limpar_banco(self) -> None:
        if messagebox.askyesno(
            "Limpar Banco de Dados",
            "Tem certeza que deseja apagar TODOS os registros importados deste banco de dados SQLite?",
        ):
            self.repo.limpar_tudo()
            self.atualizar_dados_tela()
            self.var_status.set("Banco de dados limpo.")

    def _ao_fechar(self) -> None:
        self.repo.fechar()
        self.motor.fechar()
        self.destroy()


def iniciar_aplicacao() -> None:
    app = AplicativoCalculadoraRTC()
    app.mainloop()
