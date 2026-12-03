# -*- coding: utf-8 -*-
"""
Serviço oficial de Base de Cálculo Unificada (NF-e modelo 55 / NFC-e modelo 65).
Port fiel de `BaseCalculoUnificadaService.java` e `ElementoBaseCalculo.java` do repositório
`ReceitaFederal/calculadora-rtc-regime-regular`.
"""

from __future__ import annotations

from dataclasses import dataclass, field
from decimal import Decimal
from typing import Dict, FrozenSet, List, Optional, Tuple

from .arredondamento import ZERO, arredondar_valor_fiscal, somar, subtrair

SOMA = "SOMA"
SUBTRAI = "SUBTRAI"

BASE_RG = "RG"
BASE_IS = "IS"
BASE_SN = "SN"

NATUREZA_BEM = "BEM"
NATUREZA_SERVICO = "SERVICO"


@dataclass(frozen=True)
class ElementoBaseCalculo:
    tag: str
    operacao: str
    bases: FrozenSet[str]
    natureza: Optional[str]
    ano_inicio: int
    ano_fim: int
    modelos_validos: FrozenSet[int]

    def compoe_base(self, ano: int, natureza_op: Optional[str], modelo_doc: int) -> bool:
        ano_ok = self.ano_inicio <= ano <= self.ano_fim
        nat_ok = (self.natureza is None) or (natureza_op is not None and self.natureza == natureza_op)
        mod_ok = modelo_doc in self.modelos_validos
        return ano_ok and nat_ok and mod_ok

    def motivo_nao_composicao(self, ano: int, natureza_op: Optional[str], modelo_doc: int) -> Optional[str]:
        if not (self.ano_inicio <= ano <= self.ano_fim):
            return (
                f"Campo {self.tag} não compõe as bases para o ano {ano} "
                f"(vigência {self.ano_inicio}–{self.ano_fim}) e foi ignorado no cálculo"
            )
        if not ((self.natureza is None) or (natureza_op is not None and self.natureza == natureza_op)):
            return (
                f"Campo {self.tag} não compõe as bases para a natureza {natureza_op} "
                f"(aplicável apenas a {self.natureza}) e foi ignorado no cálculo"
            )
        if modelo_doc not in self.modelos_validos:
            return f"Campo {self.tag} não compõe as bases para o documento modelo {modelo_doc} e foi ignorado no cálculo"
        return None


# Catálogo oficial idêntico ao enum ElementoBaseCalculo.java
CATALOGO_ELEMENTOS: Tuple[ElementoBaseCalculo, ...] = (
    ElementoBaseCalculo("vProd", SOMA, frozenset({BASE_RG, BASE_IS, BASE_SN}), None, 2026, 2033, frozenset({55, 65})),
    ElementoBaseCalculo("vFrete", SOMA, frozenset({BASE_RG, BASE_IS, BASE_SN}), None, 2026, 2033, frozenset({55, 65})),
    ElementoBaseCalculo("vSeg", SOMA, frozenset({BASE_RG, BASE_IS, BASE_SN}), None, 2026, 2033, frozenset({55, 65})),
    ElementoBaseCalculo("vOutro", SOMA, frozenset({BASE_RG, BASE_IS, BASE_SN}), None, 2026, 2033, frozenset({55, 65})),
    ElementoBaseCalculo("vII", SOMA, frozenset({BASE_RG, BASE_IS}), NATUREZA_BEM, 2026, 2033, frozenset({55})),
    ElementoBaseCalculo("vIS", SOMA, frozenset({BASE_RG, BASE_SN}), None, 2027, 2033, frozenset({55, 65})),
    ElementoBaseCalculo("vDesc", SUBTRAI, frozenset({BASE_RG, BASE_IS, BASE_SN}), None, 2026, 2033, frozenset({55, 65})),
    ElementoBaseCalculo("vPIS", SUBTRAI, frozenset({BASE_RG, BASE_IS}), None, 2026, 2026, frozenset({55, 65})),
    ElementoBaseCalculo("vCOFINS", SUBTRAI, frozenset({BASE_RG, BASE_IS}), None, 2026, 2026, frozenset({55, 65})),
    ElementoBaseCalculo("vICMS", SUBTRAI, frozenset({BASE_RG, BASE_IS}), NATUREZA_BEM, 2026, 2032, frozenset({55, 65})),
    ElementoBaseCalculo("vICMSUFDest", SUBTRAI, frozenset({BASE_RG, BASE_IS}), NATUREZA_BEM, 2026, 2032, frozenset({55})),
    ElementoBaseCalculo("vFCP", SUBTRAI, frozenset({BASE_RG, BASE_IS}), NATUREZA_BEM, 2026, 2032, frozenset({55, 65})),
    ElementoBaseCalculo("vFCPUFDest", SUBTRAI, frozenset({BASE_RG, BASE_IS}), NATUREZA_BEM, 2026, 2032, frozenset({55})),
    ElementoBaseCalculo("vICMSMono", SUBTRAI, frozenset({BASE_RG, BASE_IS}), NATUREZA_BEM, 2026, 2032, frozenset({55, 65})),
    ElementoBaseCalculo("vISSQN", SUBTRAI, frozenset({BASE_RG, BASE_IS}), NATUREZA_SERVICO, 2026, 2032, frozenset({55, 65})),
)


@dataclass
class BaseCalculoUnificadaOutput:
    base_rg: Decimal
    base_is: Decimal
    base_sn: Decimal
    avisos: List[str] = field(default_factory=list)


def calcular_base_unificada_exata(
    componentes: Dict[str, Decimal],
    ano: int,
    natureza: Optional[str] = NATUREZA_BEM,
    tipo_documento: int = 55,
) -> BaseCalculoUnificadaOutput:
    """
    Calcula as somas/subtrações exatas das 3 bases (RG, IS, SN), idêntico a
    `BaseCalculoUnificadaService.calcular(componentes, ano, natureza, tpDoc)`.
    """
    modelo = tipo_documento if tipo_documento in (55, 65) else 55
    ano_efetivo = min(max(ano, 2026), 2033)

    rg_soma = ZERO
    rg_sub = ZERO
    is_soma = ZERO
    is_sub = ZERO
    sn_soma = ZERO
    sn_sub = ZERO
    avisos: List[str] = []

    for elem in CATALOGO_ELEMENTOS:
        valor = componentes.get(elem.tag, ZERO)
        if valor is None or valor == ZERO:
            continue

        if not elem.compoe_base(ano_efetivo, natureza, modelo):
            motivo = elem.motivo_nao_composicao(ano_efetivo, natureza, modelo)
            if motivo:
                avisos.append(motivo)
            continue

        if elem.operacao == SOMA:
            if BASE_RG in elem.bases:
                rg_soma = somar(rg_soma, valor) or ZERO
            if BASE_IS in elem.bases:
                is_soma = somar(is_soma, valor) or ZERO
            if BASE_SN in elem.bases:
                sn_soma = somar(sn_soma, valor) or ZERO
        elif elem.operacao == SUBTRAI:
            if BASE_RG in elem.bases:
                rg_sub = somar(rg_sub, valor) or ZERO
            if BASE_IS in elem.bases:
                is_sub = somar(is_sub, valor) or ZERO
            if BASE_SN in elem.bases:
                sn_sub = somar(sn_sub, valor) or ZERO

    return BaseCalculoUnificadaOutput(
        base_rg=subtrair(rg_soma, rg_sub) or ZERO,
        base_is=subtrair(is_soma, is_sub) or ZERO,
        base_sn=subtrair(sn_soma, sn_sub) or ZERO,
        avisos=avisos,
    )


def calcular_base_unificada_publicada(
    componentes: Dict[str, Decimal],
    ano: int = 2026,
    natureza: Optional[str] = NATUREZA_BEM,
    tipo_documento: int = 55,
) -> BaseCalculoUnificadaOutput:
    """
    Calcula as 3 bases publicadas (arredondadas uma única vez a 2 casas com HALF_EVEN).
    Quando `ano=2026`, retorna exatamente o Preço Líquido / Base Oficial RTC desonerada
    dos tributos atuais (ICMS, FCP, ISSQN, PIS e COFINS).
    """
    exato = calcular_base_unificada_exata(componentes, ano=ano, natureza=natureza, tipo_documento=tipo_documento)
    return BaseCalculoUnificadaOutput(
        base_rg=arredondar_valor_fiscal(exato.base_rg) or ZERO,
        base_is=arredondar_valor_fiscal(exato.base_is) or ZERO,
        base_sn=arredondar_valor_fiscal(exato.base_sn) or ZERO,
        avisos=exato.avisos,
    )
