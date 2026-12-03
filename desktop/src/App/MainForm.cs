using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using FanucConverter.Core;

namespace FanucConverter.App
{
    public class MainForm : Form
    {
        public const string AppVersion = "1.5.0";

        private class ConvertedItem
        {
            public string SourcePath;
            public string SourceDisplay;
            public string OutputFileName;
            public string SavedPath;
            public int SourceSize;
            public int RawSize;
            public int OutputSize;
            public string LsContent;
            public byte[] TpBytes;
            public List<string> Warnings = new List<string>();
        }

        private ThemePalette _theme;
        private bool _isDarkMode;
        private string _defaultSaveDir;

        // Chrome controls
        private Panel _header;
        private NavTabBar _navBar;
        private Panel _pageHost;
        private Panel[] _pages;
        private Panel _statusBar;
        private Label _statusLabel;
        private Panel _statusDot;
        private ModernButton _btnThemeToggle;
        private ToolTip _toolTip;

        // Tracked themed controls
        private readonly List<RoundedCard> _cards = new List<RoundedCard>();
        private readonly List<ModernButton> _buttons = new List<ModernButton>();
        private readonly List<ModernProgressBar> _progressBars = new List<ModernProgressBar>();
        private readonly List<KpiTile> _kpiTiles = new List<KpiTile>();
        private readonly List<TextBox> _inputs = new List<TextBox>();
        private readonly List<CheckBox> _checkBoxes = new List<CheckBox>();
        private readonly List<Label> _fieldLabels = new List<Label>();
        private readonly List<Label> _sectionLabels = new List<Label>();
        private readonly List<ListView> _listViews = new List<ListView>();
        private readonly List<SplitContainer> _splits = new List<SplitContainer>();
        private readonly List<Panel> _cardInnerPanels = new List<Panel>();

        // Tab 1: TP -> LS
        private RoundedCard _tp2lsTopCard;
        private TextBox _tp2lsInput;
        private TextBox _tp2lsOutput;
        private CheckBox _tp2lsAutoComments;
        private CheckBox _tp2lsAutoSave;
        private TextBox _tp2lsCommentsDir;
        private ModernProgressBar _tp2lsProgress;
        private ModernButton _tp2lsBtnDownload;
        private ModernButton _tp2lsBtnMerge;
        private ModernButton _tp2lsBtnOpenFolder;
        private ModernButton _tp2lsBtnSaveSelected;
        private ModernButton _tp2lsBtnSaveAll;
        private ModernButton _tp2lsBtnCopyCode;
        private KpiTile _tpKpiFiles, _tpKpiSize, _tpKpiComments, _tpKpiWarnings;
        private ListView _tp2lsResultList;
        private TextBox _tp2lsLog;
        private RichTextBox _tp2lsPreview;
        private Label _tp2lsPreviewLabel;
        private Panel _tp2lsCodeBar;
        private string[] _tp2lsMultiInputs;
        private readonly List<ConvertedItem> _tp2lsResults = new List<ConvertedItem>();
        private string _tp2lsLastSavedPath;

        // Tab 2: LS -> TP
        private RoundedCard _ls2tpTopCard;
        private TextBox _ls2tpInput;
        private TextBox _ls2tpOutput;
        private CheckBox _ls2tpSkipNonProg;
        private CheckBox _ls2tpLongName;
        private CheckBox _ls2tpUncompressed;
        private CheckBox _ls2tpStrictMode;
        private CheckBox _ls2tpAutoSave;
        private ModernProgressBar _ls2tpProgress;
        private ModernButton _ls2tpBtnDownload;
        private ModernButton _ls2tpBtnOpenFolder;
        private ModernButton _ls2tpBtnSaveSelected;
        private ModernButton _ls2tpBtnSaveAll;
        private ModernButton _ls2tpBtnInspectSelected;
        private KpiTile _lsKpiProgs, _lsKpiSize, _lsKpiRatio, _lsKpiWarnings;
        private ListView _ls2tpResultList;
        private TextBox _ls2tpLog;
        private Panel _ls2tpLogBar;
        private string[] _ls2tpMultiInputs;
        private readonly List<ConvertedItem> _ls2tpResults = new List<ConvertedItem>();
        private string _ls2tpLastSavedPath;

        // Tab 3: Inspector
        private RoundedCard _inspTopCard;
        private TextBox _inspPath;
        private ComboBox _inspProgCombo;
        private CheckBox _inspUseComments;
        private ListView _inspMeta;
        private RichTextBox _inspCode;
        private Panel _inspCodeBar;
        private Label _inspCodeLabel;
        private ModernButton _inspSaveLs;
        private ModernButton _inspSaveTp;
        private ModernButton _inspOpenFolder;
        private ModernButton _inspBtnCopyCode;
        private string _inspCurrentLs;
        private byte[] _inspCurrentTpBytes;
        private string _inspCurrentFile;
        private string _inspLastSavedPath;
        private List<MultiLsHelper.LsChunk> _inspChunks;

        public MainForm(string initialFile)
        {
            LoadSettings(out _defaultSaveDir, out _isDarkMode);
            _theme = _isDarkMode ? ThemePalette.CreateDark() : ThemePalette.CreateLight();

            Text = "FANUC TP <-> LS 변환기 v" + AppVersion + " — R-30iB Plus 실기 호환 · 멀티 /PROG 지원";
            Size = new Size(1120, 760);
            MinimumSize = new Size(980, 680);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Malgun Gothic", 9.1f, FontStyle.Regular);
            AllowDrop = true;
            KeyPreview = true;
            DoubleBuffered = true;

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            BuildUi();
            SetupTooltips();
            ApplyTheme(_theme);
            ShowPage(0);

            DragEnter += OnFormDragEnter;
            DragLeave += OnFormDragLeave;
            DragDrop += OnFormDragDrop;
            KeyDown += OnFormKeyDown;

            if (!string.IsNullOrEmpty(initialFile) && File.Exists(initialFile))
            {
                string ext = Path.GetExtension(initialFile).ToLowerInvariant();
                if (ext == ".tp")
                {
                    ShowPage(2);
                    InspectFile(initialFile);
                }
                else if (ext == ".ls")
                {
                    ShowPage(1);
                    _ls2tpInput.Text = initialFile;
                    _statusLabel.Text = "LS 파일 로드됨: " + initialFile;
                }
            }
        }

        public void SelectTab(int index)
        {
            ShowPage(index);
            FitAllListViewColumns();
        }

        public void SetDarkMode(bool dark)
        {
            _isDarkMode = dark;
            _theme = _isDarkMode ? ThemePalette.CreateDark() : ThemePalette.CreateLight();
            ApplyTheme(_theme);
            if (_tp2lsPreview != null && !string.IsNullOrEmpty(_tp2lsPreview.Text))
                LsSyntaxHighlighter.ApplyHighlight(_tp2lsPreview, _tp2lsPreview.Text, _theme);
            if (_inspCode != null && !string.IsNullOrEmpty(_inspCode.Text))
                LsSyntaxHighlighter.ApplyHighlight(_inspCode, _inspCode.Text, _theme);
        }

        public void InspectFilePublic(string filePath)
        {
            InspectFile(filePath);
        }

        public void LoadSamplePathsForQa(string tpFile, string lsFile)
        {
            if (!string.IsNullOrEmpty(tpFile) && File.Exists(tpFile))
            {
                _tp2lsInput.Text = tpFile;
                _tp2lsAutoSave.Checked = false;
                RunTp2Ls();
            }
            if (!string.IsNullOrEmpty(lsFile) && File.Exists(lsFile))
            {
                _ls2tpInput.Text = lsFile;
                _ls2tpAutoSave.Checked = false;
                RunLs2Tp();
                InspectFile(lsFile);
            }
            FitAllListViewColumns();
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.D1) { ShowPage(0); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.D2) { ShowPage(1); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.D3) { ShowPage(2); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.D)
            {
                ToggleTheme();
                e.Handled = true;
            }
        }

        private static string GetSettingsFilePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(Path.Combine(appData, "FanucTpLsConverter"), "settings.ini");
        }

        private static string GetSystemDownloadsDir()
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(userProfile))
            {
                string dl = Path.Combine(userProfile, "Downloads");
                if (Directory.Exists(dl)) return dl;
            }
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        private static void LoadSettings(out string saveDir, out bool darkMode)
        {
            saveDir = GetSystemDownloadsDir();
            darkMode = false;
            try
            {
                string path = GetSettingsFilePath();
                if (File.Exists(path))
                {
                    foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string line = rawLine.Trim();
                        if (line.StartsWith("DefaultSaveDir=", StringComparison.OrdinalIgnoreCase))
                        {
                            string dir = line.Substring("DefaultSaveDir=".Length).Trim();
                            if (!string.IsNullOrEmpty(dir)) saveDir = dir;
                        }
                        else if (line.StartsWith("Theme=", StringComparison.OrdinalIgnoreCase))
                        {
                            string val = line.Substring("Theme=".Length).Trim();
                            darkMode = val.Equals("dark", StringComparison.OrdinalIgnoreCase);
                        }
                    }
                }
            }
            catch { }
        }

        private void SaveSettings()
        {
            try
            {
                string path = GetSettingsFilePath();
                string parent = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                string content =
                    "DefaultSaveDir=" + (_defaultSaveDir ?? "") + "\r\n" +
                    "Theme=" + (_isDarkMode ? "dark" : "light") + "\r\n";
                File.WriteAllText(path, content, Encoding.UTF8);
            }
            catch { }
        }

        private void SaveDefaultSaveDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            _defaultSaveDir = dir.Trim();
            SaveSettings();
        }

        private void ToggleTheme()
        {
            SetDarkMode(!_isDarkMode);
            SaveSettings();
            _statusLabel.Text = _isDarkMode ? "다크 스튜디오 테마로 전환되었습니다. (Ctrl+D)" : "라이트 정밀 테마로 전환되었습니다. (Ctrl+D)";
        }

        private void BuildUi()
        {
            _header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 68,
                Padding = new Padding(18, 10, 18, 10)
            };
            _header.Paint += OnHeaderPaint;

            _btnThemeToggle = MakeBtn("다크 모드", ButtonVariant.GhostDark, IconKind.Moon, 106, 30);
            _btnThemeToggle.Font = new Font("Malgun Gothic", 8.4f, FontStyle.Bold);
            _btnThemeToggle.Click += (s, e) => ToggleTheme();
            _header.Controls.Add(_btnThemeToggle);
            _header.Resize += (s, e) =>
            {
                _btnThemeToggle.Location = new Point(Math.Max(18, _header.ClientSize.Width - _btnThemeToggle.Width - 18), 19);
            };

            _navBar = new NavTabBar(new[]
            {
                new NavTabBar.NavItem { Title = "TP → LS 변환", Badge = "DECOMPILE", Icon = IconKind.TpToLs },
                new NavTabBar.NavItem { Title = "LS → TP 변환", Badge = "MULTI", Icon = IconKind.LsToTp },
                new NavTabBar.NavItem { Title = "파일 분석 · 미리보기", Badge = "INSPECT", Icon = IconKind.Inspect }
            });
            _navBar.SelectedIndexChanged += (s, e) => ShowPage(_navBar.SelectedIndex);

            _statusBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 30,
                Padding = new Padding(14, 0, 14, 0)
            };
            _statusBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_theme.StatusBarBorder))
                    e.Graphics.DrawLine(p, 0, 0, _statusBar.Width, 0);
            };

            _statusDot = new Panel { Width = 14, Dock = DockStyle.Left };
            _statusDot.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(_theme.Success))
                    e.Graphics.FillEllipse(b, 2, (_statusDot.Height - 8) / 2, 8, 8);
            };

            _statusLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Malgun Gothic", 8.4f),
                AutoEllipsis = true,
                Text = "준비됨  |  기본 저장 위치: " + _defaultSaveDir + "  |  .tp / .ls 파일이나 폴더를 창에 드래그 앤 드롭하세요."
            };
            _statusBar.Controls.Add(_statusLabel);
            _statusBar.Controls.Add(_statusDot);

            _pageHost = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 12, 14, 10)
            };

            _pages = new Panel[3];
            for (int i = 0; i < 3; i++)
            {
                _pages[i] = new Panel { Dock = DockStyle.Fill, Visible = false };
                _pageHost.Controls.Add(_pages[i]);
            }

            BuildTp2LsPage(_pages[0]);
            BuildLs2TpPage(_pages[1]);
            BuildInspectorPage(_pages[2]);

            Controls.Add(_pageHost);
            Controls.Add(_statusBar);
            Controls.Add(_navBar);
            Controls.Add(_header);
        }

        private void OnHeaderPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Rectangle rc = _header.ClientRectangle;
            if (rc.Width <= 0 || rc.Height <= 0) return;

            using (LinearGradientBrush gb = new LinearGradientBrush(rc, _theme.HeaderBg, _theme.HeaderBgEnd, LinearGradientMode.Horizontal))
                g.FillRectangle(gb, rc);

            using (SolidBrush ab = new SolidBrush(_theme.Accent))
                g.FillRectangle(ab, 0, rc.Height - 3, rc.Width, 3);

            Rectangle emblem = new Rectangle(18, 13, 40, 40);
            using (GraphicsPath ep = VectorIcons.RoundedRect(emblem, 9))
            using (SolidBrush eb = new SolidBrush(_theme.Accent))
                g.FillPath(eb, ep);

            using (Font ef1 = new Font("Segoe UI", 10.2f, FontStyle.Bold))
            using (Font ef2 = new Font("Segoe UI", 8.2f, FontStyle.Bold))
            using (SolidBrush dark = new SolidBrush(Color.FromArgb(15, 23, 42)))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString("TP", ef1, dark, new RectangleF(emblem.X, emblem.Y + 2, emblem.Width, 20), sf);
                g.DrawString("LS", ef2, dark, new RectangleF(emblem.X, emblem.Y + 19, emblem.Width, 18), sf);
            }

            using (Font tf = new Font("Malgun Gothic", 14.2f, FontStyle.Bold))
            using (Font sf = new Font("Malgun Gothic", 8.5f, FontStyle.Regular))
            using (SolidBrush wb = new SolidBrush(Color.FromArgb(248, 250, 252)))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(170, 186, 206)))
            {
                string title = "FANUC TP ↔ LS 변환기";
                g.DrawString(title, tf, wb, 68, 10);

                SizeF tsz = g.MeasureString(title, tf);
                Rectangle vPill = new Rectangle(68 + (int)Math.Ceiling(tsz.Width) + 8, 14, 58, 21);
                using (GraphicsPath vp = VectorIcons.RoundedRect(vPill, 6))
                using (SolidBrush vbg = new SolidBrush(Color.FromArgb(40, 245, 158, 11)))
                using (Pen vpen = new Pen(_theme.Accent, 1f))
                using (Font vf = new Font("Segoe UI", 8.2f, FontStyle.Bold))
                using (SolidBrush vfg = new SolidBrush(_theme.Accent))
                using (StringFormat vsf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillPath(vbg, vp);
                    g.DrawPath(vpen, vp);
                    g.DrawString("v" + AppVersion, vf, vfg, vPill, vsf);
                }

                Rectangle cPill = new Rectangle(vPill.Right + 6, 14, 114, 21);
                using (GraphicsPath cp = VectorIcons.RoundedRect(cPill, 6))
                using (SolidBrush cbg = new SolidBrush(Color.FromArgb(35, 34, 197, 94)))
                using (Pen cpen = new Pen(Color.FromArgb(140, 34, 197, 94), 1f))
                using (Font cf = new Font("Segoe UI", 7.8f, FontStyle.Bold))
                using (SolidBrush cfg = new SolidBrush(Color.FromArgb(134, 239, 172)))
                using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillPath(cbg, cp);
                    g.DrawPath(cpen, cp);
                    g.DrawString("R-30iB Plus Ready", cf, cfg, cPill, csf);
                }

                g.DrawString("FANUC R-30iA / R-30iB Plus 바이너리(.tp) ↔ ASCII(.ls) 양방향 변환 · 다중 /PROG 자동 분리 · 주석 복원", sf, sb, 70, 39);
            }
        }

        private void ShowPage(int idx)
        {
            if (idx < 0 || idx >= _pages.Length) return;
            for (int i = 0; i < _pages.Length; i++)
                _pages[i].Visible = (i == idx);
            if (_navBar.SelectedIndex != idx) _navBar.SelectedIndex = idx;
            FitAllListViewColumns();
        }

        private ModernButton MakeBtn(string text, ButtonVariant variant, IconKind icon, int width, int height)
        {
            ModernButton b = new ModernButton(text, variant, icon, width, height);
            _buttons.Add(b);
            return b;
        }

        private RoundedCard MakeCard()
        {
            RoundedCard c = new RoundedCard();
            _cards.Add(c);
            return c;
        }

        private ModernProgressBar MakeProgress()
        {
            ModernProgressBar p = new ModernProgressBar();
            _progressBars.Add(p);
            return p;
        }

        private KpiTile MakeKpi(string label, string value, Color accent)
        {
            KpiTile k = new KpiTile(label, value, accent);
            _kpiTiles.Add(k);
            return k;
        }

        private Label MakeFieldLabel(string text)
        {
            Label l = new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold),
                Margin = new Padding(0, 2, 6, 2)
            };
            _fieldLabels.Add(l);
            return l;
        }

        private Label MakeSectionLabel(string text)
        {
            Label l = new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold)
            };
            _sectionLabels.Add(l);
            return l;
        }

        private TextBox MakeInputBox()
        {
            TextBox tb = new TextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Malgun Gothic", 9.1f),
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 4, 6, 4)
            };
            _inputs.Add(tb);
            return tb;
        }

        private CheckBox MakeCheckBox(string text, bool isChecked)
        {
            CheckBox cb = new CheckBox
            {
                Text = text,
                Checked = isChecked,
                AutoSize = true,
                Cursor = Cursors.Hand,
                Font = new Font("Malgun Gothic", 8.6f),
                Margin = new Padding(0, 4, 14, 0)
            };
            _checkBoxes.Add(cb);
            return cb;
        }

        private static void FitLastColumn(ListView lv)
        {
            if (lv == null || lv.Columns.Count == 0 || lv.ClientSize.Width <= 60) return;
            int fixedW = 0;
            for (int i = 0; i < lv.Columns.Count - 1; i++) fixedW += lv.Columns[i].Width;
            int rem = lv.ClientSize.Width - fixedW - 2;
            if (rem > 72) lv.Columns[lv.Columns.Count - 1].Width = rem;
        }

        private void FitAllListViewColumns()
        {
            foreach (ListView lv in _listViews) FitLastColumn(lv);
        }

        private ListView MakeStyledListView()
        {
            ListView lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                GridLines = false,
                BorderStyle = BorderStyle.None,
                OwnerDraw = true,
                Font = new Font("Malgun Gothic", 8.7f)
            };
            lv.Resize += (s, e) => FitLastColumn(lv);
            lv.HandleCreated += (s, e) => FitLastColumn(lv);
            lv.DrawColumnHeader += (s, e) =>
            {
                using (SolidBrush bg = new SolidBrush(_theme.ListHeaderBg))
                using (Pen bot = new Pen(_theme.ListGrid))
                using (Font hf = new Font("Malgun Gothic", 8.3f, FontStyle.Bold))
                {
                    e.Graphics.FillRectangle(bg, e.Bounds);
                    e.Graphics.DrawLine(bot, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                    e.Graphics.DrawLine(bot, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
                    Rectangle tr = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
                    TextRenderer.DrawText(e.Graphics, e.Header.Text, hf, tr, _theme.ListHeaderFg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                }
            };
            lv.DrawItem += (s, e) => { };
            lv.DrawSubItem += (s, e) =>
            {
                bool sel = e.Item.Selected;
                Color rowBg = sel
                    ? (_theme.IsDark ? Color.FromArgb(51, 65, 85) : Color.FromArgb(254, 243, 199))
                    : (e.ItemIndex % 2 == 1 ? _theme.ListAltRow : _theme.ListBg);
                Color textCol = sel
                    ? (_theme.IsDark ? Color.FromArgb(248, 250, 252) : Color.FromArgb(15, 23, 42))
                    : _theme.TextPrimary;

                using (SolidBrush bg = new SolidBrush(rowBg))
                using (Pen grid = new Pen(_theme.ListGrid))
                {
                    e.Graphics.FillRectangle(bg, e.Bounds);
                    e.Graphics.DrawLine(grid, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                }

                string txt = e.SubItem.Text ?? "";
                bool isStatusCol = (e.ColumnIndex == lv.Columns.Count - 1) && (txt == "저장됨" || txt == "다운로드 대기");
                if (isStatusCol)
                {
                    bool saved = (txt == "저장됨");
                    Color pillBg = saved ? _theme.SuccessSoftBg : _theme.WarnSoftBg;
                    Color pillFg = saved ? _theme.SuccessSoftFg : _theme.WarnSoftFg;
                    int pw = Math.Min(e.Bounds.Width - 12, saved ? 56 : 88);
                    Rectangle pr = new Rectangle(e.Bounds.X + 6, e.Bounds.Y + 2, Math.Max(42, pw), Math.Max(14, e.Bounds.Height - 5));
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (GraphicsPath pp = VectorIcons.RoundedRect(pr, 4))
                    using (SolidBrush pb = new SolidBrush(pillBg))
                    using (Font pf = new Font("Malgun Gothic", 7.8f, FontStyle.Bold))
                    {
                        e.Graphics.FillPath(pb, pp);
                        TextRenderer.DrawText(e.Graphics, txt, pf, pr, pillFg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                }
                else
                {
                    Rectangle tr = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
                    Font f = e.ColumnIndex == 0 ? new Font("Malgun Gothic", 8.6f, FontStyle.Bold) : lv.Font;
                    TextRenderer.DrawText(e.Graphics, txt, f, tr, textCol, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                    if (e.ColumnIndex == 0) f.Dispose();
                }
            };
            _listViews.Add(lv);
            return lv;
        }

        private void BuildTp2LsPage(Panel page)
        {
            _tp2lsTopCard = MakeCard();
            _tp2lsTopCard.Dock = DockStyle.Top;
            _tp2lsTopCard.Height = 178;

            TableLayoutPanel grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 4 };
            _cardInnerPanels.Add(grid);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 144));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

            Label lIn = MakeFieldLabel("입력 (.tp / 폴더)");
            _tp2lsInput = MakeInputBox();
            _tp2lsInput.TextChanged += (s, e) =>
            {
                if (_tp2lsMultiInputs != null && !_tp2lsInput.Text.Contains(";")) _tp2lsMultiInputs = null;
            };

            ModernButton bFile = MakeBtn("파일 선택", ButtonVariant.Secondary, IconKind.File, 96, 29);
            bFile.Dock = DockStyle.Fill;
            bFile.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog
                {
                    Filter = "FANUC TP 파일 (*.tp)|*.tp|모든 파일 (*.*)|*.*",
                    Title = "변환할 .tp 파일 선택 (다중 선택 가능)",
                    Multiselect = true
                })
                {
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        _tp2lsMultiInputs = ofd.FileNames.Length > 1 ? ofd.FileNames : null;
                        _tp2lsInput.Text = ofd.FileNames.Length > 1 ? string.Join("; ", ofd.FileNames) : ofd.FileName;
                        if (string.IsNullOrWhiteSpace(_tp2lsOutput.Text)) _tp2lsOutput.Text = _defaultSaveDir;
                    }
                }
            };

            ModernButton bDir = MakeBtn("폴더 선택", ButtonVariant.Secondary, IconKind.Folder, 104, 29);
            bDir.Dock = DockStyle.Fill;
            bDir.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = ".tp 파일들이 있는 백업 폴더를 선택하세요." })
                {
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        _tp2lsMultiInputs = null;
                        _tp2lsInput.Text = fbd.SelectedPath;
                        if (string.IsNullOrWhiteSpace(_tp2lsOutput.Text)) _tp2lsOutput.Text = _defaultSaveDir;
                    }
                }
            };

            grid.Controls.Add(lIn, 0, 0);
            grid.Controls.Add(_tp2lsInput, 1, 0);
            grid.Controls.Add(bFile, 2, 0);
            grid.Controls.Add(bDir, 3, 0);

            Label lOut = MakeFieldLabel("저장 위치 (폴더)");
            _tp2lsOutput = MakeInputBox();
            _tp2lsOutput.Text = _defaultSaveDir;

            ModernButton bSetOut = MakeBtn("위치 설정", ButtonVariant.Secondary, IconKind.Folder, 96, 29);
            bSetOut.Dock = DockStyle.Fill;
            bSetOut.Click += (s, e) => ChooseSaveDirectory(_tp2lsOutput, "변환된 .ls 파일을 저장할 기본 폴더를 선택하세요.");

            ModernButton bDlDir = MakeBtn("다운로드", ButtonVariant.Secondary, IconKind.Download, 104, 29);
            bDlDir.Dock = DockStyle.Fill;
            bDlDir.Click += (s, e) =>
            {
                string dl = GetSystemDownloadsDir();
                _tp2lsOutput.Text = dl;
                _ls2tpOutput.Text = dl;
                SaveDefaultSaveDir(dl);
                _statusLabel.Text = "저장 위치를 다운로드 폴더로 설정했습니다: " + dl;
            };

            grid.Controls.Add(lOut, 0, 1);
            grid.Controls.Add(_tp2lsOutput, 1, 1);
            grid.Controls.Add(bSetOut, 2, 1);
            grid.Controls.Add(bDlDir, 3, 1);

            _tp2lsAutoComments = MakeCheckBox("주석 복원 (.vr/.sv)", true);
            _tp2lsAutoComments.Dock = DockStyle.Fill;
            _tp2lsAutoComments.Margin = new Padding(0, 2, 4, 2);

            Panel cmtWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 3, 4, 3) };
            _cardInnerPanels.Add(cmtWrap);
            _tp2lsCommentsDir = MakeInputBox();
            _tp2lsCommentsDir.Margin = new Padding(0);
            _tp2lsAutoSave = MakeCheckBox("변환 시 자동 저장", true);
            _tp2lsAutoSave.Dock = DockStyle.Right;
            _tp2lsAutoSave.Padding = new Padding(12, 2, 0, 0);
            cmtWrap.Controls.Add(_tp2lsCommentsDir);
            cmtWrap.Controls.Add(_tp2lsAutoSave);

            ModernButton bCmtDir = MakeBtn("주석 폴더", ButtonVariant.Secondary, IconKind.Folder, 96, 29);
            bCmtDir.Dock = DockStyle.Fill;
            bCmtDir.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "주석 백업 파일(.vr/.sv/summary.dg)이 있는 폴더 선택" })
                {
                    if (fbd.ShowDialog() == DialogResult.OK) _tp2lsCommentsDir.Text = fbd.SelectedPath;
                }
            };

            ModernButton bSameSrc = MakeBtn("원본 폴더", ButtonVariant.Secondary, IconKind.None, 104, 29);
            bSameSrc.Dock = DockStyle.Fill;
            bSameSrc.Click += (s, e) =>
            {
                string srcDir = ResolveSourceFolder(_tp2lsInput.Text, _tp2lsMultiInputs);
                if (!string.IsNullOrEmpty(srcDir))
                {
                    _tp2lsOutput.Text = srcDir;
                    _statusLabel.Text = "저장 위치를 입력 원본 폴더로 설정했습니다: " + srcDir;
                }
                else
                {
                    MessageBox.Show("먼저 입력 .tp 파일 또는 폴더를 선택하세요.", "안내", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            grid.Controls.Add(_tp2lsAutoComments, 0, 2);
            grid.Controls.Add(cmtWrap, 1, 2);
            grid.Controls.Add(bCmtDir, 2, 2);
            grid.Controls.Add(bSameSrc, 3, 2);

            TableLayoutPanel actionBar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 1,
                Margin = new Padding(0, 4, 0, 0)
            };
            _cardInnerPanels.Add(actionBar);
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 162));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 134));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 186));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 102));
            actionBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            ModernButton btnRun = MakeBtn("TP → LS 변환", ButtonVariant.Primary, IconKind.Play, 156, 34);
            btnRun.Dock = DockStyle.Fill;
            btnRun.Margin = new Padding(0, 1, 8, 1);
            btnRun.Click += (s, e) => RunTp2Ls();

            _tp2lsProgress = MakeProgress();
            _tp2lsProgress.Dock = DockStyle.Fill;
            _tp2lsProgress.Margin = new Padding(4, 10, 10, 10);

            _tp2lsBtnDownload = MakeBtn("LS 다운로드", ButtonVariant.Success, IconKind.Download, 128, 34);
            _tp2lsBtnDownload.Dock = DockStyle.Fill;
            _tp2lsBtnDownload.Margin = new Padding(0, 1, 6, 1);
            _tp2lsBtnDownload.Enabled = false;
            _tp2lsBtnDownload.Click += (s, e) => DownloadTp2LsResults(false);

            _tp2lsBtnMerge = MakeBtn("ALL_PROGRAMS 병합", ButtonVariant.Secondary, IconKind.Merge, 180, 34);
            _tp2lsBtnMerge.Dock = DockStyle.Fill;
            _tp2lsBtnMerge.Margin = new Padding(0, 1, 6, 1);
            _tp2lsBtnMerge.Enabled = false;
            _tp2lsBtnMerge.Click += (s, e) => SaveMergedAllProgramsLs();

            _tp2lsBtnOpenFolder = MakeBtn("폴더 열기", ButtonVariant.Secondary, IconKind.Folder, 98, 34);
            _tp2lsBtnOpenFolder.Dock = DockStyle.Fill;
            _tp2lsBtnOpenFolder.Margin = new Padding(0, 1, 0, 1);
            _tp2lsBtnOpenFolder.Enabled = false;
            _tp2lsBtnOpenFolder.Click += (s, e) => OpenInExplorer(_tp2lsLastSavedPath ?? _tp2lsOutput.Text);

            actionBar.Controls.Add(btnRun, 0, 0);
            actionBar.Controls.Add(_tp2lsProgress, 1, 0);
            actionBar.Controls.Add(_tp2lsBtnDownload, 2, 0);
            actionBar.Controls.Add(_tp2lsBtnMerge, 3, 0);
            actionBar.Controls.Add(_tp2lsBtnOpenFolder, 4, 0);

            grid.Controls.Add(actionBar, 0, 3);
            grid.SetColumnSpan(actionBar, 4);
            _tp2lsTopCard.Controls.Add(grid);

            TableLayoutPanel kpiRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 56,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(0, 8, 0, 2)
            };
            for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            kpiRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _tpKpiFiles = MakeKpi("변환된 프로그램", "0 건", Color.FromArgb(245, 158, 11));
            _tpKpiFiles.Dock = DockStyle.Fill;
            _tpKpiSize = MakeKpi("크기 변화 (TP → LS)", "—", Color.FromArgb(56, 189, 248));
            _tpKpiSize.Dock = DockStyle.Fill;
            _tpKpiComments = MakeKpi("복원된 백업 주석", "0 항목", Color.FromArgb(34, 197, 94));
            _tpKpiComments.Dock = DockStyle.Fill;
            _tpKpiWarnings = MakeKpi("호환 경고", "0 건", Color.FromArgb(148, 163, 184));
            _tpKpiWarnings.Dock = DockStyle.Fill;
            _tpKpiWarnings.Margin = new Padding(0);

            kpiRow.Controls.Add(_tpKpiFiles, 0, 0);
            kpiRow.Controls.Add(_tpKpiSize, 1, 0);
            kpiRow.Controls.Add(_tpKpiComments, 2, 0);
            kpiRow.Controls.Add(_tpKpiWarnings, 3, 0);

            SplitContainer split = new SplitContainer
            {
                Size = new Size(1060, 420),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 8
            };
            split.Panel1MinSize = 320;
            split.Panel2MinSize = 320;
            split.SplitterDistance = 470;
            _splits.Add(split);

            SplitContainer leftSplit = new SplitContainer
            {
                Size = new Size(460, 420),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterWidth = 8
            };
            leftSplit.Panel1MinSize = 130;
            leftSplit.Panel2MinSize = 110;
            leftSplit.SplitterDistance = 240;
            _splits.Add(leftSplit);

            RoundedCard listCard = MakeCard();
            listCard.Dock = DockStyle.Fill;
            listCard.Padding = new Padding(10, 8, 10, 10);

            Panel pListHeader = new Panel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(0, 0, 0, 4) };
            _cardInnerPanels.Add(pListHeader);
            Label lblList = MakeSectionLabel("변환된 .ls 파일 목록");

            _tp2lsBtnSaveAll = MakeBtn("전체 저장", ButtonVariant.Secondary, IconKind.None, 76, 24);
            _tp2lsBtnSaveAll.Font = new Font("Malgun Gothic", 8.0f);
            _tp2lsBtnSaveAll.Dock = DockStyle.Right;
            _tp2lsBtnSaveAll.Enabled = false;
            _tp2lsBtnSaveAll.Click += (s, e) => DownloadTp2LsResults(true);

            _tp2lsBtnSaveSelected = MakeBtn("선택 저장", ButtonVariant.Secondary, IconKind.None, 76, 24);
            _tp2lsBtnSaveSelected.Font = new Font("Malgun Gothic", 8.0f);
            _tp2lsBtnSaveSelected.Dock = DockStyle.Right;
            _tp2lsBtnSaveSelected.Enabled = false;
            _tp2lsBtnSaveSelected.Click += (s, e) => DownloadSingleTp2LsItem();

            pListHeader.Controls.Add(lblList);
            pListHeader.Controls.Add(_tp2lsBtnSaveSelected);
            pListHeader.Controls.Add(_tp2lsBtnSaveAll);

            _tp2lsResultList = MakeStyledListView();
            _tp2lsResultList.Columns.Add("파일명 (.ls)", 170);
            _tp2lsResultList.Columns.Add("크기 (TP → LS)", 135);
            _tp2lsResultList.Columns.Add("상태", 130);
            _tp2lsResultList.SelectedIndexChanged += (s, e) => OnTp2LsResultSelected();
            _tp2lsResultList.DoubleClick += (s, e) => DownloadSingleTp2LsItem();

            listCard.Controls.Add(_tp2lsResultList);
            listCard.Controls.Add(pListHeader);

            RoundedCard logCard = MakeCard();
            logCard.Dock = DockStyle.Fill;
            logCard.Padding = new Padding(10, 8, 10, 10);

            Label lblLog = MakeSectionLabel("변환 로그");
            lblLog.Dock = DockStyle.Top;
            lblLog.Height = 22;
            _tp2lsLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 8.8f)
            };
            logCard.Controls.Add(_tp2lsLog);
            logCard.Controls.Add(lblLog);

            leftSplit.Panel1.Controls.Add(listCard);
            leftSplit.Panel2.Controls.Add(logCard);

            RoundedCard prevCard = MakeCard();
            prevCard.IsCodeSurface = true;
            prevCard.Dock = DockStyle.Fill;
            prevCard.Padding = new Padding(2, 2, 2, 4);

            _tp2lsCodeBar = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(10, 4, 8, 4) };
            _tp2lsPreviewLabel = new Label
            {
                Text = "변환 결과 미리보기 (.ls)",
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = new Font("Malgun Gothic", 8.6f, FontStyle.Bold)
            };
            _tp2lsBtnCopyCode = MakeBtn("복사", ButtonVariant.GhostDark, IconKind.Copy, 68, 24);
            _tp2lsBtnCopyCode.Font = new Font("Malgun Gothic", 8.0f);
            _tp2lsBtnCopyCode.Dock = DockStyle.Right;
            _tp2lsBtnCopyCode.Click += (s, e) => CopyCodeToClipboard(_tp2lsPreview.Text, "LS 코드를 클립보드에 복사했습니다.");
            _tp2lsCodeBar.Controls.Add(_tp2lsPreviewLabel);
            _tp2lsCodeBar.Controls.Add(_tp2lsBtnCopyCode);

            _tp2lsPreview = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                WordWrap = false,
                Font = new Font("Consolas", 9.3f),
                ScrollBars = RichTextBoxScrollBars.Both
            };

            prevCard.Controls.Add(_tp2lsPreview);
            prevCard.Controls.Add(_tp2lsCodeBar);

            split.Panel1.Controls.Add(leftSplit);
            split.Panel2.Controls.Add(prevCard);

            Panel workspaceWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
            workspaceWrap.Controls.Add(split);

            page.Controls.Add(workspaceWrap);
            page.Controls.Add(kpiRow);
            page.Controls.Add(_tp2lsTopCard);
        }

        private void BuildLs2TpPage(Panel page)
        {
            _ls2tpTopCard = MakeCard();
            _ls2tpTopCard.Dock = DockStyle.Top;
            _ls2tpTopCard.Height = 178;

            TableLayoutPanel grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 4 };
            _cardInnerPanels.Add(grid);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 144));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

            Label lIn = MakeFieldLabel("입력 (.ls / 폴더)");
            _ls2tpInput = MakeInputBox();
            _ls2tpInput.TextChanged += (s, e) =>
            {
                if (_ls2tpMultiInputs != null && !_ls2tpInput.Text.Contains(";")) _ls2tpMultiInputs = null;
            };

            ModernButton bFile = MakeBtn("파일 선택", ButtonVariant.Secondary, IconKind.File, 96, 29);
            bFile.Dock = DockStyle.Fill;
            bFile.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog
                {
                    Filter = "FANUC LS 파일 (*.ls;*.LS)|*.ls;*.LS|모든 파일 (*.*)|*.*",
                    Title = "변환할 .ls 파일 선택 (단일/다중/ALL_PROGRAMS.LS 지원)",
                    Multiselect = true
                })
                {
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        _ls2tpMultiInputs = ofd.FileNames.Length > 1 ? ofd.FileNames : null;
                        _ls2tpInput.Text = ofd.FileNames.Length > 1 ? string.Join("; ", ofd.FileNames) : ofd.FileName;
                        if (string.IsNullOrWhiteSpace(_ls2tpOutput.Text)) _ls2tpOutput.Text = _defaultSaveDir;
                    }
                }
            };

            ModernButton bDir = MakeBtn("폴더 선택", ButtonVariant.Secondary, IconKind.Folder, 104, 29);
            bDir.Dock = DockStyle.Fill;
            bDir.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = ".ls 파일들이 있는 폴더를 선택하세요." })
                {
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        _ls2tpMultiInputs = null;
                        _ls2tpInput.Text = fbd.SelectedPath;
                        if (string.IsNullOrWhiteSpace(_ls2tpOutput.Text)) _ls2tpOutput.Text = _defaultSaveDir;
                    }
                }
            };

            grid.Controls.Add(lIn, 0, 0);
            grid.Controls.Add(_ls2tpInput, 1, 0);
            grid.Controls.Add(bFile, 2, 0);
            grid.Controls.Add(bDir, 3, 0);

            Label lOut = MakeFieldLabel("저장 위치 (폴더)");
            _ls2tpOutput = MakeInputBox();
            _ls2tpOutput.Text = _defaultSaveDir;

            ModernButton bSetOut = MakeBtn("위치 설정", ButtonVariant.Secondary, IconKind.Folder, 96, 29);
            bSetOut.Dock = DockStyle.Fill;
            bSetOut.Click += (s, e) => ChooseSaveDirectory(_ls2tpOutput, "변환된 .tp 파일을 저장할 기본 폴더를 선택하세요.");

            ModernButton bDlDir = MakeBtn("다운로드", ButtonVariant.Secondary, IconKind.Download, 104, 29);
            bDlDir.Dock = DockStyle.Fill;
            bDlDir.Click += (s, e) =>
            {
                string dl = GetSystemDownloadsDir();
                _ls2tpOutput.Text = dl;
                _tp2lsOutput.Text = dl;
                SaveDefaultSaveDir(dl);
                _statusLabel.Text = "저장 위치를 다운로드 폴더로 설정했습니다: " + dl;
            };

            grid.Controls.Add(lOut, 0, 1);
            grid.Controls.Add(_ls2tpOutput, 1, 1);
            grid.Controls.Add(bSetOut, 2, 1);
            grid.Controls.Add(bDlDir, 3, 1);

            FlowLayoutPanel optsFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(0, 3, 0, 0),
                Margin = new Padding(0)
            };
            _cardInnerPanels.Add(optsFlow);

            _ls2tpSkipNonProg = MakeCheckBox("로그성 .ls 제외", true);
            _ls2tpLongName = MakeCheckBox("장문 헤더(38B)", false);
            _ls2tpUncompressed = MakeCheckBox("비압축 RAW", false);
            _ls2tpStrictMode = MakeCheckBox("엄격 모드", false);
            _ls2tpAutoSave = MakeCheckBox("변환 시 자동 저장", true);

            optsFlow.Controls.AddRange(new Control[]
            {
                _ls2tpSkipNonProg, _ls2tpLongName, _ls2tpUncompressed, _ls2tpStrictMode, _ls2tpAutoSave
            });

            ModernButton bSameSrc = MakeBtn("원본 폴더", ButtonVariant.Secondary, IconKind.None, 104, 29);
            bSameSrc.Dock = DockStyle.Fill;
            bSameSrc.Click += (s, e) =>
            {
                string srcDir = ResolveSourceFolder(_ls2tpInput.Text, _ls2tpMultiInputs);
                if (!string.IsNullOrEmpty(srcDir))
                {
                    _ls2tpOutput.Text = srcDir;
                    _statusLabel.Text = "저장 위치를 입력 원본 폴더로 설정했습니다: " + srcDir;
                }
                else
                {
                    MessageBox.Show("먼저 입력 .ls 파일 또는 폴더를 선택하세요.", "안내", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            grid.Controls.Add(optsFlow, 0, 2);
            grid.SetColumnSpan(optsFlow, 3);
            grid.Controls.Add(bSameSrc, 3, 2);

            TableLayoutPanel actionBar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 4, 0, 0)
            };
            _cardInnerPanels.Add(actionBar);
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 168));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 152));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            actionBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            ModernButton btnRun = MakeBtn("LS → TP 변환", ButtonVariant.Primary, IconKind.Play, 162, 34);
            btnRun.Dock = DockStyle.Fill;
            btnRun.Margin = new Padding(0, 1, 8, 1);
            btnRun.Click += (s, e) => RunLs2Tp();

            _ls2tpProgress = MakeProgress();
            _ls2tpProgress.Dock = DockStyle.Fill;
            _ls2tpProgress.Margin = new Padding(4, 10, 10, 10);

            _ls2tpBtnDownload = MakeBtn("TP 다운로드", ButtonVariant.Success, IconKind.Download, 146, 34);
            _ls2tpBtnDownload.Dock = DockStyle.Fill;
            _ls2tpBtnDownload.Margin = new Padding(0, 1, 6, 1);
            _ls2tpBtnDownload.Enabled = false;
            _ls2tpBtnDownload.Click += (s, e) => DownloadLs2TpResults(false);

            _ls2tpBtnOpenFolder = MakeBtn("폴더 열기", ButtonVariant.Secondary, IconKind.Folder, 106, 34);
            _ls2tpBtnOpenFolder.Dock = DockStyle.Fill;
            _ls2tpBtnOpenFolder.Margin = new Padding(0, 1, 0, 1);
            _ls2tpBtnOpenFolder.Enabled = false;
            _ls2tpBtnOpenFolder.Click += (s, e) => OpenInExplorer(_ls2tpLastSavedPath ?? _ls2tpOutput.Text);

            actionBar.Controls.Add(btnRun, 0, 0);
            actionBar.Controls.Add(_ls2tpProgress, 1, 0);
            actionBar.Controls.Add(_ls2tpBtnDownload, 2, 0);
            actionBar.Controls.Add(_ls2tpBtnOpenFolder, 3, 0);

            grid.Controls.Add(actionBar, 0, 3);
            grid.SetColumnSpan(actionBar, 4);
            _ls2tpTopCard.Controls.Add(grid);

            TableLayoutPanel kpiRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 56,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(0, 8, 0, 2)
            };
            for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            kpiRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _lsKpiProgs = MakeKpi("생성된 TP 프로그램", "0 개", Color.FromArgb(245, 158, 11));
            _lsKpiProgs.Dock = DockStyle.Fill;
            _lsKpiSize = MakeKpi("크기 변화 (LS → TP)", "—", Color.FromArgb(56, 189, 248));
            _lsKpiSize.Dock = DockStyle.Fill;
            _lsKpiRatio = MakeKpi("평균 LZSS 압축률", "—", Color.FromArgb(34, 197, 94));
            _lsKpiRatio.Dock = DockStyle.Fill;
            _lsKpiWarnings = MakeKpi("경고 / 건너뜀", "0 / 0", Color.FromArgb(148, 163, 184));
            _lsKpiWarnings.Dock = DockStyle.Fill;
            _lsKpiWarnings.Margin = new Padding(0);

            kpiRow.Controls.Add(_lsKpiProgs, 0, 0);
            kpiRow.Controls.Add(_lsKpiSize, 1, 0);
            kpiRow.Controls.Add(_lsKpiRatio, 2, 0);
            kpiRow.Controls.Add(_lsKpiWarnings, 3, 0);

            SplitContainer split = new SplitContainer
            {
                Size = new Size(1060, 420),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 8
            };
            split.Panel1MinSize = 360;
            split.Panel2MinSize = 300;
            split.SplitterDistance = 560;
            _splits.Add(split);

            RoundedCard listCard = MakeCard();
            listCard.Dock = DockStyle.Fill;
            listCard.Padding = new Padding(10, 8, 10, 10);

            Panel pListHeader = new Panel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(0, 0, 0, 4) };
            _cardInnerPanels.Add(pListHeader);
            Label lblList = MakeSectionLabel("변환된 .tp 파일 목록 (멀티 /PROG 자동 분리 지원)");

            _ls2tpBtnSaveAll = MakeBtn("전체 저장", ButtonVariant.Secondary, IconKind.None, 76, 24);
            _ls2tpBtnSaveAll.Font = new Font("Malgun Gothic", 8.0f);
            _ls2tpBtnSaveAll.Dock = DockStyle.Right;
            _ls2tpBtnSaveAll.Enabled = false;
            _ls2tpBtnSaveAll.Click += (s, e) => DownloadLs2TpResults(true);

            _ls2tpBtnSaveSelected = MakeBtn("선택 저장", ButtonVariant.Secondary, IconKind.None, 76, 24);
            _ls2tpBtnSaveSelected.Font = new Font("Malgun Gothic", 8.0f);
            _ls2tpBtnSaveSelected.Dock = DockStyle.Right;
            _ls2tpBtnSaveSelected.Enabled = false;
            _ls2tpBtnSaveSelected.Click += (s, e) => DownloadSingleLs2TpItem();

            _ls2tpBtnInspectSelected = MakeBtn("분석 보기", ButtonVariant.Secondary, IconKind.Inspect, 82, 24);
            _ls2tpBtnInspectSelected.Font = new Font("Malgun Gothic", 8.0f);
            _ls2tpBtnInspectSelected.Dock = DockStyle.Right;
            _ls2tpBtnInspectSelected.Enabled = false;
            _ls2tpBtnInspectSelected.Click += (s, e) => InspectSelectedLs2TpItem();

            pListHeader.Controls.Add(lblList);
            pListHeader.Controls.Add(_ls2tpBtnInspectSelected);
            pListHeader.Controls.Add(_ls2tpBtnSaveSelected);
            pListHeader.Controls.Add(_ls2tpBtnSaveAll);

            _ls2tpResultList = MakeStyledListView();
            _ls2tpResultList.Columns.Add("파일명 (.tp)", 155);
            _ls2tpResultList.Columns.Add("원본 소스", 120);
            _ls2tpResultList.Columns.Add("크기 (LS → TP)", 115);
            _ls2tpResultList.Columns.Add("압축률", 56);
            _ls2tpResultList.Columns.Add("상태", 92);
            _ls2tpResultList.SelectedIndexChanged += (s, e) => UpdateLs2TpSelectionButtons();
            _ls2tpResultList.DoubleClick += (s, e) => InspectSelectedLs2TpItem();

            listCard.Controls.Add(_ls2tpResultList);
            listCard.Controls.Add(pListHeader);

            RoundedCard logCard = MakeCard();
            logCard.IsCodeSurface = true;
            logCard.Dock = DockStyle.Fill;
            logCard.Padding = new Padding(2, 2, 2, 4);

            _ls2tpLogBar = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(10, 4, 8, 4) };
            Label lblLog = new Label
            {
                Text = "컴파일 콘솔 (R-30iB Plus 호환 패치 · LZSS 압축 상세 로그)",
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = new Font("Malgun Gothic", 8.5f, FontStyle.Bold)
            };
            _ls2tpLogBar.Controls.Add(lblLog);

            _ls2tpLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9.0f)
            };

            logCard.Controls.Add(_ls2tpLog);
            logCard.Controls.Add(_ls2tpLogBar);

            split.Panel1.Controls.Add(listCard);
            split.Panel2.Controls.Add(logCard);

            Panel workspaceWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
            workspaceWrap.Controls.Add(split);

            page.Controls.Add(workspaceWrap);
            page.Controls.Add(kpiRow);
            page.Controls.Add(_ls2tpTopCard);
        }

        private void BuildInspectorPage(Panel page)
        {
            _inspTopCard = MakeCard();
            _inspTopCard.Dock = DockStyle.Top;
            _inspTopCard.Height = 64;

            TableLayoutPanel grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 8, RowCount = 1 };
            _cardInnerPanels.Add(grid);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 114));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 144));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 98));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 94));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            Label lbl = MakeFieldLabel("분석 파일 (.tp/.ls)");
            _inspPath = MakeInputBox();

            _inspProgCombo = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Malgun Gothic", 8.5f),
                Margin = new Padding(0, 5, 6, 4),
                Enabled = false
            };
            _inspProgCombo.SelectedIndexChanged += (s, e) => OnInspectorProgramSelected();

            ModernButton btnOpen = MakeBtn("파일 열기", ButtonVariant.Secondary, IconKind.File, 88, 30);
            btnOpen.Dock = DockStyle.Fill;
            btnOpen.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog { Filter = "FANUC 파일 (*.tp;*.ls)|*.tp;*.ls|모든 파일 (*.*)|*.*" })
                {
                    if (ofd.ShowDialog() == DialogResult.OK) InspectFile(ofd.FileName);
                }
            };

            _inspUseComments = MakeCheckBox("주석 복원", true);
            _inspUseComments.Dock = DockStyle.Fill;
            _inspUseComments.Margin = new Padding(8, 2, 2, 2);
            _inspUseComments.CheckedChanged += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_inspCurrentFile) && File.Exists(_inspCurrentFile))
                    InspectFile(_inspCurrentFile);
            };

            _inspSaveLs = MakeBtn("LS 저장", ButtonVariant.Success, IconKind.Download, 100, 30);
            _inspSaveLs.Dock = DockStyle.Fill;
            _inspSaveLs.Enabled = false;
            _inspSaveLs.Click += (s, e) => SaveInspectorAsLs();

            _inspSaveTp = MakeBtn("TP 저장", ButtonVariant.Success, IconKind.Download, 100, 30);
            _inspSaveTp.Dock = DockStyle.Fill;
            _inspSaveTp.Enabled = false;
            _inspSaveTp.Click += (s, e) => SaveInspectorAsTp();

            _inspOpenFolder = MakeBtn("폴더 열기", ButtonVariant.Secondary, IconKind.Folder, 90, 30);
            _inspOpenFolder.Dock = DockStyle.Fill;
            _inspOpenFolder.Enabled = false;
            _inspOpenFolder.Click += (s, e) => OpenInExplorer(_inspLastSavedPath ?? _inspCurrentFile ?? _defaultSaveDir);

            grid.Controls.Add(lbl, 0, 0);
            grid.Controls.Add(_inspPath, 1, 0);
            grid.Controls.Add(_inspProgCombo, 2, 0);
            grid.Controls.Add(btnOpen, 3, 0);
            grid.Controls.Add(_inspUseComments, 4, 0);
            grid.Controls.Add(_inspSaveLs, 5, 0);
            grid.Controls.Add(_inspSaveTp, 6, 0);
            grid.Controls.Add(_inspOpenFolder, 7, 0);
            _inspTopCard.Controls.Add(grid);

            SplitContainer split = new SplitContainer
            {
                Size = new Size(1060, 500),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 8
            };
            split.Panel1MinSize = 260;
            split.Panel2MinSize = 360;
            split.SplitterDistance = 320;
            _splits.Add(split);

            RoundedCard metaCard = MakeCard();
            metaCard.Dock = DockStyle.Fill;
            metaCard.Padding = new Padding(10, 8, 10, 10);

            Label lMeta = MakeSectionLabel("바이너리 헤더 & 속성 분석");
            lMeta.UseMnemonic = false;
            lMeta.Dock = DockStyle.Top;
            lMeta.Height = 26;

            _inspMeta = MakeStyledListView();
            _inspMeta.Columns.Add("항목", 118);
            _inspMeta.Columns.Add("값", 180);

            metaCard.Controls.Add(_inspMeta);
            metaCard.Controls.Add(lMeta);

            RoundedCard codeCard = MakeCard();
            codeCard.IsCodeSurface = true;
            codeCard.Dock = DockStyle.Fill;
            codeCard.Padding = new Padding(2, 2, 2, 4);

            _inspCodeBar = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(10, 4, 8, 4) };
            _inspCodeLabel = new Label
            {
                Text = "프로그램 코드 (.ls)",
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = new Font("Malgun Gothic", 8.6f, FontStyle.Bold)
            };
            _inspBtnCopyCode = MakeBtn("복사", ButtonVariant.GhostDark, IconKind.Copy, 68, 24);
            _inspBtnCopyCode.Font = new Font("Malgun Gothic", 8.0f);
            _inspBtnCopyCode.Dock = DockStyle.Right;
            _inspBtnCopyCode.Click += (s, e) => CopyCodeToClipboard(_inspCode.Text, "프로그램 코드를 클립보드에 복사했습니다.");
            _inspCodeBar.Controls.Add(_inspCodeLabel);
            _inspCodeBar.Controls.Add(_inspBtnCopyCode);

            _inspCode = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                WordWrap = false,
                Font = new Font("Consolas", 9.3f),
                ScrollBars = RichTextBoxScrollBars.Both
            };
            codeCard.Controls.Add(_inspCode);
            codeCard.Controls.Add(_inspCodeBar);

            split.Panel1.Controls.Add(metaCard);
            split.Panel2.Controls.Add(codeCard);

            Panel workspaceWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 0) };
            workspaceWrap.Controls.Add(split);

            page.Controls.Add(workspaceWrap);
            page.Controls.Add(_inspTopCard);
        }

        private void ApplyTheme(ThemePalette theme)
        {
            BackColor = theme.CanvasBg;
            ForeColor = theme.TextPrimary;
            _pageHost.BackColor = theme.CanvasBg;
            foreach (Panel p in _pages) p.BackColor = theme.CanvasBg;

            _statusBar.BackColor = theme.StatusBarBg;
            _statusLabel.ForeColor = theme.TextSecondary;
            _statusDot.BackColor = theme.StatusBarBg;

            _btnThemeToggle.Text = theme.IsDark ? "라이트 모드" : "다크 모드";
            _btnThemeToggle.Icon = theme.IsDark ? IconKind.Sun : IconKind.Moon;

            _navBar.ApplyTheme(theme);
            foreach (RoundedCard c in _cards) c.ApplyTheme(theme);
            foreach (Panel p in _cardInnerPanels) p.BackColor = theme.CardBg;
            foreach (ModernButton b in _buttons) b.ApplyTheme(theme);
            foreach (ModernProgressBar pb in _progressBars) pb.ApplyTheme(theme);
            foreach (KpiTile k in _kpiTiles) k.ApplyTheme(theme);
            foreach (SplitContainer sp in _splits) sp.BackColor = theme.CanvasBg;

            foreach (TextBox tb in _inputs)
            {
                tb.BackColor = theme.InputBg;
                tb.ForeColor = theme.TextPrimary;
            }
            foreach (CheckBox cb in _checkBoxes)
            {
                cb.BackColor = theme.CardBg;
                cb.ForeColor = theme.TextPrimary;
            }
            foreach (Label l in _fieldLabels) l.ForeColor = theme.TextPrimary;
            foreach (Label l in _sectionLabels) l.ForeColor = theme.TextMuted;

            foreach (ListView lv in _listViews)
            {
                lv.BackColor = theme.ListBg;
                lv.ForeColor = theme.TextPrimary;
                FitLastColumn(lv);
                lv.Invalidate();
            }

            _tp2lsLog.BackColor = theme.ListBg;
            _tp2lsLog.ForeColor = theme.TextSecondary;

            _tp2lsCodeBar.BackColor = theme.CodeBarBg;
            _tp2lsPreview.BackColor = theme.CodeBg;
            _tp2lsPreview.ForeColor = theme.CodeFg;

            _ls2tpLogBar.BackColor = theme.CodeBarBg;
            _ls2tpLog.BackColor = theme.CodeBg;
            _ls2tpLog.ForeColor = Color.FromArgb(134, 239, 172);

            _inspCodeBar.BackColor = theme.CodeBarBg;
            _inspCode.BackColor = theme.CodeBg;
            _inspCode.ForeColor = theme.CodeFg;

            _inspProgCombo.BackColor = theme.InputBg;
            _inspProgCombo.ForeColor = theme.TextPrimary;

            _header.Invalidate();
            _statusBar.Invalidate();
            _statusDot.Invalidate();
        }

        private void SetupTooltips()
        {
            _toolTip = new ToolTip { AutoPopDelay = 12000, InitialDelay = 300, ReshowDelay = 200, ShowAlways = true };
            _toolTip.SetToolTip(_tp2lsAutoComments, "입력 폴더(또는 지정 주석 폴더)의 numreg.vr, posreg.vr, sysvars.sv, summary.dg에서 레지스터/I/O 주석을 자동 복원합니다.");
            _toolTip.SetToolTip(_tp2lsAutoSave, "체크 시 변환 즉시 저장 위치에 .ls 파일을 저장합니다. 해제 시 메모리 변환 후 다운로드 버튼으로 저장합니다.");
            _toolTip.SetToolTip(_ls2tpSkipNonProg, "폴더 일괄 변환 시 /PROG 헤더가 없는 로그·설정성 .ls 파일을 자동 제외합니다.");
            _toolTip.SetToolTip(_ls2tpLongName, "프로그램명 헤더를 38바이트 장문 형식(0x03)으로 강제합니다. (해제 시 자동 선택)");
            _toolTip.SetToolTip(_ls2tpUncompressed, "LZSS 압축 없이 비압축 RAW 바이너리로 출력합니다. (실제 로봇 투입 시 해제 권장)");
            _toolTip.SetToolTip(_ls2tpStrictMode, "체크 시 미지원 벤더 옵션 구문이 있으면 오류를 발생시킵니다. 해제 시 주석으로 안전 보존합니다.");
            _toolTip.SetToolTip(_ls2tpAutoSave, "체크 시 변환 즉시 저장 위치에 .tp 파일을 저장합니다. ALL_PROGRAMS.LS는 프로그램별 .tp로 자동 분리됩니다.");
            _toolTip.SetToolTip(_btnThemeToggle, "라이트 정밀 테마 / 다크 스튜디오 테마 전환 (Ctrl+D)");
        }

        private void CopyCodeToClipboard(string text, string doneMessage)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                Clipboard.SetText(text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
                _statusLabel.Text = doneMessage;
            }
            catch (Exception ex)
            {
                MessageBox.Show("클립보드 복사 실패: " + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ChooseSaveDirectory(TextBox targetBox, string description)
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = description, ShowNewFolderButton = true })
            {
                string current = targetBox.Text.Trim();
                if (!string.IsNullOrEmpty(current) && Directory.Exists(current)) fbd.SelectedPath = current;
                else if (Directory.Exists(_defaultSaveDir)) fbd.SelectedPath = _defaultSaveDir;

                if (fbd.ShowDialog() == DialogResult.OK)
                {
                    targetBox.Text = fbd.SelectedPath;
                    _tp2lsOutput.Text = fbd.SelectedPath;
                    _ls2tpOutput.Text = fbd.SelectedPath;
                    SaveDefaultSaveDir(fbd.SelectedPath);
                    _statusLabel.Text = "기본 저장 위치가 설정되었습니다: " + fbd.SelectedPath;
                }
            }
        }

        private static string ResolveSourceFolder(string inputText, string[] multiInputs)
        {
            if (multiInputs != null && multiInputs.Length > 0 && File.Exists(multiInputs[0]))
                return Path.GetDirectoryName(multiInputs[0]);
            string input = (inputText ?? "").Trim();
            if (input.Contains(";"))
            {
                string first = input.Split(';').Select(x => x.Trim()).FirstOrDefault(File.Exists);
                if (!string.IsNullOrEmpty(first)) return Path.GetDirectoryName(first);
            }
            if (Directory.Exists(input)) return input;
            if (File.Exists(input)) return Path.GetDirectoryName(input);
            return null;
        }

        private string ResolveSaveDirectory(string outputText, string fallbackDir)
        {
            string o = (outputText ?? "").Trim();
            if (string.IsNullOrEmpty(o))
                return !string.IsNullOrEmpty(_defaultSaveDir) ? _defaultSaveDir : fallbackDir;
            if (Directory.Exists(o)) return o;
            string ext = Path.GetExtension(o).ToLowerInvariant();
            if (ext == ".ls" || ext == ".tp")
            {
                string parent = Path.GetDirectoryName(Path.GetFullPath(o));
                return string.IsNullOrEmpty(parent) ? _defaultSaveDir : parent;
            }
            return o;
        }

        private string ResolveSingleOutputFilePath(string outputText, string sourceFile, string targetExt)
        {
            string o = (outputText ?? "").Trim();
            string defaultFileName = Path.GetFileNameWithoutExtension(sourceFile) + targetExt;
            if (string.IsNullOrEmpty(o))
            {
                string dir = !string.IsNullOrEmpty(_defaultSaveDir) ? _defaultSaveDir : Path.GetDirectoryName(sourceFile);
                return Path.Combine(dir, defaultFileName);
            }
            if (Directory.Exists(o)) return Path.Combine(o, defaultFileName);
            if (Path.GetExtension(o).Equals(targetExt, StringComparison.OrdinalIgnoreCase)) return Path.GetFullPath(o);
            return Path.Combine(o, defaultFileName);
        }

        private static void EnsureParentDirectory(string filePath)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes >= 1024 * 1024) return string.Format("{0:0.00} MB", bytes / (1024.0 * 1024.0));
            if (bytes >= 1024) return string.Format("{0:0.1} KB", bytes / 1024.0);
            return bytes + " B";
        }

        private void OpenInExplorer(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                string trimmed = path.Trim();
                if (File.Exists(trimmed)) { Process.Start("explorer.exe", "/select,\"" + trimmed + "\""); return; }
                if (Directory.Exists(trimmed)) { Process.Start("explorer.exe", "\"" + trimmed + "\""); return; }
                string parent = Path.GetDirectoryName(trimmed);
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) { Process.Start("explorer.exe", "\"" + parent + "\""); return; }
                MessageBox.Show("열 수 있는 폴더나 파일이 아직 존재하지 않습니다:\r\n" + trimmed, "안내", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("폴더 열기 실패:\r\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SetDragHighlight(bool active)
        {
            _tp2lsTopCard.DragHighlight = active;
            _ls2tpTopCard.DragHighlight = active;
            _inspTopCard.DragHighlight = active;
        }

        private void OnFormDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                SetDragHighlight(true);
            }
        }

        private void OnFormDragLeave(object sender, EventArgs e)
        {
            SetDragHighlight(false);
        }

        private void OnFormDragDrop(object sender, DragEventArgs e)
        {
            SetDragHighlight(false);
            string[] items = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (items == null || items.Length == 0) return;

            if (items.Length > 1)
            {
                List<string> tps = new List<string>();
                List<string> lss = new List<string>();
                foreach (string item in items)
                {
                    if (!File.Exists(item)) continue;
                    string ext = Path.GetExtension(item).ToLowerInvariant();
                    if (ext == ".tp") tps.Add(item);
                    else if (ext == ".ls") lss.Add(item);
                }
                if (tps.Count > 0 && lss.Count == 0)
                {
                    ShowPage(0);
                    _tp2lsMultiInputs = tps.ToArray();
                    _tp2lsInput.Text = string.Join("; ", _tp2lsMultiInputs);
                    _statusLabel.Text = string.Format("TP 파일 {0}개 로드됨", tps.Count);
                    return;
                }
                if (lss.Count > 0 && tps.Count == 0)
                {
                    ShowPage(1);
                    _ls2tpMultiInputs = lss.ToArray();
                    _ls2tpInput.Text = string.Join("; ", _ls2tpMultiInputs);
                    _statusLabel.Text = string.Format("LS 파일 {0}개 로드됨", lss.Count);
                    return;
                }
            }

            string p = items[0];
            if (Directory.Exists(p))
            {
                if (_navBar.SelectedIndex == 1) { _ls2tpMultiInputs = null; _ls2tpInput.Text = p; }
                else { ShowPage(0); _tp2lsMultiInputs = null; _tp2lsInput.Text = p; }
                _statusLabel.Text = "폴더 로드됨: " + p;
            }
            else if (File.Exists(p))
            {
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (_navBar.SelectedIndex == 2) InspectFile(p);
                else if (ext == ".tp") { ShowPage(0); _tp2lsMultiInputs = null; _tp2lsInput.Text = p; }
                else if (ext == ".ls") { ShowPage(1); _ls2tpMultiInputs = null; _ls2tpInput.Text = p; }
                else { ShowPage(2); InspectFile(p); }
                _statusLabel.Text = "파일 로드됨: " + p;
            }
        }

        private string[] CollectInputFiles(string inputText, string[] multiInputs, string searchPattern, out bool isBatch)
        {
            if (multiInputs != null && multiInputs.Length > 0)
            {
                List<string> valid = multiInputs.Where(File.Exists).ToList();
                isBatch = valid.Count > 1;
                return valid.ToArray();
            }
            string input = (inputText ?? "").Trim();
            if (input.Contains(";"))
            {
                List<string> valid = input.Split(';').Select(x => x.Trim()).Where(File.Exists).ToList();
                isBatch = valid.Count > 1;
                return valid.ToArray();
            }
            if (Directory.Exists(input))
            {
                string[] files = Directory.GetFiles(input, searchPattern);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                isBatch = true;
                return files;
            }
            if (File.Exists(input))
            {
                isBatch = false;
                return new[] { input };
            }
            isBatch = false;
            return new string[0];
        }

        private void RunTp2Ls()
        {
            bool isBatch;
            string[] files = CollectInputFiles(_tp2lsInput.Text, _tp2lsMultiInputs, "*.tp", out isBatch);
            if (files.Length == 0)
            {
                MessageBox.Show("유효한 입력 .tp 파일 또는 폴더를 선택하세요.", "입력 오류", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _tp2lsLog.Clear();
            _tp2lsPreview.Clear();
            _tp2lsPreviewLabel.Text = "변환 결과 미리보기 (.ls)";
            _tp2lsResultList.Items.Clear();
            _tp2lsResults.Clear();
            _tp2lsLastSavedPath = null;
            _tp2lsBtnDownload.Enabled = false;
            _tp2lsBtnMerge.Enabled = false;
            _tp2lsBtnOpenFolder.Enabled = false;
            _tp2lsBtnSaveSelected.Enabled = false;
            _tp2lsBtnSaveAll.Enabled = false;

            string outputText = _tp2lsOutput.Text.Trim();
            string outDir = ResolveSaveDirectory(outputText, Path.GetDirectoryName(files[0]));
            if (!string.IsNullOrEmpty(outDir) && Directory.Exists(outDir)) SaveDefaultSaveDir(outDir);

            string cmtDir = null;
            if (_tp2lsAutoComments.Checked)
            {
                cmtDir = !string.IsNullOrWhiteSpace(_tp2lsCommentsDir.Text)
                    ? _tp2lsCommentsDir.Text.Trim()
                    : ResolveSourceFolder(_tp2lsInput.Text, _tp2lsMultiInputs);
            }
            CommentTable comments = cmtDir != null ? CommentTable.LoadFromDirectory(cmtDir) : null;
            int cmtCount = comments != null ? comments.TotalCount : 0;
            if (cmtCount > 0)
                _tp2lsLog.AppendText(string.Format("[주석 로드] {0}개 항목 ({1})\r\n", cmtCount, cmtDir));

            _tp2lsProgress.Minimum = 0;
            _tp2lsProgress.Maximum = Math.Max(1, files.Length);
            _tp2lsProgress.Value = 0;
            _tp2lsProgress.UseSuccessColor = false;

            bool autoSave = _tp2lsAutoSave.Checked;
            if (autoSave && isBatch) Directory.CreateDirectory(outDir);

            int ok = 0, fail = 0, totalWarn = 0;
            long totalIn = 0, totalOut = 0;

            foreach (string f in files)
            {
                string name = Path.GetFileName(f);
                string outFileName = Path.GetFileNameWithoutExtension(f) + ".ls";
                try
                {
                    byte[] tpBytes = File.ReadAllBytes(f);
                    List<string> warns;
                    string ls = TpCompatEngine.DecompileTpToLs(tpBytes, comments, out warns);
                    int lsByteLen = Encoding.UTF8.GetByteCount(ls);

                    ConvertedItem item = new ConvertedItem
                    {
                        SourcePath = f,
                        SourceDisplay = name,
                        OutputFileName = outFileName,
                        SourceSize = tpBytes.Length,
                        OutputSize = lsByteLen,
                        LsContent = ls,
                        TpBytes = tpBytes,
                        Warnings = warns ?? new List<string>()
                    };

                    if (autoSave)
                    {
                        string dst = isBatch ? Path.Combine(outDir, outFileName) : ResolveSingleOutputFilePath(outputText, f, ".ls");
                        EnsureParentDirectory(dst);
                        File.WriteAllText(dst, ls, new UTF8Encoding(false));
                        item.SavedPath = dst;
                        _tp2lsLastSavedPath = isBatch ? outDir : dst;
                    }

                    _tp2lsResults.Add(item);
                    totalIn += item.SourceSize;
                    totalOut += item.OutputSize;
                    totalWarn += item.Warnings.Count;

                    ListViewItem lvi = new ListViewItem(item.OutputFileName);
                    lvi.SubItems.Add(string.Format("{0} → {1}", FormatBytes(item.SourceSize), FormatBytes(item.OutputSize)));
                    lvi.SubItems.Add(item.SavedPath != null ? "저장됨" : "다운로드 대기");
                    lvi.Tag = item;
                    _tp2lsResultList.Items.Add(lvi);

                    ok++;
                    string wTag = item.Warnings.Count > 0 ? string.Format(" [경고 {0}]", item.Warnings.Count) : "";
                    string destInfo = item.SavedPath != null ? (" -> " + item.SavedPath) : " (다운로드 대기)";
                    _tp2lsLog.AppendText(string.Format("[OK]   {0,-24} ({1,6} B -> {2,7} B){3}{4}\r\n",
                        name, tpBytes.Length, lsByteLen, wTag, destInfo));
                    foreach (string w in item.Warnings) _tp2lsLog.AppendText("       ! " + w + "\r\n");
                }
                catch (Exception ex)
                {
                    fail++;
                    _tp2lsLog.AppendText(string.Format("[FAIL] {0}: {1}\r\n", name, ex.Message));
                }

                _tp2lsProgress.Value = Math.Min(_tp2lsProgress.Maximum, _tp2lsProgress.Value + 1);
                Application.DoEvents();
            }

            _tp2lsProgress.UseSuccessColor = (fail == 0 && ok > 0);
            _tpKpiFiles.ValueText = ok + " 건" + (fail > 0 ? (" / 실패 " + fail) : "");
            _tpKpiSize.ValueText = ok > 0 ? (FormatBytes(totalIn) + " → " + FormatBytes(totalOut)) : "—";
            _tpKpiComments.ValueText = cmtCount + " 항목";
            _tpKpiWarnings.ValueText = totalWarn + " 건";
            _tpKpiWarnings.AccentColor = totalWarn > 0 ? Color.FromArgb(245, 158, 11) : Color.FromArgb(34, 197, 94);

            if (_tp2lsResults.Count > 0)
            {
                _tp2lsResultList.Items[0].Selected = true;
                _tp2lsBtnDownload.Enabled = true;
                _tp2lsBtnMerge.Enabled = true;
                _tp2lsBtnSaveSelected.Enabled = true;
                _tp2lsBtnSaveAll.Enabled = true;
                _tp2lsBtnOpenFolder.Enabled = !string.IsNullOrEmpty(_tp2lsLastSavedPath);
            }

            string summary = autoSave
                ? string.Format("완료: {0}/{1}개 변환 및 저장 성공 ({2}건 실패) -> {3}", ok, files.Length, fail, _tp2lsLastSavedPath ?? outDir)
                : string.Format("완료: {0}/{1}개 변환 성공 ({2}건 실패) — [LS 다운로드] 버튼으로 저장하세요.", ok, files.Length, fail);
            _tp2lsLog.AppendText("\r\n" + summary + "\r\n");
            _statusLabel.Text = summary;
            FitLastColumn(_tp2lsResultList);
        }

        private void OnTp2LsResultSelected()
        {
            if (_tp2lsResultList.SelectedItems.Count == 0)
            {
                _tp2lsBtnSaveSelected.Enabled = false;
                return;
            }
            ConvertedItem item = _tp2lsResultList.SelectedItems[0].Tag as ConvertedItem;
            if (item == null) return;

            _tp2lsBtnSaveSelected.Enabled = true;
            _tp2lsPreviewLabel.Text = "미리보기 — " + item.OutputFileName + (item.SavedPath != null ? "  [" + item.SavedPath + "]" : "  [미저장]");
            LsSyntaxHighlighter.ApplyHighlight(_tp2lsPreview, item.LsContent ?? "", _theme);
        }

        private void DownloadSingleTp2LsItem()
        {
            ConvertedItem item = GetSelectedItem(_tp2lsResultList, _tp2lsResults);
            if (item == null) return;

            string initDir = ResolveSaveDirectory(_tp2lsOutput.Text, _defaultSaveDir);
            using (SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "변환된 .ls 파일 저장 (다운로드)",
                Filter = "FANUC LS 파일 (*.ls)|*.ls|모든 파일 (*.*)|*.*",
                FileName = item.OutputFileName,
                InitialDirectory = Directory.Exists(initDir) ? initDir : _defaultSaveDir
            })
            {
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        EnsureParentDirectory(sfd.FileName);
                        File.WriteAllText(sfd.FileName, item.LsContent ?? "", new UTF8Encoding(false));
                        item.SavedPath = sfd.FileName;
                        _tp2lsLastSavedPath = sfd.FileName;
                        string savedDir = Path.GetDirectoryName(sfd.FileName);
                        if (!string.IsNullOrEmpty(savedDir)) { _tp2lsOutput.Text = savedDir; SaveDefaultSaveDir(savedDir); }
                        RefreshListItemStatus(_tp2lsResultList, item, "저장됨");
                        OnTp2LsResultSelected();
                        _tp2lsBtnOpenFolder.Enabled = true;
                        _statusLabel.Text = string.Format("LS 파일 저장 완료: {0} ({1})", sfd.FileName, FormatBytes(item.OutputSize));
                        _tp2lsLog.AppendText("[SAVED] " + sfd.FileName + "\r\n");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("LS 파일 저장 실패:\r\n" + ex.Message, "저장 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void DownloadTp2LsResults(bool forceFolderBatch)
        {
            if (_tp2lsResults.Count == 0) return;
            if (!forceFolderBatch && _tp2lsResults.Count == 1) { DownloadSingleTp2LsItem(); return; }

            string initDir = ResolveSaveDirectory(_tp2lsOutput.Text, _defaultSaveDir);
            using (FolderBrowserDialog fbd = new FolderBrowserDialog
            {
                Description = string.Format("변환된 .ls 파일 {0}개를 저장할 폴더를 선택하세요.", _tp2lsResults.Count),
                ShowNewFolderButton = true,
                SelectedPath = Directory.Exists(initDir) ? initDir : _defaultSaveDir
            })
            {
                if (fbd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        string dir = fbd.SelectedPath;
                        Directory.CreateDirectory(dir);
                        int saved = 0;
                        foreach (ConvertedItem item in _tp2lsResults)
                        {
                            string dst = Path.Combine(dir, item.OutputFileName);
                            File.WriteAllText(dst, item.LsContent ?? "", new UTF8Encoding(false));
                            item.SavedPath = dst;
                            RefreshListItemStatus(_tp2lsResultList, item, "저장됨");
                            saved++;
                        }
                        _tp2lsLastSavedPath = dir;
                        _tp2lsOutput.Text = dir;
                        SaveDefaultSaveDir(dir);
                        _tp2lsBtnOpenFolder.Enabled = true;
                        OnTp2LsResultSelected();
                        string msg = string.Format("LS 파일 {0}개 저장 완료: {1}", saved, dir);
                        _statusLabel.Text = msg;
                        _tp2lsLog.AppendText("[SAVED ALL] " + msg + "\r\n");
                        MessageBox.Show(msg, "다운로드 완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("일괄 저장 실패:\r\n" + ex.Message, "저장 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void SaveMergedAllProgramsLs()
        {
            if (_tp2lsResults.Count == 0) return;
            string initDir = ResolveSaveDirectory(_tp2lsOutput.Text, _defaultSaveDir);
            using (SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "ALL_PROGRAMS.LS 묶음 파일로 병합 저장",
                Filter = "FANUC LS (*.LS)|*.LS|모든 파일 (*.*)|*.*",
                FileName = "ALL_PROGRAMS.LS",
                InitialDirectory = Directory.Exists(initDir) ? initDir : _defaultSaveDir
            })
            {
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        EnsureParentDirectory(sfd.FileName);
                        string merged = string.Join("\r\n", _tp2lsResults.Select(x => (x.LsContent ?? "").TrimEnd())) + "\r\n";
                        File.WriteAllText(sfd.FileName, merged, new UTF8Encoding(false));
                        _tp2lsLastSavedPath = sfd.FileName;
                        _tp2lsBtnOpenFolder.Enabled = true;
                        string msg = string.Format("{0}개 프로그램을 ALL_PROGRAMS.LS로 병합 저장했습니다: {1}", _tp2lsResults.Count, sfd.FileName);
                        _statusLabel.Text = msg;
                        _tp2lsLog.AppendText("[MERGED] " + msg + "\r\n");
                        MessageBox.Show(msg, "병합 완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("병합 저장 실패:\r\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void RunLs2Tp()
        {
            bool isBatch;
            string[] files = CollectInputFiles(_ls2tpInput.Text, _ls2tpMultiInputs, "*.ls", out isBatch);
            if (files.Length == 0)
            {
                MessageBox.Show("유효한 입력 .ls 파일 또는 폴더를 선택하세요.", "입력 오류", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _ls2tpLog.Clear();
            _ls2tpResultList.Items.Clear();
            _ls2tpResults.Clear();
            _ls2tpLastSavedPath = null;
            _ls2tpBtnDownload.Enabled = false;
            _ls2tpBtnOpenFolder.Enabled = false;
            _ls2tpBtnSaveSelected.Enabled = false;
            _ls2tpBtnSaveAll.Enabled = false;
            _ls2tpBtnInspectSelected.Enabled = false;

            string outputText = _ls2tpOutput.Text.Trim();
            string outDir = ResolveSaveDirectory(outputText, Path.GetDirectoryName(files[0]));
            if (!string.IsNullOrEmpty(outDir) && Directory.Exists(outDir)) SaveDefaultSaveDir(outDir);

            LsCompileOptions opts = new LsCompileOptions
            {
                LongName = _ls2tpLongName.Checked ? (bool?)true : null,
                Uncompressed = _ls2tpUncompressed.Checked,
                StrictMode = _ls2tpStrictMode.Checked
            };

            _ls2tpProgress.Minimum = 0;
            _ls2tpProgress.Maximum = Math.Max(1, files.Length);
            _ls2tpProgress.Value = 0;
            _ls2tpProgress.UseSuccessColor = false;

            bool autoSave = _ls2tpAutoSave.Checked;

            int ok = 0, skipped = 0, fail = 0, totalWarn = 0;
            long totalLs = 0, totalRaw = 0, totalTp = 0;

            foreach (string f in files)
            {
                string name = Path.GetFileName(f);
                string text;
                try { text = File.ReadAllText(f, Encoding.UTF8); }
                catch (Exception ex)
                {
                    fail++;
                    _ls2tpLog.AppendText(string.Format("[FAIL] {0}: {1}\r\n", name, ex.Message));
                    _ls2tpProgress.Value = Math.Min(_ls2tpProgress.Maximum, _ls2tpProgress.Value + 1);
                    continue;
                }

                List<MultiLsHelper.LsChunk> chunks = MultiLsHelper.SplitPrograms(text);
                if (chunks.Count == 0)
                {
                    if (_ls2tpSkipNonProg.Checked || isBatch)
                    {
                        skipped++;
                        _ls2tpLog.AppendText(string.Format("[SKIP] {0,-24} (유효한 /PROG 프로그램 없음)\r\n", name));
                    }
                    else
                    {
                        fail++;
                        _ls2tpLog.AppendText(string.Format("[FAIL] {0}: 유효한 /PROG 헤더를 찾을 수 없습니다.\r\n", name));
                    }
                    _ls2tpProgress.Value = Math.Min(_ls2tpProgress.Maximum, _ls2tpProgress.Value + 1);
                    continue;
                }

                bool isMultiChunk = chunks.Count > 1;
                if (isMultiChunk)
                {
                    _ls2tpLog.AppendText(string.Format("[SPLIT] {0} 내부에서 {1}개 /PROG 감지 -> 개별 .tp 컴파일 시작\r\n", name, chunks.Count));
                    if (autoSave) Directory.CreateDirectory(outDir);
                }
                else if (autoSave && isBatch)
                {
                    Directory.CreateDirectory(outDir);
                }

                foreach (MultiLsHelper.LsChunk ch in chunks)
                {
                    string outFileName = isMultiChunk
                        ? (ch.ProgramName + ".tp")
                        : (Path.GetFileNameWithoutExtension(f) + ".tp");
                    try
                    {
                        List<string> warns;
                        byte[] raw = TpCompatEngine.CompileLsToRaw(ch.Content, opts, out warns);
                        byte[] tp = opts.Uncompressed ? raw : Lzss.Compress(raw);

                        int srcBytes = Encoding.UTF8.GetByteCount(ch.Content);
                        ConvertedItem item = new ConvertedItem
                        {
                            SourcePath = f,
                            SourceDisplay = isMultiChunk ? (name + " [" + ch.ProgramName + "]") : name,
                            OutputFileName = outFileName,
                            SourceSize = srcBytes,
                            RawSize = raw.Length,
                            OutputSize = tp.Length,
                            LsContent = ch.Content,
                            TpBytes = tp,
                            Warnings = warns ?? new List<string>()
                        };

                        if (autoSave)
                        {
                            string dst = (isBatch || isMultiChunk)
                                ? Path.Combine(outDir, outFileName)
                                : ResolveSingleOutputFilePath(outputText, f, ".tp");
                            EnsureParentDirectory(dst);
                            File.WriteAllBytes(dst, tp);
                            item.SavedPath = dst;
                            _ls2tpLastSavedPath = (isBatch || isMultiChunk) ? outDir : dst;
                        }

                        _ls2tpResults.Add(item);
                        totalLs += srcBytes;
                        totalRaw += raw.Length;
                        totalTp += tp.Length;
                        totalWarn += item.Warnings.Count;

                        double ratio = raw.Length > 0 ? (100.0 * tp.Length / raw.Length) : 100.0;
                        ListViewItem lvi = new ListViewItem(item.OutputFileName);
                        lvi.SubItems.Add(item.SourceDisplay);
                        lvi.SubItems.Add(string.Format("{0} → {1}", FormatBytes(item.SourceSize), FormatBytes(item.OutputSize)));
                        lvi.SubItems.Add(string.Format("{0:0.0}%", ratio));
                        lvi.SubItems.Add(item.SavedPath != null ? "저장됨" : "다운로드 대기");
                        lvi.Tag = item;
                        _ls2tpResultList.Items.Add(lvi);

                        ok++;
                        string wTag = item.Warnings.Count > 0 ? string.Format(" [호환 {0}]", item.Warnings.Count) : "";
                        string destInfo = item.SavedPath != null ? (" -> " + item.SavedPath) : " (다운로드 대기)";
                        _ls2tpLog.AppendText(string.Format("[OK]   {0,-22} LS {1,6} B -> RAW {2,5} B -> TP {3,5} B ({4:0.0}%){5}{6}\r\n",
                            outFileName, srcBytes, raw.Length, tp.Length, ratio, wTag, destInfo));
                        foreach (string w in item.Warnings) _ls2tpLog.AppendText("       ! " + w + "\r\n");
                    }
                    catch (Exception ex)
                    {
                        fail++;
                        _ls2tpLog.AppendText(string.Format("[FAIL] {0} ({1}): {2}\r\n", name, ch.ProgramName, ex.Message));
                    }
                }

                _ls2tpProgress.Value = Math.Min(_ls2tpProgress.Maximum, _ls2tpProgress.Value + 1);
                Application.DoEvents();
            }

            _ls2tpProgress.UseSuccessColor = (fail == 0 && ok > 0);
            _lsKpiProgs.ValueText = ok + " 개" + (fail > 0 ? (" / 실패 " + fail) : "");
            _lsKpiSize.ValueText = ok > 0 ? (FormatBytes(totalLs) + " → " + FormatBytes(totalTp)) : "—";
            _lsKpiRatio.ValueText = (totalRaw > 0) ? string.Format("{0:0.1}%", 100.0 * totalTp / totalRaw) : "—";
            _lsKpiWarnings.ValueText = string.Format("{0} / {1}", totalWarn, skipped);
            _lsKpiWarnings.AccentColor = (totalWarn > 0 || fail > 0) ? Color.FromArgb(245, 158, 11) : Color.FromArgb(34, 197, 94);

            if (_ls2tpResults.Count > 0)
            {
                _ls2tpResultList.Items[0].Selected = true;
                _ls2tpBtnDownload.Enabled = true;
                _ls2tpBtnSaveSelected.Enabled = true;
                _ls2tpBtnSaveAll.Enabled = true;
                _ls2tpBtnInspectSelected.Enabled = true;
                _ls2tpBtnOpenFolder.Enabled = !string.IsNullOrEmpty(_ls2tpLastSavedPath);
            }

            string summary = autoSave
                ? string.Format("완료: {0}개 TP 프로그램 생성 및 저장 (건너뜀 {1}, 실패 {2}) -> {3}", ok, skipped, fail, _ls2tpLastSavedPath ?? outDir)
                : string.Format("완료: {0}개 TP 프로그램 생성 (건너뜀 {1}, 실패 {2}) — [TP 다운로드]로 저장하세요.", ok, skipped, fail);
            _ls2tpLog.AppendText("\r\n" + summary + "\r\n");
            _statusLabel.Text = summary;
            FitLastColumn(_ls2tpResultList);
        }

        private void UpdateLs2TpSelectionButtons()
        {
            bool hasSel = _ls2tpResultList.SelectedItems.Count > 0;
            _ls2tpBtnSaveSelected.Enabled = hasSel;
            _ls2tpBtnInspectSelected.Enabled = hasSel;
        }

        private void DownloadSingleLs2TpItem()
        {
            ConvertedItem item = GetSelectedItem(_ls2tpResultList, _ls2tpResults);
            if (item == null || item.TpBytes == null) return;

            string initDir = ResolveSaveDirectory(_ls2tpOutput.Text, _defaultSaveDir);
            using (SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "변환된 .tp 파일 저장 (다운로드)",
                Filter = "FANUC TP 파일 (*.tp)|*.tp|모든 파일 (*.*)|*.*",
                FileName = item.OutputFileName,
                InitialDirectory = Directory.Exists(initDir) ? initDir : _defaultSaveDir
            })
            {
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        EnsureParentDirectory(sfd.FileName);
                        File.WriteAllBytes(sfd.FileName, item.TpBytes);
                        item.SavedPath = sfd.FileName;
                        _ls2tpLastSavedPath = sfd.FileName;
                        string savedDir = Path.GetDirectoryName(sfd.FileName);
                        if (!string.IsNullOrEmpty(savedDir)) { _ls2tpOutput.Text = savedDir; SaveDefaultSaveDir(savedDir); }
                        RefreshListItemStatus(_ls2tpResultList, item, "저장됨");
                        _ls2tpBtnOpenFolder.Enabled = true;
                        _statusLabel.Text = string.Format("TP 파일 저장 완료: {0} ({1})", sfd.FileName, FormatBytes(item.TpBytes.Length));
                        _ls2tpLog.AppendText("[SAVED] " + sfd.FileName + "\r\n");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("TP 파일 저장 실패:\r\n" + ex.Message, "저장 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void DownloadLs2TpResults(bool forceFolderBatch)
        {
            if (_ls2tpResults.Count == 0) return;
            if (!forceFolderBatch && _ls2tpResults.Count == 1) { DownloadSingleLs2TpItem(); return; }

            string initDir = ResolveSaveDirectory(_ls2tpOutput.Text, _defaultSaveDir);
            using (FolderBrowserDialog fbd = new FolderBrowserDialog
            {
                Description = string.Format("변환된 .tp 파일 {0}개를 저장할 폴더를 선택하세요.", _ls2tpResults.Count),
                ShowNewFolderButton = true,
                SelectedPath = Directory.Exists(initDir) ? initDir : _defaultSaveDir
            })
            {
                if (fbd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        string dir = fbd.SelectedPath;
                        Directory.CreateDirectory(dir);
                        int saved = 0;
                        foreach (ConvertedItem item in _ls2tpResults)
                        {
                            if (item.TpBytes == null) continue;
                            string dst = Path.Combine(dir, item.OutputFileName);
                            File.WriteAllBytes(dst, item.TpBytes);
                            item.SavedPath = dst;
                            RefreshListItemStatus(_ls2tpResultList, item, "저장됨");
                            saved++;
                        }
                        _ls2tpLastSavedPath = dir;
                        _ls2tpOutput.Text = dir;
                        SaveDefaultSaveDir(dir);
                        _ls2tpBtnOpenFolder.Enabled = true;
                        string msg = string.Format("TP 파일 {0}개 저장 완료: {1}", saved, dir);
                        _statusLabel.Text = msg;
                        _ls2tpLog.AppendText("[SAVED ALL] " + msg + "\r\n");
                        MessageBox.Show(msg, "다운로드 완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("일괄 저장 실패:\r\n" + ex.Message, "저장 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void InspectSelectedLs2TpItem()
        {
            ConvertedItem item = GetSelectedItem(_ls2tpResultList, _ls2tpResults);
            if (item == null) return;
            ShowPage(2);
            if (!string.IsNullOrEmpty(item.SavedPath) && File.Exists(item.SavedPath))
                InspectFile(item.SavedPath);
            else if (item.TpBytes != null)
                InspectTpBytes(item.TpBytes, item.OutputFileName, item.SourcePath);
        }

        private static ConvertedItem GetSelectedItem(ListView listView, List<ConvertedItem> allItems)
        {
            if (listView.SelectedItems.Count > 0)
            {
                ConvertedItem tag = listView.SelectedItems[0].Tag as ConvertedItem;
                if (tag != null) return tag;
            }
            return allItems.Count > 0 ? allItems[0] : null;
        }

        private static void RefreshListItemStatus(ListView listView, ConvertedItem target, string statusText)
        {
            foreach (ListViewItem lvi in listView.Items)
            {
                if (object.ReferenceEquals(lvi.Tag, target))
                {
                    int lastCol = lvi.SubItems.Count - 1;
                    if (lastCol >= 0) lvi.SubItems[lastCol].Text = statusText;
                    listView.Invalidate();
                    break;
                }
            }
        }

        private void AddMeta(string key, string value)
        {
            ListViewItem item = new ListViewItem(key);
            item.SubItems.Add(value ?? "");
            _inspMeta.Items.Add(item);
        }

        private void InspectTpBytes(byte[] tpBytes, string displayName, string sourceDirHint)
        {
            _inspPath.Text = displayName;
            _inspCurrentFile = displayName;
            _inspLastSavedPath = null;
            _inspMeta.Items.Clear();
            _inspCode.Clear();
            _inspCurrentLs = null;
            _inspCurrentTpBytes = tpBytes;
            _inspSaveLs.Enabled = false;
            _inspSaveTp.Enabled = false;
            _inspOpenFolder.Enabled = false;

            try
            {
                ParsedTp p = TpToLs.Parse(tpBytes);
                string hintDir = !string.IsNullOrEmpty(sourceDirHint)
                    ? (Directory.Exists(sourceDirHint) ? sourceDirHint : Path.GetDirectoryName(sourceDirHint))
                    : null;
                CommentTable comments = (_inspUseComments.Checked && !string.IsNullOrEmpty(hintDir) && Directory.Exists(hintDir))
                    ? CommentTable.LoadFromDirectory(hintDir)
                    : null;
                List<string> warns;
                string ls = TpCompatEngine.DecompileTpToLs(tpBytes, comments, out warns);

                AddMeta("파일 형식", "FANUC Binary (.tp)");
                AddMeta("프로그램명", p.ProgName);
                AddMeta("호환 규격", "R-30iA / R-30iB Plus");
                AddMeta("서브타입", string.IsNullOrEmpty(p.SubTypeName) ? "일반 TP" : p.SubTypeName);
                AddMeta("헤더 모드", p.HdrType == 3 ? "장문 (38B)" : "단축 (14B)");
                AddMeta("압축 크기", tpBytes.Length + " bytes");
                AddMeta("원본 바이너리", p.Raw.Length + " bytes");
                AddMeta("LZSS 압축률", string.Format("{0:0.0}%", 100.0 * tpBytes.Length / Math.Max(1, p.Raw.Length)));
                AddMeta("명령어 수", p.Instructions.Count + " 줄");
                AddMeta("티칭 좌표 수", p.PositionCount + " 개");
                AddMeta("OWNER", p.Attr.Owner);
                AddMeta("COMMENT", p.Attr.Comment);
                AddMeta("CREATE", p.Attr.Create);
                AddMeta("MODIFIED", p.Attr.Modified);
                AddMeta("PROTECT", p.Attr.Protect);
                AddMeta("DEFAULT_GROUP", p.Attr.DefaultGroup);
                AddMeta("FILE_NAME (S4)", string.IsNullOrEmpty(p.FileName) ? "(없음)" : p.FileName);
                if (comments != null && comments.TotalCount > 0) AddMeta("주석 테이블", comments.TotalCount + " 항목 적용");

                _inspCodeLabel.Text = "프로그램 코드 (.ls) — " + p.ProgName;
                LsSyntaxHighlighter.ApplyHighlight(_inspCode, ls, _theme);
                _inspCurrentLs = ls;
                _inspSaveLs.Enabled = true;
                _inspSaveTp.Enabled = true;
                _inspOpenFolder.Enabled = File.Exists(displayName);
                _statusLabel.Text = "TP 분석 완료: " + Path.GetFileName(displayName);
                FitLastColumn(_inspMeta);
            }
            catch (Exception ex)
            {
                MessageBox.Show("TP 분석 오류:\r\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void InspectLsChunk(MultiLsHelper.LsChunk chunk, string displayName, int totalChunks, int chunkIdx)
        {
            _inspMeta.Items.Clear();
            _inspCode.Clear();
            _inspCurrentLs = chunk.Content;
            _inspCurrentTpBytes = null;

            List<string> warns;
            byte[] raw = TpCompatEngine.CompileLsToRaw(chunk.Content, null, out warns);
            byte[] tp = Lzss.Compress(raw);
            _inspCurrentTpBytes = tp;
            ParsedTp p = TpToLs.Parse(raw);

            AddMeta("파일 형식", totalChunks > 1 ? string.Format("멀티 ASCII .ls ({0}/{1})", chunkIdx + 1, totalChunks) : "FANUC ASCII (.ls)");
            AddMeta("프로그램명", p.ProgName);
            AddMeta("호환 규격", "R-30iB Plus 패치 적용");
            AddMeta("서브타입", string.IsNullOrEmpty(p.SubTypeName) ? "일반 TP" : p.SubTypeName);
            AddMeta("LS 크기", Encoding.UTF8.GetByteCount(chunk.Content) + " bytes");
            AddMeta("컴파일 RAW", raw.Length + " bytes");
            AddMeta("예상 TP 크기", tp.Length + " bytes");
            AddMeta("압축률", string.Format("{0:0.0}%", 100.0 * tp.Length / Math.Max(1, raw.Length)));
            AddMeta("명령어 수", p.Instructions.Count + " 줄");
            AddMeta("티칭 좌표 수", p.PositionCount + " 개");
            AddMeta("OWNER", p.Attr.Owner);
            AddMeta("PROTECT", p.Attr.Protect);
            AddMeta("DEFAULT_GROUP", p.Attr.DefaultGroup);
            if (warns != null && warns.Count > 0) AddMeta("호환 경고", warns.Count + " 건");

            _inspCodeLabel.Text = "프로그램 코드 (.ls) — " + chunk.ProgramName;
            LsSyntaxHighlighter.ApplyHighlight(_inspCode, chunk.Content, _theme);
            _inspSaveLs.Enabled = true;
            _inspSaveTp.Enabled = true;
            _statusLabel.Text = "LS 분석 및 R-30iB Plus 컴파일 검증 완료: " + chunk.ProgramName;
            FitLastColumn(_inspMeta);
        }

        private void OnInspectorProgramSelected()
        {
            if (_inspChunks == null || _inspProgCombo.SelectedIndex < 0 || _inspProgCombo.SelectedIndex >= _inspChunks.Count)
                return;
            InspectLsChunk(_inspChunks[_inspProgCombo.SelectedIndex], _inspCurrentFile, _inspChunks.Count, _inspProgCombo.SelectedIndex);
        }

        private void InspectFile(string filePath)
        {
            _inspPath.Text = filePath;
            _inspCurrentFile = filePath;
            _inspLastSavedPath = null;
            _inspChunks = null;
            _inspProgCombo.Items.Clear();
            _inspProgCombo.Enabled = false;
            _inspMeta.Items.Clear();
            _inspCode.Clear();
            _inspCurrentLs = null;
            _inspCurrentTpBytes = null;
            _inspSaveLs.Enabled = false;
            _inspSaveTp.Enabled = false;
            _inspOpenFolder.Enabled = File.Exists(filePath);

            try
            {
                string ext = Path.GetExtension(filePath).ToLowerInvariant();
                if (ext == ".tp")
                {
                    byte[] tpBytes = File.ReadAllBytes(filePath);
                    InspectTpBytes(tpBytes, filePath, filePath);
                }
                else
                {
                    string text = File.ReadAllText(filePath, Encoding.UTF8);
                    List<MultiLsHelper.LsChunk> chunks = MultiLsHelper.SplitPrograms(text);
                    if (chunks.Count > 0)
                    {
                        _inspChunks = chunks;
                        foreach (MultiLsHelper.LsChunk c in chunks) _inspProgCombo.Items.Add(c.ProgramName);
                        _inspProgCombo.Enabled = chunks.Count > 1;
                        _inspProgCombo.SelectedIndex = 0;
                    }
                    else
                    {
                        _inspCurrentLs = text;
                        AddMeta("파일 형식", "비프로그램 텍스트 (.ls)");
                        AddMeta("파일 크기", Encoding.UTF8.GetByteCount(text) + " bytes");
                        LsSyntaxHighlighter.ApplyHighlight(_inspCode, text, _theme);
                        _statusLabel.Text = "비프로그램 .ls 파일입니다 (/PROG 헤더 없음).";
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("파일 분석 오류:\r\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SaveInspectorAsLs()
        {
            if (string.IsNullOrEmpty(_inspCurrentLs)) return;
            string defName = (_inspChunks != null && _inspProgCombo.SelectedIndex >= 0)
                ? _inspChunks[_inspProgCombo.SelectedIndex].ProgramName
                : Path.GetFileNameWithoutExtension(_inspCurrentFile ?? "program");

            using (SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "LS 파일 저장 (다운로드)",
                Filter = "FANUC LS 파일 (*.ls)|*.ls|모든 파일 (*.*)|*.*",
                FileName = defName + ".ls",
                InitialDirectory = Directory.Exists(_defaultSaveDir) ? _defaultSaveDir : GetSystemDownloadsDir()
            })
            {
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        EnsureParentDirectory(sfd.FileName);
                        File.WriteAllText(sfd.FileName, _inspCurrentLs, new UTF8Encoding(false));
                        _inspLastSavedPath = sfd.FileName;
                        string dir = Path.GetDirectoryName(sfd.FileName);
                        if (!string.IsNullOrEmpty(dir)) SaveDefaultSaveDir(dir);
                        _inspOpenFolder.Enabled = true;
                        _statusLabel.Text = "LS 저장 완료: " + sfd.FileName;
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("LS 저장 실패:\r\n" + ex.Message, "저장 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void SaveInspectorAsTp()
        {
            if (string.IsNullOrEmpty(_inspCurrentLs) && _inspCurrentTpBytes == null) return;
            string defName = (_inspChunks != null && _inspProgCombo.SelectedIndex >= 0)
                ? _inspChunks[_inspProgCombo.SelectedIndex].ProgramName
                : Path.GetFileNameWithoutExtension(_inspCurrentFile ?? "program");

            using (SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "TP 파일 저장 (다운로드)",
                Filter = "FANUC TP 파일 (*.tp)|*.tp|모든 파일 (*.*)|*.*",
                FileName = defName + ".tp",
                InitialDirectory = Directory.Exists(_defaultSaveDir) ? _defaultSaveDir : GetSystemDownloadsDir()
            })
            {
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        List<string> w;
                        byte[] tp = _inspCurrentTpBytes ?? TpCompatEngine.CompileLsToTp(_inspCurrentLs, null, out w);
                        EnsureParentDirectory(sfd.FileName);
                        File.WriteAllBytes(sfd.FileName, tp);
                        _inspLastSavedPath = sfd.FileName;
                        string dir = Path.GetDirectoryName(sfd.FileName);
                        if (!string.IsNullOrEmpty(dir)) SaveDefaultSaveDir(dir);
                        _inspOpenFolder.Enabled = true;
                        _statusLabel.Text = string.Format("TP 저장 완료: {0} ({1})", sfd.FileName, FormatBytes(tp.Length));
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("TP 저장 실패:\r\n" + ex.Message, "저장 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }
    }
}
