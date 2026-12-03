# -*- coding: utf-8 -*-
"""
Política numérica centralizada da Calculadora RTC.
Port fiel de `br.gov.serpro.rtc.shared.util.ArredondamentoUtils` (ADR003 - ABNT NBR 5891:2014).

Regras oficiais do repositório ReceitaFederal/calculadora-rtc-regime-regular:
1. Modo único: ROUND_HALF_EVEN (ABNT NBR 5891: no empate exato, arredonda-se para o algarismo par).
2. Aritmética interna exata: soma, subtração, multiplicação e conversões percentual <-> fração
   não arredondam (precisão arbitrária / ilimitada).
3. Divisão: única operação interna que pode não ter resultado finito; usa CONTEXTO_DIVISAO
   com 34 dígitos significativos (IEEE 754 decimal128) e ROUND_HALF_EVEN.
4. Cada número publicado é arredondado UMA vez, no cálculo:
   - Valor monetário fiscal: 2 casas decimais (`arredondar_valor_fiscal`)
   - Alíquota publicada: 4 casas decimais em pontos percentuais (`arredondar_aliquota_publicada`)
5. Somas e totais usam os valores publicados.
"""

from __future__ import annotations

from decimal import Context, Decimal, ROUND_DOWN, ROUND_HALF_EVEN
from typing import Iterable, List, Optional

MODO = ROUND_HALF_EVEN
ESCALA_VALOR_FISCAL = Decimal("0.01")
ESCALA_ALIQUOTA_MAX = Decimal("0.0001")
ESCALA_QUANTIDADE = Decimal("0.0001")

# Contexto exclusivo para divisão: 34 dígitos significativos (IEEE 754 decimal128), HALF_EVEN
CONTEXTO_DIVISAO = Context(prec=34, rounding=MODO)

# Contexto exato (sem perda de dígitos em somas/subtrações/multiplicações de números grandes)
CONTEXTO_EXATO = Context(prec=80, rounding=MODO)

ZERO = Decimal("0")
UM = Decimal("1")
CEM = Decimal("100")


def to_decimal(valor: object, padrao: Optional[Decimal] = ZERO) -> Optional[Decimal]:
    """Converte número/texto para Decimal exato sem artefatos de ponto flutuante."""
    if valor is None:
        return padrao
    if isinstance(valor, Decimal):
        return valor
    if isinstance(valor, int):
        return Decimal(valor)
    if isinstance(valor, float):
        return Decimal(str(valor))
    texto = str(valor).strip()
    if not texto:
        return padrao
    if "," in texto and "." in texto:
        texto = texto.replace(".", "").replace(",", ".")
    elif "," in texto:
        texto = texto.replace(",", ".")
    return Decimal(texto)


def somar(v1: Optional[Decimal], v2: Optional[Decimal]) -> Optional[Decimal]:
    if v1 is None or v2 is None:
        return None
    return CONTEXTO_EXATO.add(v1, v2)


def subtrair(v1: Optional[Decimal], v2: Optional[Decimal]) -> Optional[Decimal]:
    if v1 is None or v2 is None:
        return None
    return CONTEXTO_EXATO.subtract(v1, v2)


def multiplicar(v1: Optional[Decimal], v2: Optional[Decimal]) -> Optional[Decimal]:
    if v1 is None or v2 is None:
        return None
    return CONTEXTO_EXATO.multiply(v1, v2)


def dividir(dividendo: Optional[Decimal], divisor: Optional[Decimal]) -> Optional[Decimal]:
    if dividendo is None or divisor is None:
        return None
    if divisor == ZERO:
        raise ZeroDivisionError("Divisão por zero na expressão tributária.")
    return CONTEXTO_DIVISAO.divide(dividendo, divisor)


def totalizar(valores: Iterable[Decimal]) -> Decimal:
    total = ZERO
    for v in valores:
        if v is not None:
            total = CONTEXTO_EXATO.add(total, v)
    return total


def percentual_para_fracao(percentual: Optional[Decimal]) -> Optional[Decimal]:
    """Pontos percentuais -> fração (ex.: 1.25 -> 0.0125), exata."""
    if percentual is None:
        return None
    return percentual.scaleb(-2, context=CONTEXTO_EXATO)


def fracao_para_percentual(fracao: Optional[Decimal]) -> Optional[Decimal]:
    """Fração -> pontos percentuais (ex.: 0.006132 -> 0.6132), exata."""
    if fracao is None:
        return None
    return fracao.scaleb(2, context=CONTEXTO_EXATO)


def arredondar_valor_fiscal(valor: Optional[Decimal]) -> Optional[Decimal]:
    """Arredonda valor monetário fiscal UMA vez a 2 casas decimais com HALF_EVEN."""
    if valor is None:
        return None
    return valor.quantize(ESCALA_VALOR_FISCAL, rounding=MODO)


def arredondar_aliquota_publicada(aliquota_percentual: Optional[Decimal]) -> Optional[Decimal]:
    """Arredonda alíquota (em pontos percentuais, ex: 8.8000) UMA vez a 4 casas com HALF_EVEN."""
    if aliquota_percentual is None:
        return None
    return aliquota_percentual.quantize(ESCALA_ALIQUOTA_MAX, rounding=MODO)


def publicar_aliquota(fracao: Optional[Decimal]) -> Optional[Decimal]:
    """
    Equivalente a `CalculoCbsIbsService.publicarAliquota`:
    Converte a fração para pontos percentuais, arredonda a 4 casas e devolve como fração.
    """
    if fracao is None:
        return None
    return percentual_para_fracao(arredondar_aliquota_publicada(fracao_para_percentual(fracao)))


def ratear_valor_fiscal(parcelas_exatas: List[Decimal]) -> List[Decimal]:
    """Rateia um valor fiscal em parcelas de 2 casas cuja soma fecha exatamente com o total."""
    if not parcelas_exatas:
        return []
    total = arredondar_valor_fiscal(totalizar(parcelas_exatas)) or ZERO
    parcelas: List[Decimal] = []
    restos: List[Decimal] = []
    distribuido = ZERO
    for exata in parcelas_exatas:
        truncada = exata.quantize(ESCALA_VALOR_FISCAL, rounding=ROUND_DOWN)
        parcelas.append(truncada)
        restos.append(subtrair(exata, truncada) or ZERO)
        distribuido = somar(distribuido, truncada) or ZERO

    ordem = sorted(range(len(parcelas_exatas)), key=lambda idx: restos[idx], reverse=True)
    centavos_faltantes = int(((subtrair(total, distribuido) or ZERO) * CEM).to_integral_exact())
    for k in range(centavos_faltantes):
        pos = ordem[k % len(ordem)]
        parcelas[pos] = somar(parcelas[pos], ESCALA_VALOR_FISCAL) or ZERO
    return parcelas


def formatar_moeda_br(valor: Optional[Decimal]) -> str:
    v = arredondar_valor_fiscal(valor if valor is not None else ZERO) or ZERO
    sinal = "-" if v < ZERO else ""
    v_abs = abs(v)
    inteiro, frac = f"{v_abs:.2f}".split(".")
    inteiro_fmt = f"{int(inteiro):,}".replace(",", ".")
    return f"{sinal}{inteiro_fmt},{frac}"


def formatar_percentual_br(valor_percentual: Optional[Decimal]) -> str:
    v = arredondar_aliquota_publicada(valor_percentual if valor_percentual is not None else ZERO) or ZERO
    texto = f"{v:.4f}".rstrip("0")
    partes = texto.split(".")
    frac = partes[1] if len(partes) > 1 else ""
    if len(frac) < 2:
        frac = frac.ljust(2, "0")
    inteiro_fmt = f"{int(partes[0]):,}".replace(",", ".") if partes[0] not in ("", "-") else partes[0]
    return f"{inteiro_fmt},{frac}"
