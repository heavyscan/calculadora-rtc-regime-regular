# -*- coding: utf-8 -*-
"""
Repositório SQLite acumulativo de resultados da Reforma Tributária (`banco_reforma_tributaria.db`).
Armazena todos os itens de NF-e/NFC-e importados em lote, evita duplicidade pela chave única
(`chave_nfe + n_item`), guarda o payload original extraído do XML para permitir recálculo imediato
quando o usuário altera parâmetros/alíquotas de 2027, e expõe consultas filtradas e resumos.
"""

from __future__ import annotations

import dataclasses
import json
import os
import sqlite3
import sys
from datetime import datetime
from decimal import Decimal
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Tuple

from .arredondamento import ZERO, to_decimal
from .motor_rtc import MotorCalculadoraRTC, ParametrosSimulacaoRTC, RegistroCalculadoSimRT
from .xml_nfe_parser import ItemNFeExtraido


def caminho_padrao_banco_resultados() -> str:
    """Retorna o caminho padrão do banco SQLite de saída na mesma pasta do `.exe` (portátil)."""
    if getattr(sys, "frozen", False):
        pasta_base = Path(sys.executable).resolve().parent
    else:
        pasta_base = Path(__file__).resolve().parent.parent
    return str(pasta_base / "banco_reforma_tributaria.db")


def _serializar_item_xml(item: ItemNFeExtraido) -> str:
    d = dataclasses.asdict(item)
    for k, v in d.items():
        if isinstance(v, Decimal):
            d[k] = str(v)
    return json.dumps(d, ensure_ascii=False)


def _desserializar_item_xml(payload_json: str) -> ItemNFeExtraido:
    d = json.loads(payload_json)
    campos_dec = {
        "q_com", "v_un_com", "v_prod", "q_trib", "v_un_trib",
        "v_frete", "v_seg", "v_desc", "v_outro",
        "v_bc_icms", "p_icms", "v_icms", "v_icms_deson", "v_fcp",
        "v_bc_st", "v_icms_st", "v_fcp_st", "v_icms_mono",
        "v_icms_uf_dest", "v_fcp_uf_dest",
        "p_ipi", "v_ipi", "v_ii", "v_issqn", "p_issqn",
        "v_bc_pis", "p_pis", "v_pis",
        "v_bc_cofins", "p_cofins", "v_cofins",
        "xml_vbc_ibscbs", "xml_p_ibs_uf", "xml_v_ibs_uf",
        "xml_p_ibs_mun", "xml_v_ibs_mun", "xml_v_ibs",
        "xml_p_cbs", "xml_v_cbs",
        "xml_vbc_is", "xml_p_is", "xml_v_is",
    }
    for k in campos_dec:
        if k in d:
            d[k] = to_decimal(d[k], ZERO) or ZERO
    return ItemNFeExtraido(**d)


class RepositorioResultadosDB:
    """Gerencia o banco de dados SQLite consolidado gerado pelo aplicativo."""

    def __init__(self, caminho_db: Optional[str] = None) -> None:
        self.caminho_db = caminho_db or caminho_padrao_banco_resultados()
        os.makedirs(os.path.dirname(os.path.abspath(self.caminho_db)), exist_ok=True)
        self.conn = sqlite3.connect(self.caminho_db, check_same_thread=False)
        self.conn.row_factory = sqlite3.Row
        self._inicializar_schema()

    def fechar(self) -> None:
        try:
            self.conn.close()
        except Exception:
            pass

    def _inicializar_schema(self) -> None:
        self.conn.executescript(
            """
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = NORMAL;

            CREATE TABLE IF NOT EXISTS configuracoes (
                chave TEXT PRIMARY KEY,
                valor TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS itens_reforma_tributaria (
                chave_unica_item TEXT PRIMARY KEY,
                data_hora_processamento TEXT NOT NULL,
                arquivo_origem TEXT,
                chave_nfe TEXT,
                modelo INTEGER,
                serie TEXT,
                numero_nf TEXT,
                data_emissao TEXT,
                natureza_operacao TEXT,
                emit_cnpj_cpf TEXT,
                emit_nome TEXT,
                emit_uf TEXT,
                dest_cnpj_cpf TEXT,
                dest_nome TEXT,
                dest_uf TEXT,
                dest_municipio TEXT,
                dest_cmun INTEGER,

                n_item INTEGER,
                c_prod TEXT,
                x_prod TEXT,
                inf_ad_prod TEXT,
                ncm TEXT,
                ncm_descricao_rfb TEXT,
                cfop TEXT,
                u_com TEXT,
                q_com_xml REAL,
                v_un_com_xml REAL,

                data_simulacao_rtc TEXT,
                cst_rtc TEXT,
                cclasstrib_rtc TEXT,
                cclasstrib_descricao TEXT,
                tratamento_descricao TEXT,
                fundamentacao_legal TEXT,
                estado_calculo_rtc TEXT,
                sugestoes_cclasstrib_ncm TEXT,
                incide_imposto_seletivo INTEGER,
                avisos_rtc TEXT,
                memoria_calculo_rtc TEXT,

                xml_vbc_ibscbs_2026 REAL,
                xml_vcbs_2026 REAL,
                xml_vibs_2026 REAL,

                -- Bloco 1: Regime Atual (Sim. RT)
                item_codigo_sim TEXT,
                cst_icms_sim TEXT,
                atual_preco_liquido REAL,
                atual_qtde REAL,
                atual_preco_bruto REAL,
                atual_aliq_icms REAL,
                atual_vl_icms REAL,
                atual_aliq_ipi REAL,
                atual_vl_ipi REAL,
                atual_aliq_pis REAL,
                atual_vl_pis REAL,
                atual_aliq_cofins REAL,
                atual_vl_cofins REAL,
                atual_preco_total_liq REAL,
                atual_valor_total_nf_item REAL,

                -- Detalhamento Oficial RTC
                rtc_vbc_ibscbs REAL,
                rtc_p_red_cbs_pct REAL,
                rtc_p_aliq_efet_cbs_pct REAL,
                rtc_v_cbs REAL,
                rtc_p_red_ibs_uf_pct REAL,
                rtc_p_aliq_efet_ibs_uf_pct REAL,
                rtc_v_ibs_uf REAL,
                rtc_p_red_ibs_mun_pct REAL,
                rtc_p_aliq_efet_ibs_mun_pct REAL,
                rtc_v_ibs_mun REAL,
                rtc_v_ibs_total REAL,
                rtc_v_is REAL,
                rtc_v_dif_total REAL,

                -- Bloco 2: Regime 2027 - Reforma Tributária (com ICMS)
                r27_preco_liquido REAL,
                r27_preco_com_icms REAL,
                r27_qtde REAL,
                r27_aliq_icms REAL,
                r27_vl_icms REAL,
                r27_aliq_ipi REAL,
                r27_vl_ipi REAL,
                r27_aliq_cbs REAL,
                r27_vl_cbs REAL,
                r27_aliq_ibs REAL,
                r27_vl_ibs REAL,
                r27_preco_total REAL,

                -- Bloco 3: Regime 2027 - Reforma Tributária - Preço Líquido
                r27_liq_preco_liquido REAL,
                r27_liq_qtde REAL,
                r27_liq_aliq_icms REAL,
                r27_liq_vl_icms REAL,
                r27_liq_aliq_ipi REAL,
                r27_liq_vl_ipi REAL,
                r27_liq_aliq_cbs REAL,
                r27_liq_vl_cbs REAL,
                r27_liq_aliq_ibs REAL,
                r27_liq_vl_ibs REAL,
                r27_liq_preco_total REAL,

                variacao_r27_vs_bruto_rs REAL,
                variacao_r27_vs_bruto_pct REAL,

                payload_xml_json TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_itens_chave_nfe ON itens_reforma_tributaria(chave_nfe);
            CREATE INDEX IF NOT EXISTS idx_itens_numero_nf ON itens_reforma_tributaria(numero_nf);
            CREATE INDEX IF NOT EXISTS idx_itens_ncm ON itens_reforma_tributaria(ncm);
            CREATE INDEX IF NOT EXISTS idx_itens_emit ON itens_reforma_tributaria(emit_nome);
            CREATE INDEX IF NOT EXISTS idx_itens_dest ON itens_reforma_tributaria(dest_nome);

            CREATE VIEW IF NOT EXISTS vw_resumo_por_nfe AS
            SELECT
                chave_nfe,
                numero_nf,
                serie,
                data_emissao,
                emit_cnpj_cpf,
                emit_nome,
                emit_uf,
                dest_cnpj_cpf,
                dest_nome,
                dest_uf,
                COUNT(*) AS qtd_itens,
                ROUND(SUM(atual_valor_total_nf_item), 2) AS total_atual_nf,
                ROUND(SUM(atual_preco_liquido), 2) AS total_base_oficial_rtc,
                ROUND(SUM(atual_vl_icms), 2) AS total_icms_atual,
                ROUND(SUM(atual_vl_pis + atual_vl_cofins), 2) AS total_pis_cofins_atual,
                ROUND(SUM(r27_vl_cbs), 2) AS total_cbs_2027,
                ROUND(SUM(r27_vl_ibs), 2) AS total_ibs_2027,
                ROUND(SUM(r27_preco_total), 2) AS total_2027_com_icms,
                ROUND(SUM(r27_liq_preco_total), 2) AS total_2027_preco_liquido,
                ROUND(SUM(variacao_r27_vs_bruto_rs), 2) AS diferenca_2027_vs_atual_rs
            FROM itens_reforma_tributaria
            GROUP BY chave_nfe, numero_nf, serie, data_emissao, emit_cnpj_cpf, emit_nome, emit_uf, dest_cnpj_cpf, dest_nome, dest_uf;
            """
        )
        self.conn.commit()

    def salvar_parametros(self, params: ParametrosSimulacaoRTC) -> None:
        dados = {
            "data_fato_gerador": params.data_fato_gerador,
            "aliquota_cbs_nominal": str(params.aliquota_cbs_nominal),
            "aliquota_ibs_uf_nominal": str(params.aliquota_ibs_uf_nominal),
            "aliquota_ibs_mun_nominal": str(params.aliquota_ibs_mun_nominal),
            "cst_padrao": params.cst_padrao,
            "cclasstrib_padrao": params.cclasstrib_padrao,
            "usar_cclasstrib_do_xml": "1" if params.usar_cclasstrib_do_xml else "0",
            "aplicar_beneficio_ncm_automatico": "1" if params.aplicar_beneficio_ncm_automatico else "0",
            "aliquota_is_ad_valorem_padrao": str(params.aliquota_is_ad_valorem_padrao),
        }
        with self.conn:
            for ch, vl in dados.items():
                self.conn.execute(
                    "INSERT OR REPLACE INTO configuracoes (chave, valor) VALUES (?, ?)",
                    (ch, vl),
                )

    def carregar_parametros(self) -> ParametrosSimulacaoRTC:
        rows = self.conn.execute("SELECT chave, valor FROM configuracoes").fetchall()
        mapa = {str(r["chave"]): str(r["valor"]) for r in rows}
        p = ParametrosSimulacaoRTC()
        if "data_fato_gerador" in mapa:
            p.data_fato_gerador = mapa["data_fato_gerador"]
        if "aliquota_cbs_nominal" in mapa:
            p.aliquota_cbs_nominal = to_decimal(mapa["aliquota_cbs_nominal"], p.aliquota_cbs_nominal) or p.aliquota_cbs_nominal
        if "aliquota_ibs_uf_nominal" in mapa:
            p.aliquota_ibs_uf_nominal = to_decimal(mapa["aliquota_ibs_uf_nominal"], p.aliquota_ibs_uf_nominal) or p.aliquota_ibs_uf_nominal
        if "aliquota_ibs_mun_nominal" in mapa:
            p.aliquota_ibs_mun_nominal = to_decimal(mapa["aliquota_ibs_mun_nominal"], p.aliquota_ibs_mun_nominal) or p.aliquota_ibs_mun_nominal
        if "cst_padrao" in mapa:
            p.cst_padrao = mapa["cst_padrao"]
        if "cclasstrib_padrao" in mapa:
            p.cclasstrib_padrao = mapa["cclasstrib_padrao"]
        if "usar_cclasstrib_do_xml" in mapa:
            p.usar_cclasstrib_do_xml = mapa["usar_cclasstrib_do_xml"] == "1"
        if "aplicar_beneficio_ncm_automatico" in mapa:
            p.aplicar_beneficio_ncm_automatico = mapa["aplicar_beneficio_ncm_automatico"] == "1"
        if "aliquota_is_ad_valorem_padrao" in mapa:
            p.aliquota_is_ad_valorem_padrao = to_decimal(mapa["aliquota_is_ad_valorem_padrao"], ZERO) or ZERO
        return p

    def salvar_lote(
        self,
        pares_item_calculado: Iterable[Tuple[ItemNFeExtraido, RegistroCalculadoSimRT]],
    ) -> Tuple[int, int]:
        """
        Insere ou atualiza um lote de itens calculados.
        Retorna `(inseridos_novos, atualizados_existentes)`.
        """
        agora = datetime.now().strftime("%Y-%m-%d %H:%M:%S")
        novos = 0
        atualizados = 0

        existentes = {
            str(r[0])
            for r in self.conn.execute("SELECT chave_unica_item FROM itens_reforma_tributaria").fetchall()
        }

        colunas = [
            "chave_unica_item", "data_hora_processamento", "arquivo_origem", "chave_nfe",
            "modelo", "serie", "numero_nf", "data_emissao", "natureza_operacao",
            "emit_cnpj_cpf", "emit_nome", "emit_uf",
            "dest_cnpj_cpf", "dest_nome", "dest_uf", "dest_municipio", "dest_cmun",
            "n_item", "c_prod", "x_prod", "inf_ad_prod", "ncm", "ncm_descricao_rfb",
            "cfop", "u_com", "q_com_xml", "v_un_com_xml",
            "data_simulacao_rtc", "cst_rtc", "cclasstrib_rtc", "cclasstrib_descricao",
            "tratamento_descricao", "fundamentacao_legal", "estado_calculo_rtc",
            "sugestoes_cclasstrib_ncm", "incide_imposto_seletivo", "avisos_rtc", "memoria_calculo_rtc",
            "xml_vbc_ibscbs_2026", "xml_vcbs_2026", "xml_vibs_2026",
            "item_codigo_sim", "cst_icms_sim",
            "atual_preco_liquido", "atual_qtde", "atual_preco_bruto",
            "atual_aliq_icms", "atual_vl_icms", "atual_aliq_ipi", "atual_vl_ipi",
            "atual_aliq_pis", "atual_vl_pis", "atual_aliq_cofins", "atual_vl_cofins",
            "atual_preco_total_liq", "atual_valor_total_nf_item",
            "rtc_vbc_ibscbs", "rtc_p_red_cbs_pct", "rtc_p_aliq_efet_cbs_pct", "rtc_v_cbs",
            "rtc_p_red_ibs_uf_pct", "rtc_p_aliq_efet_ibs_uf_pct", "rtc_v_ibs_uf",
            "rtc_p_red_ibs_mun_pct", "rtc_p_aliq_efet_ibs_mun_pct", "rtc_v_ibs_mun",
            "rtc_v_ibs_total", "rtc_v_is", "rtc_v_dif_total",
            "r27_preco_liquido", "r27_preco_com_icms", "r27_qtde",
            "r27_aliq_icms", "r27_vl_icms", "r27_aliq_ipi", "r27_vl_ipi",
            "r27_aliq_cbs", "r27_vl_cbs", "r27_aliq_ibs", "r27_vl_ibs", "r27_preco_total",
            "r27_liq_preco_liquido", "r27_liq_qtde",
            "r27_liq_aliq_icms", "r27_liq_vl_icms", "r27_liq_aliq_ipi", "r27_liq_vl_ipi",
            "r27_liq_aliq_cbs", "r27_liq_vl_cbs", "r27_liq_aliq_ibs", "r27_liq_vl_ibs",
            "r27_liq_preco_total",
            "variacao_r27_vs_bruto_rs", "variacao_r27_vs_bruto_pct",
            "payload_xml_json",
        ]
        placeholders = ", ".join(["?"] * len(colunas))
        sql = f"INSERT OR REPLACE INTO itens_reforma_tributaria ({', '.join(colunas)}) VALUES ({placeholders})"

        linhas_db = []
        for item_xml, reg in pares_item_calculado:
            if reg.chave_unica_item in existentes:
                atualizados += 1
            else:
                novos += 1
                existentes.add(reg.chave_unica_item)

            d_reg = dataclasses.asdict(reg)
            payload = _serializar_item_xml(item_xml)

            valores_linha = []
            for col in colunas:
                if col == "data_hora_processamento":
                    valores_linha.append(agora)
                elif col == "payload_xml_json":
                    valores_linha.append(payload)
                else:
                    val = d_reg[col]
                    if isinstance(val, Decimal):
                        valores_linha.append(float(val))
                    elif isinstance(val, bool):
                        valores_linha.append(1 if val else 0)
                    else:
                        valores_linha.append(val)
            linhas_db.append(tuple(valores_linha))

        with self.conn:
            self.conn.executemany(sql, linhas_db)

        return novos, atualizados

    def recalcular_todos_os_itens(self, motor: MotorCalculadoraRTC, params: ParametrosSimulacaoRTC) -> int:
        """Recalcula todos os itens já gravados no banco usando os novos parâmetros de simulação."""
        rows = self.conn.execute(
            "SELECT payload_xml_json FROM itens_reforma_tributaria ORDER BY data_emissao, numero_nf, n_item"
        ).fetchall()
        if not rows:
            return 0
        pares = []
        for r in rows:
            item_xml = _desserializar_item_xml(str(r["payload_xml_json"]))
            calc = motor.processar_item(item_xml, params)
            pares.append((item_xml, calc))
        self.salvar_lote(pares)
        self.salvar_parametros(params)
        return len(pares)

    def listar_itens(self, termo_busca: str = "") -> List[Dict[str, object]]:
        termo = (termo_busca or "").strip()
        if not termo:
            rows = self.conn.execute(
                """
                SELECT * FROM itens_reforma_tributaria
                ORDER BY data_emissao DESC, CAST(numero_nf AS INTEGER) DESC, n_item ASC
                """
            ).fetchall()
        else:
            like = f"%{termo}%"
            rows = self.conn.execute(
                """
                SELECT * FROM itens_reforma_tributaria
                WHERE numero_nf LIKE ?
                   OR chave_nfe LIKE ?
                   OR emit_nome LIKE ?
                   OR emit_cnpj_cpf LIKE ?
                   OR dest_nome LIKE ?
                   OR dest_cnpj_cpf LIKE ?
                   OR c_prod LIKE ?
                   OR x_prod LIKE ?
                   OR ncm LIKE ?
                   OR cclasstrib_rtc LIKE ?
                   OR inf_ad_prod LIKE ?
                ORDER BY data_emissao DESC, CAST(numero_nf AS INTEGER) DESC, n_item ASC
                """,
                (like, like, like, like, like, like, like, like, like, like, like),
            ).fetchall()
        return [dict(r) for r in rows]

    def listar_resumo_por_nfe(self) -> List[Dict[str, object]]:
        rows = self.conn.execute(
            "SELECT * FROM vw_resumo_por_nfe ORDER BY data_emissao DESC, CAST(numero_nf AS INTEGER) DESC"
        ).fetchall()
        return [dict(r) for r in rows]

    def obter_totais_gerais(self) -> Dict[str, object]:
        row = self.conn.execute(
            """
            SELECT
                COUNT(*) AS total_itens,
                COUNT(DISTINCT chave_nfe) AS total_notas,
                COALESCE(SUM(atual_valor_total_nf_item), 0.0) AS soma_bruto_atual,
                COALESCE(SUM(atual_preco_liquido), 0.0) AS soma_base_rtc,
                COALESCE(SUM(atual_vl_icms), 0.0) AS soma_icms_atual,
                COALESCE(SUM(atual_vl_pis + atual_vl_cofins), 0.0) AS soma_pis_cofins_atual,
                COALESCE(SUM(r27_vl_cbs), 0.0) AS soma_cbs_2027,
                COALESCE(SUM(r27_vl_ibs), 0.0) AS soma_ibs_2027,
                COALESCE(SUM(r27_preco_total), 0.0) AS soma_total_2027_icms,
                COALESCE(SUM(r27_liq_preco_total), 0.0) AS soma_total_2027_liq,
                COALESCE(SUM(variacao_r27_vs_bruto_rs), 0.0) AS soma_variacao_rs
            FROM itens_reforma_tributaria
            """
        ).fetchone()
        return dict(row) if row else {}

    def excluir_itens(self, chaves_unicas: List[str]) -> int:
        if not chaves_unicas:
            return 0
        placeholders = ", ".join(["?"] * len(chaves_unicas))
        with self.conn:
            cur = self.conn.execute(
                f"DELETE FROM itens_reforma_tributaria WHERE chave_unica_item IN ({placeholders})",
                tuple(chaves_unicas),
            )
            return cur.rowcount

    def limpar_tudo(self) -> None:
        with self.conn:
            self.conn.execute("DELETE FROM itens_reforma_tributaria")
