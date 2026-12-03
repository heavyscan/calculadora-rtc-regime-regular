using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Web.Script.Serialization;

namespace CalculadoraRTC
{
    public sealed class RepositorioResultadosDB : IDisposable
    {
        public SqliteDb Db { get; private set; }
        public string CaminhoDb { get { return Db.Caminho; } }

        private static readonly string[] ColunasTabela = new string[]
        {
            "chave_unica_item", "data_hora_processamento", "arquivo_origem", "chave_nfe",
            "modelo", "serie", "numero_nf", "data_emissao", "natureza_operacao",
            "emit_cnpj_cpf", "emit_nome", "emit_uf",
            "dest_cnpj_cpf", "dest_nome", "dest_uf", "dest_municipio", "dest_cmun",
            "n_item", "c_prod", "x_prod", "inf_ad_prod", "ncm", "ncm_descricao_rfb",
            "cfop", "u_com", "q_com_xml", "v_un_com_xml",
            "data_simulacao_rtc", "cst_rtc", "cclasstrib_rtc", "cclasstrib_descricao",
            "tratamento_descricao", "fundamentacao_legal", "estado_calculo_rtc",
            "sugestoes_cclasstrib_ncm", "avisos_rtc", "memoria_calculo_rtc",
            "xml_vbc_ibscbs_2026", "xml_vcbs_2026", "xml_vibs_2026",
            "item_codigo_sim", "cst_icms_sim",
            "atual_preco_liquido", "atual_qtde", "atual_preco_bruto",
            "atual_aliq_icms", "atual_vl_icms", "atual_aliq_ipi", "atual_vl_ipi",
            "atual_aliq_pis", "atual_vl_pis", "atual_aliq_cofins", "atual_vl_cofins",
            "atual_preco_total_liq", "atual_valor_total_nf_item",
            "rtc_vbc_ibscbs", "rtc_p_red_cbs_pct", "rtc_p_aliq_efet_cbs_pct", "rtc_v_cbs",
            "rtc_v_ibs_uf", "rtc_v_ibs_mun", "rtc_v_ibs_total", "rtc_v_is",
            "r27_preco_liquido", "r27_preco_com_icms", "r27_qtde",
            "r27_aliq_icms", "r27_vl_icms", "r27_aliq_ipi", "r27_vl_ipi",
            "r27_aliq_cbs", "r27_vl_cbs", "r27_aliq_ibs", "r27_vl_ibs", "r27_preco_total",
            "r27_liq_preco_liquido", "r27_liq_qtde",
            "r27_liq_aliq_icms", "r27_liq_vl_icms", "r27_liq_aliq_ipi", "r27_liq_vl_ipi",
            "r27_liq_aliq_cbs", "r27_liq_vl_cbs", "r27_liq_aliq_ibs", "r27_liq_vl_ibs",
            "r27_liq_preco_total",
            "variacao_r27_vs_bruto_rs", "variacao_r27_vs_bruto_pct",
            "payload_xml_json"
        };

        public static string CaminhoPadrao()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "banco_reforma_tributaria.db");
        }

        public RepositorioResultadosDB(string caminho)
        {
            string arq = string.IsNullOrWhiteSpace(caminho) ? CaminhoPadrao() : caminho;
            string dir = Path.GetDirectoryName(Path.GetFullPath(arq));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            Db = new SqliteDb(arq, false);
            InicializarSchema();
        }

        private void InicializarSchema()
        {
            Db.ExecuteNonQuery(@"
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
                    avisos_rtc TEXT,
                    memoria_calculo_rtc TEXT,
                    xml_vbc_ibscbs_2026 REAL,
                    xml_vcbs_2026 REAL,
                    xml_vibs_2026 REAL,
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
                    rtc_vbc_ibscbs REAL,
                    rtc_p_red_cbs_pct REAL,
                    rtc_p_aliq_efet_cbs_pct REAL,
                    rtc_v_cbs REAL,
                    rtc_v_ibs_uf REAL,
                    rtc_v_ibs_mun REAL,
                    rtc_v_ibs_total REAL,
                    rtc_v_is REAL,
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

                CREATE VIEW IF NOT EXISTS vw_resumo_por_nfe AS
                SELECT
                    chave_nfe, numero_nf, serie, data_emissao,
                    emit_cnpj_cpf, emit_nome, emit_uf,
                    dest_cnpj_cpf, dest_nome, dest_uf,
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
            ");
        }

        public void SalvarParametros(ParametrosSimulacaoRTC p)
        {
            Db.ExecuteNonQuery("BEGIN;");
            try
            {
                SalvarCfg("data_fato_gerador", p.DataFatoGerador);
                SalvarCfg("aliquota_cbs_nominal", p.AliquotaCbsNominal.ToString(CultureInfo.InvariantCulture));
                SalvarCfg("aliquota_ibs_uf_nominal", p.AliquotaIbsUfNominal.ToString(CultureInfo.InvariantCulture));
                SalvarCfg("aliquota_ibs_mun_nominal", p.AliquotaIbsMunNominal.ToString(CultureInfo.InvariantCulture));
                SalvarCfg("cclasstrib_padrao", p.CClassTribPadrao);
                SalvarCfg("usar_cclasstrib_do_xml", p.UsarCClassTribDoXml ? "1" : "0");
                SalvarCfg("aplicar_beneficio_ncm_automatico", p.AplicarBeneficioNcmAutomatico ? "1" : "0");
                Db.ExecuteNonQuery("COMMIT;");
            }
            catch
            {
                Db.ExecuteNonQuery("ROLLBACK;");
                throw;
            }
        }

        private void SalvarCfg(string k, string v)
        {
            Db.ExecuteParameterized("INSERT OR REPLACE INTO configuracoes (chave, valor) VALUES (?, ?)", k, v ?? "");
        }

        public ParametrosSimulacaoRTC CarregarParametros()
        {
            ParametrosSimulacaoRTC p = new ParametrosSimulacaoRTC();
            var rows = Db.Query("SELECT chave, valor FROM configuracoes", null);
            foreach (var r in rows)
            {
                string k = Convert.ToString(r["chave"]);
                string v = Convert.ToString(r["valor"]);
                if (k == "data_fato_gerador") p.DataFatoGerador = v;
                else if (k == "aliquota_cbs_nominal") p.AliquotaCbsNominal = ArredondamentoUtils.ToDecimal(v, 11.34m);
                else if (k == "aliquota_ibs_uf_nominal") p.AliquotaIbsUfNominal = ArredondamentoUtils.ToDecimal(v, 0.05m);
                else if (k == "aliquota_ibs_mun_nominal") p.AliquotaIbsMunNominal = ArredondamentoUtils.ToDecimal(v, 0.05m);
                else if (k == "cclasstrib_padrao") p.CClassTribPadrao = v;
                else if (k == "usar_cclasstrib_do_xml") p.UsarCClassTribDoXml = (v == "1");
                else if (k == "aplicar_beneficio_ncm_automatico") p.AplicarBeneficioNcmAutomatico = (v == "1");
            }
            return p;
        }

        public void SalvarLote(IList<ItemNFeExtraido> itensXml, IList<Dictionary<string, object>> calculados, out int novos, out int atualizados)
        {
            novos = 0;
            atualizados = 0;
            HashSet<string> existentes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Db.Query("SELECT chave_unica_item FROM itens_reforma_tributaria", null))
                existentes.Add(Convert.ToString(r["chave_unica_item"]));

            StringBuilder sbPh = new StringBuilder();
            for (int i = 0; i < ColunasTabela.Length; i++)
            {
                if (i > 0) sbPh.Append(", ");
                sbPh.Append("?");
            }
            string sql = string.Format("INSERT OR REPLACE INTO itens_reforma_tributaria ({0}) VALUES ({1})",
                string.Join(", ", ColunasTabela), sbPh.ToString());

            JavaScriptSerializer js = new JavaScriptSerializer();
            string agora = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            Db.ExecuteNonQuery("BEGIN;");
            try
            {
                for (int i = 0; i < calculados.Count; i++)
                {
                    Dictionary<string, object> reg = calculados[i];
                    string ch = Convert.ToString(reg["chave_unica_item"]);
                    if (existentes.Contains(ch)) atualizados++;
                    else { novos++; existentes.Add(ch); }

                    string payloadJson = js.Serialize(itensXml[i]);
                    object[] args = new object[ColunasTabela.Length];
                    for (int c = 0; c < ColunasTabela.Length; c++)
                    {
                        string col = ColunasTabela[c];
                        if (col == "data_hora_processamento") args[c] = agora;
                        else if (col == "payload_xml_json") args[c] = payloadJson;
                        else args[c] = reg.ContainsKey(col) ? reg[col] : null;
                    }
                    Db.ExecuteParameterized(sql, args);
                }
                Db.ExecuteNonQuery("COMMIT;");
            }
            catch
            {
                Db.ExecuteNonQuery("ROLLBACK;");
                throw;
            }
        }

        public int RecalcularTudo(MotorCalculadoraRTC motor, ParametrosSimulacaoRTC paramsRtc)
        {
            var rows = Db.Query("SELECT payload_xml_json FROM itens_reforma_tributaria ORDER BY data_emissao, numero_nf, n_item", null);
            if (rows.Count == 0) { SalvarParametros(paramsRtc); return 0; }

            JavaScriptSerializer js = new JavaScriptSerializer();
            List<ItemNFeExtraido> itensXml = new List<ItemNFeExtraido>(rows.Count);
            List<Dictionary<string, object>> calcs = new List<Dictionary<string, object>>(rows.Count);
            foreach (var r in rows)
            {
                ItemNFeExtraido it = js.Deserialize<ItemNFeExtraido>(Convert.ToString(r["payload_xml_json"]));
                itensXml.Add(it);
                calcs.Add(motor.ProcessarItem(it, paramsRtc));
            }
            int n, a;
            SalvarLote(itensXml, calcs, out n, out a);
            SalvarParametros(paramsRtc);
            return calcs.Count;
        }

        public List<Dictionary<string, object>> ListarItens(string busca)
        {
            if (string.IsNullOrWhiteSpace(busca))
            {
                return Db.Query("SELECT * FROM itens_reforma_tributaria ORDER BY data_emissao DESC, CAST(numero_nf AS INTEGER) DESC, n_item ASC", null);
            }
            string lk = "%" + busca.Trim() + "%";
            return Db.Query(@"
                SELECT * FROM itens_reforma_tributaria
                WHERE numero_nf LIKE ? OR chave_nfe LIKE ? OR emit_nome LIKE ? OR emit_cnpj_cpf LIKE ?
                   OR dest_nome LIKE ? OR dest_cnpj_cpf LIKE ? OR c_prod LIKE ? OR x_prod LIKE ?
                   OR ncm LIKE ? OR cclasstrib_rtc LIKE ? OR inf_ad_prod LIKE ?
                ORDER BY data_emissao DESC, CAST(numero_nf AS INTEGER) DESC, n_item ASC",
                null, lk, lk, lk, lk, lk, lk, lk, lk, lk, lk, lk);
        }

        public List<Dictionary<string, object>> ListarResumoPorNFe()
        {
            return Db.Query("SELECT * FROM vw_resumo_por_nfe ORDER BY data_emissao DESC, CAST(numero_nf AS INTEGER) DESC", null);
        }

        public Dictionary<string, object> ObterTotaisGerais()
        {
            return Db.QueryFirstOrDefault(@"
                SELECT
                    COUNT(*) AS total_itens,
                    COUNT(DISTINCT chave_nfe) AS total_notas,
                    COALESCE(SUM(atual_valor_total_nf_item), 0.0) AS soma_bruto_atual,
                    COALESCE(SUM(atual_preco_liquido), 0.0) AS soma_base_rtc,
                    COALESCE(SUM(r27_vl_cbs), 0.0) AS soma_cbs_2027,
                    COALESCE(SUM(r27_vl_ibs), 0.0) AS soma_ibs_2027,
                    COALESCE(SUM(r27_preco_total), 0.0) AS soma_total_2027_icms,
                    COALESCE(SUM(r27_liq_preco_total), 0.0) AS soma_total_2027_liq
                FROM itens_reforma_tributaria", null);
        }

        public void ExcluirItens(IList<string> chaves)
        {
            if (chaves == null || chaves.Count == 0) return;
            Db.ExecuteNonQuery("BEGIN;");
            try
            {
                foreach (string ch in chaves)
                    Db.ExecuteParameterized("DELETE FROM itens_reforma_tributaria WHERE chave_unica_item = ?", ch);
                Db.ExecuteNonQuery("COMMIT;");
            }
            catch { Db.ExecuteNonQuery("ROLLBACK;"); throw; }
        }

        public void LimparTudo()
        {
            Db.ExecuteNonQuery("DELETE FROM itens_reforma_tributaria;");
        }

        public void Dispose()
        {
            if (Db != null) { Db.Dispose(); Db = null; }
        }
    }

    /// <summary>
    /// Exportador OpenXML (.xlsx) nativo de 3 abas ("Sim. RT", "Banco de Dados Consolidado" e "Resumo por NF-e") + CSV.
    /// Zero dependências externas.
    /// </summary>
    public static class ExportadorPlanilha
    {
        // Estilos indexados em styles.xml:
        // 0 = Normal, 1 = TituloBlocoAtual (azul escuro), 2 = TituloBloco2027 (verde escuro), 3 = TituloBloco2027Liq (roxo),
        // 4 = HeaderSubAtual, 5 = HeaderSub2027, 6 = HeaderSub2027Liq,
        // 7 = TextoEsq, 8 = TextoCentro, 9 = Moeda (R$ #,##0.00), 10 = Percentual (0.00%), 11 = Percentual4 (0.0000%), 12 = TotalMoeda, 13 = TotalTexto

        public static string ColLetter(int col1Based)
        {
            string res = "";
            int n = col1Based;
            while (n > 0)
            {
                int rem = (n - 1) % 26;
                res = (char)('A' + rem) + res;
                n = (n - 1) / 26;
            }
            return res;
        }

        private static string Esc(object val)
        {
            if (val == null) return "";
            return SecurityElement.Escape(Convert.ToString(val, CultureInfo.InvariantCulture)) ?? "";
        }

        private static string NumInv(object val)
        {
            decimal d = ArredondamentoUtils.ToDecimal(val, 0m);
            return d.ToString(CultureInfo.InvariantCulture);
        }

        private static void AddCellStr(StringBuilder sb, int r, int c, string val, int style)
        {
            sb.AppendFormat("<c r=\"{0}{1}\" s=\"{2}\" t=\"inlineStr\"><is><t>{3}</t></is></c>",
                ColLetter(c), r, style, Esc(val));
        }

        private static void AddCellNum(StringBuilder sb, int r, int c, object val, int style)
        {
            sb.AppendFormat("<c r=\"{0}{1}\" s=\"{2}\"><v>{3}</v></c>",
                ColLetter(c), r, style, NumInv(val));
        }

        private static void AddCellFormula(StringBuilder sb, int r, int c, string formulaSemIgual, object cachedVal, int style)
        {
            sb.AppendFormat("<c r=\"{0}{1}\" s=\"{2}\"><f>{3}</f><v>{4}</v></c>",
                ColLetter(c), r, style, Esc(formulaSemIgual), NumInv(cachedVal));
        }

        public static void ExportarXlsx(string caminhoSaida, List<Dictionary<string, object>> itens, List<Dictionary<string, object>> resumosNfe)
        {
            if (File.Exists(caminhoSaida)) File.Delete(caminhoSaida);
            using (FileStream fs = File.Create(caminhoSaida))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                WriteZipEntry(zip, "[Content_Types].xml", GerarContentTypes());
                WriteZipEntry(zip, "_rels/.rels", GerarRootRels());
                WriteZipEntry(zip, "xl/workbook.xml", GerarWorkbook());
                WriteZipEntry(zip, "xl/_rels/workbook.xml.rels", GerarWorkbookRels());
                WriteZipEntry(zip, "xl/styles.xml", GerarStyles());
                WriteZipEntry(zip, "xl/worksheets/sheet1.xml", GerarSheetSimRT(itens));
                WriteZipEntry(zip, "xl/worksheets/sheet2.xml", GerarSheetConsolidado(itens));
                WriteZipEntry(zip, "xl/worksheets/sheet3.xml", GerarSheetResumoNFe(resumosNfe));
            }
        }

        private static void WriteZipEntry(ZipArchive zip, string path, string xml)
        {
            ZipArchiveEntry entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using (StreamWriter sw = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            {
                sw.Write(xml);
            }
        }

        private static string GerarContentTypes()
        {
            return @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types"">
  <Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/>
  <Default Extension=""xml"" ContentType=""application/xml""/>
  <Override PartName=""/xl/workbook.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml""/>
  <Override PartName=""/xl/styles.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml""/>
  <Override PartName=""/xl/worksheets/sheet1.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml""/>
  <Override PartName=""/xl/worksheets/sheet2.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml""/>
  <Override PartName=""/xl/worksheets/sheet3.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml""/>
</Types>";
        }

        private static string GerarRootRels()
        {
            return @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
  <Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"" Target=""xl/workbook.xml""/>
</Relationships>";
        }

        private static string GerarWorkbook()
        {
            return @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<workbook xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"" xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships"">
  <sheets>
    <sheet name=""Sim. RT"" sheetId=""1"" r:id=""rId1""/>
    <sheet name=""Banco de Dados Consolidado"" sheetId=""2"" r:id=""rId2""/>
    <sheet name=""Resumo por NF-e"" sheetId=""3"" r:id=""rId3""/>
  </sheets>
</workbook>";
        }

        private static string GerarWorkbookRels()
        {
            return @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
  <Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"" Target=""worksheets/sheet1.xml""/>
  <Relationship Id=""rId2"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"" Target=""worksheets/sheet2.xml""/>
  <Relationship Id=""rId3"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"" Target=""worksheets/sheet3.xml""/>
  <Relationship Id=""rId4"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"" Target=""styles.xml""/>
</Relationships>";
        }

        private static string GerarStyles()
        {
            return @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<styleSheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
  <numFmts count=""3"">
    <numFmt numFmtId=""164"" formatCode=""&quot;R$&quot;\ #,##0.00;\-&quot;R$&quot;\ #,##0.00;&quot;R$&quot;\ &quot;-&quot;&quot;"" />
    <numFmt numFmtId=""165"" formatCode=""0.00%"" />
    <numFmt numFmtId=""166"" formatCode=""0.0000%"" />
  </numFmts>
  <fonts count=""4"">
    <font><sz val=""10""/><name val=""Segoe UI""/><color rgb=""FF111827""/></font>
    <font><b/><sz val=""11""/><name val=""Segoe UI""/><color rgb=""FFFFFFFF""/></font>
    <font><b/><sz val=""10""/><name val=""Segoe UI""/><color rgb=""FF111827""/></font>
    <font><b/><sz val=""10""/><name val=""Segoe UI""/><color rgb=""FF0F2942""/></font>
  </fonts>
  <fills count=""9"">
    <fill><patternFill patternType=""none""/></fill>
    <fill><patternFill patternType=""gray125""/></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FF1E3A5F""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FF0F5132""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FF3B2F63""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFD9E6F2""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFD1E7DD""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFE2D9F3""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFEEF2F6""/></patternFill></fill>
  </fills>
  <borders count=""3"">
    <border><left/><right/><top/><bottom/><diagonal/></border>
    <border>
      <left style=""thin""><color rgb=""FFD0D7DE""/></left>
      <right style=""thin""><color rgb=""FFD0D7DE""/></right>
      <top style=""thin""><color rgb=""FFD0D7DE""/></top>
      <bottom style=""thin""><color rgb=""FFD0D7DE""/></bottom>
      <diagonal/>
    </border>
    <border>
      <left style=""thin""><color rgb=""FFD0D7DE""/></left>
      <right style=""thin""><color rgb=""FFD0D7DE""/></right>
      <top style=""medium""><color rgb=""FF1F2937""/></top>
      <bottom style=""double""><color rgb=""FF1F2937""/></bottom>
      <diagonal/>
    </border>
  </borders>
  <cellStyleXfs count=""1""><xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0""/></cellStyleXfs>
  <cellXfs count=""14"">
    <xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0"" xfId=""0""/>
    <xf numFmtId=""0"" fontId=""1"" fillId=""2"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""1"" fillId=""3"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""1"" fillId=""4"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""2"" fillId=""5"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center"" wrapText=""1""/></xf>
    <xf numFmtId=""0"" fontId=""2"" fillId=""6"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center"" wrapText=""1""/></xf>
    <xf numFmtId=""0"" fontId=""2"" fillId=""7"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center"" wrapText=""1""/></xf>
    <xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyFont=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""left"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyFont=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""164"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyNumberFormat=""1"" applyFont=""1"" applyBorder=""1""/>
    <xf numFmtId=""165"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyNumberFormat=""1"" applyFont=""1"" applyBorder=""1""/>
    <xf numFmtId=""166"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyNumberFormat=""1"" applyFont=""1"" applyBorder=""1""/>
    <xf numFmtId=""164"" fontId=""3"" fillId=""8"" borderId=""2"" xfId=""0"" applyNumberFormat=""1"" applyFont=""1"" applyFill=""1"" applyBorder=""1""/>
    <xf numFmtId=""0"" fontId=""3"" fillId=""8"" borderId=""2"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1""/>
  </cellXfs>
</styleSheet>";
        }

        private static string GerarSheetSimRT(List<Dictionary<string, object>> itens)
        {
            StringBuilder sb = new StringBuilder(65536);
            sb.Append(@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<worksheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
  <sheetViews><sheetView workbookViewId=""0""><pane xSplit=""3"" ySplit=""2"" topLeftCell=""D3"" activePane=""bottomRight"" state=""frozen""/></sheetView></sheetViews>
  <cols>
    <col min=""1"" max=""1"" width=""20"" customWidth=""1""/>
    <col min=""2"" max=""3"" width=""12"" customWidth=""1""/>
    <col min=""4"" max=""15"" width=""15.5"" customWidth=""1""/>
    <col min=""16"" max=""16"" width=""3"" customWidth=""1""/>
    <col min=""17"" max=""28"" width=""15.5"" customWidth=""1""/>
    <col min=""29"" max=""29"" width=""3"" customWidth=""1""/>
    <col min=""30"" max=""40"" width=""15.5"" customWidth=""1""/>
  </cols>
  <sheetData>");

            // Row 1: Títulos dos 3 blocos
            sb.Append(@"<row r=""1"" ht=""26"" customHeight=""1"">");
            AddCellStr(sb, 1, 1, "REGIME ATUAL", 1);
            for (int c = 2; c <= 15; c++) AddCellStr(sb, 1, c, "", 1);
            AddCellStr(sb, 1, 17, "REGIME 2027 - REFORMA TRIBUTÁRIA", 2);
            for (int c = 18; c <= 28; c++) AddCellStr(sb, 1, c, "", 2);
            AddCellStr(sb, 1, 30, "REGIME 2027 - REFORMA TRIBUTÁRIA - PREÇO LÍQUIDO", 3);
            for (int c = 31; c <= 40; c++) AddCellStr(sb, 1, c, "", 3);
            sb.Append("</row>");

            // Row 2: Subcabeçalhos idênticos ao Sim. RT
            string[] h1 = { "Item", "NCM", "CST", "Preço Líquido", "Qtde", "Preço Bruto", "Aliq. ICMS", "VL ICMS", "Aliq. IPI", "VL IPI", "Aliq. PIS", "VL Pis", "Aliq. Cofins", "Vl Cofins", "Preço Total" };
            string[] h2 = { "Preço Líquido", "Preço com ICMS", "Qtde", "Aliq. ICMS", "VL ICMS", "Aliq. IPI", "VL IPI", "Aliq.CBS", "CSB", "Aliq.IBS", "IBS", "Preço Total" };
            string[] h3 = { "Preço Líquido", "Qtde", "Aliq. ICMS", "VL ICMS", "Aliq. IPI", "VL IPI", "Aliq.CBS", "CSB", "Aliq.IBS", "IBS", "Preço Total" };

            sb.Append(@"<row r=""2"" ht=""24"" customHeight=""1"">");
            for (int i = 0; i < h1.Length; i++) AddCellStr(sb, 2, i + 1, h1[i], 4);
            for (int i = 0; i < h2.Length; i++) AddCellStr(sb, 2, i + 17, h2[i], 5);
            for (int i = 0; i < h3.Length; i++) AddCellStr(sb, 2, i + 30, h3[i], 6);
            sb.Append("</row>");

            for (int i = 0; i < itens.Count; i++)
            {
                var it = itens[i];
                int r = i + 3;
                sb.AppendFormat(@"<row r=""{0}"">", r);

                AddCellStr(sb, r, 1, Convert.ToString(it["item_codigo_sim"]), 7);
                AddCellStr(sb, r, 2, Convert.ToString(it["ncm"]), 8);
                AddCellStr(sb, r, 3, Convert.ToString(it["cst_icms_sim"]), 8);
                AddCellNum(sb, r, 4, it["atual_preco_liquido"], 9);
                AddCellNum(sb, r, 5, it["atual_qtde"], 8);
                AddCellNum(sb, r, 6, it["atual_preco_bruto"], 9);
                AddCellNum(sb, r, 7, it["atual_aliq_icms"], 10);
                AddCellNum(sb, r, 8, it["atual_vl_icms"], 9);
                AddCellNum(sb, r, 9, it["atual_aliq_ipi"], 10);
                AddCellNum(sb, r, 10, it["atual_vl_ipi"], 9);
                AddCellNum(sb, r, 11, it["atual_aliq_pis"], 10);
                AddCellNum(sb, r, 12, it["atual_vl_pis"], 9);
                AddCellNum(sb, r, 13, it["atual_aliq_cofins"], 10);
                AddCellNum(sb, r, 14, it["atual_vl_cofins"], 9);
                AddCellFormula(sb, r, 15, string.Format("ROUND((D{0}+J{0})*E{0},2)", r), it["atual_preco_total_liq"], 9);

                // Bloco 2
                AddCellFormula(sb, r, 17, string.Format("D{0}", r), it["r27_preco_liquido"], 9);
                AddCellFormula(sb, r, 18, string.Format("IF(T{0}<1,ROUND(Q{0}/(1-T{0}),2),Q{0})", r), it["r27_preco_com_icms"], 9);
                AddCellNum(sb, r, 19, it["r27_qtde"], 8);
                AddCellNum(sb, r, 20, it["r27_aliq_icms"], 10);
                AddCellFormula(sb, r, 21, string.Format("ROUND((R{0}+W{0}+Y{0}+AA{0})*T{0},2)", r), it["r27_vl_icms"], 9);
                AddCellNum(sb, r, 22, it["r27_aliq_ipi"], 10);
                AddCellFormula(sb, r, 23, string.Format("ROUND(Q{0}*V{0},2)", r), it["r27_vl_ipi"], 9);
                AddCellNum(sb, r, 24, it["r27_aliq_cbs"], 10);
                AddCellNum(sb, r, 25, it["r27_vl_cbs"], 9);
                AddCellNum(sb, r, 26, it["r27_aliq_ibs"], 10);
                AddCellNum(sb, r, 27, it["r27_vl_ibs"], 9);
                AddCellFormula(sb, r, 28, string.Format("ROUND((R{0}+W{0}+Y{0}+AA{0})*S{0},2)", r), it["r27_preco_total"], 9);

                // Bloco 3
                AddCellFormula(sb, r, 30, string.Format("D{0}", r), it["r27_liq_preco_liquido"], 9);
                AddCellNum(sb, r, 31, it["r27_liq_qtde"], 8);
                AddCellNum(sb, r, 32, it["r27_liq_aliq_icms"], 10);
                AddCellFormula(sb, r, 33, string.Format("ROUND((AD{0}+AI{0}+AK{0}+AM{0})*AF{0},2)", r), it["r27_liq_vl_icms"], 9);
                AddCellNum(sb, r, 34, it["r27_liq_aliq_ipi"], 10);
                AddCellFormula(sb, r, 35, string.Format("ROUND(AD{0}*AH{0},2)", r), it["r27_liq_vl_ipi"], 9);
                AddCellNum(sb, r, 36, it["r27_liq_aliq_cbs"], 10);
                AddCellNum(sb, r, 37, it["r27_liq_vl_cbs"], 9);
                AddCellNum(sb, r, 38, it["r27_liq_aliq_ibs"], 10);
                AddCellNum(sb, r, 39, it["r27_liq_vl_ibs"], 9);
                AddCellFormula(sb, r, 40, string.Format("ROUND(AD{0}+AI{0}+AK{0}+AM{0},2)", r), it["r27_liq_preco_total"], 9);

                sb.Append("</row>");
            }

            if (itens.Count > 0)
            {
                int rFim = itens.Count + 2;
                int rTot = rFim + 1;
                int[] colsMoeda = { 4, 6, 8, 10, 12, 14, 15, 17, 18, 21, 23, 25, 27, 28, 30, 33, 35, 37, 39, 40 };
                HashSet<int> setMoeda = new HashSet<int>(colsMoeda);
                sb.AppendFormat(@"<row r=""{0}"">", rTot);
                AddCellStr(sb, rTot, 1, "TOTAL GERAL", 13);
                for (int c = 2; c <= 40; c++)
                {
                    if (c == 16 || c == 29) continue;
                    if (setMoeda.Contains(c))
                    {
                        string cl = ColLetter(c);
                        AddCellFormula(sb, rTot, c, string.Format("SUM({0}3:{0}{1})", cl, rFim), 0m, 12);
                    }
                    else AddCellStr(sb, rTot, c, "", 13);
                }
                sb.Append("</row>");
            }

            sb.Append(@"  </sheetData>
  <mergeCells count=""3"">
    <mergeCell ref=""A1:O1""/>
    <mergeCell ref=""Q1:AB1""/>
    <mergeCell ref=""AD1:AN1""/>
  </mergeCells>
</worksheet>");
            return sb.ToString();
        }

        private sealed class ColMap
        {
            public string Titulo; public string Campo; public string Tipo;
            public ColMap(string t, string c, string tp) { Titulo = t; Campo = c; Tipo = tp; }
        }

        private static string GerarSheetConsolidado(List<Dictionary<string, object>> itens)
        {
            ColMap[] cols = new ColMap[]
            {
                new ColMap("Número NF", "numero_nf", "txt"),
                new ColMap("Série", "serie", "txt"),
                new ColMap("Data Emissão", "data_emissao", "txt"),
                new ColMap("Chave NF-e", "chave_nfe", "txt"),
                new ColMap("CNPJ/CPF Emitente", "emit_cnpj_cpf", "txt"),
                new ColMap("Emitente", "emit_nome", "txt"),
                new ColMap("UF Emit.", "emit_uf", "txt"),
                new ColMap("CNPJ/CPF Destinatário", "dest_cnpj_cpf", "txt"),
                new ColMap("Destinatário", "dest_nome", "txt"),
                new ColMap("UF Dest.", "dest_uf", "txt"),
                new ColMap("Município Dest.", "dest_municipio", "txt"),
                new ColMap("Nº Item", "n_item", "num"),
                new ColMap("Cód. Produto (cProd)", "c_prod", "txt"),
                new ColMap("Item / Descrição (xProd)", "x_prod", "txt"),
                new ColMap("NCM", "ncm", "txt"),
                new ColMap("Descrição NCM (RFB)", "ncm_descricao_rfb", "txt"),
                new ColMap("CFOP", "cfop", "txt"),
                new ColMap("Unid.", "u_com", "txt"),
                new ColMap("Qtde XML", "q_com_xml", "num"),
                new ColMap("Vl. Unitário XML", "v_un_com_xml", "moeda"),
                new ColMap("CST ICMS", "cst_icms_sim", "txt"),
                new ColMap("CST IBS/CBS", "cst_rtc", "txt"),
                new ColMap("cClassTrib", "cclasstrib_rtc", "txt"),
                new ColMap("Descrição cClassTrib (RFB)", "cclasstrib_descricao", "txt"),
                new ColMap("Fundamentação Legal", "fundamentacao_legal", "txt"),
                new ColMap("Preço Bruto Atual", "atual_preco_bruto", "moeda"),
                new ColMap("Aliq. ICMS Atual", "atual_aliq_icms", "pct"),
                new ColMap("VL ICMS Atual", "atual_vl_icms", "moeda"),
                new ColMap("VL IPI Atual", "atual_vl_ipi", "moeda"),
                new ColMap("VL PIS Atual", "atual_vl_pis", "moeda"),
                new ColMap("VL COFINS Atual", "atual_vl_cofins", "moeda"),
                new ColMap("Valor Total NF Item", "atual_valor_total_nf_item", "moeda"),
                new ColMap("Base Oficial RTC (Preço Líquido)", "atual_preco_liquido", "moeda"),
                new ColMap("Aliq. Efetiva CBS 2027", "r27_aliq_cbs", "pct4"),
                new ColMap("VL CBS 2027", "r27_vl_cbs", "moeda"),
                new ColMap("Aliq. Efetiva IBS 2027", "r27_aliq_ibs", "pct4"),
                new ColMap("VL IBS UF 2027", "rtc_v_ibs_uf", "moeda"),
                new ColMap("VL IBS Mun 2027", "rtc_v_ibs_mun", "moeda"),
                new ColMap("VL IBS Total 2027", "r27_vl_ibs", "moeda"),
                new ColMap("2027 Preço c/ ICMS", "r27_preco_com_icms", "moeda"),
                new ColMap("2027 VL ICMS", "r27_vl_icms", "moeda"),
                new ColMap("2027 Preço Total (c/ ICMS)", "r27_preco_total", "moeda"),
                new ColMap("2027 Preço Total (Líquido)", "r27_liq_preco_total", "moeda"),
                new ColMap("Diferença 2027 vs Atual (R$)", "variacao_r27_vs_bruto_rs", "moeda"),
                new ColMap("Diferença 2027 vs Atual (%)", "variacao_r27_vs_bruto_pct", "pct"),
                new ColMap("XML 2026 vBC Destacado", "xml_vbc_ibscbs_2026", "moeda"),
                new ColMap("Status RTC", "estado_calculo_rtc", "txt"),
                new ColMap("Benefícios NCM Disponíveis", "sugestoes_cclasstrib_ncm", "txt"),
                new ColMap("Memória de Cálculo Oficial RTC", "memoria_calculo_rtc", "txt"),
                new ColMap("Arquivo XML Origem", "arquivo_origem", "txt")
            };
            return GerarTabelaGenerica(cols, itens, 1);
        }

        private static string GerarSheetResumoNFe(List<Dictionary<string, object>> resumos)
        {
            ColMap[] cols = new ColMap[]
            {
                new ColMap("Número NF", "numero_nf", "txt"),
                new ColMap("Série", "serie", "txt"),
                new ColMap("Data Emissão", "data_emissao", "txt"),
                new ColMap("CNPJ Emitente", "emit_cnpj_cpf", "txt"),
                new ColMap("Emitente", "emit_nome", "txt"),
                new ColMap("UF Emit.", "emit_uf", "txt"),
                new ColMap("CNPJ Destinatário", "dest_cnpj_cpf", "txt"),
                new ColMap("Destinatário", "dest_nome", "txt"),
                new ColMap("UF Dest.", "dest_uf", "txt"),
                new ColMap("Qtd. Itens", "qtd_itens", "num"),
                new ColMap("Total NF Atual", "total_atual_nf", "moeda"),
                new ColMap("Base Oficial RTC", "total_base_oficial_rtc", "moeda"),
                new ColMap("ICMS Atual", "total_icms_atual", "moeda"),
                new ColMap("PIS + COFINS Atual", "total_pis_cofins_atual", "moeda"),
                new ColMap("Total CBS 2027", "total_cbs_2027", "moeda"),
                new ColMap("Total IBS 2027", "total_ibs_2027", "moeda"),
                new ColMap("Total 2027 (c/ ICMS)", "total_2027_com_icms", "moeda"),
                new ColMap("Total 2027 (Preço Líquido)", "total_2027_preco_liquido", "moeda"),
                new ColMap("Diferença 2027 vs Atual (R$)", "diferenca_2027_vs_atual_rs", "moeda"),
                new ColMap("Chave NF-e", "chave_nfe", "txt")
            };
            return GerarTabelaGenerica(cols, resumos, 2);
        }

        private static string GerarTabelaGenerica(ColMap[] cols, List<Dictionary<string, object>> linhas, int headerStyle)
        {
            StringBuilder sb = new StringBuilder(32768);
            sb.Append(@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<worksheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
  <sheetViews><sheetView workbookViewId=""0""><pane ySplit=""1"" topLeftCell=""A2"" activePane=""bottomLeft"" state=""frozen""/></sheetView></sheetViews>
  <cols>");
            for (int c = 0; c < cols.Length; c++)
            {
                int w = cols[c].Tipo == "moeda" ? 18 : (cols[c].Titulo.Contains("Chave") || cols[c].Titulo.Contains("Memória") ? 45 : 20);
                sb.AppendFormat(@"<col min=""{0}"" max=""{0}"" width=""{1}"" customWidth=""1""/>", c + 1, w);
            }
            sb.Append("</cols><sheetData>");

            sb.Append(@"<row r=""1"" ht=""26"" customHeight=""1"">");
            for (int c = 0; c < cols.Length; c++)
                AddCellStr(sb, 1, c + 1, cols[c].Titulo, headerStyle);
            sb.Append("</row>");

            for (int i = 0; i < linhas.Count; i++)
            {
                int r = i + 2;
                var row = linhas[i];
                sb.AppendFormat(@"<row r=""{0}"">", r);
                for (int c = 0; c < cols.Length; c++)
                {
                    object v = row.ContainsKey(cols[c].Campo) ? row[cols[c].Campo] : null;
                    string tp = cols[c].Tipo;
                    if (tp == "moeda") AddCellNum(sb, r, c + 1, v, 9);
                    else if (tp == "pct") AddCellNum(sb, r, c + 1, v, 10);
                    else if (tp == "pct4") AddCellNum(sb, r, c + 1, v, 11);
                    else if (tp == "num") AddCellNum(sb, r, c + 1, v, 8);
                    else AddCellStr(sb, r, c + 1, v != null ? Convert.ToString(v) : "", 7);
                }
                sb.Append("</row>");
            }

            sb.Append("</sheetData>");
            if (linhas.Count > 0)
            {
                sb.AppendFormat(@"<autoFilter ref=""A1:{0}{1}""/>", ColLetter(cols.Length), linhas.Count + 1);
            }
            sb.Append("</worksheet>");
            return sb.ToString();
        }

        public static void ExportarCsv(string caminhoSaida, List<Dictionary<string, object>> itens)
        {
            using (StreamWriter sw = new StreamWriter(caminhoSaida, false, new UTF8Encoding(true)))
            {
                if (itens == null || itens.Count == 0)
                {
                    sw.WriteLine("Sem registros");
                    return;
                }
                List<string> cols = new List<string>();
                foreach (string k in itens[0].Keys)
                {
                    if (!string.Equals(k, "payload_xml_json", StringComparison.OrdinalIgnoreCase))
                        cols.Add(k);
                }
                sw.WriteLine(string.Join(";", cols.ToArray()));
                foreach (var it in itens)
                {
                    string[] vals = new string[cols.Count];
                    for (int i = 0; i < cols.Count; i++)
                    {
                        object v = it[cols[i]];
                        if (v is double || v is decimal)
                            vals[i] = ArredondamentoUtils.ToDecimal(v, 0m).ToString("0.####", ArredondamentoUtils.CulturaBR);
                        else
                            vals[i] = "\"" + Convert.ToString(v ?? "").Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
                    }
                    sw.WriteLine(string.Join(";", vals));
                }
            }
        }
    }
}
