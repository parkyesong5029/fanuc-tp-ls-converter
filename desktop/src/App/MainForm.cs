using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using FanucConverter.Core;

namespace FanucConverter.App
{
    public class MainForm : Form
    {
        private const string AppVersion = "1.2.0";

        private static readonly Color ColHeaderBg = Color.FromArgb(26, 32, 44);
        private static readonly Color ColAccent = Color.FromArgb(245, 166, 35);
        private static readonly Color ColAccentDark = Color.FromArgb(212, 136, 18);
        private static readonly Color ColDownload = Color.FromArgb(22, 138, 92);
        private static readonly Color ColDownloadDark = Color.FromArgb(16, 108, 72);
        private static readonly Color ColBg = Color.FromArgb(245, 247, 250);
        private static readonly Color ColCard = Color.White;
        private static readonly Color ColBorder = Color.FromArgb(214, 221, 230);
        private static readonly Color ColText = Color.FromArgb(30, 38, 50);
        private static readonly Color ColMuted = Color.FromArgb(95, 108, 126);
        private static readonly Color ColCodeBg = Color.FromArgb(24, 28, 36);
        private static readonly Color ColCodeFg = Color.FromArgb(230, 237, 243);

        private class ConvertedItem
        {
            public string SourcePath;
            public string OutputFileName;
            public string SavedPath;
            public int SourceSize;
            public int RawSize;
            public int OutputSize;
            public string LsContent;
            public byte[] TpBytes;
            public List<string> Warnings = new List<string>();
        }

        private string _defaultSaveDir;
        private TabControl _tabs;
        private Label _statusLabel;
        private ToolTip _toolTip;

        // Tab 1: TP -> LS
        private TextBox _tp2lsInput;
        private TextBox _tp2lsOutput;
        private CheckBox _tp2lsAutoComments;
        private CheckBox _tp2lsAutoSave;
        private TextBox _tp2lsCommentsDir;
        private ProgressBar _tp2lsProgress;
        private Button _tp2lsBtnDownload;
        private Button _tp2lsBtnOpenFolder;
        private Button _tp2lsBtnSaveSelected;
        private Button _tp2lsBtnSaveAll;
        private ListView _tp2lsResultList;
        private TextBox _tp2lsLog;
        private TextBox _tp2lsPreview;
        private Label _tp2lsPreviewLabel;
        private string[] _tp2lsMultiInputs;
        private readonly List<ConvertedItem> _tp2lsResults = new List<ConvertedItem>();
        private string _tp2lsLastSavedPath;

        // Tab 2: LS -> TP
        private TextBox _ls2tpInput;
        private TextBox _ls2tpOutput;
        private CheckBox _ls2tpSkipNonProg;
        private CheckBox _ls2tpLongName;
        private CheckBox _ls2tpUncompressed;
        private CheckBox _ls2tpStrictMode;
        private CheckBox _ls2tpAutoSave;
        private ProgressBar _ls2tpProgress;
        private Button _ls2tpBtnDownload;
        private Button _ls2tpBtnOpenFolder;
        private Button _ls2tpBtnSaveSelected;
        private Button _ls2tpBtnSaveAll;
        private Button _ls2tpBtnInspectSelected;
        private ListView _ls2tpResultList;
        private TextBox _ls2tpLog;
        private string[] _ls2tpMultiInputs;
        private readonly List<ConvertedItem> _ls2tpResults = new List<ConvertedItem>();
        private string _ls2tpLastSavedPath;

        // Tab 3: Inspector
        private TextBox _inspPath;
        private CheckBox _inspUseComments;
        private ListView _inspMeta;
        private TextBox _inspCode;
        private Button _inspSaveLs;
        private Button _inspSaveTp;
        private Button _inspOpenFolder;
        private string _inspCurrentLs;
        private byte[] _inspCurrentTpBytes;
        private string _inspCurrentFile;
        private string _inspLastSavedPath;

        public MainForm(string initialFile)
        {
            _defaultSaveDir = LoadDefaultSaveDir();

            Text = "FANUC TP ↔ LS 변환기 v" + AppVersion + " (범용 에디션)";
            Size = new Size(1020, 740);
            MinimumSize = new Size(900, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = ColBg;
            Font = new Font("Malgun Gothic", 9.2f, FontStyle.Regular);
            AllowDrop = true;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }

            BuildUi();
            SetupTooltips();

            DragEnter += OnFormDragEnter;
            DragDrop += OnFormDragDrop;

            if (!string.IsNullOrEmpty(initialFile) && File.Exists(initialFile))
            {
                _tabs.SelectedIndex = 2;
                InspectFile(initialFile);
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

        private static string LoadDefaultSaveDir()
        {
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
                            if (!string.IsNullOrEmpty(dir)) return dir;
                        }
                    }
                }
            }
            catch { }
            return GetSystemDownloadsDir();
        }

        private void SaveDefaultSaveDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            _defaultSaveDir = dir.Trim();
            try
            {
                string path = GetSettingsFilePath();
                string parent = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                File.WriteAllText(path, "DefaultSaveDir=" + _defaultSaveDir + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        private void BuildUi()
        {
            // Header panel
            Panel header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 68,
                BackColor = ColHeaderBg,
                Padding = new Padding(18, 10, 18, 10)
            };
            header.Paint += (s, e) =>
            {
                using (SolidBrush b = new SolidBrush(ColAccent))
                {
                    e.Graphics.FillRectangle(b, 0, header.Height - 3, header.Width, 3);
                }
            };

            Label lblTitle = new Label
            {
                Text = "FANUC TP ↔ LS 변환기",
                ForeColor = Color.White,
                Font = new Font("Malgun Gothic", 15f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(18, 9)
            };
            Label lblSub = new Label
            {
                Text = "FANUC R-30iA / R-30iB Teach Pendant 바이너리(.tp) ↔ ASCII(.ls) 양방향 변환 · 저장 위치 설정 · 파일 다운로드",
                ForeColor = Color.FromArgb(180, 192, 210),
                Font = new Font("Malgun Gothic", 8.6f),
                AutoSize = true,
                Location = new Point(20, 39)
            };
            Label lblBadge = new Label
            {
                Text = "v" + AppVersion,
                ForeColor = ColHeaderBg,
                BackColor = ColAccent,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Size = new Size(58, 22)
            };
            header.Resize += (s, e) =>
            {
                lblBadge.Location = new Point(Math.Max(18, header.ClientSize.Width - lblBadge.Width - 18), 20);
            };
            header.Controls.Add(lblTitle);
            header.Controls.Add(lblSub);
            header.Controls.Add(lblBadge);

            // Status bar
            Panel statusBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 28,
                BackColor = Color.FromArgb(234, 238, 244),
                Padding = new Padding(12, 5, 12, 4)
            };
            _statusLabel = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = ColMuted,
                Font = new Font("Malgun Gothic", 8.5f),
                Text = "준비됨  |  기본 저장 위치: " + _defaultSaveDir + "  |  .tp / .ls 파일이나 폴더를 드래그 앤 드롭할 수 있습니다."
            };
            statusBar.Controls.Add(_statusLabel);

            // Tabs
            Panel body = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 10, 12, 8),
                BackColor = ColBg
            };

            _tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = new Font("Malgun Gothic", 9.6f, FontStyle.Bold),
                Padding = new Point(16, 6)
            };

            TabPage tabTp2Ls = new TabPage("  TP → LS 변환  ") { BackColor = ColBg, Padding = new Padding(8) };
            TabPage tabLs2Tp = new TabPage("  LS → TP 변환  ") { BackColor = ColBg, Padding = new Padding(8) };
            TabPage tabInspector = new TabPage("  파일 분석 & 미리보기  ") { BackColor = ColBg, Padding = new Padding(8) };

            BuildTp2LsTab(tabTp2Ls);
            BuildLs2TpTab(tabLs2Tp);
            BuildInspectorTab(tabInspector);

            _tabs.TabPages.Add(tabTp2Ls);
            _tabs.TabPages.Add(tabLs2Tp);
            _tabs.TabPages.Add(tabInspector);

            body.Controls.Add(_tabs);

            Controls.Add(body);
            Controls.Add(statusBar);
            Controls.Add(header);
        }

        private void SetupTooltips()
        {
            _toolTip = new ToolTip
            {
                AutoPopDelay = 12000,
                InitialDelay = 350,
                ReshowDelay = 200,
                ShowAlways = true
            };
            _toolTip.SetToolTip(_tp2lsAutoComments, "입력 폴더(또는 지정 주석 폴더)의 numreg.vr, posreg.vr, sysvars.sv, summary.dg에서 레지스터/I/O 주석을 자동 복원합니다.");
            _toolTip.SetToolTip(_tp2lsAutoSave, "체크 시 변환 즉시 저장 위치에 .ls 파일을 저장합니다. 해제 시 메모리에서만 변환 후 다운로드 버튼으로 저장합니다.");
            _toolTip.SetToolTip(_ls2tpSkipNonProg, "폴더 일괄 변환 시 /PROG 헤더가 없는 로그·설정성 .ls 파일을 자동으로 건너뜁니다. (권장: 체크)");
            _toolTip.SetToolTip(_ls2tpLongName, "프로그램명 헤더를 38바이트 장문 형식(0x03)으로 강제합니다. 해제 시 8자 이하 14B / 9자 이상 38B로 자동 선택됩니다.");
            _toolTip.SetToolTip(_ls2tpUncompressed, "LZSS 압축 없이 비압축 RAW 바이너리로 출력합니다. (디버깅 전용 — 실제 로봇 투입 시 반드시 해제)");
            _toolTip.SetToolTip(_ls2tpStrictMode, "체크 시 미지원 벤더 옵션 구문(SPOT, Weld 등)이 있으면 오류를 발생시킵니다. 해제 시 주석으로 호환 보존합니다.");
            _toolTip.SetToolTip(_ls2tpAutoSave, "체크 시 변환 즉시 저장 위치에 .tp 파일을 저장합니다. 해제 시 메모리에서만 변환 후 다운로드 버튼으로 저장합니다.");
        }

        private Button MakeButton(string text, bool primary, int width)
        {
            Button btn = new Button
            {
                Text = text,
                Width = width,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Malgun Gothic", 8.9f, primary ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand,
                BackColor = primary ? ColAccent : Color.White,
                ForeColor = primary ? Color.FromArgb(22, 26, 34) : ColText,
                Margin = new Padding(4, 2, 0, 2)
            };
            btn.FlatAppearance.BorderColor = primary ? ColAccentDark : ColBorder;
            btn.FlatAppearance.BorderSize = 1;
            return btn;
        }

        private Button MakeDownloadButton(string text, int width)
        {
            Button btn = new Button
            {
                Text = text,
                Width = width,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Malgun Gothic", 8.9f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                BackColor = ColDownload,
                ForeColor = Color.White,
                Margin = new Padding(6, 2, 0, 2)
            };
            btn.FlatAppearance.BorderColor = ColDownloadDark;
            btn.FlatAppearance.BorderSize = 1;
            btn.EnabledChanged += (s, e) =>
            {
                btn.BackColor = btn.Enabled ? ColDownload : Color.FromArgb(215, 222, 228);
                btn.ForeColor = btn.Enabled ? Color.White : Color.FromArgb(130, 140, 152);
                btn.FlatAppearance.BorderColor = btn.Enabled ? ColDownloadDark : ColBorder;
            };
            return btn;
        }

        private static Label MakeFieldLabel(string text)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 8.9f, FontStyle.Bold),
                Margin = new Padding(0, 2, 6, 2)
            };
        }

        private static TextBox MakeInputBox()
        {
            return new TextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Malgun Gothic", 9f),
                Margin = new Padding(0, 4, 4, 4)
            };
        }

        private void BuildTp2LsTab(TabPage page)
        {
            Panel topCard = new Panel
            {
                Dock = DockStyle.Top,
                Height = 166,
                BackColor = ColCard,
                Padding = new Padding(12, 10, 12, 10),
                BorderStyle = BorderStyle.FixedSingle
            };

            TableLayoutPanel grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 4,
                BackColor = ColCard
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

            // Row 0: Input
            Label lIn = MakeFieldLabel("입력 (.tp 파일 / 폴더)");
            _tp2lsInput = MakeInputBox();
            _tp2lsInput.TextChanged += (s, e) =>
            {
                if (_tp2lsMultiInputs != null && !_tp2lsInput.Text.Contains(";"))
                    _tp2lsMultiInputs = null;
            };

            Button bFile = MakeButton("파일 선택", false, 88);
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
                        if (ofd.FileNames.Length > 1)
                        {
                            _tp2lsMultiInputs = ofd.FileNames;
                            _tp2lsInput.Text = string.Join("; ", ofd.FileNames);
                        }
                        else
                        {
                            _tp2lsMultiInputs = null;
                            _tp2lsInput.Text = ofd.FileName;
                        }
                        if (string.IsNullOrWhiteSpace(_tp2lsOutput.Text))
                            _tp2lsOutput.Text = _defaultSaveDir;
                    }
                }
            };

            Button bDir = MakeButton("폴더 선택", false, 96);
            bDir.Dock = DockStyle.Fill;
            bDir.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = ".tp 파일들이 있는 폴더를 선택하세요." })
                {
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        _tp2lsMultiInputs = null;
                        _tp2lsInput.Text = fbd.SelectedPath;
                        if (string.IsNullOrWhiteSpace(_tp2lsOutput.Text))
                            _tp2lsOutput.Text = _defaultSaveDir;
                    }
                }
            };

            grid.Controls.Add(lIn, 0, 0);
            grid.Controls.Add(_tp2lsInput, 1, 0);
            grid.Controls.Add(bFile, 2, 0);
            grid.Controls.Add(bDir, 3, 0);

            // Row 1: Save Location
            Label lOut = MakeFieldLabel("저장 위치 (폴더)");
            _tp2lsOutput = MakeInputBox();
            _tp2lsOutput.Text = _defaultSaveDir;

            Button bSetOut = MakeButton("위치 설정", false, 88);
            bSetOut.Dock = DockStyle.Fill;
            bSetOut.Click += (s, e) => ChooseSaveDirectory(_tp2lsOutput, "변환된 .ls 파일을 저장할 기본 폴더를 선택하세요.");

            Button bDlDir = MakeButton("다운로드 폴더", false, 96);
            bDlDir.Dock = DockStyle.Fill;
            bDlDir.Click += (s, e) =>
            {
                string dl = GetSystemDownloadsDir();
                _tp2lsOutput.Text = dl;
                SaveDefaultSaveDir(dl);
                _statusLabel.Text = "저장 위치를 다운로드 폴더로 설정했습니다: " + dl;
            };

            grid.Controls.Add(lOut, 0, 1);
            grid.Controls.Add(_tp2lsOutput, 1, 1);
            grid.Controls.Add(bSetOut, 2, 1);
            grid.Controls.Add(bDlDir, 3, 1);

            // Row 2: Comments & Auto-save
            _tp2lsAutoComments = new CheckBox
            {
                Text = "주석 자동 복원 (.vr/.sv)",
                Checked = true,
                Dock = DockStyle.Fill,
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 8.6f),
                Margin = new Padding(0, 2, 4, 2)
            };

            Panel cmtWrap = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            _tp2lsCommentsDir = new TextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Malgun Gothic", 8.7f)
            };
            _tp2lsAutoSave = new CheckBox
            {
                Text = "변환 시 자동 저장",
                Checked = true,
                AutoSize = true,
                Dock = DockStyle.Right,
                Padding = new Padding(10, 4, 0, 0),
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 8.6f)
            };
            cmtWrap.Controls.Add(_tp2lsCommentsDir);
            cmtWrap.Controls.Add(_tp2lsAutoSave);
            cmtWrap.Padding = new Padding(0, 4, 4, 4);

            Button bCmtDir = MakeButton("주석 폴더", false, 88);
            bCmtDir.Dock = DockStyle.Fill;
            bCmtDir.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "주석 백업 파일(.vr/.sv/summary.dg)이 있는 폴더 선택 (비우면 입력 폴더 자동 사용)" })
                {
                    if (fbd.ShowDialog() == DialogResult.OK) _tp2lsCommentsDir.Text = fbd.SelectedPath;
                }
            };

            Button bSameSrc = MakeButton("원본 폴더로", false, 96);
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

            // Row 3: Action Bar
            TableLayoutPanel actionBar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 2, 0, 0)
            };
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 166));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 152));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
            actionBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            Button btnRun = MakeButton("▶  TP → LS 변환", true, 160);
            btnRun.Dock = DockStyle.Fill;
            btnRun.Margin = new Padding(0, 2, 8, 2);
            btnRun.Click += (s, e) => RunTp2Ls();

            _tp2lsProgress = new ProgressBar
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 8, 6)
            };

            _tp2lsBtnDownload = MakeDownloadButton("↓  LS 파일 다운로드", 146);
            _tp2lsBtnDownload.Dock = DockStyle.Fill;
            _tp2lsBtnDownload.Margin = new Padding(0, 2, 6, 2);
            _tp2lsBtnDownload.Enabled = false;
            _tp2lsBtnDownload.Click += (s, e) => DownloadTp2LsResults(false);

            _tp2lsBtnOpenFolder = MakeButton("저장 폴더 열기", false, 104);
            _tp2lsBtnOpenFolder.Dock = DockStyle.Fill;
            _tp2lsBtnOpenFolder.Margin = new Padding(0, 2, 0, 2);
            _tp2lsBtnOpenFolder.Enabled = false;
            _tp2lsBtnOpenFolder.Click += (s, e) => OpenInExplorer(_tp2lsLastSavedPath ?? _tp2lsOutput.Text);

            actionBar.Controls.Add(btnRun, 0, 0);
            actionBar.Controls.Add(_tp2lsProgress, 1, 0);
            actionBar.Controls.Add(_tp2lsBtnDownload, 2, 0);
            actionBar.Controls.Add(_tp2lsBtnOpenFolder, 3, 0);

            grid.Controls.Add(actionBar, 0, 3);
            grid.SetColumnSpan(actionBar, 4);

            topCard.Controls.Add(grid);

            // Split container: Left = Result List + Log, Right = LS Preview
            SplitContainer split = new SplitContainer
            {
                Size = new Size(920, 420),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                BackColor = ColBg
            };
            split.Panel1MinSize = 260;
            split.Panel2MinSize = 260;
            split.SplitterDistance = 420;

            SplitContainer leftSplit = new SplitContainer
            {
                Size = new Size(420, 420),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                BackColor = ColBg
            };
            leftSplit.Panel1MinSize = 120;
            leftSplit.Panel2MinSize = 100;
            leftSplit.SplitterDistance = 230;

            // Converted LS list panel
            Panel pList = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 4, 2) };
            Panel pListHeader = new Panel { Dock = DockStyle.Top, Height = 28 };
            Label lblList = new Label
            {
                Text = "변환된 .ls 파일 목록",
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ColMuted,
                Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold)
            };
            _tp2lsBtnSaveAll = MakeButton("전체 폴더 저장", false, 100);
            _tp2lsBtnSaveAll.Height = 24;
            _tp2lsBtnSaveAll.Font = new Font("Malgun Gothic", 8.2f);
            _tp2lsBtnSaveAll.Dock = DockStyle.Right;
            _tp2lsBtnSaveAll.Enabled = false;
            _tp2lsBtnSaveAll.Click += (s, e) => DownloadTp2LsResults(true);

            _tp2lsBtnSaveSelected = MakeButton("선택 LS 저장", false, 92);
            _tp2lsBtnSaveSelected.Height = 24;
            _tp2lsBtnSaveSelected.Font = new Font("Malgun Gothic", 8.2f);
            _tp2lsBtnSaveSelected.Dock = DockStyle.Right;
            _tp2lsBtnSaveSelected.Enabled = false;
            _tp2lsBtnSaveSelected.Click += (s, e) => DownloadSingleTp2LsItem();

            pListHeader.Controls.Add(lblList);
            pListHeader.Controls.Add(_tp2lsBtnSaveSelected);
            pListHeader.Controls.Add(_tp2lsBtnSaveAll);

            _tp2lsResultList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                GridLines = true,
                Font = new Font("Malgun Gothic", 8.7f),
                BackColor = Color.White
            };
            _tp2lsResultList.Columns.Add("파일명 (.ls)", 150);
            _tp2lsResultList.Columns.Add("크기 (TP → LS)", 115);
            _tp2lsResultList.Columns.Add("저장 상태", 130);
            _tp2lsResultList.SelectedIndexChanged += (s, e) => OnTp2LsResultSelected();
            _tp2lsResultList.DoubleClick += (s, e) => DownloadSingleTp2LsItem();

            pList.Controls.Add(_tp2lsResultList);
            pList.Controls.Add(pListHeader);

            // Log panel
            Panel pLog = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 4, 4, 0) };
            Label lblLog = new Label { Text = "변환 로그", Dock = DockStyle.Top, Height = 20, ForeColor = ColMuted, Font = new Font("Malgun Gothic", 8.6f, FontStyle.Bold) };
            _tp2lsLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 8.8f),
                BackColor = Color.White,
                ForeColor = ColText
            };
            pLog.Controls.Add(_tp2lsLog);
            pLog.Controls.Add(lblLog);

            leftSplit.Panel1.Controls.Add(pList);
            leftSplit.Panel2.Controls.Add(pLog);

            // Preview panel
            Panel pPrev = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 8, 0, 0) };
            _tp2lsPreviewLabel = new Label
            {
                Text = "변환 결과 미리보기 (.ls)",
                Dock = DockStyle.Top,
                Height = 28,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ColMuted,
                Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold)
            };
            _tp2lsPreview = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9.1f),
                BackColor = ColCodeBg,
                ForeColor = ColCodeFg
            };
            pPrev.Controls.Add(_tp2lsPreview);
            pPrev.Controls.Add(_tp2lsPreviewLabel);

            split.Panel1.Controls.Add(leftSplit);
            split.Panel2.Controls.Add(pPrev);

            page.Controls.Add(split);
            page.Controls.Add(topCard);
        }

        private void BuildLs2TpTab(TabPage page)
        {
            Panel topCard = new Panel
            {
                Dock = DockStyle.Top,
                Height = 166,
                BackColor = ColCard,
                Padding = new Padding(12, 10, 12, 10),
                BorderStyle = BorderStyle.FixedSingle
            };

            TableLayoutPanel grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 4,
                BackColor = ColCard
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

            // Row 0: Input
            Label lIn = MakeFieldLabel("입력 (.ls 파일 / 폴더)");
            _ls2tpInput = MakeInputBox();
            _ls2tpInput.TextChanged += (s, e) =>
            {
                if (_ls2tpMultiInputs != null && !_ls2tpInput.Text.Contains(";"))
                    _ls2tpMultiInputs = null;
            };

            Button bFile = MakeButton("파일 선택", false, 88);
            bFile.Dock = DockStyle.Fill;
            bFile.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog
                {
                    Filter = "FANUC LS 파일 (*.ls)|*.ls|모든 파일 (*.*)|*.*",
                    Title = "변환할 .ls 파일 선택 (다중 선택 가능)",
                    Multiselect = true
                })
                {
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        if (ofd.FileNames.Length > 1)
                        {
                            _ls2tpMultiInputs = ofd.FileNames;
                            _ls2tpInput.Text = string.Join("; ", ofd.FileNames);
                        }
                        else
                        {
                            _ls2tpMultiInputs = null;
                            _ls2tpInput.Text = ofd.FileName;
                        }
                        if (string.IsNullOrWhiteSpace(_ls2tpOutput.Text))
                            _ls2tpOutput.Text = _defaultSaveDir;
                    }
                }
            };

            Button bDir = MakeButton("폴더 선택", false, 96);
            bDir.Dock = DockStyle.Fill;
            bDir.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = ".ls 파일들이 있는 폴더를 선택하세요." })
                {
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        _ls2tpMultiInputs = null;
                        _ls2tpInput.Text = fbd.SelectedPath;
                        if (string.IsNullOrWhiteSpace(_ls2tpOutput.Text))
                            _ls2tpOutput.Text = _defaultSaveDir;
                    }
                }
            };

            grid.Controls.Add(lIn, 0, 0);
            grid.Controls.Add(_ls2tpInput, 1, 0);
            grid.Controls.Add(bFile, 2, 0);
            grid.Controls.Add(bDir, 3, 0);

            // Row 1: Save Location
            Label lOut = MakeFieldLabel("저장 위치 (폴더)");
            _ls2tpOutput = MakeInputBox();
            _ls2tpOutput.Text = _defaultSaveDir;

            Button bSetOut = MakeButton("위치 설정", false, 88);
            bSetOut.Dock = DockStyle.Fill;
            bSetOut.Click += (s, e) => ChooseSaveDirectory(_ls2tpOutput, "변환된 .tp 파일을 저장할 기본 폴더를 선택하세요.");

            Button bDlDir = MakeButton("다운로드 폴더", false, 96);
            bDlDir.Dock = DockStyle.Fill;
            bDlDir.Click += (s, e) =>
            {
                string dl = GetSystemDownloadsDir();
                _ls2tpOutput.Text = dl;
                SaveDefaultSaveDir(dl);
                _statusLabel.Text = "저장 위치를 다운로드 폴더로 설정했습니다: " + dl;
            };

            grid.Controls.Add(lOut, 0, 1);
            grid.Controls.Add(_ls2tpOutput, 1, 1);
            grid.Controls.Add(bSetOut, 2, 1);
            grid.Controls.Add(bDlDir, 3, 1);

            // Row 2: Compile options + same-folder button
            FlowLayoutPanel optsFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(0, 4, 0, 0),
                Margin = new Padding(0)
            };
            _ls2tpSkipNonProg = new CheckBox
            {
                Text = "로그성 .ls 제외",
                Checked = true,
                AutoSize = true,
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 8.6f),
                Margin = new Padding(0, 2, 12, 0)
            };
            _ls2tpLongName = new CheckBox
            {
                Text = "장문 헤더(38B)",
                Checked = false,
                AutoSize = true,
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 8.6f),
                Margin = new Padding(0, 2, 12, 0)
            };
            _ls2tpUncompressed = new CheckBox
            {
                Text = "비압축 RAW",
                Checked = false,
                AutoSize = true,
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 8.6f),
                Margin = new Padding(0, 2, 12, 0)
            };
            _ls2tpStrictMode = new CheckBox
            {
                Text = "엄격 모드",
                Checked = false,
                AutoSize = true,
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 8.6f),
                Margin = new Padding(0, 2, 12, 0)
            };
            _ls2tpAutoSave = new CheckBox
            {
                Text = "변환 시 자동 저장",
                Checked = true,
                AutoSize = true,
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 8.6f),
                Margin = new Padding(0, 2, 0, 0)
            };
            optsFlow.Controls.AddRange(new Control[]
            {
                _ls2tpSkipNonProg, _ls2tpLongName, _ls2tpUncompressed, _ls2tpStrictMode, _ls2tpAutoSave
            });

            Button bSameSrc = MakeButton("원본 폴더로", false, 96);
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

            // Row 3: Action Bar
            TableLayoutPanel actionBar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 2, 0, 0)
            };
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 166));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 152));
            actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
            actionBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            Button btnRun = MakeButton("▶  LS → TP 변환", true, 160);
            btnRun.Dock = DockStyle.Fill;
            btnRun.Margin = new Padding(0, 2, 8, 2);
            btnRun.Click += (s, e) => RunLs2Tp();

            _ls2tpProgress = new ProgressBar
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 8, 6)
            };

            _ls2tpBtnDownload = MakeDownloadButton("↓  TP 파일 다운로드", 146);
            _ls2tpBtnDownload.Dock = DockStyle.Fill;
            _ls2tpBtnDownload.Margin = new Padding(0, 2, 6, 2);
            _ls2tpBtnDownload.Enabled = false;
            _ls2tpBtnDownload.Click += (s, e) => DownloadLs2TpResults(false);

            _ls2tpBtnOpenFolder = MakeButton("저장 폴더 열기", false, 104);
            _ls2tpBtnOpenFolder.Dock = DockStyle.Fill;
            _ls2tpBtnOpenFolder.Margin = new Padding(0, 2, 0, 2);
            _ls2tpBtnOpenFolder.Enabled = false;
            _ls2tpBtnOpenFolder.Click += (s, e) => OpenInExplorer(_ls2tpLastSavedPath ?? _ls2tpOutput.Text);

            actionBar.Controls.Add(btnRun, 0, 0);
            actionBar.Controls.Add(_ls2tpProgress, 1, 0);
            actionBar.Controls.Add(_ls2tpBtnDownload, 2, 0);
            actionBar.Controls.Add(_ls2tpBtnOpenFolder, 3, 0);

            grid.Controls.Add(actionBar, 0, 3);
            grid.SetColumnSpan(actionBar, 4);

            topCard.Controls.Add(grid);

            // Split container: Left = Converted TP File List, Right = Compile Log
            SplitContainer split = new SplitContainer
            {
                Size = new Size(920, 420),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                BackColor = ColBg
            };
            split.Panel1MinSize = 300;
            split.Panel2MinSize = 260;
            split.SplitterDistance = 460;

            Panel pList = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 4, 0) };
            Panel pListHeader = new Panel { Dock = DockStyle.Top, Height = 28 };
            Label lblList = new Label
            {
                Text = "변환된 .tp 파일 목록",
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ColMuted,
                Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold)
            };

            _ls2tpBtnSaveAll = MakeButton("전체 폴더 저장", false, 98);
            _ls2tpBtnSaveAll.Height = 24;
            _ls2tpBtnSaveAll.Font = new Font("Malgun Gothic", 8.1f);
            _ls2tpBtnSaveAll.Dock = DockStyle.Right;
            _ls2tpBtnSaveAll.Enabled = false;
            _ls2tpBtnSaveAll.Click += (s, e) => DownloadLs2TpResults(true);

            _ls2tpBtnSaveSelected = MakeButton("선택 TP 저장", false, 92);
            _ls2tpBtnSaveSelected.Height = 24;
            _ls2tpBtnSaveSelected.Font = new Font("Malgun Gothic", 8.1f);
            _ls2tpBtnSaveSelected.Dock = DockStyle.Right;
            _ls2tpBtnSaveSelected.Enabled = false;
            _ls2tpBtnSaveSelected.Click += (s, e) => DownloadSingleLs2TpItem();

            _ls2tpBtnInspectSelected = MakeButton("분석 보기", false, 72);
            _ls2tpBtnInspectSelected.Height = 24;
            _ls2tpBtnInspectSelected.Font = new Font("Malgun Gothic", 8.1f);
            _ls2tpBtnInspectSelected.Dock = DockStyle.Right;
            _ls2tpBtnInspectSelected.Enabled = false;
            _ls2tpBtnInspectSelected.Click += (s, e) => InspectSelectedLs2TpItem();

            pListHeader.Controls.Add(lblList);
            pListHeader.Controls.Add(_ls2tpBtnInspectSelected);
            pListHeader.Controls.Add(_ls2tpBtnSaveSelected);
            pListHeader.Controls.Add(_ls2tpBtnSaveAll);

            _ls2tpResultList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                GridLines = true,
                Font = new Font("Malgun Gothic", 8.7f),
                BackColor = Color.White
            };
            _ls2tpResultList.Columns.Add("파일명 (.tp)", 145);
            _ls2tpResultList.Columns.Add("크기 (LS → TP)", 120);
            _ls2tpResultList.Columns.Add("압축률", 64);
            _ls2tpResultList.Columns.Add("저장 상태", 120);
            _ls2tpResultList.SelectedIndexChanged += (s, e) => UpdateLs2TpSelectionButtons();
            _ls2tpResultList.DoubleClick += (s, e) => DownloadSingleLs2TpItem();

            pList.Controls.Add(_ls2tpResultList);
            pList.Controls.Add(pListHeader);

            Panel logWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 8, 0, 0) };
            Label lblLog = new Label
            {
                Text = "컴파일 로그 (파일별 원본 / LZSS 압축 크기 및 저장 경로)",
                Dock = DockStyle.Top,
                Height = 28,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = ColMuted,
                Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold)
            };
            _ls2tpLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9.0f),
                BackColor = ColCodeBg,
                ForeColor = ColCodeFg
            };
            logWrap.Controls.Add(_ls2tpLog);
            logWrap.Controls.Add(lblLog);

            split.Panel1.Controls.Add(pList);
            split.Panel2.Controls.Add(logWrap);

            page.Controls.Add(split);
            page.Controls.Add(topCard);
        }

        private void BuildInspectorTab(TabPage page)
        {
            Panel topCard = new Panel
            {
                Dock = DockStyle.Top,
                Height = 58,
                BackColor = ColCard,
                Padding = new Padding(10, 9, 10, 9),
                BorderStyle = BorderStyle.FixedSingle
            };

            TableLayoutPanel grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 7,
                RowCount = 1,
                BackColor = ColCard
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            Label lbl = MakeFieldLabel("분석 파일 (.tp / .ls)");
            _inspPath = MakeInputBox();

            Button btnOpen = MakeButton("파일 열기", false, 80);
            btnOpen.Dock = DockStyle.Fill;
            btnOpen.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog { Filter = "FANUC 파일 (*.tp;*.ls)|*.tp;*.ls|모든 파일 (*.*)|*.*" })
                {
                    if (ofd.ShowDialog() == DialogResult.OK) InspectFile(ofd.FileName);
                }
            };

            _inspUseComments = new CheckBox
            {
                Text = "주석 복원",
                Checked = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Malgun Gothic", 8.6f),
                Margin = new Padding(4, 2, 2, 2)
            };
            _inspUseComments.CheckedChanged += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_inspCurrentFile) && File.Exists(_inspCurrentFile))
                    InspectFile(_inspCurrentFile);
            };

            _inspSaveLs = MakeDownloadButton("↓ LS 다운로드", 104);
            _inspSaveLs.Dock = DockStyle.Fill;
            _inspSaveLs.Margin = new Padding(4, 2, 0, 2);
            _inspSaveLs.Enabled = false;
            _inspSaveLs.Click += (s, e) => SaveInspectorAsLs();

            _inspSaveTp = MakeDownloadButton("↓ TP 다운로드", 104);
            _inspSaveTp.Dock = DockStyle.Fill;
            _inspSaveTp.Margin = new Padding(4, 2, 0, 2);
            _inspSaveTp.Enabled = false;
            _inspSaveTp.Click += (s, e) => SaveInspectorAsTp();

            _inspOpenFolder = MakeButton("폴더 열기", false, 84);
            _inspOpenFolder.Dock = DockStyle.Fill;
            _inspOpenFolder.Enabled = false;
            _inspOpenFolder.Click += (s, e) => OpenInExplorer(_inspLastSavedPath ?? _inspCurrentFile ?? _defaultSaveDir);

            grid.Controls.Add(lbl, 0, 0);
            grid.Controls.Add(_inspPath, 1, 0);
            grid.Controls.Add(btnOpen, 2, 0);
            grid.Controls.Add(_inspUseComments, 3, 0);
            grid.Controls.Add(_inspSaveLs, 4, 0);
            grid.Controls.Add(_inspSaveTp, 5, 0);
            grid.Controls.Add(_inspOpenFolder, 6, 0);

            topCard.Controls.Add(grid);

            SplitContainer split = new SplitContainer
            {
                Size = new Size(920, 450),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                BackColor = ColBg
            };
            split.Panel1MinSize = 200;
            split.Panel2MinSize = 260;
            split.SplitterDistance = 290;

            Panel leftWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 4, 0) };
            Label lMeta = new Label { Text = "바이너리 헤더 & 속성 분석", UseMnemonic = false, Dock = DockStyle.Top, Height = 22, ForeColor = ColMuted, Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold) };
            _inspMeta = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                Font = new Font("Malgun Gothic", 8.9f),
                BackColor = Color.White
            };
            _inspMeta.Columns.Add("항목", 112);
            _inspMeta.Columns.Add("값", 165);
            leftWrap.Controls.Add(_inspMeta);
            leftWrap.Controls.Add(lMeta);

            Panel rightWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 10, 0, 0) };
            Label lCode = new Label { Text = "프로그램 코드 (.ls)", Dock = DockStyle.Top, Height = 22, ForeColor = ColMuted, Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold) };
            _inspCode = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9.2f),
                BackColor = ColCodeBg,
                ForeColor = ColCodeFg
            };
            rightWrap.Controls.Add(_inspCode);
            rightWrap.Controls.Add(lCode);

            split.Panel1.Controls.Add(leftWrap);
            split.Panel2.Controls.Add(rightWrap);

            page.Controls.Add(split);
            page.Controls.Add(topCard);
        }

        private void ChooseSaveDirectory(TextBox targetBox, string description)
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog
            {
                Description = description,
                ShowNewFolderButton = true
            })
            {
                string current = targetBox.Text.Trim();
                if (!string.IsNullOrEmpty(current))
                {
                    if (Directory.Exists(current)) fbd.SelectedPath = current;
                    else
                    {
                        string parent = Path.GetDirectoryName(current);
                        if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) fbd.SelectedPath = parent;
                    }
                }
                else if (Directory.Exists(_defaultSaveDir))
                {
                    fbd.SelectedPath = _defaultSaveDir;
                }

                if (fbd.ShowDialog() == DialogResult.OK)
                {
                    targetBox.Text = fbd.SelectedPath;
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

            if (Directory.Exists(o))
            {
                return Path.Combine(o, defaultFileName);
            }

            string ext = Path.GetExtension(o).ToLowerInvariant();
            if (ext == targetExt.ToLowerInvariant())
            {
                return Path.GetFullPath(o);
            }

            // Treat as directory path (even if it does not exist yet)
            return Path.Combine(o, defaultFileName);
        }

        private static void EnsureParentDirectory(string filePath)
        {
            string full = Path.GetFullPath(filePath);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        private void OpenInExplorer(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                string trimmed = path.Trim();
                if (File.Exists(trimmed))
                {
                    Process.Start("explorer.exe", "/select,\"" + trimmed + "\"");
                    return;
                }
                if (Directory.Exists(trimmed))
                {
                    Process.Start("explorer.exe", "\"" + trimmed + "\"");
                    return;
                }
                string parent = Path.GetDirectoryName(trimmed);
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                {
                    Process.Start("explorer.exe", "\"" + parent + "\"");
                    return;
                }
                MessageBox.Show("열 수 있는 폴더나 파일이 아직 존재하지 않습니다:\r\n" + trimmed, "안내", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("폴더 열기 실패:\r\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnFormDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void OnFormDragDrop(object sender, DragEventArgs e)
        {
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
                    _tabs.SelectedIndex = 0;
                    _tp2lsMultiInputs = tps.ToArray();
                    _tp2lsInput.Text = string.Join("; ", _tp2lsMultiInputs);
                    _statusLabel.Text = string.Format("TP 파일 {0}개 로드됨", tps.Count);
                    return;
                }
                if (lss.Count > 0 && tps.Count == 0)
                {
                    _tabs.SelectedIndex = 1;
                    _ls2tpMultiInputs = lss.ToArray();
                    _ls2tpInput.Text = string.Join("; ", _ls2tpMultiInputs);
                    _statusLabel.Text = string.Format("LS 파일 {0}개 로드됨", lss.Count);
                    return;
                }
            }

            string p = items[0];
            if (Directory.Exists(p))
            {
                if (_tabs.SelectedIndex == 1)
                {
                    _ls2tpMultiInputs = null;
                    _ls2tpInput.Text = p;
                }
                else
                {
                    _tabs.SelectedIndex = 0;
                    _tp2lsMultiInputs = null;
                    _tp2lsInput.Text = p;
                }
                _statusLabel.Text = "폴더 로드됨: " + p;
            }
            else if (File.Exists(p))
            {
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (_tabs.SelectedIndex == 2)
                {
                    InspectFile(p);
                }
                else if (ext == ".tp")
                {
                    _tabs.SelectedIndex = 0;
                    _tp2lsMultiInputs = null;
                    _tp2lsInput.Text = p;
                }
                else if (ext == ".ls")
                {
                    _tabs.SelectedIndex = 1;
                    _ls2tpMultiInputs = null;
                    _ls2tpInput.Text = p;
                }
                else
                {
                    _tabs.SelectedIndex = 2;
                    InspectFile(p);
                }
                _statusLabel.Text = "파일 로드됨: " + p;
            }
        }

        private string[] CollectInputFiles(string inputText, string[] multiInputs, string searchPattern, out bool isBatch)
        {
            if (multiInputs != null && multiInputs.Length > 0)
            {
                List<string> valid = new List<string>();
                foreach (string f in multiInputs)
                {
                    if (File.Exists(f)) valid.Add(f);
                }
                isBatch = valid.Count > 1;
                return valid.ToArray();
            }

            string input = (inputText ?? "").Trim();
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
                return new string[] { input };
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
            _tp2lsBtnOpenFolder.Enabled = false;
            _tp2lsBtnSaveSelected.Enabled = false;
            _tp2lsBtnSaveAll.Enabled = false;

            string outputText = _tp2lsOutput.Text.Trim();
            string outDir = ResolveSaveDirectory(outputText, Path.GetDirectoryName(files[0]));
            if (!string.IsNullOrEmpty(outDir) && Directory.Exists(outDir))
            {
                SaveDefaultSaveDir(outDir);
            }

            string cmtDir = null;
            if (_tp2lsAutoComments.Checked)
            {
                cmtDir = !string.IsNullOrWhiteSpace(_tp2lsCommentsDir.Text)
                    ? _tp2lsCommentsDir.Text.Trim()
                    : ResolveSourceFolder(_tp2lsInput.Text, _tp2lsMultiInputs);
            }
            CommentTable comments = cmtDir != null ? CommentTable.LoadFromDirectory(cmtDir) : null;
            if (comments != null && comments.TotalCount > 0)
            {
                _tp2lsLog.AppendText(string.Format("[주석 로드] {0}개 항목 ({1})\r\n", comments.TotalCount, cmtDir));
            }

            _tp2lsProgress.Minimum = 0;
            _tp2lsProgress.Maximum = Math.Max(1, files.Length);
            _tp2lsProgress.Value = 0;

            bool autoSave = _tp2lsAutoSave.Checked;
            if (autoSave && isBatch)
            {
                Directory.CreateDirectory(outDir);
            }

            int ok = 0, fail = 0;
            foreach (string f in files)
            {
                string name = Path.GetFileName(f);
                string outFileName = Path.GetFileNameWithoutExtension(f) + ".ls";
                try
                {
                    byte[] tpBytes = File.ReadAllBytes(f);
                    List<string> warns;
                    string ls = TpToLs.Convert(tpBytes, comments, out warns);
                    int lsByteLen = Encoding.UTF8.GetByteCount(ls);

                    ConvertedItem item = new ConvertedItem
                    {
                        SourcePath = f,
                        OutputFileName = outFileName,
                        SourceSize = tpBytes.Length,
                        OutputSize = lsByteLen,
                        LsContent = ls,
                        Warnings = warns ?? new List<string>()
                    };

                    if (autoSave)
                    {
                        string dst = isBatch
                            ? Path.Combine(outDir, outFileName)
                            : ResolveSingleOutputFilePath(outputText, f, ".ls");
                        EnsureParentDirectory(dst);
                        File.WriteAllText(dst, ls, new UTF8Encoding(false));
                        item.SavedPath = dst;
                        _tp2lsLastSavedPath = isBatch ? outDir : dst;
                    }

                    _tp2lsResults.Add(item);

                    ListViewItem lvi = new ListViewItem(item.OutputFileName);
                    lvi.SubItems.Add(string.Format("{0} B → {1} B", item.SourceSize, item.OutputSize));
                    lvi.SubItems.Add(item.SavedPath != null ? "저장됨" : "다운로드 대기");
                    lvi.Tag = item;
                    _tp2lsResultList.Items.Add(lvi);

                    ok++;
                    string wTag = item.Warnings.Count > 0 ? string.Format(" [경고 {0}건]", item.Warnings.Count) : "";
                    string destInfo = item.SavedPath != null ? (" -> " + item.SavedPath) : " (다운로드 대기)";
                    _tp2lsLog.AppendText(string.Format("[OK]   {0,-28} ({1,5} B -> {2,6} B){3}{4}\r\n",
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

            if (_tp2lsResults.Count > 0)
            {
                _tp2lsResultList.Items[0].Selected = true;
                _tp2lsBtnDownload.Enabled = true;
                _tp2lsBtnSaveSelected.Enabled = true;
                _tp2lsBtnSaveAll.Enabled = true;
                _tp2lsBtnOpenFolder.Enabled = !string.IsNullOrEmpty(_tp2lsLastSavedPath);
            }

            string summary = autoSave
                ? string.Format("완료: {0}/{1}개 변환 및 저장 성공 ({2}건 실패) -> {3}", ok, files.Length, fail, _tp2lsLastSavedPath ?? outDir)
                : string.Format("완료: {0}/{1}개 변환 성공 ({2}건 실패) — [LS 파일 다운로드] 버튼으로 저장하세요.", ok, files.Length, fail);
            _tp2lsLog.AppendText("\r\n" + summary + "\r\n");
            _statusLabel.Text = summary;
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
            _tp2lsPreviewLabel.Text = "변환 결과 미리보기 — " + item.OutputFileName + (item.SavedPath != null ? "  [" + item.SavedPath + "]" : "  [미저장]");
            _tp2lsPreview.Text = item.LsContent ?? "";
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
                        if (!string.IsNullOrEmpty(savedDir))
                        {
                            _tp2lsOutput.Text = savedDir;
                            SaveDefaultSaveDir(savedDir);
                        }
                        RefreshListItemStatus(_tp2lsResultList, item, "저장됨");
                        OnTp2LsResultSelected();
                        _tp2lsBtnOpenFolder.Enabled = true;
                        _statusLabel.Text = string.Format("LS 파일 저장 완료: {0} ({1} bytes)", sfd.FileName, item.OutputSize);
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
            if (!forceFolderBatch && _tp2lsResults.Count == 1)
            {
                DownloadSingleTp2LsItem();
                return;
            }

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
            if (!string.IsNullOrEmpty(outDir) && Directory.Exists(outDir))
            {
                SaveDefaultSaveDir(outDir);
            }

            LsCompileOptions opts = new LsCompileOptions
            {
                LongName = _ls2tpLongName.Checked ? (bool?)true : null,
                Uncompressed = _ls2tpUncompressed.Checked,
                StrictMode = _ls2tpStrictMode.Checked
            };

            _ls2tpProgress.Minimum = 0;
            _ls2tpProgress.Maximum = Math.Max(1, files.Length);
            _ls2tpProgress.Value = 0;

            bool autoSave = _ls2tpAutoSave.Checked;
            if (autoSave && isBatch)
            {
                Directory.CreateDirectory(outDir);
            }

            int ok = 0, skipped = 0, fail = 0;
            foreach (string f in files)
            {
                string name = Path.GetFileName(f);
                string text;
                try
                {
                    text = File.ReadAllText(f, Encoding.UTF8);
                }
                catch (Exception ex)
                {
                    fail++;
                    _ls2tpLog.AppendText(string.Format("[FAIL] {0}: {1}\r\n", name, ex.Message));
                    _ls2tpProgress.Value = Math.Min(_ls2tpProgress.Maximum, _ls2tpProgress.Value + 1);
                    continue;
                }

                if (isBatch && _ls2tpSkipNonProg.Checked && !LsToTp.IsProgramLs(text))
                {
                    skipped++;
                    _ls2tpLog.AppendText(string.Format("[SKIP] {0,-28} (비프로그램 .ls 파일)\r\n", name));
                    _ls2tpProgress.Value = Math.Min(_ls2tpProgress.Maximum, _ls2tpProgress.Value + 1);
                    continue;
                }

                string outFileName = Path.GetFileNameWithoutExtension(f) + ".tp";
                try
                {
                    List<string> warns;
                    byte[] raw = LsToTp.CompileRaw(text, opts, out warns);
                    byte[] tp = opts.Uncompressed ? raw : Lzss.Compress(raw);

                    ConvertedItem item = new ConvertedItem
                    {
                        SourcePath = f,
                        OutputFileName = outFileName,
                        SourceSize = Encoding.UTF8.GetByteCount(text),
                        RawSize = raw.Length,
                        OutputSize = tp.Length,
                        LsContent = text,
                        TpBytes = tp,
                        Warnings = warns ?? new List<string>()
                    };

                    if (autoSave)
                    {
                        string dst = isBatch
                            ? Path.Combine(outDir, outFileName)
                            : ResolveSingleOutputFilePath(outputText, f, ".tp");
                        EnsureParentDirectory(dst);
                        File.WriteAllBytes(dst, tp);
                        item.SavedPath = dst;
                        _ls2tpLastSavedPath = isBatch ? outDir : dst;
                    }

                    _ls2tpResults.Add(item);

                    double ratio = raw.Length > 0 ? (100.0 * tp.Length / raw.Length) : 100.0;
                    ListViewItem lvi = new ListViewItem(item.OutputFileName);
                    lvi.SubItems.Add(string.Format("{0} B → {1} B", item.SourceSize, item.OutputSize));
                    lvi.SubItems.Add(string.Format("{0:0.0}%", ratio));
                    lvi.SubItems.Add(item.SavedPath != null ? "저장됨" : "다운로드 대기");
                    lvi.Tag = item;
                    _ls2tpResultList.Items.Add(lvi);

                    ok++;
                    string wTag = item.Warnings.Count > 0 ? string.Format(" [호환 {0}건]", item.Warnings.Count) : "";
                    string destInfo = item.SavedPath != null ? (" -> " + item.SavedPath) : " (다운로드 대기)";
                    _ls2tpLog.AppendText(string.Format("[OK]   {0,-28} LS {1,6} B -> RAW {2,5} B -> TP {3,5} B ({4:0.0}%){5}{6}\r\n",
                        name, item.SourceSize, raw.Length, tp.Length, ratio, wTag, destInfo));
                    foreach (string w in item.Warnings) _ls2tpLog.AppendText("       ! " + w + "\r\n");
                }
                catch (Exception ex)
                {
                    fail++;
                    _ls2tpLog.AppendText(string.Format("[FAIL] {0}: {1}\r\n", name, ex.Message));
                }

                _ls2tpProgress.Value = Math.Min(_ls2tpProgress.Maximum, _ls2tpProgress.Value + 1);
                Application.DoEvents();
            }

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
                ? string.Format("완료: {0}개 변환 및 저장 성공, {1}개 건너뜀, {2}건 실패 -> {3}", ok, skipped, fail, _ls2tpLastSavedPath ?? outDir)
                : string.Format("완료: {0}개 변환 성공, {1}개 건너뜀, {2}건 실패 — [TP 파일 다운로드] 버튼으로 저장하세요.", ok, skipped, fail);
            _ls2tpLog.AppendText("\r\n" + summary + "\r\n");
            _statusLabel.Text = summary;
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
                        if (!string.IsNullOrEmpty(savedDir))
                        {
                            _ls2tpOutput.Text = savedDir;
                            SaveDefaultSaveDir(savedDir);
                        }
                        RefreshListItemStatus(_ls2tpResultList, item, "저장됨");
                        _ls2tpBtnOpenFolder.Enabled = true;
                        _statusLabel.Text = string.Format("TP 파일 저장 완료: {0} ({1} bytes)", sfd.FileName, item.TpBytes.Length);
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
            if (!forceFolderBatch && _ls2tpResults.Count == 1)
            {
                DownloadSingleLs2TpItem();
                return;
            }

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

            _tabs.SelectedIndex = 2;
            if (!string.IsNullOrEmpty(item.SavedPath) && File.Exists(item.SavedPath))
            {
                InspectFile(item.SavedPath);
            }
            else if (item.TpBytes != null)
            {
                InspectTpBytes(item.TpBytes, item.OutputFileName, item.SourcePath);
            }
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
                string hintDir = !string.IsNullOrEmpty(sourceDirHint) ? Path.GetDirectoryName(sourceDirHint) : null;
                CommentTable comments = (_inspUseComments.Checked && !string.IsNullOrEmpty(hintDir) && Directory.Exists(hintDir))
                    ? CommentTable.LoadFromDirectory(hintDir)
                    : null;
                string ls = TpToLs.Convert(tpBytes, comments);

                AddMeta("파일 형식", "FANUC Binary (.tp)");
                AddMeta("프로그램명", p.ProgName);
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
                if (comments != null) AddMeta("주석 테이블", comments.TotalCount + " 항목 적용됨");

                _inspCode.Text = ls;
                _inspCurrentLs = ls;
                _inspSaveLs.Enabled = true;
                _inspSaveTp.Enabled = true;
                _inspOpenFolder.Enabled = File.Exists(displayName);
                _statusLabel.Text = "TP 분석 완료: " + Path.GetFileName(displayName);
            }
            catch (Exception ex)
            {
                MessageBox.Show("TP 분석 오류:\r\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void InspectFile(string filePath)
        {
            _inspPath.Text = filePath;
            _inspCurrentFile = filePath;
            _inspLastSavedPath = null;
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
                    _inspCode.Text = text;
                    _inspCurrentLs = text;
                    if (LsToTp.IsProgramLs(text))
                    {
                        byte[] raw = LsToTp.CompileRaw(text, null);
                        byte[] tp = Lzss.Compress(raw);
                        _inspCurrentTpBytes = tp;
                        ParsedTp p = TpToLs.Parse(raw);

                        AddMeta("파일 형식", "FANUC ASCII (.ls)");
                        AddMeta("프로그램명", p.ProgName);
                        AddMeta("서브타입", string.IsNullOrEmpty(p.SubTypeName) ? "일반 TP" : p.SubTypeName);
                        AddMeta("LS 크기", Encoding.UTF8.GetByteCount(text) + " bytes");
                        AddMeta("컴파일 RAW", raw.Length + " bytes");
                        AddMeta("예상 TP 크기", tp.Length + " bytes");
                        AddMeta("명령어 수", p.Instructions.Count + " 줄");
                        AddMeta("티칭 좌표 수", p.PositionCount + " 개");
                        AddMeta("OWNER", p.Attr.Owner);
                        AddMeta("PROTECT", p.Attr.Protect);
                        AddMeta("DEFAULT_GROUP", p.Attr.DefaultGroup);

                        _inspSaveLs.Enabled = true;
                        _inspSaveTp.Enabled = true;
                        _statusLabel.Text = "LS 분석 및 컴파일 검증 완료: " + Path.GetFileName(filePath);
                    }
                    else
                    {
                        AddMeta("파일 형식", "비프로그램 텍스트 (.ls)");
                        AddMeta("파일 크기", Encoding.UTF8.GetByteCount(text) + " bytes");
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
            using (SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "LS 파일 다운로드 (저장 위치 선택)",
                Filter = "FANUC LS 파일 (*.ls)|*.ls|모든 파일 (*.*)|*.*",
                FileName = Path.GetFileNameWithoutExtension(_inspCurrentFile ?? "program") + ".ls",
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
                        _statusLabel.Text = "LS 다운로드 완료: " + sfd.FileName;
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
            using (SaveFileDialog sfd = new SaveFileDialog
            {
                Title = "TP 파일 다운로드 (저장 위치 선택)",
                Filter = "FANUC TP 파일 (*.tp)|*.tp|모든 파일 (*.*)|*.*",
                FileName = Path.GetFileNameWithoutExtension(_inspCurrentFile ?? "program") + ".tp",
                InitialDirectory = Directory.Exists(_defaultSaveDir) ? _defaultSaveDir : GetSystemDownloadsDir()
            })
            {
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        byte[] tp = _inspCurrentTpBytes ?? LsToTp.Convert(_inspCurrentLs, null);
                        EnsureParentDirectory(sfd.FileName);
                        File.WriteAllBytes(sfd.FileName, tp);
                        _inspLastSavedPath = sfd.FileName;
                        string dir = Path.GetDirectoryName(sfd.FileName);
                        if (!string.IsNullOrEmpty(dir)) SaveDefaultSaveDir(dir);
                        _inspOpenFolder.Enabled = true;
                        _statusLabel.Text = string.Format("TP 다운로드 완료: {0} ({1} bytes)", sfd.FileName, tp.Length);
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
