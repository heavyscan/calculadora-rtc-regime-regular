# -*- coding: utf-8 -*-
"""
Leitor robusto de arquivos XML de NF-e (modelo 55) e NFC-e (modelo 65),
suportando `<nfeProc>`, `<NFe>`, `<infNFe>`, pastas recursivas e pacotes `.zip`.
"""

from __future__ import annotations

import os
import xml.etree.ElementTree as ET
import zipfile
from dataclasses import dataclass, field
from decimal import Decimal
from typing import Dict, Iterable, List, Optional, Tuple

from .arredondamento import ZERO, to_decimal


@dataclass
class ItemNFeExtraido:
    # Cabeçalho NF-e
    arquivo_origem: str
    chave_nfe: str
    modelo: int
    serie: str
    numero_nf: str
    data_emissao: str
    ano_emissao: int
    natureza_operacao: str
    tp_nf: str
    id_dest: str
    cmun_fg: Optional[int]

    # Emitente
    emit_cnpj_cpf: str
    emit_nome: str
    emit_uf: str
    emit_municipio: str
    emit_cmun: Optional[int]
    emit_crt: str

    # Destinatário
    dest_cnpj_cpf: str
    dest_nome: str
    dest_uf: str
    dest_municipio: str
    dest_cmun: Optional[int]

    # Dados do Produto / Item
    n_item: int
    c_prod: str
    c_ean: str
    x_prod: str
    inf_ad_prod: str
    ncm: str
    nbs: str
    cfop: str
    u_com: str
    q_com: Decimal
    v_un_com: Decimal
    v_prod: Decimal
    u_trib: str
    q_trib: Decimal
    v_un_trib: Decimal
    v_frete: Decimal
    v_seg: Decimal
    v_desc: Decimal
    v_outro: Decimal
    x_ped: str
    n_item_ped: str

    # Tributos atuais do XML
    orig_icms: str
    cst_icms: str
    cst_icms_completo: str
    v_bc_icms: Decimal
    p_icms: Decimal  # em pontos percentuais (ex: 18.00)
    v_icms: Decimal
    v_icms_deson: Decimal
    v_fcp: Decimal
    v_bc_st: Decimal
    v_icms_st: Decimal
    v_fcp_st: Decimal
    v_icms_mono: Decimal
    v_icms_uf_dest: Decimal
    v_fcp_uf_dest: Decimal

    cst_ipi: str
    p_ipi: Decimal  # em pontos percentuais (ex: 3.25)
    v_ipi: Decimal

    v_ii: Decimal

    v_issqn: Decimal
    p_issqn: Decimal

    cst_pis: str
    v_bc_pis: Decimal
    p_pis: Decimal  # em pontos percentuais (ex: 1.65)
    v_pis: Decimal

    cst_cofins: str
    v_bc_cofins: Decimal
    p_cofins: Decimal  # em pontos percentuais (ex: 7.60)
    v_cofins: Decimal

    # Grupo Reforma Tributária eventualmente já presente no XML (ex: 2026+)
    xml_possui_ibscbs: bool = False
    xml_cst_ibscbs: str = ""
    xml_cclasstrib: str = ""
    xml_vbc_ibscbs: Decimal = ZERO
    xml_p_ibs_uf: Decimal = ZERO
    xml_v_ibs_uf: Decimal = ZERO
    xml_p_ibs_mun: Decimal = ZERO
    xml_v_ibs_mun: Decimal = ZERO
    xml_v_ibs: Decimal = ZERO
    xml_p_cbs: Decimal = ZERO
    xml_v_cbs: Decimal = ZERO

    xml_possui_is: bool = False
    xml_cst_is: str = ""
    xml_cclasstrib_is: str = ""
    xml_vbc_is: Decimal = ZERO
    xml_p_is: Decimal = ZERO
    xml_v_is: Decimal = ZERO

    def componentes_base_calculo(self) -> Dict[str, Decimal]:
        """Retorna o mapa oficial de `ElementoBaseCalculo` para `BaseCalculoUnificadaService`."""
        return {
            "vProd": self.v_prod,
            "vFrete": self.v_frete,
            "vSeg": self.v_seg,
            "vOutro": self.v_outro,
            "vII": self.v_ii,
            "vIS": self.xml_v_is,
            "vDesc": self.v_desc,
            "vPIS": self.v_pis,
            "vCOFINS": self.v_cofins,
            "vICMS": self.v_icms,
            "vICMSUFDest": self.v_icms_uf_dest,
            "vFCP": self.v_fcp,
            "vFCPUFDest": self.v_fcp_uf_dest,
            "vICMSMono": self.v_icms_mono,
            "vISSQN": self.v_issqn,
        }


def _remover_namespaces(elem: ET.Element) -> None:
    """Remove namespaces in-place para consultas XPath limpas e independentes de versão."""
    for el in elem.iter():
        if "}" in el.tag:
            el.tag = el.tag.split("}", 1)[1]


def _txt(pai: Optional[ET.Element], caminho: str, padrao: str = "") -> str:
    if pai is None:
        return padrao
    el = pai.find(caminho)
    if el is None or el.text is None:
        return padrao
    return el.text.strip()


def _dec(pai: Optional[ET.Element], caminho: str, padrao: Decimal = ZERO) -> Decimal:
    texto = _txt(pai, caminho, "")
    if not texto:
        return padrao
    return to_decimal(texto, padrao) or padrao


def _int_opt(pai: Optional[ET.Element], caminho: str) -> Optional[int]:
    texto = _txt(pai, caminho, "")
    if texto.isdigit():
        return int(texto)
    return None


def parsear_xml_bytes(conteudo: bytes, nome_origem: str = "arquivo.xml") -> List[ItemNFeExtraido]:
    """Extrai todos os itens (`<det>`) de um XML de NF-e / NFC-e."""
    try:
        raiz = ET.fromstring(conteudo)
    except ET.ParseError as exc:
        raise ValueError(f"XML inválido em '{nome_origem}': {exc}") from exc

    _remover_namespaces(raiz)

    inf_nfe = raiz.find(".//infNFe")
    if inf_nfe is None:
        if raiz.tag == "infNFe":
            inf_nfe = raiz
        else:
            raise ValueError(
                f"O arquivo '{nome_origem}' não contém a tag <infNFe> (verifique se é uma NF-e/NFC-e e não um evento/cancelamento)."
            )

    # Chave de acesso: prioriza protNFe/infProt/chNFe, fallback para infNFe/@Id
    chave_nfe = _txt(raiz, ".//protNFe/infProt/chNFe", "")
    if not chave_nfe:
        attr_id = inf_nfe.attrib.get("Id", "")
        chave_nfe = attr_id[3:] if attr_id.upper().startswith("NFE") else attr_id

    ide = inf_nfe.find("ide")
    modelo = _int_opt(ide, "mod") or 55
    serie = _txt(ide, "serie")
    numero_nf = _txt(ide, "nNF")
    dh_emi = _txt(ide, "dhEmi") or _txt(ide, "dEmi")
    data_emissao = dh_emi[:10] if len(dh_emi) >= 10 else dh_emi
    ano_emissao = int(data_emissao[:4]) if len(data_emissao) >= 4 and data_emissao[:4].isdigit() else 2026
    nat_op = _txt(ide, "natOp")
    tp_nf = _txt(ide, "tpNF")
    id_dest = _txt(ide, "idDest")
    cmun_fg = _int_opt(ide, "cMunFG")

    emit = inf_nfe.find("emit")
    emit_doc = _txt(emit, "CNPJ") or _txt(emit, "CPF")
    emit_nome = _txt(emit, "xNome")
    emit_uf = _txt(emit, "enderEmit/UF")
    emit_mun = _txt(emit, "enderEmit/xMun")
    emit_cmun = _int_opt(emit, "enderEmit/cMun")
    emit_crt = _txt(emit, "CRT")

    dest = inf_nfe.find("dest")
    dest_doc = _txt(dest, "CNPJ") or _txt(dest, "CPF") or _txt(dest, "idEstrangeiro")
    dest_nome = _txt(dest, "xNome")
    dest_uf = _txt(dest, "enderDest/UF")
    dest_mun = _txt(dest, "enderDest/xMun")
    dest_cmun = _int_opt(dest, "enderDest/cMun")

    dets = inf_nfe.findall("det")
    if not dets:
        raise ValueError(f"Nenhum item (<det>) encontrado na NF-e '{nome_origem}'.")

    itens: List[ItemNFeExtraido] = []
    for idx, det in enumerate(dets, start=1):
        n_item_str = det.attrib.get("nItem", str(idx))
        n_item = int(n_item_str) if n_item_str.isdigit() else idx

        prod = det.find("prod")
        imposto = det.find("imposto")

        # Extração do ICMS (qualquer subgrupo ICMS00..ICMS90, ICMSSN*, ICMSMono*)
        orig_icms = ""
        cst_icms = ""
        v_bc_icms = ZERO
        p_icms = ZERO
        v_icms = ZERO
        v_icms_deson = ZERO
        v_fcp = ZERO
        v_bc_st = ZERO
        v_icms_st = ZERO
        v_fcp_st = ZERO
        v_icms_mono = ZERO

        icms_container = imposto.find("ICMS") if imposto is not None else None
        if icms_container is not None and len(icms_container) > 0:
            icms_sub = icms_container[0]
            orig_icms = _txt(icms_sub, "orig")
            cst_icms = _txt(icms_sub, "CST") or _txt(icms_sub, "CSOSN")
            v_bc_icms = _dec(icms_sub, "vBC")
            p_icms = _dec(icms_sub, "pICMS")
            v_icms = _dec(icms_sub, "vICMS")
            v_icms_deson = _dec(icms_sub, "vICMSDeson")
            v_fcp = _dec(icms_sub, "vFCP")
            v_bc_st = _dec(icms_sub, "vBCST")
            v_icms_st = _dec(icms_sub, "vICMSST")
            v_fcp_st = _dec(icms_sub, "vFCPST")
            v_icms_mono = _dec(icms_sub, "vICMSMono")

        cst_icms_completo = f"{orig_icms}{cst_icms}" if (orig_icms or cst_icms) else ""

        icms_uf_dest = imposto.find("ICMSUFDest") if imposto is not None else None
        v_icms_uf_dest = _dec(icms_uf_dest, "vICMSUFDest")
        v_fcp_uf_dest = _dec(icms_uf_dest, "vFCPUFDest")

        # IPI
        cst_ipi = ""
        p_ipi = ZERO
        v_ipi = ZERO
        ipi_el = imposto.find("IPI") if imposto is not None else None
        if ipi_el is not None:
            ipi_sub = ipi_el.find("IPITrib") or ipi_el.find("IPINT")
            if ipi_sub is not None:
                cst_ipi = _txt(ipi_sub, "CST")
                p_ipi = _dec(ipi_sub, "pIPI")
                v_ipi = _dec(ipi_sub, "vIPI")

        # II e ISSQN
        v_ii = _dec(imposto, "II/vII")
        v_issqn = _dec(imposto, "ISSQN/vISSQN")
        p_issqn = _dec(imposto, "ISSQN/vAliq")

        # PIS
        cst_pis = ""
        v_bc_pis = ZERO
        p_pis = ZERO
        v_pis = ZERO
        pis_el = imposto.find("PIS") if imposto is not None else None
        if pis_el is not None and len(pis_el) > 0:
            pis_sub = pis_el[0]
            cst_pis = _txt(pis_sub, "CST")
            v_bc_pis = _dec(pis_sub, "vBC")
            p_pis = _dec(pis_sub, "pPIS")
            v_pis = _dec(pis_sub, "vPIS")

        # COFINS
        cst_cofins = ""
        v_bc_cofins = ZERO
        p_cofins = ZERO
        v_cofins = ZERO
        cofins_el = imposto.find("COFINS") if imposto is not None else None
        if cofins_el is not None and len(cofins_el) > 0:
            cofins_sub = cofins_el[0]
            cst_cofins = _txt(cofins_sub, "CST")
            v_bc_cofins = _dec(cofins_sub, "vBC")
            p_cofins = _dec(cofins_sub, "pCOFINS")
            v_cofins = _dec(cofins_sub, "vCOFINS")

        # Imposto Seletivo <IS>
        is_el = imposto.find("IS") if imposto is not None else None
        xml_possui_is = is_el is not None
        xml_cst_is = _txt(is_el, "CSTIS")
        xml_cclasstrib_is = _txt(is_el, "cClassTribIS")
        xml_vbc_is = _dec(is_el, "vBCIS")
        xml_p_is = _dec(is_el, "pIS")
        xml_v_is = _dec(is_el, "vIS")

        # Grupo Reforma Tributária <IBSCBS>
        ibscbs_el = imposto.find("IBSCBS") if imposto is not None else None
        xml_possui_ibscbs = ibscbs_el is not None
        xml_cst_ibscbs = _txt(ibscbs_el, "CST")
        xml_cclasstrib = _txt(ibscbs_el, "cClassTrib")
        g_ibscbs = ibscbs_el.find("gIBSCBS") if ibscbs_el is not None else None
        xml_vbc_ibscbs = _dec(g_ibscbs, "vBC")
        xml_p_ibs_uf = _dec(g_ibscbs, "gIBSUF/pIBSUF")
        xml_v_ibs_uf = _dec(g_ibscbs, "gIBSUF/vIBSUF")
        xml_p_ibs_mun = _dec(g_ibscbs, "gIBSMun/pIBSMun")
        xml_v_ibs_mun = _dec(g_ibscbs, "gIBSMun/vIBSMun")
        xml_v_ibs = _dec(g_ibscbs, "vIBS")
        xml_p_cbs = _dec(g_ibscbs, "gCBS/pCBS")
        xml_v_cbs = _dec(g_ibscbs, "gCBS/vCBS")

        ncm_limpo = "".join(ch for ch in _txt(prod, "NCM") if ch.isdigit())
        nbs_limpo = "".join(ch for ch in _txt(prod, "NBS") if ch.isdigit())

        itens.append(
            ItemNFeExtraido(
                arquivo_origem=os.path.basename(nome_origem),
                chave_nfe=chave_nfe,
                modelo=modelo,
                serie=serie,
                numero_nf=numero_nf,
                data_emissao=data_emissao,
                ano_emissao=ano_emissao,
                natureza_operacao=nat_op,
                tp_nf=tp_nf,
                id_dest=id_dest,
                cmun_fg=cmun_fg,
                emit_cnpj_cpf=emit_doc,
                emit_nome=emit_nome,
                emit_uf=emit_uf,
                emit_municipio=emit_mun,
                emit_cmun=emit_cmun,
                emit_crt=emit_crt,
                dest_cnpj_cpf=dest_doc,
                dest_nome=dest_nome,
                dest_uf=dest_uf,
                dest_municipio=dest_mun,
                dest_cmun=dest_cmun,
                n_item=n_item,
                c_prod=_txt(prod, "cProd"),
                c_ean=_txt(prod, "cEAN"),
                x_prod=_txt(prod, "xProd"),
                inf_ad_prod=_txt(det, "infAdProd"),
                ncm=ncm_limpo,
                nbs=nbs_limpo,
                cfop=_txt(prod, "CFOP"),
                u_com=_txt(prod, "uCom") or "UN",
                q_com=_dec(prod, "qCom", Decimal("1")),
                v_un_com=_dec(prod, "vUnCom"),
                v_prod=_dec(prod, "vProd"),
                u_trib=_txt(prod, "uTrib") or "UN",
                q_trib=_dec(prod, "qTrib", Decimal("1")),
                v_un_trib=_dec(prod, "vUnTrib"),
                v_frete=_dec(prod, "vFrete"),
                v_seg=_dec(prod, "vSeg"),
                v_desc=_dec(prod, "vDesc"),
                v_outro=_dec(prod, "vOutro"),
                x_ped=_txt(prod, "xPed"),
                n_item_ped=_txt(prod, "nItemPed"),
                orig_icms=orig_icms,
                cst_icms=cst_icms,
                cst_icms_completo=cst_icms_completo,
                v_bc_icms=v_bc_icms,
                p_icms=p_icms,
                v_icms=v_icms,
                v_icms_deson=v_icms_deson,
                v_fcp=v_fcp,
                v_bc_st=v_bc_st,
                v_icms_st=v_icms_st,
                v_fcp_st=v_fcp_st,
                v_icms_mono=v_icms_mono,
                v_icms_uf_dest=v_icms_uf_dest,
                v_fcp_uf_dest=v_fcp_uf_dest,
                cst_ipi=cst_ipi,
                p_ipi=p_ipi,
                v_ipi=v_ipi,
                v_ii=v_ii,
                v_issqn=v_issqn,
                p_issqn=p_issqn,
                cst_pis=cst_pis,
                v_bc_pis=v_bc_pis,
                p_pis=p_pis,
                v_pis=v_pis,
                cst_cofins=cst_cofins,
                v_bc_cofins=v_bc_cofins,
                p_cofins=p_cofins,
                v_cofins=v_cofins,
                xml_possui_ibscbs=xml_possui_ibscbs,
                xml_cst_ibscbs=xml_cst_ibscbs,
                xml_cclasstrib=xml_cclasstrib,
                xml_vbc_ibscbs=xml_vbc_ibscbs,
                xml_p_ibs_uf=xml_p_ibs_uf,
                xml_v_ibs_uf=xml_v_ibs_uf,
                xml_p_ibs_mun=xml_p_ibs_mun,
                xml_v_ibs_mun=xml_v_ibs_mun,
                xml_v_ibs=xml_v_ibs,
                xml_p_cbs=xml_p_cbs,
                xml_v_cbs=xml_v_cbs,
                xml_possui_is=xml_possui_is,
                xml_cst_is=xml_cst_is,
                xml_cclasstrib_is=xml_cclasstrib_is,
                xml_vbc_is=xml_vbc_is,
                xml_p_is=xml_p_is,
                xml_v_is=xml_v_is,
            )
        )

    return itens


def coletar_fontes_xml(caminhos: Iterable[str]) -> Tuple[List[ItemNFeExtraido], List[str]]:
    """
    Lê múltiplos caminhos (arquivos `.xml`, arquivos `.zip` contendo XMLs ou diretórios recursivos).
    Retorna `(itens_extraidos, lista_de_erros)`.
    """
    todos_itens: List[ItemNFeExtraido] = []
    erros: List[str] = []
    arquivos_vistos = set()

    def _processar_arquivo(caminho_abs: str) -> None:
        norm = os.path.normcase(os.path.abspath(caminho_abs))
        if norm in arquivos_vistos:
            return
        arquivos_vistos.add(norm)
        ext = os.path.splitext(caminho_abs)[1].lower()
        if ext == ".xml":
            try:
                with open(caminho_abs, "rb") as fh:
                    dados = fh.read()
                todos_itens.extend(parsear_xml_bytes(dados, caminho_abs))
            except Exception as exc:
                erros.append(f"{os.path.basename(caminho_abs)}: {exc}")
        elif ext == ".zip":
            try:
                with zipfile.ZipFile(caminho_abs, "r") as zf:
                    for info in zf.infolist():
                        if not info.is_dir() and info.filename.lower().endswith(".xml"):
                            try:
                                dados = zf.read(info.filename)
                                todos_itens.extend(parsear_xml_bytes(dados, info.filename))
                            except Exception as exc:
                                erros.append(f"{os.path.basename(caminho_abs)} -> {info.filename}: {exc}")
            except Exception as exc:
                erros.append(f"{os.path.basename(caminho_abs)}: {exc}")

    for cam in caminhos:
        if os.path.isdir(cam):
            for raiz, _, arquivos in os.walk(cam):
                for arq in sorted(arquivos):
                    if arq.lower().endswith((".xml", ".zip")):
                        _processar_arquivo(os.path.join(raiz, arq))
        elif os.path.isfile(cam):
            _processar_arquivo(cam)
        else:
            erros.append(f"Caminho não encontrado: {cam}")

    return todos_itens, erros
