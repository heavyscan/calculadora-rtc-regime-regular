# -*- coding: utf-8 -*-
"""
Motor Oficial de Cálculo da Reforma Tributária do Consumo (RTC - LC 214/2025).
Port fiel de `ProcessamentoItemService`, `CalculoTributoService`, `CalculoCbsIbsService`,
`CalculoImpostoSeletivoService`, `NcmAplicavelService` e `MemoriaCalculoService` do repositório
`https://github.com/ReceitaFederal/calculadora-rtc-regime-regular`, operando sobre o banco
SQLite oficial `calculadora-pro.db` (somente leitura) e gerando os 3 blocos de simulação de preços
da planilha `Sim. RT`.
"""

from __future__ import annotations

import os
import re
import sqlite3
import sys
from dataclasses import dataclass
from decimal import Decimal
from pathlib import Path
from typing import Dict, List, Optional, Tuple

from .arredondamento import (
    CEM,
    UM,
    ZERO,
    arredondar_aliquota_publicada,
    arredondar_valor_fiscal,
    dividir,
    formatar_moeda_br,
    formatar_percentual_br,
    fracao_para_percentual,
    multiplicar,
    percentual_para_fracao,
    publicar_aliquota,
    somar,
    subtrair,
    to_decimal,
)
from .avaliador_expressao import avaliar_expressao
from .base_calculo_unificada import (
    NATUREZA_BEM,
    NATUREZA_SERVICO,
    calcular_base_unificada_publicada,
)
from .xml_nfe_parser import ItemNFeExtraido

TBTO_IS = 1
TBTO_CBS = 2
TBTO_IBS_UF = 3
TBTO_IBS_MUN = 4

PBIO = Decimal("30")
PDIF_PADRAO = Decimal("100")
VARIACAO_EAC = Decimal("5")
ALIQUOTA_EAC = Decimal("0.1922")
ALIQUOTA_GASOLINA_A = Decimal("0.7925")


def localizar_banco_oficial_rtc() -> str:
    """Localiza o arquivo `calculadora-pro.db` tanto em execução Python quanto empacotado no `.exe`."""
    candidatos: List[Path] = []
    if getattr(sys, "frozen", False) and hasattr(sys, "_MEIPASS"):
        base_meipass = Path(getattr(sys, "_MEIPASS"))
        candidatos.append(base_meipass / "data" / "calculadora-pro.db")
        candidatos.append(base_meipass / "src" / "data" / "calculadora-pro.db")

    dir_atual = Path(__file__).resolve().parent
    candidatos.append(dir_atual / "data" / "calculadora-pro.db")
    candidatos.append(dir_atual.parent / "calculadora" / "db" / "calculadora-pro.db")

    for c in candidatos:
        if c.is_file():
            return str(c)

    raise FileNotFoundError(
        "Banco oficial 'calculadora-pro.db' da Receita Federal não foi encontrado. "
        f"Locais verificados: {[str(c) for c in candidatos]}"
    )


@dataclass
class ParametrosSimulacaoRTC:
    """Parâmetros configuráveis da simulação Reforma Tributária 2027+."""

    data_fato_gerador: str = "2027-01-01"
    aliquota_cbs_nominal: Decimal = Decimal("11.34")  # % (ex: 11,34% planilha ou 8,80% RFB)
    aliquota_ibs_uf_nominal: Decimal = Decimal("0.05")  # % (0,05%)
    aliquota_ibs_mun_nominal: Decimal = Decimal("0.05")  # % (0,05% -> soma IBS = 0,10%)
    cst_padrao: str = "000"
    cclasstrib_padrao: str = "000001"
    usar_cclasstrib_do_xml: bool = True
    aplicar_beneficio_ncm_automatico: bool = False  # Se True e XML não tiver cClassTrib reduzido, sugere/aplica anexo
    aliquota_is_ad_valorem_padrao: Decimal = Decimal("0.00")  # % caso NCM tenha incidência de IS


@dataclass
class ResultadoTributoUnitario:
    tributo_id: int
    aliquota_nominal_pct: Decimal
    percentual_reducao_pct: Decimal
    aliquota_efetiva_pct: Decimal
    base_calculo: Decimal
    tributo_calculado: Decimal
    percentual_diferimento_pct: Decimal
    valor_diferimento: Decimal
    tributo_devido: Decimal
    memoria_calculo: str


@dataclass
class RegistroCalculadoSimRT:
    """Representa uma linha completa calculada pronta para o banco SQLite e para exportação Excel (`Sim. RT`)."""

    # Identificação / NF-e
    chave_unica_item: str  # chave_nfe + "_" + n_item
    arquivo_origem: str
    chave_nfe: str
    modelo: int
    serie: str
    numero_nf: str
    data_emissao: str
    natureza_operacao: str
    emit_cnpj_cpf: str
    emit_nome: str
    emit_uf: str
    dest_cnpj_cpf: str
    dest_nome: str
    dest_uf: str
    dest_municipio: str
    dest_cmun: Optional[int]

    # Produto XML
    n_item: int
    c_prod: str
    x_prod: str
    inf_ad_prod: str
    ncm: str
    ncm_descricao_rfb: str
    cfop: str
    u_com: str
    q_com_xml: Decimal
    v_un_com_xml: Decimal

    # Enquadramento Oficial RTC (Repositório Receita Federal)
    data_simulacao_rtc: str
    cst_rtc: str
    cclasstrib_rtc: str
    cclasstrib_descricao: str
    tratamento_descricao: str
    fundamentacao_legal: str
    estado_calculo_rtc: str  # CALCULADO / CALCULO_SIMULADO / ALERTA_VINCULO_NCM
    sugestoes_cclasstrib_ncm: str
    incide_imposto_seletivo: bool
    avisos_rtc: str
    memoria_calculo_rtc: str

    # XML 2026 (se destacado na nota original)
    xml_vbc_ibscbs_2026: Decimal
    xml_vcbs_2026: Decimal
    xml_vibs_2026: Decimal

    # === BLOCO 1: REGIME ATUAL (Colunas A..O da aba Sim. RT) ===
    item_codigo_sim: str  # Col A (xProd ou cProd)
    cst_icms_sim: str  # Col C (ex: 600)
    atual_preco_liquido: Decimal  # Col D (Base Oficial RTC sem impostos atuais: ex 9205.46)
    atual_qtde: Decimal  # Col E (1 para representar o total do item da NF-e, igual à planilha)
    atual_preco_bruto: Decimal  # Col F (vProd + vFrete + vSeg + vOutro + vII - vDesc: ex 12370.44)
    atual_aliq_icms: Decimal  # Col G (fração: ex 0.18)
    atual_vl_icms: Decimal  # Col H (vICMS XML: ex 2226.68)
    atual_aliq_ipi: Decimal  # Col I (fração: ex 0.00)
    atual_vl_ipi: Decimal  # Col J (vIPI XML: ex 0.00)
    atual_aliq_pis: Decimal  # Col K (fração: ex 0.0165)
    atual_vl_pis: Decimal  # Col L (vPIS XML: ex 167.37)
    atual_aliq_cofins: Decimal  # Col M (fração: ex 0.0760)
    atual_vl_cofins: Decimal  # Col N (vCOFINS XML: ex 770.93)
    atual_preco_total_liq: Decimal  # Col O ((Preço Líquido + VL IPI) * Qtde)
    atual_valor_total_nf_item: Decimal  # Valor comercial com impostos na NF-e (Preço Bruto + IPI + ST)

    # Detalhamento oficial RTC 2027 (CBS / IBS UF / IBS Mun / IS)
    rtc_vbc_ibscbs: Decimal
    rtc_p_red_cbs_pct: Decimal
    rtc_p_aliq_efet_cbs_pct: Decimal
    rtc_v_cbs: Decimal
    rtc_p_red_ibs_uf_pct: Decimal
    rtc_p_aliq_efet_ibs_uf_pct: Decimal
    rtc_v_ibs_uf: Decimal
    rtc_p_red_ibs_mun_pct: Decimal
    rtc_p_aliq_efet_ibs_mun_pct: Decimal
    rtc_v_ibs_mun: Decimal
    rtc_v_ibs_total: Decimal
    rtc_v_is: Decimal
    rtc_v_dif_total: Decimal

    # === BLOCO 2: REGIME 2027 - REFORMA TRIBUTÁRIA (COM ICMS) (Colunas Q..AB da aba Sim. RT) ===
    r27_preco_liquido: Decimal  # Col Q
    r27_preco_com_icms: Decimal  # Col R (= Q / (1 - Aliq ICMS))
    r27_qtde: Decimal  # Col S (1)
    r27_aliq_icms: Decimal  # Col T (fração: ex 0.18)
    r27_vl_icms: Decimal  # Col U (= (R + W + Y + AA) * T)
    r27_aliq_ipi: Decimal  # Col V (fração)
    r27_vl_ipi: Decimal  # Col W (= Q * V)
    r27_aliq_cbs: Decimal  # Col X (fração alíquota efetiva CBS: ex 0.1134)
    r27_vl_cbs: Decimal  # Col Y (vCBS oficial RTC)
    r27_aliq_ibs: Decimal  # Col Z (fração soma alíquotas efetivas IBS UF + Mun: ex 0.0010)
    r27_vl_ibs: Decimal  # Col AA (vIBS oficial RTC = vIBSUF + vIBSMun)
    r27_preco_total: Decimal  # Col AB (= (R + W + Y + AA + vIS) * S)

    # === BLOCO 3: REGIME 2027 - REFORMA TRIBUTÁRIA - PREÇO LÍQUIDO (Colunas AD..AN da aba Sim. RT) ===
    r27_liq_preco_liquido: Decimal  # Col AD
    r27_liq_qtde: Decimal  # Col AE (1)
    r27_liq_aliq_icms: Decimal  # Col AF (fração)
    r27_liq_vl_icms: Decimal  # Col AG (= (AD + AI + AK + AM) * AF)
    r27_liq_aliq_ipi: Decimal  # Col AH (fração)
    r27_liq_vl_ipi: Decimal  # Col AI (= AD * AH)
    r27_liq_aliq_cbs: Decimal  # Col AJ (fração alíquota efetiva CBS)
    r27_liq_vl_cbs: Decimal  # Col AK (vCBS oficial RTC)
    r27_liq_aliq_ibs: Decimal  # Col AL (fração alíquota efetiva IBS)
    r27_liq_vl_ibs: Decimal  # Col AM (vIBS oficial RTC)
    r27_liq_preco_total: Decimal  # Col AN (= AD + AI + AK + AM + vIS)

    # Indicadores comparativos
    variacao_r27_vs_bruto_rs: Decimal  # r27_preco_total - atual_valor_total_nf_item
    variacao_r27_vs_bruto_pct: Decimal  # em fração (ex: -0.0250 = -2,50%)


class MotorCalculadoraRTC:
    """
    Motor tributário conectado ao banco SQLite oficial `calculadora-pro.db` (somente leitura),
    reproduzindo fielmente as regras da API `ReceitaFederal/calculadora-rtc-regime-regular`.
    """

    def __init__(self, caminho_db_oficial: Optional[str] = None) -> None:
        self.caminho_db = caminho_db_oficial or localizar_banco_oficial_rtc()
        uri = Path(self.caminho_db).resolve().as_uri() + "?mode=ro"
        self.conn = sqlite3.connect(uri, uri=True, check_same_thread=False)
        self.conn.row_factory = sqlite3.Row

    def fechar(self) -> None:
        try:
            self.conn.close()
        except Exception:
            pass

    def obter_versao_base_oficial(self) -> str:
        row = self.conn.execute(
            "SELECT * FROM VERSAO_BASE_DADO ORDER BY rowid DESC LIMIT 1"
        ).fetchone()
        if not row:
            return "Desconhecida"
        versao = str(row[3]) if len(row) > 3 else str(row[0])
        data_curta = str(row[1])[:10] if len(row) > 1 else ""
        desc = str(row[2]) if len(row) > 2 else ""
        return f"{versao} ({data_curta}) - {desc}"

    def listar_classificacoes_cbs_ibs(self, data: str = "2027-01-01") -> List[Dict[str, object]]:
        """Lista todas as classificações tributárias (`cClassTrib`) vigentes de CBS/IBS para consulta na UI."""
        rows = self.conn.execute(
            """
            SELECT
                ct.CLTR_CD AS cclasstrib,
                st.SITR_CD AS cst,
                ct.CLTR_DESCRICAO AS descricao,
                ct.CLTR_TIPO_ALIQUOTA AS tipo_aliquota,
                tt.TRTR_DESCRICAO AS tratamento,
                COALESCE(pr_cbs.PERE_VALOR, 0.0) AS red_cbs,
                COALESCE(pr_ibs.PERE_VALOR, 0.0) AS red_ibs
            FROM TRATAMENTO_CLASSIFICACAO tc
            JOIN CLASSIFICACAO_TRIBUTARIA ct ON tc.TRCL_CLTR_ID = ct.CLTR_ID
            JOIN SITUACAO_TRIBUTARIA st ON st.SITR_ID = ct.CLTR_SITR_ID
            JOIN TRATAMENTO_TRIBUTARIO tt ON tt.TRTR_ID = tc.TRCL_TRTR_ID
            JOIN TRIBUTO_SITUACAO_TRIBUTARIA tst ON tst.TRST_SITR_ID = st.SITR_ID AND tst.TRST_TBTO_ID = 2
            LEFT JOIN PERCENTUAL_REDUCAO pr_cbs
                ON pr_cbs.PERE_CLTR_ID = ct.CLTR_ID AND pr_cbs.PERE_TBTO_ID = 2
                AND :data BETWEEN pr_cbs.PERE_INICIO_VIGENCIA AND COALESCE(pr_cbs.PERE_FIM_VIGENCIA, :data)
            LEFT JOIN PERCENTUAL_REDUCAO pr_ibs
                ON pr_ibs.PERE_CLTR_ID = ct.CLTR_ID AND pr_ibs.PERE_TBTO_ID = 3
                AND :data BETWEEN pr_ibs.PERE_INICIO_VIGENCIA AND COALESCE(pr_ibs.PERE_FIM_VIGENCIA, :data)
            WHERE :data BETWEEN tc.TRCL_INICIO_VIGENCIA AND COALESCE(tc.TRCL_FIM_VIGENCIA, :data)
              AND :data BETWEEN ct.CLTR_INICIO_VIGENCIA AND COALESCE(ct.CLTR_FIM_VIGENCIA, :data)
              AND :data BETWEEN tt.TRTR_INICIO_VIGENCIA AND COALESCE(tt.TRTR_FIM_VIGENCIA, :data)
              AND :data BETWEEN st.SITR_INICIO_VIGENCIA AND COALESCE(st.SITR_FIM_VIGENCIA, :data)
              AND :data BETWEEN tst.TRST_INICIO_VIGENCIA AND COALESCE(tst.TRST_FIM_VIGENCIA, :data)
            ORDER BY ct.CLTR_CD
            """,
            {"data": data},
        ).fetchall()
        return [dict(r) for r in rows]

    def buscar_descricao_ncm(self, ncm: str) -> str:
        if not ncm:
            return "NCM não informada"
        row = self.conn.execute(
            "SELECT NCM_DESCRICAO FROM NCM WHERE NCM_CD = ? ORDER BY NCM_INICIO_VIGENCIA DESC LIMIT 1",
            (ncm,),
        ).fetchone()
        return str(row["NCM_DESCRICAO"]) if row else "NCM não localizada na tabela vigente"

    def sugerir_classificacoes_por_ncm(self, ncm: str, data: str) -> List[Tuple[str, str, str, Decimal]]:
        """
        Procura no banco oficial (`NCM_APLICAVEL` + `EXCECAO_NCM_APLICAVEL`) se a NCM possui
        enquadramentos especiais (redução de alíquota / alíquota zero / cesta básica / saúde / agro).
        Retorna lista de `(cst, cClassTrib, descricao, reducao_cbs_pct)`.
        """
        if not ncm or len(ncm) != 8:
            return []
        rows = self.conn.execute(
            """
            SELECT DISTINCT
                st.SITR_CD AS cst,
                ct.CLTR_CD AS cclasstrib,
                ct.CLTR_DESCRICAO AS descricao,
                COALESCE(pr.PERE_VALOR, 0.0) AS red_cbs,
                ct.CLTR_ID AS cltr_id
            FROM NCM_APLICAVEL n
            JOIN CLASSIFICACAO_TRIBUTARIA ct ON ct.CLTR_ID = n.NCMA_CLTR_ID
            JOIN SITUACAO_TRIBUTARIA st ON st.SITR_ID = ct.CLTR_SITR_ID
            JOIN TRIBUTO_SITUACAO_TRIBUTARIA tst ON tst.TRST_SITR_ID = st.SITR_ID AND tst.TRST_TBTO_ID = 2
            LEFT JOIN PERCENTUAL_REDUCAO pr
                ON pr.PERE_CLTR_ID = ct.CLTR_ID AND pr.PERE_TBTO_ID = 2
                AND :data BETWEEN pr.PERE_INICIO_VIGENCIA AND COALESCE(pr.PERE_FIM_VIGENCIA, :data)
            WHERE n.NCMA_NCM_CD = SUBSTR(:ncm, 1, LENGTH(n.NCMA_NCM_CD))
              AND :data BETWEEN n.NCMA_INICIO_VIGENCIA AND COALESCE(n.NCMA_FIM_VIGENCIA, :data)
              AND :data BETWEEN ct.CLTR_INICIO_VIGENCIA AND COALESCE(ct.CLTR_FIM_VIGENCIA, :data)
            ORDER BY red_cbs DESC, ct.CLTR_CD
            """,
            {"ncm": ncm, "data": data},
        ).fetchall()

        validos: List[Tuple[str, str, str, Decimal]] = []
        for r in rows:
            if self._validar_ncm_contra_anexo(ncm, int(r["cltr_id"]), data):
                validos.append(
                    (
                        str(r["cst"]),
                        str(r["cclasstrib"]),
                        str(r["descricao"]),
                        to_decimal(r["red_cbs"]) or ZERO,
                    )
                )
        return validos

    def _validar_ncm_contra_anexo(self, ncm: str, id_cltr: int, data: str) -> bool:
        """
        Implementa exatamente a tabela-verdade `A, E, S` de `NcmAplicavelService.java`:
        Rejeita quando `!A` ou quando `(E e !S)`. Classificação sem anexo aceita qualquer NCM.
        """
        tem_anexo = self.conn.execute(
            """
            SELECT 1 FROM NCM_APLICAVEL n
            WHERE n.NCMA_CLTR_ID = :id_cltr
              AND :data BETWEEN n.NCMA_INICIO_VIGENCIA AND COALESCE(n.NCMA_FIM_VIGENCIA, :data)
            LIMIT 1
            """,
            {"id_cltr": id_cltr, "data": data},
        ).fetchone()
        if not tem_anexo:
            return True
        if not ncm or len(ncm) != 8:
            return False

        pred_a = (
            self.conn.execute(
                """
                SELECT 1 FROM NCM_APLICAVEL n
                WHERE n.NCMA_NCM_CD = SUBSTR(:ncm, 1, LENGTH(n.NCMA_NCM_CD))
                  AND n.NCMA_CLTR_ID = :id_cltr
                  AND :data BETWEEN n.NCMA_INICIO_VIGENCIA AND COALESCE(n.NCMA_FIM_VIGENCIA, :data)
                LIMIT 1
                """,
                {"ncm": ncm, "id_cltr": id_cltr, "data": data},
            ).fetchone()
            is not None
        )
        if not pred_a:
            return False

        pred_e = (
            self.conn.execute(
                """
                SELECT 1 FROM EXCECAO_NCM_APLICAVEL e
                JOIN NCM_APLICAVEL n ON e.ENCM_NCMA_ID = n.NCMA_ID
                WHERE n.NCMA_NCM_CD = SUBSTR(:ncm, 1, LENGTH(n.NCMA_NCM_CD))
                  AND e.ENCM_NCM_CD = SUBSTR(:ncm, 1, LENGTH(e.ENCM_NCM_CD))
                  AND n.NCMA_CLTR_ID = :id_cltr
                  AND :data BETWEEN e.ENCM_INICIO_VIGENCIA AND COALESCE(e.ENCM_FIM_VIGENCIA, :data)
                LIMIT 1
                """,
                {"ncm": ncm, "id_cltr": id_cltr, "data": data},
            ).fetchone()
            is not None
        )
        if not pred_e:
            return True

        pred_s = (
            self.conn.execute(
                """
                SELECT 1 FROM NCM_APLICAVEL n
                LEFT JOIN EXCECAO_NCM_APLICAVEL e ON e.ENCM_NCMA_ID = n.NCMA_ID
                WHERE n.NCMA_NCM_CD = SUBSTR(:ncm, 1, LENGTH(n.NCMA_NCM_CD))
                  AND n.NCMA_CLTR_ID = :id_cltr
                  AND :data BETWEEN n.NCMA_INICIO_VIGENCIA AND COALESCE(n.NCMA_FIM_VIGENCIA, :data)
                  AND (e.ENCM_ID IS NULL OR :data NOT BETWEEN e.ENCM_INICIO_VIGENCIA AND COALESCE(e.ENCM_FIM_VIGENCIA, :data))
                LIMIT 1
                """,
                {"ncm": ncm, "id_cltr": id_cltr, "data": data},
            ).fetchone()
            is not None
        )
        return pred_s

    def existe_incidencia_imposto_seletivo(self, ncm: str, data: str) -> bool:
        """Verifica em `ALIQUOTA_AD_VALOREM_PRODUTO` / `ALIQUOTA_AD_REM_PRODUTO` se a NCM tem IS."""
        if not ncm or len(ncm) != 8:
            return False
        adv = self.conn.execute(
            """
            SELECT 1 FROM ALIQUOTA_AD_VALOREM_PRODUTO a
            JOIN ALIQUOTA_AD_VALOREM av ON av.AADV_ID = a.AAVP_AADV_ID
            WHERE a.AAVP_NCM_CD = SUBSTR(:ncm, 1, LENGTH(a.AAVP_NCM_CD))
              AND av.AADV_TBTO_ID = 1
              AND :data BETWEEN a.AAVP_INICIO_VIGENCIA AND COALESCE(a.AAVP_FIM_VIGENCIA, :data)
              AND NOT EXISTS (
                  SELECT 1 FROM EXCECAO_AD_VALOREM_PRODUTO e
                  WHERE e.EAVP_AAVP_ID = a.AAVP_ID
                    AND e.EAVP_NCM_CD = SUBSTR(:ncm, 1, LENGTH(e.EAVP_NCM_CD))
                    AND :data BETWEEN e.EAVP_INICIO_VIGENCIA AND COALESCE(e.EAVP_FIM_VIGENCIA, :data)
              )
            LIMIT 1
            """,
            {"ncm": ncm, "data": data},
        ).fetchone()
        if adv:
            return True
        adr = self.conn.execute(
            """
            SELECT 1 FROM ALIQUOTA_AD_REM_PRODUTO a
            JOIN ALIQUOTA_AD_REM ar ON ar.AARE_ID = a.AARP_AARE_ID
            WHERE a.AARP_NCM_CD = SUBSTR(:ncm, 1, LENGTH(a.AARP_NCM_CD))
              AND ar.AARE_TBTO_ID = 1
              AND :data BETWEEN a.AARP_INICIO_VIGENCIA AND COALESCE(a.AARP_FIM_VIGENCIA, :data)
            LIMIT 1
            """,
            {"ncm": ncm, "data": data},
        ).fetchone()
        return adr is not None

    def _buscar_dados_classificacao(self, cclasstrib: str, data: str) -> Optional[sqlite3.Row]:
        return self.conn.execute(
            """
            SELECT
                ct.CLTR_ID,
                ct.CLTR_CD,
                ct.CLTR_DESCRICAO,
                ct.CLTR_MEMORIA_CALCULO,
                ct.CLTR_TIPO_ALIQUOTA,
                st.SITR_ID,
                st.SITR_CD,
                st.SITR_IND_GIBSCBS,
                st.SITR_IND_GRED,
                st.SITR_IND_GDIF,
                tt.TRTR_ID,
                tt.TRTR_DESCRICAO,
                tt.TRTR_EXPRESSAO_ALIQUOTA,
                tt.TRTR_EXPRESSAO_ALIQUOTA_EFETIVA,
                tt.TRTR_EXPRESSAO_BASE_CALCULO,
                tt.TRTR_EXPRESSAO_TRIBUTO_CALCULADO,
                tt.TRTR_EXPRESSAO_TRIBUTO_DEVIDO,
                tt.TRTR_EXPRESSAO_PERCENTUAL_DIFERIMENTO,
                tt.TRTR_EXPRESSAO_VALOR_DIFERIMENTO,
                tt.TRTR_IN_POSSUI_PERCENTUAL_REDUCAO,
                tt.TRTR_IN_EXIGE_GRUPO_DESONERACAO,
                tt.TRTR_IN_POSSUI_MONOFASIA,
                tt.TRTR_IN_POSSUI_AJUSTE,
                fl.FDLG_TEXTO_CURTO AS norma_curta
            FROM CLASSIFICACAO_TRIBUTARIA ct
            JOIN SITUACAO_TRIBUTARIA st ON st.SITR_ID = ct.CLTR_SITR_ID
            JOIN TRIBUTO_SITUACAO_TRIBUTARIA tst ON tst.TRST_SITR_ID = st.SITR_ID AND tst.TRST_TBTO_ID = 2
            JOIN TRATAMENTO_CLASSIFICACAO tc ON tc.TRCL_CLTR_ID = ct.CLTR_ID
            JOIN TRATAMENTO_TRIBUTARIO tt ON tt.TRTR_ID = tc.TRCL_TRTR_ID
            LEFT JOIN FUNDAMENTACAO_CLASSIFICACAO fc
                ON fc.FDCL_CLTR_ID = ct.CLTR_ID
                AND :data BETWEEN fc.FDCL_INICIO_VIGENCIA AND COALESCE(fc.FDCL_FIM_VIGENCIA, :data)
            LEFT JOIN FUNDAMENTACAO_LEGAL fl ON fl.FDLG_ID = fc.FDCL_FDLG_ID
            WHERE ct.CLTR_CD = :codigo
              AND :data BETWEEN ct.CLTR_INICIO_VIGENCIA AND COALESCE(ct.CLTR_FIM_VIGENCIA, :data)
              AND :data BETWEEN st.SITR_INICIO_VIGENCIA AND COALESCE(st.SITR_FIM_VIGENCIA, :data)
              AND :data BETWEEN tst.TRST_INICIO_VIGENCIA AND COALESCE(tst.TRST_FIM_VIGENCIA, :data)
              AND :data BETWEEN tc.TRCL_INICIO_VIGENCIA AND COALESCE(tc.TRCL_FIM_VIGENCIA, :data)
              AND :data BETWEEN tt.TRTR_INICIO_VIGENCIA AND COALESCE(tt.TRTR_FIM_VIGENCIA, :data)
            LIMIT 1
            """,
            {"codigo": cclasstrib, "data": data},
        ).fetchone()

    def _buscar_percentual_reducao(self, cltr_id: int, tributo_id: int, data: str) -> Decimal:
        row = self.conn.execute(
            """
            SELECT PERE_VALOR FROM PERCENTUAL_REDUCAO
            WHERE PERE_CLTR_ID = :cltr_id
              AND PERE_TBTO_ID = :tbto_id
              AND :data BETWEEN PERE_INICIO_VIGENCIA AND COALESCE(PERE_FIM_VIGENCIA, :data)
            LIMIT 1
            """,
            {"cltr_id": cltr_id, "tbto_id": tributo_id, "data": data},
        ).fetchone()
        return to_decimal(row["PERE_VALOR"]) if row and row["PERE_VALOR"] is not None else ZERO

    def _buscar_aliquota_banco(self, tributo_id: int, codigo_uf: Optional[int], codigo_mun: Optional[int], data: str) -> Decimal:
        """Busca alíquota padrão/referência vigente no banco (ex: 2026: CBS=0.9, IBSUF=0.1, IBSMun=0.0)."""
        row = self.conn.execute(
            """
            SELECT r.ALRE_VALOR, p.ALPA_VALOR, p.ALPA_FORMA_APLICACAO
            FROM ALIQUOTA_REFERENCIA r
            LEFT JOIN ALIQUOTA_PADRAO p
                ON p.ALPA_ALRE_ID = r.ALRE_ID
                AND ((:mun IS NULL AND p.ALPA_MUNI_CD IS NULL) OR p.ALPA_MUNI_CD = :mun)
                AND ((:uf IS NULL AND p.ALPA_UF_CD IS NULL) OR p.ALPA_UF_CD = :uf)
                AND :data BETWEEN p.ALPA_INICIO_VIGENCIA AND COALESCE(p.ALPA_FIM_VIGENCIA, :data)
            WHERE r.ALRE_TBTO_ID = :tbto_id
              AND :data BETWEEN r.ALRE_INICIO_VIGENCIA AND COALESCE(r.ALRE_FIM_VIGENCIA, :data)
            LIMIT 1
            """,
            {"tbto_id": tributo_id, "uf": codigo_uf, "mun": codigo_mun, "data": data},
        ).fetchone()
        if not row:
            return ZERO
        val_ref = to_decimal(row["ALRE_VALOR"]) or ZERO
        val_pad = to_decimal(row["ALPA_VALOR"], None)
        forma = row["ALPA_FORMA_APLICACAO"]
        if val_pad is None:
            return val_ref
        if forma == "ACRESCIMO":
            return somar(val_ref, val_pad) or ZERO
        if forma == "DECRESCIMO":
            return subtrair(val_ref, val_pad) or ZERO
        return val_pad

    def _buscar_aliquota_fixa(self, tributo_id: int, cltr_id: int, data: str) -> Optional[Decimal]:
        row = self.conn.execute(
            """
            SELECT AADV_VALOR FROM ALIQUOTA_AD_VALOREM
            WHERE AADV_TBTO_ID = :tbto_id AND AADV_CLTR_ID = :cltr_id
              AND :data BETWEEN AADV_INICIO_VIGENCIA AND COALESCE(AADV_FIM_VIGENCIA, :data)
            LIMIT 1
            """,
            {"tbto_id": tributo_id, "cltr_id": cltr_id, "data": data},
        ).fetchone()
        return to_decimal(row["AADV_VALOR"], None) if row and row["AADV_VALOR"] is not None else None

    def _calcular_tributo_individual(
        self,
        tributo_id: int,
        dados_cltr: sqlite3.Row,
        base_calculo_informada: Decimal,
        quantidade: Decimal,
        unidade: str,
        imposto_seletivo_calculado: Decimal,
        aliquota_nominal_pct: Optional[Decimal],
        codigo_uf: Optional[int],
        codigo_mun: Optional[int],
        data: str,
    ) -> ResultadoTributoUnitario:
        """
        Port exato de `CalculoCbsIbsService.calcularCbsIbs`:
        - Avalia expressaoAliquota -> publicarAliquota (4 casas)
        - Avalia expressaoAliquotaEfetiva -> publicarAliquota (4 casas)
        - Avalia expressaoBaseCalculo -> arredondarValorFiscal (2 casas)
        - Avalia expressaoTributoCalculado -> arredondarValorFiscal (2 casas)
        - Avalia diferimento / tributoDevido -> arredondarValorFiscal (2 casas)
        """
        if not bool(dados_cltr["SITR_IND_GIBSCBS"]) and not bool(dados_cltr["TRTR_IN_POSSUI_MONOFASIA"]):
            return ResultadoTributoUnitario(
                tributo_id=tributo_id,
                aliquota_nominal_pct=ZERO,
                percentual_reducao_pct=ZERO,
                aliquota_efetiva_pct=ZERO,
                base_calculo=ZERO,
                tributo_calculado=ZERO,
                percentual_diferimento_pct=ZERO,
                valor_diferimento=ZERO,
                tributo_devido=ZERO,
                memoria_calculo="Operação sem destaque de grupo IBS/CBS (isenção/imunidade/não incidência).",
            )

        cltr_id = int(dados_cltr["CLTR_ID"])
        codigo_cltr = str(dados_cltr["CLTR_CD"])
        possui_reducao = bool(dados_cltr["TRTR_IN_POSSUI_PERCENTUAL_REDUCAO"])
        possui_monofasia = bool(dados_cltr["TRTR_IN_POSSUI_MONOFASIA"])
        exige_desoneracao = bool(dados_cltr["TRTR_IN_EXIGE_GRUPO_DESONERACAO"])

        perc_reducao_pct = self._buscar_percentual_reducao(cltr_id, tributo_id, data) if possui_reducao else ZERO
        valor_perc_reducao = percentual_para_fracao(perc_reducao_pct) or ZERO

        tipo_aliquota = "Padrão" if codigo_cltr == "510001" else str(dados_cltr["CLTR_TIPO_ALIQUOTA"] or "Padrão")
        aliquota_dividida_por_cem = False
        aliquota_informada_aplicada = False
        valor_aliquota = ZERO
        val_ad_rem_principal = ZERO
        val_ad_rem_secundaria = ZERO
        p_bio = ZERO
        p_dif_var = ZERO
        var_pp = ZERO

        if tipo_aliquota in ("Padrão", "Uniforme nacional (referência)"):
            if aliquota_nominal_pct is not None:
                valor_aliquota = percentual_para_fracao(aliquota_nominal_pct) or ZERO
                aliquota_informada_aplicada = True
            else:
                aliq_db = self._buscar_aliquota_banco(tributo_id, codigo_uf, codigo_mun, data)
                valor_aliquota = percentual_para_fracao(aliq_db) or ZERO
            aliquota_dividida_por_cem = True
        elif tipo_aliquota == "Uniforme setorial":
            if possui_monofasia:
                val_ad_rem_principal = ALIQUOTA_GASOLINA_A
                val_ad_rem_secundaria = ALIQUOTA_EAC
                p_bio = percentual_para_fracao(PBIO) or ZERO
                p_dif_var = percentual_para_fracao(PDIF_PADRAO) or ZERO
                var_pp = VARIACAO_EAC
            else:
                aliq_fixa = self._buscar_aliquota_fixa(tributo_id, cltr_id, data)
                aliq_uso = aliquota_nominal_pct if aliquota_nominal_pct is not None else (aliq_fixa or ZERO)
                valor_aliquota = percentual_para_fracao(aliq_uso) or ZERO
                aliquota_informada_aplicada = aliquota_nominal_pct is not None
                aliquota_dividida_por_cem = True
        elif tipo_aliquota == "Fixa":
            aliq_fixa = self._buscar_aliquota_fixa(tributo_id, cltr_id, data)
            aliq_uso = aliquota_nominal_pct if aliquota_nominal_pct is not None else (aliq_fixa or ZERO)
            valor_aliquota = percentual_para_fracao(aliq_uso) or ZERO
            aliquota_informada_aplicada = aliquota_nominal_pct is not None
            aliquota_dividida_por_cem = True
        else:  # "Sem alíquota" ou outros
            if aliquota_nominal_pct is not None and tipo_aliquota != "Sem alíquota":
                valor_aliquota = percentual_para_fracao(aliquota_nominal_pct) or ZERO
                aliquota_informada_aplicada = True
                aliquota_dividida_por_cem = True
            else:
                valor_aliquota = ZERO

        expr_aliquota = str(dados_cltr["TRTR_EXPRESSAO_ALIQUOTA"] or "").strip()
        expr_aliquota_efetiva = str(dados_cltr["TRTR_EXPRESSAO_ALIQUOTA_EFETIVA"] or "").strip()
        expr_bc = str(dados_cltr["TRTR_EXPRESSAO_BASE_CALCULO"] or "").strip()
        expr_trib_calc = str(dados_cltr["TRTR_EXPRESSAO_TRIBUTO_CALCULADO"] or "").strip()
        expr_trib_devido = str(dados_cltr["TRTR_EXPRESSAO_TRIBUTO_DEVIDO"] or "").strip()
        expr_p_dif = str(dados_cltr["TRTR_EXPRESSAO_PERCENTUAL_DIFERIMENTO"] or "").strip()
        expr_v_dif = str(dados_cltr["TRTR_EXPRESSAO_VALOR_DIFERIMENTO"] or "").strip()

        usa_var_aliquota = bool(re.search(r"\baliquota\b", expr_aliquota))
        variaveis_base: Dict[str, Decimal] = {
            "aliquota": valor_aliquota,
            "quantidade": quantidade,
            "percentualReducao": valor_perc_reducao,
            "pRedutorCompraGov": ZERO,
            "aliquotaPadraoOuReferencia": ZERO,
            "aliquotaReferencia": ZERO,
            "aliquotaAdValorem": ZERO,
            "aliquotaAdRem": ZERO,
            "ajuste": ZERO,
            "redutor": ZERO,
            "aliquotaAdRemPrincipal": val_ad_rem_principal,
            "aliquotaAdRemSecundaria": val_ad_rem_secundaria,
            "variacaoPontoPercentual": var_pp,
            "pBio": p_bio,
            "percentualDiferimento": p_dif_var,
            "baseCalculoInformada": base_calculo_informada,
            "impostoSeletivoInformado": ZERO,
            "impostoSeletivoCalculado": imposto_seletivo_calculado,
        }

        if aliquota_informada_aplicada and not usa_var_aliquota and not exige_desoneracao and expr_aliquota != "0":
            res_aliquota = valor_aliquota
        elif expr_aliquota:
            res_aliquota = avaliar_expressao(expr_aliquota, variaveis_base)
        else:
            res_aliquota = valor_aliquota

        if aliquota_dividida_por_cem:
            res_aliquota = publicar_aliquota(res_aliquota) or ZERO

        variaveis_base["aliquota"] = res_aliquota

        if expr_aliquota_efetiva:
            res_aliquota_efetiva = avaliar_expressao(expr_aliquota_efetiva, variaveis_base)
            if aliquota_dividida_por_cem:
                res_aliquota_efetiva = publicar_aliquota(res_aliquota_efetiva) or ZERO
        else:
            res_aliquota_efetiva = res_aliquota

        variaveis_base["aliquotaEfetiva"] = res_aliquota_efetiva

        res_bc = avaliar_expressao(expr_bc, variaveis_base) if expr_bc else base_calculo_informada
        if not possui_monofasia:
            res_bc = arredondar_valor_fiscal(res_bc) or ZERO
        if res_bc < ZERO:
            res_bc = ZERO
        variaveis_base["baseCalculo"] = res_bc

        trib_calc_exato = avaliar_expressao(expr_trib_calc, variaveis_base) if expr_trib_calc else ZERO
        res_trib_calc = arredondar_valor_fiscal(trib_calc_exato) or ZERO
        variaveis_base["tributoCalculado"] = res_trib_calc

        res_trib_devido = (
            arredondar_valor_fiscal(avaliar_expressao(expr_trib_devido, variaveis_base)) or ZERO
            if expr_trib_devido
            else res_trib_calc
        )

        res_p_dif_pct = ZERO
        res_v_dif = ZERO
        if expr_p_dif and expr_v_dif:
            p_dif_frac = publicar_aliquota(avaliar_expressao(expr_p_dif, variaveis_base)) or ZERO
            res_p_dif_pct = fracao_para_percentual(p_dif_frac) or ZERO
            vars_dif = dict(variaveis_base)
            vars_dif["percentualDiferimento"] = p_dif_frac
            vars_dif["tributoCalculado"] = trib_calc_exato
            res_v_dif = arredondar_valor_fiscal(avaliar_expressao(expr_v_dif, vars_dif)) or ZERO
            res_trib_devido = subtrair(res_trib_calc, res_v_dif) or ZERO
            if res_trib_devido < ZERO:
                res_trib_devido = ZERO

        if exige_desoneracao:
            res_trib_calc = ZERO
            res_trib_devido = ZERO
            aliq_pub_pct = ZERO
            aliq_efet_pub_pct = ZERO
        else:
            aliq_pub_pct = (
                (fracao_para_percentual(res_aliquota) or ZERO) if aliquota_dividida_por_cem else res_aliquota
            )
            aliq_efet_pub_pct = (
                (fracao_para_percentual(res_aliquota_efetiva) or ZERO)
                if aliquota_dividida_por_cem
                else res_aliquota_efetiva
            )

        # Memória de cálculo oficial (MemoriaCalculoService)
        template_mem = str(dados_cltr["CLTR_MEMORIA_CALCULO"] or "")
        mapa_tokens = {
            "[norma]": str(dados_cltr["norma_curta"] or "LC 214/2025"),
            "[tratamento]": str(dados_cltr["TRTR_DESCRICAO"] or ""),
            "[base_calculo]": formatar_moeda_br(res_bc),
            "[aliquota_ad_valorem]": formatar_percentual_br(aliq_pub_pct),
            "[aliquota_ad_rem]": formatar_percentual_br(ZERO),
            "[quantidade]": str(quantidade),
            "[unidade]": unidade,
            "[percentual_reducao]": formatar_percentual_br(perc_reducao_pct),
            "[percentual_diferimento]": formatar_percentual_br(res_p_dif_pct),
            "[valor_diferimento]": formatar_moeda_br(res_v_dif),
            "[aliquota_desoneracao]": formatar_percentual_br(ZERO),
            "[montante_desoneracao]": formatar_moeda_br(ZERO),
        }
        mem_txt = template_mem
        for k, v in mapa_tokens.items():
            mem_txt = mem_txt.replace(k, v)

        return ResultadoTributoUnitario(
            tributo_id=tributo_id,
            aliquota_nominal_pct=arredondar_aliquota_publicada(aliq_pub_pct) or ZERO,
            percentual_reducao_pct=arredondar_aliquota_publicada(perc_reducao_pct) or ZERO,
            aliquota_efetiva_pct=arredondar_aliquota_publicada(aliq_efet_pub_pct) or ZERO,
            base_calculo=res_bc,
            tributo_calculado=res_trib_calc,
            percentual_diferimento_pct=arredondar_aliquota_publicada(res_p_dif_pct) or ZERO,
            valor_diferimento=res_v_dif,
            tributo_devido=res_trib_devido,
            memoria_calculo=mem_txt,
        )

    def processar_item(self, item: ItemNFeExtraido, params: ParametrosSimulacaoRTC) -> RegistroCalculadoSimRT:
        """
        Executa todo o pipeline oficial de cálculo para um item de NF-e e gera os 3 blocos
        completos da planilha `Sim. RT`.
        """
        data_sim = params.data_fato_gerador or "2027-01-01"
        ano_sim = int(data_sim[:4]) if len(data_sim) >= 4 and data_sim[:4].isdigit() else 2027
        natureza = NATUREZA_SERVICO if (item.nbs and not item.ncm) else NATUREZA_BEM

        # 1. Base Oficial RTC sem os tributos atuais (usa ano=2026 no BaseCalculoUnificada para
        #    desonerar exatamente ICMS, FCP, ISSQN, PIS e COFINS destacados no XML de origem!)
        componentes = dict(item.componentes_base_calculo())
        componentes["vIS"] = ZERO
        bc_unificada_2026 = calcular_base_unificada_publicada(
            componentes=componentes,
            ano=2026,
            natureza=natureza,
            tipo_documento=item.modelo,
        )
        preco_liquido_rtc = bc_unificada_2026.base_rg
        if preco_liquido_rtc < ZERO:
            preco_liquido_rtc = ZERO

        # Preço Bruto de mercadoria/operação antes de somar IPI/ST por fora
        preco_bruto_op = arredondar_valor_fiscal(
            (item.v_prod + item.v_frete + item.v_seg + item.v_outro + item.v_ii) - item.v_desc
        ) or ZERO

        # 2. Enquadramento tributário oficial (CST e cClassTrib)
        avisos: List[str] = []
        ncm_desc = self.buscar_descricao_ncm(item.ncm)
        sugestoes = self.sugerir_classificacoes_por_ncm(item.ncm, data_sim)
        sugestoes_fmt = "; ".join(
            f"{c_cst}/{c_cod} (-{formatar_percentual_br(red)}%): {desc[:55]}"
            for c_cst, c_cod, desc, red in sugestoes
            if c_cod != "000001"
        )

        if params.usar_cclasstrib_do_xml and item.xml_cclasstrib:
            cclasstrib_uso = item.xml_cclasstrib.zfill(6)
            cst_uso = item.xml_cst_ibscbs.zfill(3) if item.xml_cst_ibscbs else params.cst_padrao.zfill(3)
        else:
            cclasstrib_uso = params.cclasstrib_padrao.zfill(6)
            cst_uso = params.cst_padrao.zfill(3)

        if (
            params.aplicar_beneficio_ncm_automatico
            and cclasstrib_uso == "000001"
            and sugestoes
        ):
            # Escolhe a sugestão de maior redução válida para a NCM
            melhor_cst, melhor_cod, melhor_desc, melhor_red = sugestoes[0]
            if melhor_red > ZERO:
                cst_uso = melhor_cst
                cclasstrib_uso = melhor_cod
                avisos.append(
                    f"Aplicado automaticamente cClassTrib {melhor_cod} (redução {formatar_percentual_br(melhor_red)}%) vinculado à NCM {item.ncm}."
                )

        dados_cltr = self._buscar_dados_classificacao(cclasstrib_uso, data_sim)
        if dados_cltr is None:
            avisos.append(
                f"cClassTrib '{cclasstrib_uso}' não vigente em {data_sim}; aplicado regime integral '000001'."
            )
            cclasstrib_uso = "000001"
            cst_uso = "000"
            dados_cltr = self._buscar_dados_classificacao("000001", data_sim)

        assert dados_cltr is not None
        cst_uso = str(dados_cltr["SITR_CD"])

        # Validação do vínculo NCM x Anexo (NcmAplicavelService)
        estado_rtc = "CALCULO_SIMULADO" if ano_sim >= 2027 else "CALCULADO"
        if not self._validar_ncm_contra_anexo(item.ncm, int(dados_cltr["CLTR_ID"]), data_sim):
            estado_rtc = "ALERTA_VINCULO_NCM"
            avisos.append(
                f"REG-011: NCM {item.ncm} não consta no anexo vigente da cClassTrib {cclasstrib_uso}."
            )

        # 3. Verificação e cálculo do Imposto Seletivo (IS)
        incide_is = self.existe_incidencia_imposto_seletivo(item.ncm, data_sim)
        v_is_calculado = ZERO
        if incide_is:
            aliq_is_pct = item.xml_p_is if item.xml_p_is > ZERO else params.aliquota_is_ad_valorem_padrao
            if aliq_is_pct > ZERO:
                aliq_is_frac = publicar_aliquota(percentual_para_fracao(aliq_is_pct)) or ZERO
                v_is_calculado = arredondar_valor_fiscal(multiplicar(preco_liquido_rtc, aliq_is_frac)) or ZERO
            else:
                avisos.append(
                    f"Atenção: NCM {item.ncm} possui incidência de Imposto Seletivo (IS) a partir de 2027 (alíquota nominal IS = 0,00%)."
                )

        # 4. Alíquotas nominais (2026 usa banco se não for simulação 2027+; 2027+ usa nominais configuradas)
        aliq_cbs_in = params.aliquota_cbs_nominal if ano_sim >= 2027 else None
        aliq_ibs_uf_in = params.aliquota_ibs_uf_nominal if ano_sim >= 2027 else None
        aliq_ibs_mun_in = params.aliquota_ibs_mun_nominal if ano_sim >= 2027 else None

        uf_cod_row = self.conn.execute("SELECT UF_CD FROM UF WHERE UF_SIGLA = ?", (item.dest_uf or item.emit_uf,)).fetchone()
        cod_uf = int(uf_cod_row["UF_CD"]) if uf_cod_row else None
        cod_mun = item.dest_cmun or item.emit_cmun

        res_cbs = self._calcular_tributo_individual(
            tributo_id=TBTO_CBS,
            dados_cltr=dados_cltr,
            base_calculo_informada=preco_liquido_rtc,
            quantidade=item.q_trib,
            unidade=item.u_trib,
            imposto_seletivo_calculado=v_is_calculado,
            aliquota_nominal_pct=aliq_cbs_in,
            codigo_uf=None,
            codigo_mun=None,
            data=data_sim,
        )
        res_ibs_uf = self._calcular_tributo_individual(
            tributo_id=TBTO_IBS_UF,
            dados_cltr=dados_cltr,
            base_calculo_informada=preco_liquido_rtc,
            quantidade=item.q_trib,
            unidade=item.u_trib,
            imposto_seletivo_calculado=v_is_calculado,
            aliquota_nominal_pct=aliq_ibs_uf_in,
            codigo_uf=cod_uf,
            codigo_mun=None,
            data=data_sim,
        )
        res_ibs_mun = self._calcular_tributo_individual(
            tributo_id=TBTO_IBS_MUN,
            dados_cltr=dados_cltr,
            base_calculo_informada=preco_liquido_rtc,
            quantidade=item.q_trib,
            unidade=item.u_trib,
            imposto_seletivo_calculado=v_is_calculado,
            aliquota_nominal_pct=aliq_ibs_mun_in,
            codigo_uf=None,
            codigo_mun=cod_mun,
            data=data_sim,
        )

        # Soma dos publicados (Regra UB54a-10 da ADR003: vIBS = vIBSUF + vIBSMun)
        v_ibs_total = somar(res_ibs_uf.tributo_devido, res_ibs_mun.tributo_devido) or ZERO
        v_dif_total = (
            (somar(res_cbs.valor_diferimento, res_ibs_uf.valor_diferimento) or ZERO)
            + res_ibs_mun.valor_diferimento
        )
        vbc_rtc = res_cbs.base_calculo

        # 5. Montagem dos 3 Blocos da Planilha "Sim. RT"
        aliq_icms_frac = percentual_para_fracao(item.p_icms) or ZERO
        aliq_ipi_frac = percentual_para_fracao(item.p_ipi) or ZERO
        aliq_pis_frac = percentual_para_fracao(item.p_pis) or ZERO
        aliq_cofins_frac = percentual_para_fracao(item.p_cofins) or ZERO

        qtde_sim = UM
        atual_preco_total_liq = arredondar_valor_fiscal(
            multiplicar(somar(preco_liquido_rtc, item.v_ipi), qtde_sim)
        ) or ZERO
        atual_valor_total_nf = arredondar_valor_fiscal(
            preco_bruto_op + item.v_ipi + item.v_icms_st + item.v_fcp_st
        ) or ZERO

        # Alíquotas efetivas em fração para as colunas da planilha (ex: 11,34% -> 0.1134, 0,10% -> 0.0010)
        aliq_cbs_efet_frac = percentual_para_fracao(res_cbs.aliquota_efetiva_pct) or ZERO
        aliq_ibs_efet_pct = somar(res_ibs_uf.aliquota_efetiva_pct, res_ibs_mun.aliquota_efetiva_pct) or ZERO
        aliq_ibs_efet_frac = percentual_para_fracao(aliq_ibs_efet_pct) or ZERO

        # BLOCO 2: REGIME 2027 - REFORMA TRIBUTÁRIA (COM ICMS)
        r27_preco_liquido = preco_liquido_rtc
        fator_icms = subtrair(UM, aliq_icms_frac) or UM
        if ZERO < aliq_icms_frac < UM:
            r27_preco_com_icms = arredondar_valor_fiscal(dividir(r27_preco_liquido, fator_icms)) or ZERO
        else:
            r27_preco_com_icms = r27_preco_liquido

        r27_vl_ipi = arredondar_valor_fiscal(multiplicar(r27_preco_liquido, aliq_ipi_frac)) or ZERO
        r27_vl_cbs = res_cbs.tributo_devido
        r27_vl_ibs = v_ibs_total

        soma_base_r27 = (r27_preco_com_icms + r27_vl_ipi + r27_vl_cbs + r27_vl_ibs + v_is_calculado)
        r27_vl_icms = arredondar_valor_fiscal(multiplicar(soma_base_r27, aliq_icms_frac)) or ZERO
        r27_preco_total = arredondar_valor_fiscal(multiplicar(soma_base_r27, qtde_sim)) or ZERO

        # BLOCO 3: REGIME 2027 - REFORMA TRIBUTÁRIA - PREÇO LÍQUIDO
        r27_liq_preco_liquido = preco_liquido_rtc
        r27_liq_vl_ipi = arredondar_valor_fiscal(multiplicar(r27_liq_preco_liquido, aliq_ipi_frac)) or ZERO
        r27_liq_vl_cbs = res_cbs.tributo_devido
        r27_liq_vl_ibs = v_ibs_total

        soma_base_r27_liq = (r27_liq_preco_liquido + r27_liq_vl_ipi + r27_liq_vl_cbs + r27_liq_vl_ibs + v_is_calculado)
        r27_liq_vl_icms = arredondar_valor_fiscal(multiplicar(soma_base_r27_liq, aliq_icms_frac)) or ZERO
        r27_liq_preco_total = arredondar_valor_fiscal(soma_base_r27_liq) or ZERO

        # Indicadores comparativos (Impacto no preço total faturado ao cliente)
        var_rs = subtrair(r27_preco_total, atual_valor_total_nf) or ZERO
        var_pct = (
            (dividir(var_rs, atual_valor_total_nf) or ZERO).quantize(Decimal("0.0001"))
            if atual_valor_total_nf > ZERO
            else ZERO
        )

        chave_base = item.chave_nfe or f"{item.emit_cnpj_cpf}_{item.serie}_{item.numero_nf}_{item.arquivo_origem}"
        chave_unica = f"{chave_base}_{item.n_item}"

        item_label = item.x_prod if item.x_prod else item.c_prod
        memoria_completa = (
            f"CBS: {res_cbs.memoria_calculo} | "
            f"IBS UF: {formatar_percentual_br(res_ibs_uf.aliquota_efetiva_pct)}% (R$ {formatar_moeda_br(res_ibs_uf.tributo_devido)}) | "
            f"IBS Mun: {formatar_percentual_br(res_ibs_mun.aliquota_efetiva_pct)}% (R$ {formatar_moeda_br(res_ibs_mun.tributo_devido)})"
        )

        return RegistroCalculadoSimRT(
            chave_unica_item=chave_unica,
            arquivo_origem=item.arquivo_origem,
            chave_nfe=item.chave_nfe,
            modelo=item.modelo,
            serie=item.serie,
            numero_nf=item.numero_nf,
            data_emissao=item.data_emissao,
            natureza_operacao=item.natureza_operacao,
            emit_cnpj_cpf=item.emit_cnpj_cpf,
            emit_nome=item.emit_nome,
            emit_uf=item.emit_uf,
            dest_cnpj_cpf=item.dest_cnpj_cpf,
            dest_nome=item.dest_nome,
            dest_uf=item.dest_uf,
            dest_municipio=item.dest_municipio,
            dest_cmun=item.dest_cmun,
            n_item=item.n_item,
            c_prod=item.c_prod,
            x_prod=item.x_prod,
            inf_ad_prod=item.inf_ad_prod,
            ncm=item.ncm,
            ncm_descricao_rfb=ncm_desc,
            cfop=item.cfop,
            u_com=item.u_com,
            q_com_xml=item.q_com,
            v_un_com_xml=item.v_un_com,
            data_simulacao_rtc=data_sim,
            cst_rtc=cst_uso,
            cclasstrib_rtc=cclasstrib_uso,
            cclasstrib_descricao=str(dados_cltr["CLTR_DESCRICAO"] or ""),
            tratamento_descricao=str(dados_cltr["TRTR_DESCRICAO"] or ""),
            fundamentacao_legal=str(dados_cltr["norma_curta"] or "LC 214/2025"),
            estado_calculo_rtc=estado_rtc,
            sugestoes_cclasstrib_ncm=sugestoes_fmt,
            incide_imposto_seletivo=incide_is,
            avisos_rtc=" | ".join(avisos),
            memoria_calculo_rtc=memoria_completa,
            xml_vbc_ibscbs_2026=item.xml_vbc_ibscbs,
            xml_vcbs_2026=item.xml_v_cbs,
            xml_vibs_2026=item.xml_v_ibs,
            item_codigo_sim=item_label,
            cst_icms_sim=item.cst_icms_completo,
            atual_preco_liquido=preco_liquido_rtc,
            atual_qtde=qtde_sim,
            atual_preco_bruto=preco_bruto_op,
            atual_aliq_icms=aliq_icms_frac,
            atual_vl_icms=item.v_icms,
            atual_aliq_ipi=aliq_ipi_frac,
            atual_vl_ipi=item.v_ipi,
            atual_aliq_pis=aliq_pis_frac,
            atual_vl_pis=item.v_pis,
            atual_aliq_cofins=aliq_cofins_frac,
            atual_vl_cofins=item.v_cofins,
            atual_preco_total_liq=atual_preco_total_liq,
            atual_valor_total_nf_item=atual_valor_total_nf,
            rtc_vbc_ibscbs=vbc_rtc,
            rtc_p_red_cbs_pct=res_cbs.percentual_reducao_pct,
            rtc_p_aliq_efet_cbs_pct=res_cbs.aliquota_efetiva_pct,
            rtc_v_cbs=res_cbs.tributo_devido,
            rtc_p_red_ibs_uf_pct=res_ibs_uf.percentual_reducao_pct,
            rtc_p_aliq_efet_ibs_uf_pct=res_ibs_uf.aliquota_efetiva_pct,
            rtc_v_ibs_uf=res_ibs_uf.tributo_devido,
            rtc_p_red_ibs_mun_pct=res_ibs_mun.percentual_reducao_pct,
            rtc_p_aliq_efet_ibs_mun_pct=res_ibs_mun.aliquota_efetiva_pct,
            rtc_v_ibs_mun=res_ibs_mun.tributo_devido,
            rtc_v_ibs_total=v_ibs_total,
            rtc_v_is=v_is_calculado,
            rtc_v_dif_total=v_dif_total,
            r27_preco_liquido=r27_preco_liquido,
            r27_preco_com_icms=r27_preco_com_icms,
            r27_qtde=qtde_sim,
            r27_aliq_icms=aliq_icms_frac,
            r27_vl_icms=r27_vl_icms,
            r27_aliq_ipi=aliq_ipi_frac,
            r27_vl_ipi=r27_vl_ipi,
            r27_aliq_cbs=aliq_cbs_efet_frac,
            r27_vl_cbs=r27_vl_cbs,
            r27_aliq_ibs=aliq_ibs_efet_frac,
            r27_vl_ibs=r27_vl_ibs,
            r27_preco_total=r27_preco_total,
            r27_liq_preco_liquido=r27_liq_preco_liquido,
            r27_liq_qtde=qtde_sim,
            r27_liq_aliq_icms=aliq_icms_frac,
            r27_liq_vl_icms=r27_liq_vl_icms,
            r27_liq_aliq_ipi=aliq_ipi_frac,
            r27_liq_vl_ipi=r27_liq_vl_ipi,
            r27_liq_aliq_cbs=aliq_cbs_efet_frac,
            r27_liq_vl_cbs=r27_liq_vl_cbs,
            r27_liq_aliq_ibs=aliq_ibs_efet_frac,
            r27_liq_vl_ibs=r27_liq_vl_ibs,
            r27_liq_preco_total=r27_liq_preco_total,
            variacao_r27_vs_bruto_rs=var_rs,
            variacao_r27_vs_bruto_pct=var_pct,
        )
