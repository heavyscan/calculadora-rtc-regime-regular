using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace CalculadoraRTC
{
    /// <summary>
    /// Política numérica oficial (ADR003 - ArredondamentoUtils.java - ABNT NBR 5891:2014).
    /// </summary>
    public static class ArredondamentoUtils
    {
        public static readonly CultureInfo CulturaBR = CultureInfo.GetCultureInfo("pt-BR");
        public static readonly CultureInfo CulturaInv = CultureInfo.InvariantCulture;

        public static decimal ToDecimal(object val, decimal padrao)
        {
            if (val == null || val is DBNull) return padrao;
            if (val is decimal) return (decimal)val;
            if (val is long) return new decimal((long)val);
            if (val is int) return new decimal((int)val);
            if (val is double) return Convert.ToDecimal((double)val, CulturaInv);
            string txt = Convert.ToString(val, CulturaInv);
            if (string.IsNullOrWhiteSpace(txt)) return padrao;
            txt = txt.Trim();
            if (txt.IndexOf(',') >= 0 && txt.IndexOf('.') >= 0)
                txt = txt.Replace(".", "").Replace(",", ".");
            else if (txt.IndexOf(',') >= 0)
                txt = txt.Replace(",", ".");
            decimal res;
            if (decimal.TryParse(txt, NumberStyles.Any, CulturaInv, out res))
                return res;
            return padrao;
        }

        public static decimal PercentualParaFracao(decimal percentual)
        {
            return percentual / 100m;
        }

        public static decimal FracaoParaPercentual(decimal fracao)
        {
            return fracao * 100m;
        }

        public static decimal ArredondarValorFiscal(decimal valor)
        {
            return Math.Round(valor, 2, MidpointRounding.ToEven);
        }

        public static decimal ArredondarAliquotaPublicada(decimal aliquotaPct)
        {
            return Math.Round(aliquotaPct, 4, MidpointRounding.ToEven);
        }

        public static decimal PublicarAliquota(decimal fracao)
        {
            return PercentualParaFracao(ArredondarAliquotaPublicada(FracaoParaPercentual(fracao)));
        }

        public static string FormatarMoedaBR(decimal valor)
        {
            return ArredondarValorFiscal(valor).ToString("N2", CulturaBR);
        }

        public static string FormatarPercentualBR(decimal valorPct)
        {
            decimal v = ArredondarAliquotaPublicada(valorPct);
            string s4 = v.ToString("0.0000", CulturaInv).TrimEnd('0');
            int dot = s4.IndexOf('.');
            string decPart = dot >= 0 ? s4.Substring(dot + 1) : "";
            if (decPart.Length < 2) decPart = decPart.PadRight(2, '0');
            long intPart = (long)Math.Truncate(Math.Abs(v));
            string prefix = v < 0m ? "-" : "";
            return prefix + intPart.ToString("N0", CulturaBR) + "," + decPart;
        }
    }

    /// <summary>
    /// Avaliador seguro de expressões aritméticas (ADR001 - AvaliadorExpressaoAritmetica.java).
    /// </summary>
    public static class AvaliadorExpressao
    {
        public static decimal Avaliar(string expressao, IDictionary<string, decimal> variaveis)
        {
            if (string.IsNullOrWhiteSpace(expressao)) return 0m;
            string trim = expressao.Trim();
            decimal direto;
            if (variaveis != null && variaveis.TryGetValue(trim, out direto))
                return direto;

            Parser p = new Parser(trim, variaveis);
            return p.ParseExpressaoCompleta();
        }

        private sealed class Parser
        {
            private readonly string _s;
            private readonly IDictionary<string, decimal> _vars;
            private int _pos;

            public Parser(string s, IDictionary<string, decimal> vars)
            {
                _s = s;
                _vars = vars;
                _pos = 0;
            }

            public decimal ParseExpressaoCompleta()
            {
                decimal v = ParseSomaSub();
                SkipSpaces();
                if (_pos < _s.Length)
                    throw new FormatException("Token inesperado na expressão: " + _s.Substring(_pos));
                return v;
            }

            private void SkipSpaces()
            {
                while (_pos < _s.Length && char.IsWhiteSpace(_s[_pos])) _pos++;
            }

            private decimal ParseSomaSub()
            {
                decimal esq = ParseMultDiv();
                while (true)
                {
                    SkipSpaces();
                    if (_pos < _s.Length && (_s[_pos] == '+' || _s[_pos] == '-'))
                    {
                        char op = _s[_pos++];
                        decimal dir = ParseMultDiv();
                        esq = (op == '+') ? (esq + dir) : (esq - dir);
                    }
                    else break;
                }
                return esq;
            }

            private decimal ParseMultDiv()
            {
                decimal esq = ParseUnario();
                while (true)
                {
                    SkipSpaces();
                    if (_pos < _s.Length && (_s[_pos] == '*' || _s[_pos] == '/'))
                    {
                        char op = _s[_pos++];
                        decimal dir = ParseUnario();
                        if (op == '*') esq = esq * dir;
                        else
                        {
                            if (dir == 0m) throw new DivideByZeroException("Divisão por zero na fórmula tributária.");
                            esq = esq / dir;
                        }
                    }
                    else break;
                }
                return esq;
            }

            private decimal ParseUnario()
            {
                SkipSpaces();
                if (_pos < _s.Length && _s[_pos] == '+') { _pos++; return ParseUnario(); }
                if (_pos < _s.Length && _s[_pos] == '-') { _pos++; return -ParseUnario(); }
                return ParsePrimario();
            }

            private decimal ParsePrimario()
            {
                SkipSpaces();
                if (_pos >= _s.Length) throw new FormatException("Expressão incompleta.");

                if (_s[_pos] == '(')
                {
                    _pos++;
                    decimal val = ParseSomaSub();
                    SkipSpaces();
                    if (_pos >= _s.Length || _s[_pos] != ')')
                        throw new FormatException("Parêntese não fechado na expressão.");
                    _pos++;
                    return val;
                }

                if (char.IsDigit(_s[_pos]) || _s[_pos] == '.')
                {
                    int ini = _pos;
                    while (_pos < _s.Length && (char.IsDigit(_s[_pos]) || _s[_pos] == '.')) _pos++;
                    string numTxt = _s.Substring(ini, _pos - ini);
                    return decimal.Parse(numTxt, NumberStyles.Any, CultureInfo.InvariantCulture);
                }

                if (char.IsLetter(_s[_pos]) || _s[_pos] == '_')
                {
                    int ini = _pos;
                    while (_pos < _s.Length && (char.IsLetterOrDigit(_s[_pos]) || _s[_pos] == '_')) _pos++;
                    string ident = _s.Substring(ini, _pos - ini);
                    decimal val;
                    if (_vars != null && _vars.TryGetValue(ident, out val))
                        return val;
                    return 0m;
                }

                throw new FormatException("Caractere inválido na expressão: " + _s[_pos]);
            }
        }
    }

    /// <summary>
    /// BaseCalculoUnificadaService + ElementoBaseCalculo oficial da Receita Federal.
    /// </summary>
    public static class BaseCalculoUnificadaService
    {
        public sealed class ResultadoBC
        {
            public decimal BaseRG { get; set; }
            public decimal BaseIS { get; set; }
            public decimal BaseSN { get; set; }
            public List<string> Avisos { get; set; }
            public ResultadoBC() { Avisos = new List<string>(); }
        }

        private sealed class ElemDef
        {
            public string Tag;
            public bool Soma;
            public bool RG;
            public bool IS;
            public bool SN;
            public string Natureza; // null, "BEM", "SERVICO"
            public int AnoIni;
            public int AnoFim;
            public bool Mod65;

            public ElemDef(string tag, bool soma, bool rg, bool isB, bool sn, string nat, int ini, int fim, bool mod65)
            {
                Tag = tag; Soma = soma; RG = rg; IS = isB; SN = sn;
                Natureza = nat; AnoIni = ini; AnoFim = fim; Mod65 = mod65;
            }
        }

        private static readonly ElemDef[] Catalogo = new ElemDef[]
        {
            new ElemDef("vProd",       true,  true, true,  true,  null,      2026, 2033, true),
            new ElemDef("vFrete",      true,  true, true,  true,  null,      2026, 2033, true),
            new ElemDef("vSeg",        true,  true, true,  true,  null,      2026, 2033, true),
            new ElemDef("vOutro",      true,  true, true,  true,  null,      2026, 2033, true),
            new ElemDef("vII",         true,  true, true,  false, "BEM",     2026, 2033, false),
            new ElemDef("vIS",         true,  true, false, true,  null,      2027, 2033, true),
            new ElemDef("vDesc",       false, true, true,  true,  null,      2026, 2033, true),
            new ElemDef("vPIS",        false, true, true,  false, null,      2026, 2026, true),
            new ElemDef("vCOFINS",     false, true, true,  false, null,      2026, 2026, true),
            new ElemDef("vICMS",       false, true, true,  false, "BEM",     2026, 2032, true),
            new ElemDef("vICMSUFDest", false, true, true,  false, "BEM",     2026, 2032, false),
            new ElemDef("vFCP",        false, true, true,  false, "BEM",     2026, 2032, true),
            new ElemDef("vFCPUFDest",  false, true, true,  false, "BEM",     2026, 2032, false),
            new ElemDef("vICMSMono",   false, true, true,  false, "BEM",     2026, 2032, true),
            new ElemDef("vISSQN",      false, true, true,  false, "SERVICO", 2026, 2032, true),
        };

        public static ResultadoBC CalcularPublicada(IDictionary<string, decimal> comp, int ano, string natureza, int modelo)
        {
            int mod = (modelo == 65) ? 65 : 55;
            int anoEfet = Math.Min(Math.Max(ano, 2026), 2033);
            decimal rgSoma = 0m, rgSub = 0m, isSoma = 0m, isSub = 0m, snSoma = 0m, snSub = 0m;
            ResultadoBC outRes = new ResultadoBC();

            foreach (ElemDef e in Catalogo)
            {
                decimal v;
                if (comp == null || !comp.TryGetValue(e.Tag, out v) || v == 0m)
                    continue;

                bool anoOk = anoEfet >= e.AnoIni && anoEfet <= e.AnoFim;
                bool natOk = (e.Natureza == null) || (natureza != null && e.Natureza == natureza);
                bool modOk = (mod == 55) || (mod == 65 && e.Mod65);

                if (!anoOk || !natOk || !modOk)
                {
                    if (!anoOk)
                        outRes.Avisos.Add(string.Format("Campo {0} ignorado no ano {1} (vigência {2}–{3})", e.Tag, anoEfet, e.AnoIni, e.AnoFim));
                    continue;
                }

                if (e.Soma)
                {
                    if (e.RG) rgSoma += v;
                    if (e.IS) isSoma += v;
                    if (e.SN) snSoma += v;
                }
                else
                {
                    if (e.RG) rgSub += v;
                    if (e.IS) isSub += v;
                    if (e.SN) snSub += v;
                }
            }

            outRes.BaseRG = ArredondamentoUtils.ArredondarValorFiscal(rgSoma - rgSub);
            outRes.BaseIS = ArredondamentoUtils.ArredondarValorFiscal(isSoma - isSub);
            outRes.BaseSN = ArredondamentoUtils.ArredondarValorFiscal(snSoma - snSub);
            return outRes;
        }
    }

    public sealed class ItemNFeExtraido
    {
        public string ArquivoOrigem { get; set; }
        public string ChaveNFe { get; set; }
        public int Modelo { get; set; }
        public string Serie { get; set; }
        public string NumeroNF { get; set; }
        public string DataEmissao { get; set; }
        public int AnoEmissao { get; set; }
        public string NaturezaOperacao { get; set; }
        public string EmitCnpjCpf { get; set; }
        public string EmitNome { get; set; }
        public string EmitUF { get; set; }
        public int EmitCMun { get; set; }
        public string DestCnpjCpf { get; set; }
        public string DestNome { get; set; }
        public string DestUF { get; set; }
        public string DestMunicipio { get; set; }
        public int DestCMun { get; set; }

        public int NItem { get; set; }
        public string CProd { get; set; }
        public string XProd { get; set; }
        public string InfAdProd { get; set; }
        public string Ncm { get; set; }
        public string Nbs { get; set; }
        public string Cfop { get; set; }
        public string UCom { get; set; }
        public decimal QCom { get; set; }
        public decimal VUnCom { get; set; }
        public decimal VProd { get; set; }
        public string UTrib { get; set; }
        public decimal QTrib { get; set; }
        public decimal VFrete { get; set; }
        public decimal VSeg { get; set; }
        public decimal VDesc { get; set; }
        public decimal VOutro { get; set; }

        public string CstIcmsCompleto { get; set; }
        public decimal PIcms { get; set; }
        public decimal VIcms { get; set; }
        public decimal VFcp { get; set; }
        public decimal VIcmsST { get; set; }
        public decimal VFcpST { get; set; }
        public decimal VIcmsMono { get; set; }
        public decimal VIcmsUFDest { get; set; }
        public decimal VFcpUFDest { get; set; }

        public decimal PIpi { get; set; }
        public decimal VIpi { get; set; }
        public decimal VIi { get; set; }
        public decimal VIssqn { get; set; }

        public decimal PPis { get; set; }
        public decimal VPis { get; set; }
        public decimal PCofins { get; set; }
        public decimal VCofins { get; set; }

        public string XmlCstIbsCbs { get; set; }
        public string XmlCClassTrib { get; set; }
        public decimal XmlVbcIbsCbs { get; set; }
        public decimal XmlVCbs { get; set; }
        public decimal XmlVIbs { get; set; }
        public decimal XmlPIs { get; set; }
        public decimal XmlVIs { get; set; }

        public Dictionary<string, decimal> ObterComponentesBC()
        {
            Dictionary<string, decimal> d = new Dictionary<string, decimal>();
            d["vProd"] = VProd;
            d["vFrete"] = VFrete;
            d["vSeg"] = VSeg;
            d["vOutro"] = VOutro;
            d["vII"] = VIi;
            d["vIS"] = 0m;
            d["vDesc"] = VDesc;
            d["vPIS"] = VPis;
            d["vCOFINS"] = VCofins;
            d["vICMS"] = VIcms;
            d["vICMSUFDest"] = VIcmsUFDest;
            d["vFCP"] = VFcp;
            d["vFCPUFDest"] = VFcpUFDest;
            d["vICMSMono"] = VIcmsMono;
            d["vISSQN"] = VIssqn;
            return d;
        }
    }

    public static class XmlNFeParser
    {
        private static XElement ChildLocal(XElement parent, string localName)
        {
            if (parent == null) return null;
            foreach (XElement el in parent.Elements())
            {
                if (string.Equals(el.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase))
                    return el;
            }
            return null;
        }

        private static XElement FindFirstDescendant(XElement root, string localName)
        {
            if (root == null) return null;
            if (string.Equals(root.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase))
                return root;
            foreach (XElement el in root.Descendants())
            {
                if (string.Equals(el.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase))
                    return el;
            }
            return null;
        }

        private static string Txt(XElement parent, string path)
        {
            if (parent == null) return string.Empty;
            string[] parts = path.Split('/');
            XElement cur = parent;
            foreach (string p in parts)
            {
                cur = ChildLocal(cur, p);
                if (cur == null) return string.Empty;
            }
            return (cur.Value ?? string.Empty).Trim();
        }

        private static decimal Dec(XElement parent, string path, decimal defVal)
        {
            string s = Txt(parent, path);
            if (string.IsNullOrEmpty(s)) return defVal;
            return ArredondamentoUtils.ToDecimal(s, defVal);
        }

        private static int IntVal(XElement parent, string path, int defVal)
        {
            string s = Txt(parent, path);
            int v;
            return int.TryParse(s, out v) ? v : defVal;
        }

        private static string SomenteDigitos(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char c in s) if (char.IsDigit(c)) sb.Append(c);
            return sb.ToString();
        }

        public static List<ItemNFeExtraido> ParsearXmlStream(Stream stream, string nomeOrigem)
        {
            XDocument doc = XDocument.Load(stream);
            XElement root = doc.Root;
            XElement infNFe = FindFirstDescendant(root, "infNFe");
            if (infNFe == null)
                throw new InvalidOperationException("Tag <infNFe> não encontrada (verifique se é NF-e/NFC-e).");

            XElement protInf = FindFirstDescendant(root, "infProt");
            string chave = Txt(protInf, "chNFe");
            if (string.IsNullOrEmpty(chave))
            {
                XAttribute idAttr = infNFe.Attribute("Id");
                string idVal = idAttr != null ? idAttr.Value : string.Empty;
                chave = idVal.StartsWith("NFe", StringComparison.OrdinalIgnoreCase) ? idVal.Substring(3) : idVal;
            }

            XElement ide = ChildLocal(infNFe, "ide");
            int modelo = IntVal(ide, "mod", 55);
            string serie = Txt(ide, "serie");
            string nNF = Txt(ide, "nNF");
            string dhEmi = Txt(ide, "dhEmi");
            if (string.IsNullOrEmpty(dhEmi)) dhEmi = Txt(ide, "dEmi");
            string dataEmi = dhEmi.Length >= 10 ? dhEmi.Substring(0, 10) : dhEmi;
            int anoEmi = 2026;
            if (dataEmi.Length >= 4) int.TryParse(dataEmi.Substring(0, 4), out anoEmi);
            string natOp = Txt(ide, "natOp");

            XElement emit = ChildLocal(infNFe, "emit");
            string emitDoc = Txt(emit, "CNPJ");
            if (string.IsNullOrEmpty(emitDoc)) emitDoc = Txt(emit, "CPF");
            string emitNome = Txt(emit, "xNome");
            string emitUF = Txt(emit, "enderEmit/UF");
            int emitCMun = IntVal(emit, "enderEmit/cMun", 0);

            XElement dest = ChildLocal(infNFe, "dest");
            string destDoc = Txt(dest, "CNPJ");
            if (string.IsNullOrEmpty(destDoc)) destDoc = Txt(dest, "CPF");
            string destNome = Txt(dest, "xNome");
            string destUF = Txt(dest, "enderDest/UF");
            string destMun = Txt(dest, "enderDest/xMun");
            int destCMun = IntVal(dest, "enderDest/cMun", 0);

            List<ItemNFeExtraido> lista = new List<ItemNFeExtraido>();
            int seq = 0;
            foreach (XElement el in infNFe.Elements())
            {
                if (!string.Equals(el.Name.LocalName, "det", StringComparison.OrdinalIgnoreCase))
                    continue;
                seq++;
                XAttribute nItemAttr = el.Attribute("nItem");
                int nItem = seq;
                if (nItemAttr != null) int.TryParse(nItemAttr.Value, out nItem);

                XElement prod = ChildLocal(el, "prod");
                XElement imposto = ChildLocal(el, "imposto");

                string orig = "", cstIcms = "";
                decimal pIcms = 0m, vIcms = 0m, vFcp = 0m, vIcmsST = 0m, vFcpST = 0m, vIcmsMono = 0m;
                XElement icmsNode = ChildLocal(imposto, "ICMS");
                if (icmsNode != null)
                {
                    foreach (XElement sub in icmsNode.Elements())
                    {
                        orig = Txt(sub, "orig");
                        cstIcms = Txt(sub, "CST");
                        if (string.IsNullOrEmpty(cstIcms)) cstIcms = Txt(sub, "CSOSN");
                        pIcms = Dec(sub, "pICMS", 0m);
                        vIcms = Dec(sub, "vICMS", 0m);
                        vFcp = Dec(sub, "vFCP", 0m);
                        vIcmsST = Dec(sub, "vICMSST", 0m);
                        vFcpST = Dec(sub, "vFCPST", 0m);
                        vIcmsMono = Dec(sub, "vICMSMono", 0m);
                        break;
                    }
                }

                XElement icmsUfDest = ChildLocal(imposto, "ICMSUFDest");
                decimal vIcmsUFDest = Dec(icmsUfDest, "vICMSUFDest", 0m);
                decimal vFcpUFDest = Dec(icmsUfDest, "vFCPUFDest", 0m);

                decimal pIpi = 0m, vIpi = 0m;
                XElement ipiNode = ChildLocal(imposto, "IPI");
                if (ipiNode != null)
                {
                    XElement ipiSub = ChildLocal(ipiNode, "IPITrib") ?? ChildLocal(ipiNode, "IPINT");
                    if (ipiSub != null)
                    {
                        pIpi = Dec(ipiSub, "pIPI", 0m);
                        vIpi = Dec(ipiSub, "vIPI", 0m);
                    }
                }

                decimal pPis = 0m, vPis = 0m;
                XElement pisNode = ChildLocal(imposto, "PIS");
                if (pisNode != null)
                {
                    foreach (XElement sub in pisNode.Elements())
                    {
                        pPis = Dec(sub, "pPIS", 0m);
                        vPis = Dec(sub, "vPIS", 0m);
                        break;
                    }
                }

                decimal pCofins = 0m, vCofins = 0m;
                XElement cofinsNode = ChildLocal(imposto, "COFINS");
                if (cofinsNode != null)
                {
                    foreach (XElement sub in cofinsNode.Elements())
                    {
                        pCofins = Dec(sub, "pCOFINS", 0m);
                        vCofins = Dec(sub, "vCOFINS", 0m);
                        break;
                    }
                }

                XElement isNode = ChildLocal(imposto, "IS");
                XElement ibsCbsNode = ChildLocal(imposto, "IBSCBS");
                XElement gIbsCbs = ChildLocal(ibsCbsNode, "gIBSCBS");

                ItemNFeExtraido item = new ItemNFeExtraido();
                item.ArquivoOrigem = Path.GetFileName(nomeOrigem);
                item.ChaveNFe = chave;
                item.modelo_dummy_fix(modelo);
                item.Modelo = modelo;
                item.Serie = serie;
                item.NumeroNF = nNF;
                item.DataEmissao = dataEmi;
                item.AnoEmissao = anoEmi;
                item.NaturezaOperacao = natOp;
                item.EmitCnpjCpf = emitDoc;
                item.EmitNome = emitNome;
                item.EmitUF = emitUF;
                item.EmitCMun = emitCMun;
                item.DestCnpjCpf = destDoc;
                item.DestNome = destNome;
                item.DestUF = destUF;
                item.DestMunicipio = destMun;
                item.DestCMun = destCMun;

                item.NItem = nItem;
                item.CProd = Txt(prod, "cProd");
                item.XProd = Txt(prod, "xProd");
                item.InfAdProd = Txt(el, "infAdProd");
                item.Ncm = SomenteDigitos(Txt(prod, "NCM"));
                item.Nbs = SomenteDigitos(Txt(prod, "NBS"));
                item.Cfop = Txt(prod, "CFOP");
                string uCom = Txt(prod, "uCom");
                item.UCom = string.IsNullOrEmpty(uCom) ? "UN" : uCom;
                item.QCom = Dec(prod, "qCom", 1m);
                item.VUnCom = Dec(prod, "vUnCom", 0m);
                item.VProd = Dec(prod, "vProd", 0m);
                string uTrib = Txt(prod, "uTrib");
                item.UTrib = string.IsNullOrEmpty(uTrib) ? item.UCom : uTrib;
                item.QTrib = Dec(prod, "qTrib", 1m);
                item.VFrete = Dec(prod, "vFrete", 0m);
                item.VSeg = Dec(prod, "vSeg", 0m);
                item.VDesc = Dec(prod, "vDesc", 0m);
                item.VOutro = Dec(prod, "vOutro", 0m);

                item.CstIcmsCompleto = orig + cstIcms;
                item.PIcms = pIcms;
                item.VIcms = vIcms;
                item.VFcp = vFcp;
                item.VIcmsST = vIcmsST;
                item.VFcpST = vFcpST;
                item.VIcmsMono = vIcmsMono;
                item.VIcmsUFDest = vIcmsUFDest;
                item.VFcpUFDest = vFcpUFDest;
                item.PIpi = pIpi;
                item.VIpi = vIpi;
                item.VIi = Dec(imposto, "II/vII", 0m);
                item.VIssqn = Dec(imposto, "ISSQN/vISSQN", 0m);
                item.PPis = pPis;
                item.VPis = vPis;
                item.PCofins = pCofins;
                item.VCofins = vCofins;

                item.XmlCstIbsCbs = Txt(ibsCbsNode, "CST");
                item.XmlCClassTrib = Txt(ibsCbsNode, "cClassTrib");
                item.XmlVbcIbsCbs = Dec(gIbsCbs, "vBC", 0m);
                item.XmlVCbs = Dec(gIbsCbs, "gCBS/vCBS", 0m);
                item.XmlVIbs = Dec(gIbsCbs, "vIBS", 0m);
                item.XmlPIs = Dec(isNode, "pIS", 0m);
                item.XmlVIs = Dec(isNode, "vIS", 0m);

                lista.Add(item);
            }

            if (lista.Count == 0)
                throw new InvalidOperationException("Nenhum item <det> encontrado no XML.");

            return lista;
        }

        public static List<ItemNFeExtraido> ColetarFontesXml(IEnumerable<string> caminhos, out List<string> erros)
        {
            List<ItemNFeExtraido> todos = new List<ItemNFeExtraido>();
            erros = new List<string>();
            HashSet<string> vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string cam in caminhos)
            {
                if (Directory.Exists(cam))
                {
                    string[] arqs = Directory.GetFiles(cam, "*.*", SearchOption.AllDirectories);
                    Array.Sort(arqs, StringComparer.OrdinalIgnoreCase);
                    foreach (string a in arqs)
                    {
                        string ext = Path.GetExtension(a).ToLowerInvariant();
                        if (ext == ".xml" || ext == ".zip")
                            ProcessarArquivo(a, vistos, todos, erros);
                    }
                }
                else if (File.Exists(cam))
                {
                    ProcessarArquivo(cam, vistos, todos, erros);
                }
                else
                {
                    erros.Add("Caminho não encontrado: " + cam);
                }
            }
            return todos;
        }

        private static void ProcessarArquivo(string caminho, HashSet<string> vistos, List<ItemNFeExtraido> todos, List<string> erros)
        {
            string full = Path.GetFullPath(caminho);
            if (!vistos.Add(full)) return;
            string ext = Path.GetExtension(full).ToLowerInvariant();
            if (ext == ".xml")
            {
                try
                {
                    using (FileStream fs = File.OpenRead(full))
                    {
                        todos.AddRange(ParsearXmlStream(fs, full));
                    }
                }
                catch (Exception ex)
                {
                    erros.Add(Path.GetFileName(full) + ": " + ex.Message);
                }
            }
            else if (ext == ".zip")
            {
                try
                {
                    using (ZipArchive zip = ZipFile.OpenRead(full))
                    {
                        foreach (ZipArchiveEntry entry in zip.Entries)
                        {
                            if (entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && entry.Length > 0)
                            {
                                try
                                {
                                    using (Stream es = entry.Open())
                                    {
                                        todos.AddRange(ParsearXmlStream(es, entry.Name));
                                    }
                                }
                                catch (Exception exIn)
                                {
                                    erros.Add(Path.GetFileName(full) + " -> " + entry.Name + ": " + exIn.Message);
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    erros.Add(Path.GetFileName(full) + ": " + ex.Message);
                }
            }
        }
    }

    internal static class ItemExtHelper
    {
        public static void modelo_dummy_fix(this ItemNFeExtraido item, int m) { }
    }

    public sealed class ParametrosSimulacaoRTC
    {
        public string DataFatoGerador { get; set; }
        public decimal AliquotaCbsNominal { get; set; }
        public decimal AliquotaIbsUfNominal { get; set; }
        public decimal AliquotaIbsMunNominal { get; set; }
        public string CstPadrao { get; set; }
        public string CClassTribPadrao { get; set; }
        public bool UsarCClassTribDoXml { get; set; }
        public bool AplicarBeneficioNcmAutomatico { get; set; }

        public ParametrosSimulacaoRTC()
        {
            DataFatoGerador = "2027-01-01";
            AliquotaCbsNominal = 11.34m;
            AliquotaIbsUfNominal = 0.05m;
            AliquotaIbsMunNominal = 0.05m;
            CstPadrao = "000";
            CClassTribPadrao = "000001";
            UsarCClassTribDoXml = true;
            AplicarBeneficioNcmAutomatico = false;
        }
    }

    public sealed class MotorCalculadoraRTC : IDisposable
    {
        public SqliteDb DbOficial { get; private set; }

        public MotorCalculadoraRTC()
        {
            string caminhoDb = ExtrairOuObterBancoOficial();
            DbOficial = new SqliteDb(caminhoDb, true);
        }

        private static string ExtrairOuObterBancoOficial()
        {
            string pastaBaseExe = AppDomain.CurrentDomain.BaseDirectory;
            string localDev = Path.Combine(pastaBaseExe, "src", "data", "calculadora-pro.db");
            if (File.Exists(localDev)) return localDev;

            string pastaCache = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CalculadoraRTC_RFB"
            );
            Directory.CreateDirectory(pastaCache);
            string destino = Path.Combine(pastaCache, "calculadora-pro-v0074.db");
            if (File.Exists(destino) && new FileInfo(destino).Length > 1000000)
                return destino;

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream resStream = asm.GetManifestResourceStream("calculadora-pro.db.gz"))
            {
                if (resStream == null)
                    throw new FileNotFoundException("Recurso embarcado 'calculadora-pro.db.gz' não encontrado no executável.");
                string tempFile = destino + ".tmp_" + Guid.NewGuid().ToString("N");
                using (GZipStream gz = new GZipStream(resStream, CompressionMode.Decompress))
                using (FileStream fs = File.Create(tempFile))
                {
                    gz.CopyTo(fs);
                }
                if (File.Exists(destino))
                {
                    try { File.Delete(tempFile); return destino; } catch { }
                }
                else
                {
                    File.Move(tempFile, destino);
                }
            }
            return destino;
        }

        public string ObterVersaoBaseOficial()
        {
            try
            {
                Dictionary<string, object> row = DbOficial.QueryFirstOrDefault(
                    "SELECT * FROM VERSAO_BASE_DADO ORDER BY rowid DESC LIMIT 1",
                    null
                );
                if (row == null) return "V0074";
                string ver = row.ContainsKey("VBDA_VERSAO_DB") ? Convert.ToString(row["VBDA_VERSAO_DB"]) : null;
                List<object> vals = new List<object>(row.Values);
                if (string.IsNullOrEmpty(ver))
                    ver = vals.Count > 3 ? Convert.ToString(vals[3]) : "V0074";
                string dt = vals.Count > 1 ? Convert.ToString(vals[1]) : "";
                if (dt.Length > 10) dt = dt.Substring(0, 10);
                string ds = vals.Count > 2 ? Convert.ToString(vals[2]) : "";
                return string.Format("{0} ({1}) - {2}", ver, dt, ds);
            }
            catch
            {
                return "V0074 (IT 2025.002 v1.71)";
            }
        }

        public List<Dictionary<string, object>> ListarClassificacoesCbsIbs(string data)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["data"] = data;
            return DbOficial.Query(@"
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
                ORDER BY ct.CLTR_CD", p);
        }

        public bool ValidarNcmContraAnexo(string ncm, long idCltr, string data)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["id_cltr"] = idCltr;
            p["data"] = data;
            p["ncm"] = ncm ?? "";

            var temAnexo = DbOficial.QueryFirstOrDefault(@"
                SELECT 1 FROM NCM_APLICAVEL n
                WHERE n.NCMA_CLTR_ID = :id_cltr
                  AND :data BETWEEN n.NCMA_INICIO_VIGENCIA AND COALESCE(n.NCMA_FIM_VIGENCIA, :data)
                LIMIT 1", p);
            if (temAnexo == null) return true;
            if (string.IsNullOrEmpty(ncm) || ncm.Length != 8) return false;

            var predA = DbOficial.QueryFirstOrDefault(@"
                SELECT 1 FROM NCM_APLICAVEL n
                WHERE n.NCMA_NCM_CD = SUBSTR(:ncm, 1, LENGTH(n.NCMA_NCM_CD))
                  AND n.NCMA_CLTR_ID = :id_cltr
                  AND :data BETWEEN n.NCMA_INICIO_VIGENCIA AND COALESCE(n.NCMA_FIM_VIGENCIA, :data)
                LIMIT 1", p);
            if (predA == null) return false;

            var predE = DbOficial.QueryFirstOrDefault(@"
                SELECT 1 FROM EXCECAO_NCM_APLICAVEL e
                JOIN NCM_APLICAVEL n ON e.ENCM_NCMA_ID = n.NCMA_ID
                WHERE n.NCMA_NCM_CD = SUBSTR(:ncm, 1, LENGTH(n.NCMA_NCM_CD))
                  AND e.ENCM_NCM_CD = SUBSTR(:ncm, 1, LENGTH(e.ENCM_NCM_CD))
                  AND n.NCMA_CLTR_ID = :id_cltr
                  AND :data BETWEEN e.ENCM_INICIO_VIGENCIA AND COALESCE(e.ENCM_FIM_VIGENCIA, :data)
                LIMIT 1", p);
            if (predE == null) return true;

            var predS = DbOficial.QueryFirstOrDefault(@"
                SELECT 1 FROM NCM_APLICAVEL n
                LEFT JOIN EXCECAO_NCM_APLICAVEL e ON e.ENCM_NCMA_ID = n.NCMA_ID
                WHERE n.NCMA_NCM_CD = SUBSTR(:ncm, 1, LENGTH(n.NCMA_NCM_CD))
                  AND n.NCMA_CLTR_ID = :id_cltr
                  AND :data BETWEEN n.NCMA_INICIO_VIGENCIA AND COALESCE(n.NCMA_FIM_VIGENCIA, :data)
                  AND (e.ENCM_ID IS NULL OR :data NOT BETWEEN e.ENCM_INICIO_VIGENCIA AND COALESCE(e.ENCM_FIM_VIGENCIA, :data))
                LIMIT 1", p);
            return predS != null;
        }

        private Dictionary<string, object> BuscarDadosClassificacao(string cclasstrib, string data)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["codigo"] = cclasstrib;
            p["data"] = data;
            return DbOficial.QueryFirstOrDefault(@"
                SELECT
                    ct.CLTR_ID, ct.CLTR_CD, ct.CLTR_DESCRICAO, ct.CLTR_MEMORIA_CALCULO, ct.CLTR_TIPO_ALIQUOTA,
                    st.SITR_ID, st.SITR_CD, st.SITR_IND_GIBSCBS,
                    tt.TRTR_ID, tt.TRTR_DESCRICAO,
                    tt.TRTR_EXPRESSAO_ALIQUOTA, tt.TRTR_EXPRESSAO_ALIQUOTA_EFETIVA,
                    tt.TRTR_EXPRESSAO_BASE_CALCULO, tt.TRTR_EXPRESSAO_TRIBUTO_CALCULADO,
                    tt.TRTR_EXPRESSAO_TRIBUTO_DEVIDO, tt.TRTR_EXPRESSAO_PERCENTUAL_DIFERIMENTO,
                    tt.TRTR_EXPRESSAO_VALOR_DIFERIMENTO,
                    tt.TRTR_IN_POSSUI_PERCENTUAL_REDUCAO, tt.TRTR_IN_EXIGE_GRUPO_DESONERACAO,
                    tt.TRTR_IN_POSSUI_MONOFASIA,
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
                LIMIT 1", p);
        }

        private decimal BuscarPercentualReducao(long cltrId, int tbtoId, string data)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["cltr_id"] = cltrId;
            p["tbto_id"] = tbtoId;
            p["data"] = data;
            var r = DbOficial.QueryFirstOrDefault(@"
                SELECT PERE_VALOR FROM PERCENTUAL_REDUCAO
                WHERE PERE_CLTR_ID = :cltr_id AND PERE_TBTO_ID = :tbto_id
                  AND :data BETWEEN PERE_INICIO_VIGENCIA AND COALESCE(PERE_FIM_VIGENCIA, :data)
                LIMIT 1", p);
            return r != null ? ArredondamentoUtils.ToDecimal(r["PERE_VALOR"], 0m) : 0m;
        }

        private void CalcularTributoIndividual(
            int tbtoId,
            Dictionary<string, object> cltr,
            decimal bcInformada,
            decimal quantidade,
            string unidade,
            decimal isCalculado,
            decimal aliqNominalPct,
            string data,
            out decimal pRedPct,
            out decimal pAliqEfetPct,
            out decimal vBC,
            out decimal vTribDevido,
            out decimal vDif,
            out string memoria)
        {
            long indGibs = Convert.ToInt64(cltr["SITR_IND_GIBSCBS"] ?? 0L);
            long indMono = Convert.ToInt64(cltr["TRTR_IN_POSSUI_MONOFASIA"] ?? 0L);
            if (indGibs == 0 && indMono == 0)
            {
                pRedPct = 0m; pAliqEfetPct = 0m; vBC = 0m; vTribDevido = 0m; vDif = 0m;
                memoria = "Operação sem destaque de IBS/CBS (isenção/imunidade/não incidência).";
                return;
            }

            long cltrId = Convert.ToInt64(cltr["CLTR_ID"]);
            bool possuiRed = Convert.ToInt64(cltr["TRTR_IN_POSSUI_PERCENTUAL_REDUCAO"] ?? 0L) != 0;
            bool exigeDeson = Convert.ToInt64(cltr["TRTR_IN_EXIGE_GRUPO_DESONERACAO"] ?? 0L) != 0;
            bool possuiMono = indMono != 0;

            pRedPct = possuiRed ? ArredondamentoUtils.ArredondarAliquotaPublicada(BuscarPercentualReducao(cltrId, tbtoId, data)) : 0m;
            decimal redFracao = ArredondamentoUtils.PercentualParaFracao(pRedPct);

            string tipoAliq = Convert.ToString(cltr["CLTR_TIPO_ALIQUOTA"] ?? "Padrão");
            bool divididaPorCem = (tipoAliq != "Sem alíquota" && !possuiMono);
            decimal valorAliq = divididaPorCem ? ArredondamentoUtils.PercentualParaFracao(aliqNominalPct) : 0m;

            string exprAliq = Convert.ToString(cltr["TRTR_EXPRESSAO_ALIQUOTA"] ?? "").Trim();
            string exprAliqEfet = Convert.ToString(cltr["TRTR_EXPRESSAO_ALIQUOTA_EFETIVA"] ?? "").Trim();
            string exprBC = Convert.ToString(cltr["TRTR_EXPRESSAO_BASE_CALCULO"] ?? "").Trim();
            string exprCalc = Convert.ToString(cltr["TRTR_EXPRESSAO_TRIBUTO_CALCULADO"] ?? "").Trim();
            string exprDev = Convert.ToString(cltr["TRTR_EXPRESSAO_TRIBUTO_DEVIDO"] ?? "").Trim();
            string exprPDif = Convert.ToString(cltr["TRTR_EXPRESSAO_PERCENTUAL_DIFERIMENTO"] ?? "").Trim();
            string exprVDif = Convert.ToString(cltr["TRTR_EXPRESSAO_VALOR_DIFERIMENTO"] ?? "").Trim();

            Dictionary<string, decimal> vars = new Dictionary<string, decimal>();
            vars["aliquota"] = valorAliq;
            vars["quantidade"] = quantidade;
            vars["percentualReducao"] = redFracao;
            vars["pRedutorCompraGov"] = 0m;
            vars["aliquotaPadraoOuReferencia"] = 0m;
            vars["aliquotaReferencia"] = 0m;
            vars["aliquotaAdValorem"] = 0m;
            vars["aliquotaAdRem"] = 0m;
            vars["aliquotaAdRemPrincipal"] = 0.7925m;
            vars["aliquotaAdRemSecundaria"] = 0.1922m;
            vars["variacaoPontoPercentual"] = 5m;
            vars["pBio"] = 0.30m;
            vars["percentualDiferimento"] = 1.00m;
            vars["baseCalculoInformada"] = bcInformada;
            vars["impostoSeletivoInformado"] = 0m;
            vars["impostoSeletivoCalculado"] = isCalculado;
            vars["ajuste"] = 0m;
            vars["redutor"] = 0m;

            bool usaVarAliq = Regex.IsMatch(exprAliq, @"\baliquota\b");
            decimal resAliq;
            if (divididaPorCem && !usaVarAliq && !exigeDeson && exprAliq != "0")
                resAliq = valorAliq;
            else if (!string.IsNullOrEmpty(exprAliq))
                resAliq = AvaliadorExpressao.Avaliar(exprAliq, vars);
            else
                resAliq = valorAliq;

            if (divididaPorCem) resAliq = ArredondamentoUtils.PublicarAliquota(resAliq);
            vars["aliquota"] = resAliq;

            decimal resAliqEfet = !string.IsNullOrEmpty(exprAliqEfet) ? AvaliadorExpressao.Avaliar(exprAliqEfet, vars) : resAliq;
            if (divididaPorCem) resAliqEfet = ArredondamentoUtils.PublicarAliquota(resAliqEfet);
            vars["aliquotaEfetiva"] = resAliqEfet;

            decimal resBC = !string.IsNullOrEmpty(exprBC) ? AvaliadorExpressao.Avaliar(exprBC, vars) : bcInformada;
            if (!possuiMono) resBC = ArredondamentoUtils.ArredondarValorFiscal(resBC);
            if (resBC < 0m) resBC = 0m;
            vars["baseCalculo"] = resBC;

            decimal calcExato = !string.IsNullOrEmpty(exprCalc) ? AvaliadorExpressao.Avaliar(exprCalc, vars) : 0m;
            decimal resCalc = ArredondamentoUtils.ArredondarValorFiscal(calcExato);
            vars["tributoCalculado"] = resCalc;

            decimal resDev = !string.IsNullOrEmpty(exprDev) ? ArredondamentoUtils.ArredondarValorFiscal(AvaliadorExpressao.Avaliar(exprDev, vars)) : resCalc;
            vDif = 0m;
            decimal pDifPct = 0m;
            if (!string.IsNullOrEmpty(exprPDif) && !string.IsNullOrEmpty(exprVDif))
            {
                decimal pDifFrac = ArredondamentoUtils.PublicarAliquota(AvaliadorExpressao.Avaliar(exprPDif, vars));
                pDifPct = ArredondamentoUtils.FracaoParaPercentual(pDifFrac);
                vars["percentualDiferimento"] = pDifFrac;
                vars["tributoCalculado"] = calcExato;
                vDif = ArredondamentoUtils.ArredondarValorFiscal(AvaliadorExpressao.Avaliar(exprVDif, vars));
                resDev = resCalc - vDif;
                if (resDev < 0m) resDev = 0m;
            }

            if (exigeDeson)
            {
                resDev = 0m;
                pAliqEfetPct = 0m;
            }
            else
            {
                pAliqEfetPct = divididaPorCem
                    ? ArredondamentoUtils.ArredondarAliquotaPublicada(ArredondamentoUtils.FracaoParaPercentual(resAliqEfet))
                    : resAliqEfet;
            }
            vBC = resBC;
            vTribDevido = resDev;

            string tmpl = Convert.ToString(cltr["CLTR_MEMORIA_CALCULO"] ?? "");
            memoria = tmpl
                .Replace("[norma]", Convert.ToString(cltr["norma_curta"] ?? "LC 214/2025"))
                .Replace("[tratamento]", Convert.ToString(cltr["TRTR_DESCRICAO"] ?? ""))
                .Replace("[base_calculo]", ArredondamentoUtils.FormatarMoedaBR(vBC))
                .Replace("[aliquota_ad_valorem]", ArredondamentoUtils.FormatarPercentualBR(aliqNominalPct))
                .Replace("[aliquota_ad_rem]", "0,00")
                .Replace("[quantidade]", Convert.ToString(quantidade, CultureInfo.InvariantCulture))
                .Replace("[unidade]", unidade ?? "UN")
                .Replace("[percentual_reducao]", ArredondamentoUtils.FormatarPercentualBR(pRedPct))
                .Replace("[percentual_diferimento]", ArredondamentoUtils.FormatarPercentualBR(pDifPct))
                .Replace("[valor_diferimento]", ArredondamentoUtils.FormatarMoedaBR(vDif))
                .Replace("[aliquota_desoneracao]", "0,00")
                .Replace("[montante_desoneracao]", "0,00");
        }

        public Dictionary<string, object> ProcessarItem(ItemNFeExtraido item, ParametrosSimulacaoRTC p)
        {
            string dataSim = string.IsNullOrWhiteSpace(p.DataFatoGerador) ? "2027-01-01" : p.DataFatoGerador.Trim();
            string natureza = (!string.IsNullOrEmpty(item.Nbs) && string.IsNullOrEmpty(item.Ncm)) ? "SERVICO" : "BEM";

            BaseCalculoUnificadaService.ResultadoBC bcUnif = BaseCalculoUnificadaService.CalcularPublicada(
                item.ObterComponentesBC(), 2026, natureza, item.Modelo
            );
            decimal precoLiqRtc = bcUnif.BaseRG < 0m ? 0m : bcUnif.BaseRG;
            decimal precoBrutoOp = ArredondamentoUtils.ArredondarValorFiscal(
                (item.VProd + item.VFrete + item.VSeg + item.VOutro + item.VIi) - item.VDesc
            );

            // Descrição NCM e sugestões
            string descNcm = "NCM não informada";
            if (!string.IsNullOrEmpty(item.Ncm))
            {
                var rNcm = DbOficial.QueryFirstOrDefault(
                    "SELECT NCM_DESCRICAO FROM NCM WHERE NCM_CD = ? ORDER BY NCM_INICIO_VIGENCIA DESC LIMIT 1",
                    null, item.Ncm
                );
                descNcm = rNcm != null ? Convert.ToString(rNcm["NCM_DESCRICAO"]) : "NCM não localizada na tabela vigente";
            }

            List<string> sugestoesTxt = new List<string>();
            string melhorCClassAuto = null;
            if (!string.IsNullOrEmpty(item.Ncm) && item.Ncm.Length == 8)
            {
                Dictionary<string, object> ps = new Dictionary<string, object>();
                ps["ncm"] = item.Ncm;
                ps["data"] = dataSim;
                var rowsSug = DbOficial.Query(@"
                    SELECT DISTINCT st.SITR_CD AS cst, ct.CLTR_CD AS cod, ct.CLTR_DESCRICAO AS desc,
                           COALESCE(pr.PERE_VALOR, 0.0) AS red, ct.CLTR_ID AS id
                    FROM NCM_APLICAVEL n
                    JOIN CLASSIFICACAO_TRIBUTARIA ct ON ct.CLTR_ID = n.NCMA_CLTR_ID
                    JOIN SITUACAO_TRIBUTARIA st ON st.SITR_ID = ct.CLTR_SITR_ID
                    JOIN TRIBUTO_SITUACAO_TRIBUTARIA tst ON tst.TRST_SITR_ID = st.SITR_ID AND tst.TRST_TBTO_ID = 2
                    LEFT JOIN PERCENTUAL_REDUCAO pr ON pr.PERE_CLTR_ID = ct.CLTR_ID AND pr.PERE_TBTO_ID = 2
                        AND :data BETWEEN pr.PERE_INICIO_VIGENCIA AND COALESCE(pr.PERE_FIM_VIGENCIA, :data)
                    WHERE n.NCMA_NCM_CD = SUBSTR(:ncm, 1, LENGTH(n.NCMA_NCM_CD))
                      AND :data BETWEEN n.NCMA_INICIO_VIGENCIA AND COALESCE(n.NCMA_FIM_VIGENCIA, :data)
                      AND :data BETWEEN ct.CLTR_INICIO_VIGENCIA AND COALESCE(ct.CLTR_FIM_VIGENCIA, :data)
                    ORDER BY red DESC, ct.CLTR_CD", ps);

                foreach (var rs in rowsSug)
                {
                    long cid = Convert.ToInt64(rs["id"]);
                    string cod = Convert.ToString(rs["cod"]);
                    if (cod != "000001" && ValidarNcmContraAnexo(item.Ncm, cid, dataSim))
                    {
                        decimal redV = ArredondamentoUtils.ToDecimal(rs["red"], 0m);
                        if (melhorCClassAuto == null && redV > 0m) melhorCClassAuto = cod;
                        string dCurta = Convert.ToString(rs["desc"]);
                        if (dCurta.Length > 50) dCurta = dCurta.Substring(0, 50) + "...";
                        sugestoesTxt.Add(string.Format("{0}/{1} (-{2}%): {3}", rs["cst"], cod, ArredondamentoUtils.FormatarPercentualBR(redV), dCurta));
                    }
                }
            }

            string cclassUso = (p.UsarCClassTribDoXml && !string.IsNullOrEmpty(item.XmlCClassTrib))
                ? item.XmlCClassTrib.PadLeft(6, '0')
                : (p.CClassTribPadrao ?? "000001").PadLeft(6, '0');

            List<string> avisos = new List<string>();
            if (p.AplicarBeneficioNcmAutomatico && cclassUso == "000001" && melhorCClassAuto != null)
            {
                cclassUso = melhorCClassAuto;
                avisos.Add("Aplicado benefício automático NCM cClassTrib " + melhorCClassAuto);
            }

            Dictionary<string, object> dadosCltr = BuscarDadosClassificacao(cclassUso, dataSim);
            if (dadosCltr == null)
            {
                avisos.Add("cClassTrib " + cclassUso + " não encontrada; usado 000001.");
                cclassUso = "000001";
                dadosCltr = BuscarDadosClassificacao("000001", dataSim);
            }

            string estadoRtc = "CALCULO_SIMULADO";
            if (!ValidarNcmContraAnexo(item.Ncm, Convert.ToInt64(dadosCltr["CLTR_ID"]), dataSim))
            {
                estadoRtc = "ALERTA_VINCULO_NCM";
                avisos.Add(string.Format("REG-011: NCM {0} não vinculada ao anexo da cClassTrib {1}.", item.Ncm, cclassUso));
            }

            decimal pRedCbs, pEfetCbs, vbcRtc, vCbs, vDifCbs;
            string memCbs;
            CalcularTributoIndividual(2, dadosCltr, precoLiqRtc, item.QTrib, item.UTrib, 0m, p.AliquotaCbsNominal, dataSim,
                out pRedCbs, out pEfetCbs, out vbcRtc, out vCbs, out vDifCbs, out memCbs);

            decimal pRedUf, pEfetUf, vbcUf, vIbsUf, vDifUf;
            string memUf;
            CalcularTributoIndividual(3, dadosCltr, precoLiqRtc, item.QTrib, item.UTrib, 0m, p.AliquotaIbsUfNominal, dataSim,
                out pRedUf, out pEfetUf, out vbcUf, out vIbsUf, out vDifUf, out memUf);

            decimal pRedMun, pEfetMun, vbcMun, vIbsMun, vDifMun;
            string memMun;
            CalcularTributoIndividual(4, dadosCltr, precoLiqRtc, item.QTrib, item.UTrib, 0m, p.AliquotaIbsMunNominal, dataSim,
                out pRedMun, out pEfetMun, out vbcMun, out vIbsMun, out vDifMun, out memMun);

            decimal vIbsTotal = vIbsUf + vIbsMun;

            decimal aliqIcmsFrac = ArredondamentoUtils.PercentualParaFracao(item.PIcms);
            decimal aliqIpiFrac = ArredondamentoUtils.PercentualParaFracao(item.PIpi);
            decimal aliqPisFrac = ArredondamentoUtils.PercentualParaFracao(item.PPis);
            decimal aliqCofinsFrac = ArredondamentoUtils.PercentualParaFracao(item.PCofins);

            decimal aliqCbsFrac = ArredondamentoUtils.PercentualParaFracao(pEfetCbs);
            decimal aliqIbsFrac = ArredondamentoUtils.PercentualParaFracao(pEfetUf + pEfetMun);

            decimal atualPrecoTotalLiq = ArredondamentoUtils.ArredondarValorFiscal(precoLiqRtc + item.VIpi);
            decimal atualValorTotalNF = ArredondamentoUtils.ArredondarValorFiscal(precoBrutoOp + item.VIpi + item.VIcmsST + item.VFcpST);

            // Bloco 2: Regime 2027 com ICMS
            decimal r27PrecoComIcms = (aliqIcmsFrac > 0m && aliqIcmsFrac < 1m)
                ? ArredondamentoUtils.ArredondarValorFiscal(precoLiqRtc / (1m - aliqIcmsFrac))
                : precoLiqRtc;
            decimal r27VlIpi = ArredondamentoUtils.ArredondarValorFiscal(precoLiqRtc * aliqIpiFrac);
            decimal somaR27 = r27PrecoComIcms + r27VlIpi + vCbs + vIbsTotal;
            decimal r27VlIcms = ArredondamentoUtils.ArredondarValorFiscal(somaR27 * aliqIcmsFrac);
            decimal r27PrecoTotal = ArredondamentoUtils.ArredondarValorFiscal(somaR27);

            // Bloco 3: Regime 2027 Preço Líquido
            decimal r27LiqVlIpi = r27VlIpi;
            decimal somaR27Liq = precoLiqRtc + r27LiqVlIpi + vCbs + vIbsTotal;
            decimal r27LiqVlIcms = ArredondamentoUtils.ArredondarValorFiscal(somaR27Liq * aliqIcmsFrac);
            decimal r27LiqPrecoTotal = ArredondamentoUtils.ArredondarValorFiscal(somaR27Liq);

            decimal varRs = r27PrecoTotal - atualValorTotalNF;
            decimal varPct = atualValorTotalNF > 0m ? Math.Round(varRs / atualValorTotalNF, 4, MidpointRounding.ToEven) : 0m;

            string chaveBase = !string.IsNullOrEmpty(item.ChaveNFe)
                ? item.ChaveNFe
                : string.Format("{0}_{1}_{2}", item.EmitCnpjCpf, item.Serie, item.NumeroNF);

            Dictionary<string, object> reg = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            reg["chave_unica_item"] = chaveBase + "_" + item.NItem;
            reg["arquivo_origem"] = item.ArquivoOrigem;
            reg["chave_nfe"] = item.ChaveNFe;
            reg["modelo"] = item.Modelo;
            reg["serie"] = item.Serie;
            reg["numero_nf"] = item.NumeroNF;
            reg["data_emissao"] = item.DataEmissao;
            reg["natureza_operacao"] = item.NaturezaOperacao;
            reg["emit_cnpj_cpf"] = item.EmitCnpjCpf;
            reg["emit_nome"] = item.EmitNome;
            reg["emit_uf"] = item.EmitUF;
            reg["dest_cnpj_cpf"] = item.DestCnpjCpf;
            reg["dest_nome"] = item.DestNome;
            reg["dest_uf"] = item.DestUF;
            reg["dest_municipio"] = item.DestMunicipio;
            reg["dest_cmun"] = item.DestCMun;

            reg["n_item"] = item.NItem;
            reg["c_prod"] = item.CProd;
            reg["x_prod"] = item.XProd;
            reg["inf_ad_prod"] = item.InfAdProd;
            reg["ncm"] = item.Ncm;
            reg["ncm_descricao_rfb"] = descNcm;
            reg["cfop"] = item.Cfop;
            reg["u_com"] = item.UCom;
            reg["q_com_xml"] = item.QCom;
            reg["v_un_com_xml"] = item.VUnCom;

            reg["data_simulacao_rtc"] = dataSim;
            reg["cst_rtc"] = Convert.ToString(dadosCltr["SITR_CD"]);
            reg["cclasstrib_rtc"] = cclassUso;
            reg["cclasstrib_descricao"] = Convert.ToString(dadosCltr["CLTR_DESCRICAO"] ?? "");
            reg["tratamento_descricao"] = Convert.ToString(dadosCltr["TRTR_DESCRICAO"] ?? "");
            reg["fundamentacao_legal"] = Convert.ToString(dadosCltr["norma_curta"] ?? "LC 214/2025");
            reg["estado_calculo_rtc"] = estadoRtc;
            reg["sugestoes_cclasstrib_ncm"] = string.Join("; ", sugestoesTxt.ToArray());
            reg["avisos_rtc"] = string.Join(" | ", avisos.ToArray());
            reg["memoria_calculo_rtc"] = string.Format("CBS: {0} | IBS UF: {1}% (R$ {2}) | IBS Mun: {3}% (R$ {4})",
                memCbs,
                ArredondamentoUtils.FormatarPercentualBR(pEfetUf), ArredondamentoUtils.FormatarMoedaBR(vIbsUf),
                ArredondamentoUtils.FormatarPercentualBR(pEfetMun), ArredondamentoUtils.FormatarMoedaBR(vIbsMun));

            reg["xml_vbc_ibscbs_2026"] = item.XmlVbcIbsCbs;
            reg["xml_vcbs_2026"] = item.XmlVCbs;
            reg["xml_vibs_2026"] = item.XmlVIbs;

            reg["item_codigo_sim"] = !string.IsNullOrEmpty(item.XProd) ? item.XProd : item.CProd;
            reg["cst_icms_sim"] = item.CstIcmsCompleto;
            reg["atual_preco_liquido"] = precoLiqRtc;
            reg["atual_qtde"] = 1m;
            reg["atual_preco_bruto"] = precoBrutoOp;
            reg["atual_aliq_icms"] = aliqIcmsFrac;
            reg["atual_vl_icms"] = item.VIcms;
            reg["atual_aliq_ipi"] = aliqIpiFrac;
            reg["atual_vl_ipi"] = item.VIpi;
            reg["atual_aliq_pis"] = aliqPisFrac;
            reg["atual_vl_pis"] = item.VPis;
            reg["atual_aliq_cofins"] = aliqCofinsFrac;
            reg["atual_vl_cofins"] = item.VCofins;
            reg["atual_preco_total_liq"] = atualPrecoTotalLiq;
            reg["atual_valor_total_nf_item"] = atualValorTotalNF;

            reg["rtc_vbc_ibscbs"] = vbcRtc;
            reg["rtc_p_red_cbs_pct"] = pRedCbs;
            reg["rtc_p_aliq_efet_cbs_pct"] = pEfetCbs;
            reg["rtc_v_cbs"] = vCbs;
            reg["rtc_v_ibs_uf"] = vIbsUf;
            reg["rtc_v_ibs_mun"] = vIbsMun;
            reg["rtc_v_ibs_total"] = vIbsTotal;
            reg["rtc_v_is"] = 0m;

            reg["r27_preco_liquido"] = precoLiqRtc;
            reg["r27_preco_com_icms"] = r27PrecoComIcms;
            reg["r27_qtde"] = 1m;
            reg["r27_aliq_icms"] = aliqIcmsFrac;
            reg["r27_vl_icms"] = r27VlIcms;
            reg["r27_aliq_ipi"] = aliqIpiFrac;
            reg["r27_vl_ipi"] = r27VlIpi;
            reg["r27_aliq_cbs"] = aliqCbsFrac;
            reg["r27_vl_cbs"] = vCbs;
            reg["r27_aliq_ibs"] = aliqIbsFrac;
            reg["r27_vl_ibs"] = vIbsTotal;
            reg["r27_preco_total"] = r27PrecoTotal;

            reg["r27_liq_preco_liquido"] = precoLiqRtc;
            reg["r27_liq_qtde"] = 1m;
            reg["r27_liq_aliq_icms"] = aliqIcmsFrac;
            reg["r27_liq_vl_icms"] = r27LiqVlIcms;
            reg["r27_liq_aliq_ipi"] = aliqIpiFrac;
            reg["r27_liq_vl_ipi"] = r27LiqVlIpi;
            reg["r27_liq_aliq_cbs"] = aliqCbsFrac;
            reg["r27_liq_vl_cbs"] = vCbs;
            reg["r27_liq_aliq_ibs"] = aliqIbsFrac;
            reg["r27_liq_vl_ibs"] = vIbsTotal;
            reg["r27_liq_preco_total"] = r27LiqPrecoTotal;

            reg["variacao_r27_vs_bruto_rs"] = varRs;
            reg["variacao_r27_vs_bruto_pct"] = varPct;

            return reg;
        }

        public void Dispose()
        {
            if (DbOficial != null)
            {
                DbOficial.Dispose();
                DbOficial = null;
            }
        }
    }
}
