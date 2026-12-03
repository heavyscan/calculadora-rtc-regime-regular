using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CalculadoraRTC
{
    public sealed class JanelaPrincipalForm : Form
    {
        private MotorCalculadoraRTC _motor;
        private RepositorioResultadosDB _repo;
        private ParametrosSimulacaoRTC _params;

        private Label _lblCaminhoDb;
        private Button _btnEnviarXml;
        private Button _btnEnviarPasta;

        private TextBox _txtDataSim;
        private TextBox _txtCbs;
        private TextBox _txtIbsUf;
        private TextBox _txtIbsMun;
        private TextBox _txtCClassTrib;
        private CheckBox _chkPriorizarXml;
        private CheckBox _chkAutoNcm;

        private Label _kpiNotasItens;
        private Label _kpiTotalAtual;
        private Label _kpiBaseRtc;
        private Label _kpiCbsIbs;
        private Label _kpiR27Icms;
        private Label _kpiR27Liq;

        private TextBox _txtBuscaItens;
        private DataGridView _gridItens;
        private TextBox _txtDetalheItem;

        private DataGridView _gridResumoNFe;
        private TextBox _txtBuscaCat;
        private DataGridView _gridCatalogo;

        private Label _lblStatus;
        private ProgressBar _progressBar;

        private Dictionary<string, Dictionary<string, object>> _mapaItensAtuais;
        private List<Dictionary<string, object>> _catalogoCompleto;

        public JanelaPrincipalForm()
        {
            _mapaItensAtuais = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            _catalogoCompleto = new List<Dictionary<string, object>>();

            _motor = new MotorCalculadoraRTC();
            _repo = new RepositorioResultadosDB(RepositorioResultadosDB.CaminhoPadrao());
            _params = _repo.CarregarParametros();

            Text = "Calculadora RTC — Reforma Tributária & Simulador de Preços (LC 214/2025 - Receita Federal)";
            Size = new Size(1440, 860);
            MinimumSize = new Size(1180, 720);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(241, 245, 249);
            Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            try
            {
                Icon icoExe = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icoExe != null) Icon = icoExe;
            }
            catch
            {
                Icon = SystemIcons.Shield;
            }

            ConstruirInterface();
            PreencherCamposParametros();
            CarregarCatalogoOficial();
            AtualizarDadosNaTela();
        }

        private static void AtivarDoubleBuffer(DataGridView dgv)
        {
            PropertyInfo pi = typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
            if (pi != null) pi.SetValue(dgv, true, null);
        }

        private static string FmtRS(object val)
        {
            return "R$ " + ArredondamentoUtils.FormatarMoedaBR(ArredondamentoUtils.ToDecimal(val, 0m));
        }

        private static string FmtPctFrac(object val)
        {
            decimal pct = ArredondamentoUtils.ToDecimal(val, 0m) * 100m;
            return ArredondamentoUtils.FormatarPercentualBR(pct) + "%";
        }

        private void ConstruirInterface()
        {
            // 1. Rodapé de Status
            Panel rodape = new Panel();
            rodape.Dock = DockStyle.Bottom;
            rodape.Height = 32;
            rodape.BackColor = Color.FromArgb(226, 232, 240);
            rodape.Padding = new Padding(12, 5, 12, 5);

            _progressBar = new ProgressBar();
            _progressBar.Dock = DockStyle.Right;
            _progressBar.Width = 220;
            rodape.Controls.Add(_progressBar);

            _lblStatus = new Label();
            _lblStatus.Dock = DockStyle.Fill;
            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            _lblStatus.ForeColor = Color.FromArgb(30, 41, 59);
            _lblStatus.Text = "Pronto. Envie múltiplos arquivos .XML (ou .ZIP / Pasta) para alimentar o banco de dados.";
            rodape.Controls.Add(_lblStatus);

            // 2. Cabeçalho Institucional
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 66;
            header.BackColor = Color.FromArgb(15, 41, 66);
            header.Padding = new Padding(16, 10, 16, 10);

            Panel hdrDir = new Panel();
            hdrDir.Dock = DockStyle.Right;
            hdrDir.Width = 370;
            hdrDir.BackColor = Color.Transparent;

            _lblCaminhoDb = new Label();
            _lblCaminhoDb.Dock = DockStyle.Top;
            _lblCaminhoDb.Height = 20;
            _lblCaminhoDb.TextAlign = ContentAlignment.MiddleRight;
            _lblCaminhoDb.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            _lblCaminhoDb.ForeColor = Color.FromArgb(147, 197, 253);
            _lblCaminhoDb.Text = "Banco SQLite: " + Path.GetFileName(_repo.CaminhoDb);

            FlowLayoutPanel flwDb = new FlowLayoutPanel();
            flwDb.Dock = DockStyle.Bottom;
            flwDb.Height = 26;
            flwDb.FlowDirection = FlowDirection.RightToLeft;
            flwDb.WrapContents = false;

            Button btnAbrirPasta = CriarBotao("Abrir Pasta", Color.FromArgb(51, 65, 85), Color.White, 95, 24, 8F);
            btnAbrirPasta.Click += delegate { AbrirPastaBanco(); };
            Button btnTrocarDb = CriarBotao("Selecionar/Criar Banco (.db)", Color.FromArgb(30, 64, 175), Color.White, 180, 24, 8F);
            btnTrocarDb.Click += delegate { TrocarBanco(); };

            flwDb.Controls.Add(btnAbrirPasta);
            flwDb.Controls.Add(btnTrocarDb);
            hdrDir.Controls.Add(_lblCaminhoDb);
            hdrDir.Controls.Add(flwDb);
            header.Controls.Add(hdrDir);

            Label lblTitulo = new Label();
            lblTitulo.Dock = DockStyle.Top;
            lblTitulo.Height = 26;
            lblTitulo.Font = new Font("Segoe UI", 13.5F, FontStyle.Bold);
            lblTitulo.ForeColor = Color.White;
            lblTitulo.Text = "Calculadora RTC — Reforma Tributária & Recálculo de Preços (LC 214/2025)";

            Label lblSub = new Label();
            lblSub.Dock = DockStyle.Fill;
            lblSub.Font = new Font("Segoe UI", 8.75F, FontStyle.Regular);
            lblSub.ForeColor = Color.FromArgb(203, 213, 225);
            lblSub.Text = "Métricas Oficiais: ReceitaFederal/calculadora-rtc-regime-regular • Base SQLite Embarcada: " + _motor.ObterVersaoBaseOficial();

            header.Controls.Add(lblSub);
            header.Controls.Add(lblTitulo);

            // 3. Barra de Ações e Parâmetros 2027
            Panel painelTopo = new Panel();
            painelTopo.Dock = DockStyle.Top;
            painelTopo.Height = 96;
            painelTopo.BackColor = Color.White;
            painelTopo.Padding = new Padding(12, 8, 12, 8);

            // Linha 1 de botões
            Panel linhaBotoes = new Panel();
            linhaBotoes.Dock = DockStyle.Top;
            linhaBotoes.Height = 38;

            FlowLayoutPanel flwEsq = new FlowLayoutPanel();
            flwEsq.Dock = DockStyle.Left;
            flwEsq.Width = 820;
            flwEsq.WrapContents = false;

            _btnEnviarXml = CriarBotao("+ Enviar Arquivos .XML / .ZIP", Color.FromArgb(21, 128, 61), Color.White, 215, 32, 9.5F);
            _btnEnviarXml.Click += delegate { EnviarArquivosXml(); };

            _btnEnviarPasta = CriarBotao("Enviar Pasta com XMLs", Color.FromArgb(15, 118, 110), Color.White, 180, 32, 9.5F);
            _btnEnviarPasta.Click += delegate { EnviarPastaXml(); };

            Button btnExportXlsx = CriarBotao("Exportar Excel (.XLSX - Layout Sim. RT + Base)", Color.FromArgb(29, 78, 216), Color.White, 290, 32, 9.5F);
            btnExportXlsx.Click += delegate { ExportarXlsx(); };

            Button btnExportCsv = CriarBotao("Exportar .CSV", Color.FromArgb(71, 85, 105), Color.White, 108, 32, 9F);
            btnExportCsv.Click += delegate { ExportarCsv(); };

            flwEsq.Controls.Add(_btnEnviarXml);
            flwEsq.Controls.Add(_btnEnviarPasta);
            flwEsq.Controls.Add(btnExportXlsx);
            flwEsq.Controls.Add(btnExportCsv);

            FlowLayoutPanel flwPresets = new FlowLayoutPanel();
            flwPresets.Dock = DockStyle.Right;
            flwPresets.Width = 540;
            flwPresets.FlowDirection = FlowDirection.RightToLeft;
            flwPresets.WrapContents = false;

            Button btnPresetRfb = CriarBotao("Preset RFB (CBS 8,80% | IBS 0,10%)", Color.FromArgb(220, 252, 231), Color.FromArgb(21, 128, 61), 220, 28, 8.25F);
            btnPresetRfb.Click += delegate { AplicarPreset("8,80", "0,05", "0,05"); };

            Button btnPresetPlan = CriarBotao("Preset Planilha (CBS 11,34% | IBS 0,10%)", Color.FromArgb(224, 242, 254), Color.FromArgb(3, 105, 161), 240, 28, 8.25F);
            btnPresetPlan.Click += delegate { AplicarPreset("11,34", "0,05", "0,05"); };

            flwPresets.Controls.Add(btnPresetRfb);
            flwPresets.Controls.Add(btnPresetPlan);

            linhaBotoes.Controls.Add(flwPresets);
            linhaBotoes.Controls.Add(flwEsq);

            // Linha 2 de parâmetros
            Panel linhaParams = new Panel();
            linhaParams.Dock = DockStyle.Bottom;
            linhaParams.Height = 36;

            Button btnRecalc = CriarBotao("Salvar e Recalcular Banco", Color.FromArgb(124, 58, 237), Color.White, 195, 28, 9F);
            btnRecalc.Dock = DockStyle.Right;
            btnRecalc.Click += delegate { SalvarERecalcularBanco(); };
            linhaParams.Controls.Add(btnRecalc);

            FlowLayoutPanel flwParams = new FlowLayoutPanel();
            flwParams.Dock = DockStyle.Fill;
            flwParams.WrapContents = false;
            flwParams.Padding = new Padding(0, 3, 0, 0);

            _txtDataSim = AdicionarCampoParam(flwParams, "Data Simulação:", 82);
            _txtCbs = AdicionarCampoParam(flwParams, "CBS Nominal (%):", 54);
            _txtIbsUf = AdicionarCampoParam(flwParams, "IBS UF (%):", 48);
            _txtIbsMun = AdicionarCampoParam(flwParams, "IBS Mun (%):", 48);
            _txtCClassTrib = AdicionarCampoParam(flwParams, "cClassTrib Padrão:", 62);

            _chkPriorizarXml = new CheckBox();
            _chkPriorizarXml.Text = "Priorizar cClassTrib do XML";
            _chkPriorizarXml.AutoSize = true;
            _chkPriorizarXml.Margin = new Padding(8, 4, 8, 0);
            flwParams.Controls.Add(_chkPriorizarXml);

            _chkAutoNcm = new CheckBox();
            _chkAutoNcm.Text = "Auto-aplicar redução NCM (LC 214)";
            _chkAutoNcm.AutoSize = true;
            _chkAutoNcm.Margin = new Padding(4, 4, 4, 0);
            flwParams.Controls.Add(_chkAutoNcm);

            linhaParams.Controls.Add(flwParams);

            painelTopo.Controls.Add(linhaParams);
            painelTopo.Controls.Add(linhaBotoes);

            // 4. Painel de KPIs (6 cards)
            TableLayoutPanel tblKpis = new TableLayoutPanel();
            tblKpis.Dock = DockStyle.Top;
            tblKpis.Height = 68;
            tblKpis.ColumnCount = 6;
            tblKpis.RowCount = 1;
            tblKpis.Padding = new Padding(9, 6, 9, 4);
            for (int i = 0; i < 6; i++)
                tblKpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.666F));

            _kpiNotasItens = CriarCardKpi(tblKpis, 0, "NOTAS / ITENS NO BANCO", Color.FromArgb(15, 23, 42));
            _kpiTotalAtual = CriarCardKpi(tblKpis, 1, "PREÇO TOTAL ATUAL (NF-e)", Color.FromArgb(30, 58, 138));
            _kpiBaseRtc = CriarCardKpi(tblKpis, 2, "BASE OFICIAL RTC (LÍQUIDO)", Color.FromArgb(3, 105, 161));
            _kpiCbsIbs = CriarCardKpi(tblKpis, 3, "TOTAL CBS + IBS (2027)", Color.FromArgb(109, 40, 217));
            _kpiR27Icms = CriarCardKpi(tblKpis, 4, "REGIME 2027 (C/ ICMS)", Color.FromArgb(21, 128, 61));
            _kpiR27Liq = CriarCardKpi(tblKpis, 5, "REGIME 2027 (PREÇO LÍQUIDO)", Color.FromArgb(67, 56, 202));

            // 5. Abas Principais
            Panel containerCentro = new Panel();
            containerCentro.Dock = DockStyle.Fill;
            containerCentro.Padding = new Padding(12, 4, 12, 6);

            TabControl tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);

            tabs.TabPages.Add(ConstruirAbaItens());
            tabs.TabPages.Add(ConstruirAbaResumoNFe());
            tabs.TabPages.Add(ConstruirAbaCatalogo());
            tabs.TabPages.Add(ConstruirAbaSobre());

            containerCentro.Controls.Add(tabs);

            Controls.Add(containerCentro);
            Controls.Add(tblKpis);
            Controls.Add(painelTopo);
            Controls.Add(header);
            Controls.Add(rodape);
        }

        private TabPage ConstruirAbaItens()
        {
            TabPage tab = new TabPage("  Sim. RT — Banco de Dados de Itens  ");
            tab.BackColor = Color.White;
            tab.Padding = new Padding(8);

            // Barra de busca superior
            Panel barraFiltro = new Panel();
            barraFiltro.Dock = DockStyle.Top;
            barraFiltro.Height = 36;

            Label lblB = new Label();
            lblB.Text = "Buscar (NF, Emitente, Destinatário, Produto, NCM, cClassTrib):";
            lblB.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            lblB.AutoSize = true;
            lblB.Location = new Point(2, 7);
            barraFiltro.Controls.Add(lblB);

            _txtBuscaItens = new TextBox();
            _txtBuscaItens.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            _txtBuscaItens.Location = new Point(350, 4);
            _txtBuscaItens.Width = 340;
            _txtBuscaItens.TextChanged += delegate { AtualizarDadosNaTela(); };
            barraFiltro.Controls.Add(_txtBuscaItens);

            Button btnLimparFiltro = CriarBotao("Limpar Filtro", Color.FromArgb(241, 245, 249), Color.FromArgb(51, 65, 85), 95, 26, 8.25F);
            btnLimparFiltro.Location = new Point(698, 4);
            btnLimparFiltro.Click += delegate { _txtBuscaItens.Text = ""; };
            barraFiltro.Controls.Add(btnLimparFiltro);

            FlowLayoutPanel flwDel = new FlowLayoutPanel();
            flwDel.Dock = DockStyle.Right;
            flwDel.Width = 330;
            flwDel.FlowDirection = FlowDirection.RightToLeft;

            Button btnLimparBanco = CriarBotao("Limpar Todo o Banco", Color.FromArgb(254, 226, 226), Color.FromArgb(185, 28, 28), 150, 26, 8.25F);
            btnLimparBanco.Click += delegate { LimparBanco(); };

            Button btnExcluirSel = CriarBotao("Excluir Selecionados", Color.FromArgb(254, 243, 199), Color.FromArgb(146, 64, 14), 145, 26, 8.25F);
            btnExcluirSel.Click += delegate { ExcluirSelecionados(); };

            flwDel.Controls.Add(btnLimparBanco);
            flwDel.Controls.Add(btnExcluirSel);
            barraFiltro.Controls.Add(flwDel);

            // Painel inferior de Memória de Cálculo Oficial RTC
            GroupBox grpDet = new GroupBox();
            grpDet.Dock = DockStyle.Bottom;
            grpDet.Height = 96;
            grpDet.Font = new Font("Segoe UI", 8.75F, FontStyle.Bold);
            grpDet.ForeColor = Color.FromArgb(15, 41, 66);
            grpDet.Text = " Memória de Cálculo Oficial RTC & Diagnóstico Fiscal do Item Selecionado ";

            _txtDetalheItem = new TextBox();
            _txtDetalheItem.Dock = DockStyle.Fill;
            _txtDetalheItem.Multiline = true;
            _txtDetalheItem.ReadOnly = true;
            _txtDetalheItem.ScrollBars = ScrollBars.Vertical;
            _txtDetalheItem.BorderStyle = BorderStyle.None;
            _txtDetalheItem.BackColor = Color.FromArgb(248, 250, 252);
            _txtDetalheItem.ForeColor = Color.FromArgb(30, 41, 59);
            _txtDetalheItem.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            grpDet.Controls.Add(_txtDetalheItem);

            // Grid principal
            _gridItens = CriarGridPadrao();
            _gridItens.SelectionChanged += delegate { AoSelecionarLinhaItem(); };

            AdicionarColuna(_gridItens, "chave_unica_item", "ID", 10, false, DataGridViewContentAlignment.MiddleLeft);
            AdicionarColuna(_gridItens, "numero_nf", "Nº NF", 75, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridItens, "data_emissao", "Emissão", 85, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridItens, "emit_nome", "Emitente", 165, true, DataGridViewContentAlignment.MiddleLeft);
            AdicionarColuna(_gridItens, "dest_nome", "Destinatário", 175, true, DataGridViewContentAlignment.MiddleLeft);
            AdicionarColuna(_gridItens, "n_item", "Item", 48, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridItens, "item_codigo_sim", "Código / Item", 130, true, DataGridViewContentAlignment.MiddleLeft);
            AdicionarColuna(_gridItens, "ncm", "NCM", 80, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridItens, "cst_icms_sim", "CST", 55, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridItens, "cclasstrib_rtc", "cClassTrib", 80, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridItens, "atual_preco_bruto", "Preço Bruto Atual", 118, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "atual_preco_liquido", "Base Oficial RTC", 118, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "atual_aliq_icms", "ICMS %", 70, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "atual_vl_icms", "VL ICMS Atual", 108, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "atual_vl_pis", "VL PIS", 92, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "atual_vl_cofins", "VL COFINS", 98, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "r27_preco_com_icms", "2027 Preço c/ ICMS", 128, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "r27_aliq_cbs", "Aliq.CBS", 78, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "r27_vl_cbs", "CBS 2027", 105, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "r27_aliq_ibs", "Aliq.IBS", 75, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "r27_vl_ibs", "IBS 2027", 95, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "r27_vl_icms", "2027 VL ICMS", 110, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "r27_preco_total", "2027 Total (c/ ICMS)", 135, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "r27_liq_preco_total", "2027 Total (Líquido)", 135, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridItens, "variacao_r27_vs_bruto_rs", "Dif. 2027 x Atual", 120, true, DataGridViewContentAlignment.MiddleRight);

            tab.Controls.Add(_gridItens);
            tab.Controls.Add(grpDet);
            tab.Controls.Add(barraFiltro);
            return tab;
        }

        private TabPage ConstruirAbaResumoNFe()
        {
            TabPage tab = new TabPage("  Resumo Consolidado por NF-e  ");
            tab.BackColor = Color.White;
            tab.Padding = new Padding(8);

            _gridResumoNFe = CriarGridPadrao();
            AdicionarColuna(_gridResumoNFe, "numero_nf", "Nº NF", 85, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridResumoNFe, "serie", "Série", 55, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridResumoNFe, "data_emissao", "Emissão", 90, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridResumoNFe, "emit_nome", "Emitente", 190, true, DataGridViewContentAlignment.MiddleLeft);
            AdicionarColuna(_gridResumoNFe, "dest_nome", "Destinatário", 210, true, DataGridViewContentAlignment.MiddleLeft);
            AdicionarColuna(_gridResumoNFe, "dest_uf", "UF", 48, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridResumoNFe, "qtd_itens", "Itens", 55, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridResumoNFe, "total_atual_nf", "Total NF Atual", 122, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridResumoNFe, "total_base_oficial_rtc", "Base Oficial RTC", 122, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridResumoNFe, "total_icms_atual", "ICMS Atual", 112, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridResumoNFe, "total_pis_cofins_atual", "PIS+COFINS Atual", 122, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridResumoNFe, "total_cbs_2027", "Total CBS 2027", 115, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridResumoNFe, "total_ibs_2027", "Total IBS 2027", 110, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridResumoNFe, "total_2027_com_icms", "Total 2027 (c/ ICMS)", 138, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridResumoNFe, "total_2027_preco_liquido", "Total 2027 (Líquido)", 138, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridResumoNFe, "diferenca_2027_vs_atual_rs", "Diferença R$", 118, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridResumoNFe, "chave_nfe", "Chave de Acesso NF-e", 310, true, DataGridViewContentAlignment.MiddleLeft);

            tab.Controls.Add(_gridResumoNFe);
            return tab;
        }

        private TabPage ConstruirAbaCatalogo()
        {
            TabPage tab = new TabPage("  Catálogo Oficial cClassTrib (Receita Federal)  ");
            tab.BackColor = Color.White;
            tab.Padding = new Padding(8);

            Panel topo = new Panel();
            topo.Dock = DockStyle.Top;
            topo.Height = 36;

            Label lbl = new Label();
            lbl.Text = "Filtrar cClassTrib / Descrição:";
            lbl.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            lbl.AutoSize = true;
            lbl.Location = new Point(2, 7);
            topo.Controls.Add(lbl);

            _txtBuscaCat = new TextBox();
            _txtBuscaCat.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            _txtBuscaCat.Location = new Point(175, 4);
            _txtBuscaCat.Width = 320;
            _txtBuscaCat.TextChanged += delegate { FiltrarCatalogo(); };
            topo.Controls.Add(_txtBuscaCat);

            Label lblDica = new Label();
            lblDica.Text = "Dica: Dê duplo-clique em uma linha para definir como 'cClassTrib Padrão' nos parâmetros.";
            lblDica.Font = new Font("Segoe UI", 8.75F, FontStyle.Regular);
            lblDica.ForeColor = Color.FromArgb(3, 105, 161);
            lblDica.AutoSize = true;
            lblDica.Location = new Point(520, 7);
            topo.Controls.Add(lblDica);

            _gridCatalogo = CriarGridPadrao();
            _gridCatalogo.CellDoubleClick += AoDuploCliqueCatalogo;
            AdicionarColuna(_gridCatalogo, "cclasstrib", "cClassTrib", 90, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridCatalogo, "cst", "CST", 65, true, DataGridViewContentAlignment.MiddleCenter);
            AdicionarColuna(_gridCatalogo, "red_cbs", "Redução CBS", 105, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridCatalogo, "red_ibs", "Redução IBS", 105, true, DataGridViewContentAlignment.MiddleRight);
            AdicionarColuna(_gridCatalogo, "tipo_aliquota", "Tipo de Alíquota", 180, true, DataGridViewContentAlignment.MiddleLeft);
            AdicionarColuna(_gridCatalogo, "tratamento", "Tratamento Tributário Oficial", 260, true, DataGridViewContentAlignment.MiddleLeft);
            AdicionarColuna(_gridCatalogo, "descricao", "Descrição Oficial (LC 214/2025)", 560, true, DataGridViewContentAlignment.MiddleLeft);

            tab.Controls.Add(_gridCatalogo);
            tab.Controls.Add(topo);
            return tab;
        }

        private static Image CarregarImagemLogo()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream st = asm.GetManifestResourceStream("Logo.jpeg"))
                {
                    if (st != null)
                    {
                        using (Image tmp = Image.FromStream(st))
                        {
                            return new Bitmap(tmp);
                        }
                    }
                }
            }
            catch { }

            try
            {
                string camDisco = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logo.jpeg");
                if (File.Exists(camDisco))
                {
                    byte[] bytes = File.ReadAllBytes(camDisco);
                    using (MemoryStream ms = new MemoryStream(bytes))
                    using (Image tmp = Image.FromStream(ms))
                    {
                        return new Bitmap(tmp);
                    }
                }
            }
            catch { }
            return null;
        }

        private TabPage ConstruirAbaSobre()
        {
            TabPage tab = new TabPage("  Sobre  ");
            tab.BackColor = Color.FromArgb(7, 17, 26);

            Panel cardCentral = new Panel();
            cardCentral.Size = new Size(680, 500);
            cardCentral.BackColor = Color.FromArgb(10, 23, 36);
            cardCentral.BorderStyle = BorderStyle.FixedSingle;

            PictureBox picLogo = new PictureBox();
            picLogo.Size = new Size(460, 300);
            picLogo.Location = new Point((cardCentral.Width - picLogo.Width) / 2, 18);
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            picLogo.BackColor = Color.Transparent;
            Image imgLogo = CarregarImagemLogo();
            if (imgLogo != null) picLogo.Image = imgLogo;
            cardCentral.Controls.Add(picLogo);

            Label lblNomeSistema = new Label();
            lblNomeSistema.AutoSize = false;
            lblNomeSistema.Size = new Size(640, 28);
            lblNomeSistema.Location = new Point(20, 326);
            lblNomeSistema.TextAlign = ContentAlignment.MiddleCenter;
            lblNomeSistema.Font = new Font("Segoe UI", 13F, FontStyle.Bold);
            lblNomeSistema.ForeColor = Color.White;
            lblNomeSistema.Text = "Calculadora RTC — Reforma Tributária & Recálculo de Preços";
            cardCentral.Controls.Add(lblNomeSistema);

            Label lblBase = new Label();
            lblBase.AutoSize = false;
            lblBase.Size = new Size(640, 22);
            lblBase.Location = new Point(20, 354);
            lblBase.TextAlign = ContentAlignment.MiddleCenter;
            lblBase.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            lblBase.ForeColor = Color.FromArgb(148, 163, 184);
            lblBase.Text = "Motor Oficial Receita Federal (LC 214/2025) • Base Embarcada: " + _motor.ObterVersaoBaseOficial();
            cardCentral.Controls.Add(lblBase);

            Panel sep = new Panel();
            sep.Size = new Size(520, 1);
            sep.Location = new Point(80, 388);
            sep.BackColor = Color.FromArgb(30, 58, 95);
            cardCentral.Controls.Add(sep);

            Label lblDev = new Label();
            lblDev.AutoSize = false;
            lblDev.Size = new Size(640, 28);
            lblDev.Location = new Point(20, 404);
            lblDev.TextAlign = ContentAlignment.MiddleCenter;
            lblDev.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
            lblDev.ForeColor = Color.FromArgb(241, 245, 249);
            lblDev.Text = "Desenvolvedor: Luiz Eduardo E. de Souza";
            cardCentral.Controls.Add(lblDev);

            LinkLabel lnkContato = new LinkLabel();
            lnkContato.AutoSize = false;
            lnkContato.Size = new Size(460, 26);
            lnkContato.Location = new Point(65, 438);
            lnkContato.TextAlign = ContentAlignment.MiddleCenter;
            lnkContato.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            lnkContato.ForeColor = Color.FromArgb(203, 213, 225);
            lnkContato.LinkColor = Color.FromArgb(56, 189, 248);
            lnkContato.ActiveLinkColor = Color.FromArgb(125, 211, 252);
            lnkContato.VisitedLinkColor = Color.FromArgb(56, 189, 248);
            string textoContato = "Contato: luizeduardoesouza@gmail.com";
            string email = "luizeduardoesouza@gmail.com";
            lnkContato.Text = textoContato;
            lnkContato.Links.Clear();
            lnkContato.Links.Add(textoContato.IndexOf(email, StringComparison.Ordinal), email.Length, email);
            lnkContato.LinkClicked += delegate
            {
                try
                {
                    Process.Start("mailto:" + email);
                }
                catch
                {
                    Clipboard.SetText(email);
                    MessageBox.Show(this, "E-mail copiado para a área de transferência:\n" + email, "Contato", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            cardCentral.Controls.Add(lnkContato);

            Button btnCopiarEmail = CriarBotao("Copiar E-mail", Color.FromArgb(30, 58, 95), Color.FromArgb(224, 242, 254), 105, 26, 8.25F);
            btnCopiarEmail.Location = new Point(525, 438);
            btnCopiarEmail.Click += delegate
            {
                Clipboard.SetText(email);
                _lblStatus.Text = "E-mail de contato copiado: " + email;
            };
            cardCentral.Controls.Add(btnCopiarEmail);

            EventHandler centralizar = delegate
            {
                int x = Math.Max(16, (tab.ClientSize.Width - cardCentral.Width) / 2);
                int y = Math.Max(12, (tab.ClientSize.Height - cardCentral.Height) / 2);
                cardCentral.Location = new Point(x, y);
            };
            tab.Resize += centralizar;
            tab.Controls.Add(cardCentral);
            centralizar(null, EventArgs.Empty);
            return tab;
        }

        private static DataGridView CriarGridPadrao()
        {
            DataGridView g = new DataGridView();
            g.Dock = DockStyle.Fill;
            g.ReadOnly = true;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.MultiSelect = true;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.RowHeadersVisible = false;
            g.BackgroundColor = Color.White;
            g.BorderStyle = BorderStyle.FixedSingle;
            g.GridColor = Color.FromArgb(226, 232, 240);
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersHeight = 32;
            g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(241, 245, 249);
            g.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(15, 23, 42);
            g.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.75F, FontStyle.Bold);
            g.DefaultCellStyle.Font = new Font("Segoe UI", 8.75F, FontStyle.Regular);
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(219, 234, 254);
            g.DefaultCellStyle.SelectionForeColor = Color.FromArgb(15, 23, 42);
            g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
            g.RowTemplate.Height = 26;
            AtivarDoubleBuffer(g);
            return g;
        }

        private static void AdicionarColuna(DataGridView g, string nome, string titulo, int largura, bool visivel, DataGridViewContentAlignment align)
        {
            DataGridViewTextBoxColumn col = new DataGridViewTextBoxColumn();
            col.Name = nome;
            col.HeaderText = titulo;
            col.Width = largura;
            col.Visible = visivel;
            col.DefaultCellStyle.Alignment = align;
            col.SortMode = DataGridViewColumnSortMode.Automatic;
            g.Columns.Add(col);
        }

        private static Button CriarBotao(string texto, Color bg, Color fg, int w, int h, float fontSize)
        {
            Button b = new Button();
            b.Text = texto;
            b.Size = new Size(w, h);
            b.BackColor = bg;
            b.ForeColor = fg;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Segoe UI", fontSize, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
            return b;
        }

        private static TextBox AdicionarCampoParam(FlowLayoutPanel parent, string rotulo, int width)
        {
            Label l = new Label();
            l.Text = rotulo;
            l.AutoSize = true;
            l.Font = new Font("Segoe UI", 8.75F, FontStyle.Bold);
            l.ForeColor = Color.FromArgb(51, 65, 85);
            l.Margin = new Padding(4, 5, 2, 0);
            parent.Controls.Add(l);

            TextBox t = new TextBox();
            t.Width = width;
            t.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            t.Margin = new Padding(0, 2, 8, 0);
            parent.Controls.Add(t);
            return t;
        }

        private static Label CriarCardKpi(TableLayoutPanel tbl, int col, string titulo, Color corValor)
        {
            Panel card = new Panel();
            card.Dock = DockStyle.Fill;
            card.BackColor = Color.White;
            card.BorderStyle = BorderStyle.FixedSingle;
            card.Margin = new Padding(3, 0, 3, 0);
            card.Padding = new Padding(8, 5, 8, 5);

            Label lTit = new Label();
            lTit.Dock = DockStyle.Top;
            lTit.Height = 16;
            lTit.Font = new Font("Segoe UI", 7.5F, FontStyle.Bold);
            lTit.ForeColor = Color.FromArgb(100, 116, 139);
            lTit.Text = titulo;

            Label lVal = new Label();
            lVal.Dock = DockStyle.Fill;
            lVal.Font = new Font("Segoe UI", 11.5F, FontStyle.Bold);
            lVal.ForeColor = corValor;
            lVal.Text = "R$ 0,00";

            card.Controls.Add(lVal);
            card.Controls.Add(lTit);
            tbl.Controls.Add(card, col, 0);
            return lVal;
        }

        private void PreencherCamposParametros()
        {
            _txtDataSim.Text = _params.DataFatoGerador;
            _txtCbs.Text = ArredondamentoUtils.FormatarPercentualBR(_params.AliquotaCbsNominal);
            _txtIbsUf.Text = ArredondamentoUtils.FormatarPercentualBR(_params.AliquotaIbsUfNominal);
            _txtIbsMun.Text = ArredondamentoUtils.FormatarPercentualBR(_params.AliquotaIbsMunNominal);
            _txtCClassTrib.Text = _params.CClassTribPadrao;
            _chkPriorizarXml.Checked = _params.UsarCClassTribDoXml;
            _chkAutoNcm.Checked = _params.AplicarBeneficioNcmAutomatico;
        }

        private ParametrosSimulacaoRTC LerParametrosDaTela()
        {
            decimal cbs = ArredondamentoUtils.ToDecimal(_txtCbs.Text, -1m);
            decimal uf = ArredondamentoUtils.ToDecimal(_txtIbsUf.Text, -1m);
            decimal mun = ArredondamentoUtils.ToDecimal(_txtIbsMun.Text, -1m);
            if (cbs < 0m || uf < 0m || mun < 0m)
            {
                MessageBox.Show(this, "Informe alíquotas numéricas válidas e não negativas.", "Parâmetros Inválidos", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
            ParametrosSimulacaoRTC p = new ParametrosSimulacaoRTC();
            p.DataFatoGerador = string.IsNullOrWhiteSpace(_txtDataSim.Text) ? "2027-01-01" : _txtDataSim.Text.Trim();
            p.AliquotaCbsNominal = cbs;
            p.AliquotaIbsUfNominal = uf;
            p.AliquotaIbsMunNominal = mun;
            string cc = (_txtCClassTrib.Text ?? "").Trim();
            p.CClassTribPadrao = string.IsNullOrEmpty(cc) ? "000001" : cc.PadLeft(6, '0');
            p.CstPadrao = p.CClassTribPadrao.Substring(0, 3);
            p.UsarCClassTribDoXml = _chkPriorizarXml.Checked;
            p.AplicarBeneficioNcmAutomatico = _chkAutoNcm.Checked;
            return p;
        }

        private void AplicarPreset(string cbs, string uf, string mun)
        {
            _txtCbs.Text = cbs;
            _txtIbsUf.Text = uf;
            _txtIbsMun.Text = mun;
            SalvarERecalcularBanco();
        }

        private void CarregarCatalogoOficial()
        {
            _catalogoCompleto = _motor.ListarClassificacoesCbsIbs("2027-01-01");
            FiltrarCatalogo();
        }

        private void FiltrarCatalogo()
        {
            string termo = (_txtBuscaCat.Text ?? "").Trim().ToLowerInvariant();
            _gridCatalogo.Rows.Clear();
            foreach (var r in _catalogoCompleto)
            {
                string concat = string.Format("{0} {1} {2} {3}", r["cclasstrib"], r["cst"], r["tratamento"], r["descricao"]).ToLowerInvariant();
                if (!string.IsNullOrEmpty(termo) && !concat.Contains(termo)) continue;
                _gridCatalogo.Rows.Add(
                    r["cclasstrib"],
                    r["cst"],
                    ArredondamentoUtils.FormatarPercentualBR(ArredondamentoUtils.ToDecimal(r["red_cbs"], 0m)) + "%",
                    ArredondamentoUtils.FormatarPercentualBR(ArredondamentoUtils.ToDecimal(r["red_ibs"], 0m)) + "%",
                    r["tipo_aliquota"],
                    r["tratamento"],
                    r["descricao"]
                );
            }
        }

        private void AoDuploCliqueCatalogo(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            string cod = Convert.ToString(_gridCatalogo.Rows[e.RowIndex].Cells["cclasstrib"].Value);
            string desc = Convert.ToString(_gridCatalogo.Rows[e.RowIndex].Cells["descricao"].Value);
            _txtCClassTrib.Text = cod;
            _chkPriorizarXml.Checked = false;
            MessageBox.Show(this,
                string.Format("cClassTrib '{0}' selecionado como padrão:\n{1}\n\nClique em 'Salvar e Recalcular Banco' para aplicá-lo.", cod, desc),
                "Classificação Selecionada", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public void AtualizarDadosNaTela()
        {
            string busca = _txtBuscaItens != null ? _txtBuscaItens.Text : "";
            List<Dictionary<string, object>> itens = _repo.ListarItens(busca);
            List<Dictionary<string, object>> resumos = _repo.ListarResumoPorNFe();
            Dictionary<string, object> totais = _repo.ObterTotaisGerais();

            long qNotas = totais != null ? Convert.ToInt64(totais["total_notas"] ?? 0L) : 0L;
            long qItens = totais != null ? Convert.ToInt64(totais["total_itens"] ?? 0L) : 0L;
            _kpiNotasItens.Text = string.Format("{0} NF-e • {1} Itens", qNotas, qItens);
            _kpiTotalAtual.Text = FmtRS(totais != null ? totais["soma_bruto_atual"] : 0m);
            _kpiBaseRtc.Text = FmtRS(totais != null ? totais["soma_base_rtc"] : 0m);
            decimal somaCbsIbs = ArredondamentoUtils.ToDecimal(totais != null ? totais["soma_cbs_2027"] : 0m, 0m)
                               + ArredondamentoUtils.ToDecimal(totais != null ? totais["soma_ibs_2027"] : 0m, 0m);
            _kpiCbsIbs.Text = FmtRS(somaCbsIbs);
            _kpiR27Icms.Text = FmtRS(totais != null ? totais["soma_total_2027_icms"] : 0m);
            _kpiR27Liq.Text = FmtRS(totais != null ? totais["soma_total_2027_liq"] : 0m);

            _gridItens.SuspendLayout();
            _gridItens.Rows.Clear();
            _mapaItensAtuais.Clear();
            foreach (var it in itens)
            {
                string id = Convert.ToString(it["chave_unica_item"]);
                _mapaItensAtuais[id] = it;
                int rowIdx = _gridItens.Rows.Add(
                    id,
                    it["numero_nf"],
                    it["data_emissao"],
                    it["emit_nome"],
                    it["dest_nome"],
                    it["n_item"],
                    it["item_codigo_sim"],
                    it["ncm"],
                    it["cst_icms_sim"],
                    it["cclasstrib_rtc"],
                    FmtRS(it["atual_preco_bruto"]),
                    FmtRS(it["atual_preco_liquido"]),
                    FmtPctFrac(it["atual_aliq_icms"]),
                    FmtRS(it["atual_vl_icms"]),
                    FmtRS(it["atual_vl_pis"]),
                    FmtRS(it["atual_vl_cofins"]),
                    FmtRS(it["r27_preco_com_icms"]),
                    FmtPctFrac(it["r27_aliq_cbs"]),
                    FmtRS(it["r27_vl_cbs"]),
                    FmtPctFrac(it["r27_aliq_ibs"]),
                    FmtRS(it["r27_vl_ibs"]),
                    FmtRS(it["r27_vl_icms"]),
                    FmtRS(it["r27_preco_total"]),
                    FmtRS(it["r27_liq_preco_total"]),
                    FmtRS(it["variacao_r27_vs_bruto_rs"])
                );
                if (Convert.ToString(it["estado_calculo_rtc"]) == "ALERTA_VINCULO_NCM")
                    _gridItens.Rows[rowIdx].DefaultCellStyle.BackColor = Color.FromArgb(254, 242, 242);
            }
            _gridItens.ResumeLayout();

            _gridResumoNFe.SuspendLayout();
            _gridResumoNFe.Rows.Clear();
            foreach (var nf in resumos)
            {
                _gridResumoNFe.Rows.Add(
                    nf["numero_nf"],
                    nf["serie"],
                    nf["data_emissao"],
                    nf["emit_nome"],
                    nf["dest_nome"],
                    nf["dest_uf"],
                    nf["qtd_itens"],
                    FmtRS(nf["total_atual_nf"]),
                    FmtRS(nf["total_base_oficial_rtc"]),
                    FmtRS(nf["total_icms_atual"]),
                    FmtRS(nf["total_pis_cofins_atual"]),
                    FmtRS(nf["total_cbs_2027"]),
                    FmtRS(nf["total_ibs_2027"]),
                    FmtRS(nf["total_2027_com_icms"]),
                    FmtRS(nf["total_2027_preco_liquido"]),
                    FmtRS(nf["diferenca_2027_vs_atual_rs"]),
                    nf["chave_nfe"]
                );
            }
            _gridResumoNFe.ResumeLayout();
        }

        private void AoSelecionarLinhaItem()
        {
            if (_gridItens.SelectedRows.Count == 0) return;
            string id = Convert.ToString(_gridItens.SelectedRows[0].Cells["chave_unica_item"].Value);
            Dictionary<string, object> it;
            if (!_mapaItensAtuais.TryGetValue(id, out it)) return;

            List<string> linhas = new List<string>();
            linhas.Add(string.Format("NF-e {0} (Série {1}) • Chave: {2} • Produto XML: cProd={3} | xProd={4} | Qtde XML={5} {6} x {7}",
                it["numero_nf"], it["serie"], it["chave_nfe"], it["c_prod"], it["x_prod"], it["q_com_xml"], it["u_com"], FmtRS(it["v_un_com_xml"])));
            linhas.Add(string.Format("NCM {0} ({1}) • Enquadramento RTC: CST {2} / cClassTrib {3} — {4} [{5}]",
                it["ncm"], it["ncm_descricao_rfb"], it["cst_rtc"], it["cclasstrib_rtc"], it["cclasstrib_descricao"], it["fundamentacao_legal"]));
            linhas.Add("Memória Oficial RTC: " + Convert.ToString(it["memoria_calculo_rtc"]));

            decimal vbc26 = ArredondamentoUtils.ToDecimal(it["xml_vbc_ibscbs_2026"], 0m);
            if (vbc26 > 0m)
            {
                linhas.Add(string.Format("Destaque RTC 2026 já presente no XML: vBC = {0} | vCBS = {1} | vIBS = {2}",
                    FmtRS(vbc26), FmtRS(it["xml_vcbs_2026"]), FmtRS(it["xml_vibs_2026"])));
            }
            string sug = Convert.ToString(it["sugestoes_cclasstrib_ncm"]);
            if (!string.IsNullOrEmpty(sug))
                linhas.Add("Benefícios NCM disponíveis na LC 214/2025: " + sug);
            string av = Convert.ToString(it["avisos_rtc"]);
            if (!string.IsNullOrEmpty(av))
                linhas.Add("Avisos: " + av);

            _txtDetalheItem.Text = string.Join(Environment.NewLine, linhas.ToArray());
        }

        private void EnviarArquivosXml()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Selecione um ou mais arquivos .XML de NF-e/NFC-e (ou .ZIP)";
                dlg.Filter = "Arquivos XML e ZIP (*.xml;*.zip)|*.xml;*.zip|Todos os arquivos (*.*)|*.*";
                dlg.Multiselect = true;
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.FileNames.Length > 0)
                {
                    ExecutarImportacaoAssincrona(dlg.FileNames);
                }
            }
        }

        private void EnviarPastaXml()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Selecione a pasta contendo os arquivos .XML (lê subpastas automaticamente)";
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                {
                    ExecutarImportacaoAssincrona(new string[] { dlg.SelectedPath });
                }
            }
        }

        private void ExecutarImportacaoAssincrona(string[] caminhos)
        {
            ParametrosSimulacaoRTC p = LerParametrosDaTela();
            if (p == null) return;
            _params = p;
            _repo.SalvarParametros(p);

            _btnEnviarXml.Enabled = false;
            _btnEnviarPasta.Enabled = false;
            _progressBar.Style = ProgressBarStyle.Marquee;
            _lblStatus.Text = "Processando arquivos XML com o motor oficial RTC...";

            Task.Run(delegate
            {
                try
                {
                    List<string> erros;
                    List<ItemNFeExtraido> itensXml = XmlNFeParser.ColetarFontesXml(caminhos, out erros);
                    List<Dictionary<string, object>> calcs = new List<Dictionary<string, object>>(itensXml.Count);
                    for (int i = 0; i < itensXml.Count; i++)
                    {
                        calcs.Add(_motor.ProcessarItem(itensXml[i], p));
                    }
                    int novos = 0, atual = 0;
                    if (calcs.Count > 0)
                        _repo.SalvarLote(itensXml, calcs, out novos, out atual);

                    BeginInvoke((Action)delegate
                    {
                        _btnEnviarXml.Enabled = true;
                        _btnEnviarPasta.Enabled = true;
                        _progressBar.Style = ProgressBarStyle.Blocks;
                        _progressBar.Value = 100;
                        AtualizarDadosNaTela();
                        string msg = string.Format("Concluído: {0} item(ns) novo(s) inserido(s), {1} atualizado(s) no banco '{2}'.",
                            novos, atual, Path.GetFileName(_repo.CaminhoDb));
                        _lblStatus.Text = msg;
                        if (erros.Count > 0)
                        {
                            int max = Math.Min(erros.Count, 10);
                            string det = string.Join("\n", erros.GetRange(0, max).ToArray());
                            MessageBox.Show(this, msg + "\n\nAvisos:\n" + det, "Importação com Avisos", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        else if (novos == 0 && atual == 0)
                        {
                            MessageBox.Show(this, "Nenhum item de NF-e/NFC-e foi encontrado nos arquivos selecionados.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((Action)delegate
                    {
                        _btnEnviarXml.Enabled = true;
                        _btnEnviarPasta.Enabled = true;
                        _progressBar.Style = ProgressBarStyle.Blocks;
                        _progressBar.Value = 0;
                        _lblStatus.Text = "Erro no processamento.";
                        MessageBox.Show(this, ex.Message, "Erro ao Processar XML", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
            });
        }

        private void SalvarERecalcularBanco()
        {
            ParametrosSimulacaoRTC p = LerParametrosDaTela();
            if (p == null) return;
            _params = p;
            int qtd = _repo.RecalcularTudo(_motor, p);
            AtualizarDadosNaTela();
            _lblStatus.Text = string.Format("Parâmetros salvos e {0} item(ns) recalculado(s) (CBS={1}% | IBS UF={2}% | IBS Mun={3}%).",
                qtd,
                ArredondamentoUtils.FormatarPercentualBR(p.AliquotaCbsNominal),
                ArredondamentoUtils.FormatarPercentualBR(p.AliquotaIbsUfNominal),
                ArredondamentoUtils.FormatarPercentualBR(p.AliquotaIbsMunNominal));
        }

        private void ExportarXlsx()
        {
            var itens = _repo.ListarItens(_txtBuscaItens.Text);
            if (itens.Count == 0)
            {
                MessageBox.Show(this, "Não há itens no banco para exportar. Envie arquivos .XML primeiro.", "Banco Vazio", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "Exportar Planilha Reforma Tributária (.xlsx)";
                dlg.Filter = "Planilha Excel (*.xlsx)|*.xlsx";
                dlg.FileName = "Banco_Simulacao_Reforma_Tributaria.xlsx";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        ExportadorPlanilha.ExportarXlsx(dlg.FileName, itens, _repo.ListarResumoPorNFe());
                        _lblStatus.Text = "Excel exportado com sucesso: " + dlg.FileName;
                        if (MessageBox.Show(this,
                            "Planilha Excel gerada com sucesso (abas 'Sim. RT', 'Banco de Dados Consolidado' e 'Resumo por NF-e'):\n\n" + dlg.FileName + "\n\nDeseja abrir o arquivo agora?",
                            "Exportação Concluída", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                        {
                            Process.Start(dlg.FileName);
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "Erro ao salvar arquivo (verifique se não está aberto no Excel):\n" + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void ExportarCsv()
        {
            var itens = _repo.ListarItens(_txtBuscaItens.Text);
            if (itens.Count == 0)
            {
                MessageBox.Show(this, "Não há itens para exportar.", "Banco Vazio", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "Exportar Base Consolidada (.csv)";
                dlg.Filter = "Arquivo CSV (*.csv)|*.csv";
                dlg.FileName = "Banco_Simulacao_Reforma_Tributaria.csv";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    ExportadorPlanilha.ExportarCsv(dlg.FileName, itens);
                    _lblStatus.Text = "CSV exportado com sucesso: " + dlg.FileName;
                    MessageBox.Show(this, "Arquivo CSV salvo em:\n" + dlg.FileName, "CSV Exportado", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void TrocarBanco()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "Selecionar ou Criar Banco de Dados SQLite (.db)";
                dlg.Filter = "Banco SQLite (*.db;*.sqlite)|*.db;*.sqlite";
                dlg.OverwritePrompt = false;
                dlg.FileName = Path.GetFileName(_repo.CaminhoDb);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _repo.Dispose();
                    _repo = new RepositorioResultadosDB(dlg.FileName);
                    _params = _repo.CarregarParametros();
                    PreencherCamposParametros();
                    _lblCaminhoDb.Text = "Banco SQLite: " + Path.GetFileName(dlg.FileName);
                    AtualizarDadosNaTela();
                    _lblStatus.Text = "Banco SQLite ativo alterado para: " + dlg.FileName;
                }
            }
        }

        private void AbrirPastaBanco()
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(_repo.CaminhoDb));
            if (Directory.Exists(dir)) Process.Start("explorer.exe", dir);
        }

        private void ExcluirSelecionados()
        {
            if (_gridItens.SelectedRows.Count == 0)
            {
                MessageBox.Show(this, "Selecione um ou mais itens na tabela para excluir.", "Seleção Vazia", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(this, string.Format("Deseja excluir {0} item(ns) selecionado(s)?", _gridItens.SelectedRows.Count),
                "Confirmar Exclusão", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                List<string> ids = new List<string>();
                foreach (DataGridViewRow r in _gridItens.SelectedRows)
                    ids.Add(Convert.ToString(r.Cells["chave_unica_item"].Value));
                _repo.ExcluirItens(ids);
                AtualizarDadosNaTela();
                _lblStatus.Text = ids.Count + " item(ns) excluído(s).";
            }
        }

        private void LimparBanco()
        {
            if (MessageBox.Show(this, "Tem certeza que deseja apagar TODOS os itens deste banco SQLite?",
                "Limpar Banco de Dados", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                _repo.LimparTudo();
                AtualizarDadosNaTela();
                _txtDetalheItem.Text = "";
                _lblStatus.Text = "Banco de dados limpo.";
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_repo != null) _repo.Dispose();
            if (_motor != null) _motor.Dispose();
            base.OnFormClosed(e);
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0 && string.Equals(args[0], "--cli", StringComparison.OrdinalIgnoreCase))
            {
                return ExecutarCli(args);
            }

            if (args != null && args.Length > 0 && string.Equals(args[0], "--smoke-test-gui", StringComparison.OrdinalIgnoreCase))
            {
                string logFile = args.Length > 1 ? args[1] : "smoke_gui.log";
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (JanelaPrincipalForm frm = new JanelaPrincipalForm())
                    {
                        frm.Show();
                        Application.DoEvents();
                        File.WriteAllText(logFile, "SMOKE_GUI_OK | Title=" + frm.Text);
                        frm.Close();
                    }
                    return 0;
                }
                catch (Exception exSmoke)
                {
                    File.WriteAllText(logFile, "SMOKE_GUI_ERR: " + exSmoke.ToString());
                    return 3;
                }
            }

            try
            {
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs ev)
                {
                    MessageBox.Show("Erro inesperado:\n" + ev.Exception.Message, "Calculadora RTC", MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                Application.Run(new JanelaPrincipalForm());
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Falha ao iniciar a Calculadora RTC:\n\n" + ex.ToString(), "Erro de Inicialização", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static int ExecutarCli(string[] args)
        {
            try
            {
                List<string> entradas = new List<string>();
                string dbPath = RepositorioResultadosDB.CaminhoPadrao();
                string xlsxPath = "";
                ParametrosSimulacaoRTC p = new ParametrosSimulacaoRTC();

                for (int i = 1; i < args.Length; i++)
                {
                    string a = args[i];
                    if (a == "--db" && i + 1 < args.Length) dbPath = args[++i];
                    else if (a == "--xlsx" && i + 1 < args.Length) xlsxPath = args[++i];
                    else if (a == "--data" && i + 1 < args.Length) p.DataFatoGerador = args[++i];
                    else if (a == "--cbs" && i + 1 < args.Length) p.AliquotaCbsNominal = ArredondamentoUtils.ToDecimal(args[++i], 11.34m);
                    else if (a == "--ibs-uf" && i + 1 < args.Length) p.AliquotaIbsUfNominal = ArredondamentoUtils.ToDecimal(args[++i], 0.05m);
                    else if (a == "--ibs-mun" && i + 1 < args.Length) p.AliquotaIbsMunNominal = ArredondamentoUtils.ToDecimal(args[++i], 0.05m);
                    else if (a == "--cclasstrib" && i + 1 < args.Length) p.CClassTribPadrao = args[++i].PadLeft(6, '0');
                    else entradas.Add(a);
                }

                if (entradas.Count == 0) return 2;

                using (MotorCalculadoraRTC motor = new MotorCalculadoraRTC())
                using (RepositorioResultadosDB repo = new RepositorioResultadosDB(dbPath))
                {
                    List<string> erros;
                    List<ItemNFeExtraido> itens = XmlNFeParser.ColetarFontesXml(entradas, out erros);
                    List<Dictionary<string, object>> calcs = new List<Dictionary<string, object>>(itens.Count);
                    foreach (var it in itens)
                        calcs.Add(motor.ProcessarItem(it, p));

                    int novos, atual;
                    repo.SalvarLote(itens, calcs, out novos, out atual);
                    repo.SalvarParametros(p);

                    if (!string.IsNullOrEmpty(xlsxPath))
                        ExportadorPlanilha.ExportarXlsx(xlsxPath, repo.ListarItens(""), repo.ListarResumoPorNFe());
                }
                return 0;
            }
            catch
            {
                return 1;
            }
        }
    }
}
