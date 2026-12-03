# -*- coding: utf-8 -*-
"""
Avaliador seguro de expressões aritméticas tributárias com Decimal exato.
Port fiel de `br.gov.serpro.rtc.domain.service.calculotributo.AvaliadorExpressaoAritmetica` (ADR001).

Todas as fórmulas da tabela `TRATAMENTO_TRIBUTARIO` do banco oficial são avaliadas em sandbox AST,
sem `eval`, convertendo literais inteiros/decimais diretamente para `Decimal` (evitando divisão inteira
como `5/100 == 0`) e aplicando `dividir` com 34 dígitos significativos apenas nas divisões.
"""

from __future__ import annotations

import ast
from decimal import Decimal
from functools import lru_cache
from typing import Dict

from .arredondamento import ZERO, dividir, multiplicar, somar, subtrair, to_decimal


@lru_cache(maxsize=512)
def _compilar_ast(expressao: str) -> ast.Expression:
    return ast.parse(expressao.strip(), mode="eval")


def avaliar_expressao(expressao: str, variaveis: Dict[str, Decimal]) -> Decimal:
    """Avalia uma expressão aritmética tributária usando apenas Decimal exato."""
    expr_trim = (expressao or "").strip()
    if not expr_trim:
        return ZERO

    # Caso rápido: a expressão é exatamente o nome de uma variável
    if expr_trim in variaveis:
        val = variaveis[expr_trim]
        if val is None:
            raise ValueError(f"Variável '{expr_trim}' nula na expressão tributária.")
        return val

    arvore = _compilar_ast(expr_trim)
    return _avaliar_no(arvore.body, variaveis)


def _avaliar_no(no: ast.AST, variaveis: Dict[str, Decimal]) -> Decimal:
    if isinstance(no, ast.Constant):
        if isinstance(no.value, (int, float)):
            return to_decimal(no.value) or ZERO
        raise ValueError(f"Constante não suportada na expressão: {no.value!r}")

    if isinstance(no, ast.Name):
        if no.id not in variaveis:
            raise KeyError(f"Variável desconhecida na expressão tributária: '{no.id}'")
        valor = variaveis[no.id]
        return valor if valor is not None else ZERO

    if isinstance(no, ast.UnaryOp):
        operando = _avaliar_no(no.operand, variaveis)
        if isinstance(no.op, ast.UAdd):
            return operando
        if isinstance(no.op, ast.USub):
            return -operando
        raise ValueError(f"Operador unário não suportado: {type(no.op).__name__}")

    if isinstance(no, ast.BinOp):
        esq = _avaliar_no(no.left, variaveis)
        dir_ = _avaliar_no(no.right, variaveis)
        if isinstance(no.op, ast.Add):
            return somar(esq, dir_) or ZERO
        if isinstance(no.op, ast.Sub):
            return subtrair(esq, dir_) or ZERO
        if isinstance(no.op, ast.Mult):
            return multiplicar(esq, dir_) or ZERO
        if isinstance(no.op, ast.Div):
            return dividir(esq, dir_) or ZERO
        raise ValueError(f"Operador binário não suportado: {type(no.op).__name__}")

    raise ValueError(f"Elemento sintático não permitido na sandbox tributária: {type(no).__name__}")
