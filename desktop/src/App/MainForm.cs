using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;
using FanucConverter.Core;

namespace FanucConverter.App
{
    public class MainForm : Form
    {
        private static readonly Color ColHeaderBg = Color.FromArgb(26, 32, 44);
        private static readonly Color ColAccent = Color.FromArgb(245, 166, 35);
        private static readonly Color ColAccentDark = Color.FromArgb(212, 136, 18);
        private static readonly Color ColBg = Color.FromArgb(245, 247, 250);
        private static readonly Color ColCard = Color.White;
        private static readonly Color ColBorder = Color.FromArgb(220, 226, 234);
        private static readonly Color ColText = Color.FromArgb(30, 38, 50);
        private static readonly Color ColMuted = Color.FromArgb(100, 112, 130);
        private static readonly Color ColCodeBg = Color.FromArgb(24, 28, 36);
        private static readonly Color ColCodeFg = Color.FromArgb(230, 237, 243);

        private TabControl _tabs;

        // Tab 1: TP -> LS
        private TextBox _tp2lsInput;
        private TextBox _tp2lsOutput;
        private CheckBox _tp2lsAutoComments;
        private TextBox _tp2lsCommentsDir;
        private Button _tp2lsBtnCommentsDir;
        private ProgressBar _tp2lsProgress;
        private TextBox _tp2lsLog;
        private TextBox _tp2lsPreview;

        // Tab 2: LS -> TP
        private TextBox _ls2tpInput;
        private TextBox _ls2tpOutput;
        private CheckBox _ls2tpSkipNonProg;
        private CheckBox _ls2tpLongName;
        private CheckBox _ls2tpUncompressed;
        private CheckBox _ls2tpStrictMode;
        private ProgressBar _ls2tpProgress;
        private TextBox _ls2tpLog;

        // Tab 3: Inspector
        private TextBox _inspPath;
        private CheckBox _inspUseComments;
        private ListView _inspMeta;
        private TextBox _inspCode;
        private Button _inspSaveLs;
        private Button _inspSaveTp;
        private string _inspCurrentLs;
        private string _inspCurrentFile;

        private Label _statusLabel;

        public MainForm(string initialFile)
        {
            Text = "FANUC TP ↔ LS 변환기 v1.1 (범용 에디션)";
            Size = new Size(980, 720);
            MinimumSize = new Size(860, 620);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = ColBg;
            Font = new Font("Malgun Gothic", 9.5f, FontStyle.Regular);
            AllowDrop = true;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }

            BuildUi();

            DragEnter += OnFormDragEnter;
            DragDrop += OnFormDragDrop;

            if (!string.IsNullOrEmpty(initialFile) && File.Exists(initialFile))
            {
                _tabs.SelectedIndex = 2;
                InspectFile(initialFile);
            }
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
                Location = new Point(18, 10)
            };
            Label lblSub = new Label
            {
                Text = "FANUC R-30iA / R-30iB Teach Pendant 바이너리(.tp) ↔ ASCII(.ls) 양방향 변환 · 구조 분석",
                ForeColor = Color.FromArgb(180, 192, 210),
                Font = new Font("Malgun Gothic", 8.8f),
                AutoSize = true,
                Location = new Point(20, 39)
            };
            Label lblBadge = new Label
            {
                Text = "v1.1.0",
                ForeColor = ColHeaderBg,
                BackColor = ColAccent,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Size = new Size(54, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(header.Width - 76, 20)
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
                Text = "준비됨  |  .tp 또는 .ls 파일·폴더를 창으로 드래그 앤 드롭할 수 있습니다."
            };
            statusBar.Controls.Add(_statusLabel);

            // Tabs
            Panel body = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 12, 14, 10),
                BackColor = ColBg
            };

            _tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = new Font("Malgun Gothic", 9.8f, FontStyle.Bold),
                Padding = new Point(16, 6)
            };

            TabPage tabTp2Ls = new TabPage("  TP → LS 변환  ") { BackColor = ColBg, Padding = new Padding(10) };
            TabPage tabLs2Tp = new TabPage("  LS → TP 변환  ") { BackColor = ColBg, Padding = new Padding(10) };
            TabPage tabInspector = new TabPage("  파일 분석 & 미리보기  ") { BackColor = ColBg, Padding = new Padding(10) };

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

        private Button MakeButton(string text, bool primary, int width)
        {
            Button btn = new Button
            {
                Text = text,
                Width = width,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Malgun Gothic", 9.2f, primary ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand,
                BackColor = primary ? ColAccent : Color.White,
                ForeColor = primary ? Color.FromArgb(22, 26, 34) : ColText
            };
            btn.FlatAppearance.BorderColor = primary ? ColAccentDark : ColBorder;
            btn.FlatAppearance.BorderSize = 1;
            return btn;
        }

        private void BuildTp2LsTab(TabPage page)
        {
            Panel topCard = new Panel
            {
                Dock = DockStyle.Top,
                Height = 178,
                BackColor = ColCard,
                Padding = new Padding(14),
                BorderStyle = BorderStyle.FixedSingle
            };

            int y = 14;
            Label lIn = new Label { Text = "입력 (.tp 파일 또는 폴더)", Location = new Point(14, y + 5), Width = 160, ForeColor = ColText, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };
            _tp2lsInput = new TextBox { Location = new Point(178, y + 2), Width = 470, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Malgun Gothic", 9.2f) };
            Button bFile = MakeButton("파일 선택", false, 84);
            bFile.Location = new Point(656, y);
            bFile.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bFile.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog { Filter = "FANUC TP 파일 (*.tp)|*.tp|모든 파일 (*.*)|*.*", Title = "변환할 .tp 파일 선택" })
                {
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        _tp2lsInput.Text = ofd.FileName;
                        if (string.IsNullOrWhiteSpace(_tp2lsOutput.Text))
                            _tp2lsOutput.Text = Path.ChangeExtension(ofd.FileName, ".ls");
                    }
                }
            };
            Button bDir = MakeButton("폴더 선택", false, 84);
            bDir.Location = new Point(746, y);
            bDir.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bDir.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = ".tp 파일들이 있는 폴더를 선택하세요." })
                {
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        _tp2lsInput.Text = fbd.SelectedPath;
                        if (string.IsNullOrWhiteSpace(_tp2lsOutput.Text))
                            _tp2lsOutput.Text = Path.Combine(fbd.SelectedPath, "converted_ls");
                    }
                }
            };

            y += 40;
            Label lOut = new Label { Text = "출력 (.ls 파일 또는 폴더)", Location = new Point(14, y + 5), Width = 160, ForeColor = ColText, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };
            _tp2lsOutput = new TextBox { Location = new Point(178, y + 2), Width = 560, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Malgun Gothic", 9.2f) };
            Button bOutDir = MakeButton("경로 지정", false, 84);
            bOutDir.Location = new Point(746, y);
            bOutDir.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bOutDir.Click += (s, e) =>
            {
                if (File.Exists(_tp2lsInput.Text))
                {
                    using (SaveFileDialog sfd = new SaveFileDialog { Filter = "FANUC LS 파일 (*.ls)|*.ls", FileName = Path.GetFileNameWithoutExtension(_tp2lsInput.Text) + ".ls" })
                    {
                        if (sfd.ShowDialog() == DialogResult.OK) _tp2lsOutput.Text = sfd.FileName;
                    }
                }
                else
                {
                    using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "출력 .ls 파일을 저장할 폴더를 선택하세요." })
                    {
                        if (fbd.ShowDialog() == DialogResult.OK) _tp2lsOutput.Text = fbd.SelectedPath;
                    }
                }
            };

            y += 40;
            _tp2lsAutoComments = new CheckBox
            {
                Text = "백업 폴더 주석 자동 복원 (numreg.vr / posreg.vr / sysvars.sv / summary.dg)",
                Checked = true,
                AutoSize = true,
                Location = new Point(14, y + 3),
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 9f)
            };
            _tp2lsCommentsDir = new TextBox
            {
                Location = new Point(495, y + 1),
                Width = 243,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Font = new Font("Malgun Gothic", 8.8f)
            };
            _tp2lsBtnCommentsDir = MakeButton("주석 폴더", false, 84);
            _tp2lsBtnCommentsDir.Location = new Point(746, y - 2);
            _tp2lsBtnCommentsDir.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _tp2lsBtnCommentsDir.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "주석 백업 파일(.vr/.sv/summary.dg)이 있는 폴더 선택 (비우면 입력 폴더 자동 사용)" })
                {
                    if (fbd.ShowDialog() == DialogResult.OK) _tp2lsCommentsDir.Text = fbd.SelectedPath;
                }
            };

            y += 42;
            Button btnRun = MakeButton("▶  TP → LS 변환 실행", true, 190);
            btnRun.Height = 36;
            btnRun.Location = new Point(14, y);
            btnRun.Click += (s, e) => RunTp2Ls();

            _tp2lsProgress = new ProgressBar
            {
                Location = new Point(216, y + 6),
                Width = 614,
                Height = 24,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            topCard.Controls.AddRange(new Control[]
            {
                lIn, _tp2lsInput, bFile, bDir,
                lOut, _tp2lsOutput, bOutDir,
                _tp2lsAutoComments, _tp2lsCommentsDir, _tp2lsBtnCommentsDir,
                btnRun, _tp2lsProgress
            });

            // Split container for log + preview
            SplitContainer split = new SplitContainer
            {
                Size = new Size(900, 400),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                BackColor = ColBg
            };
            split.Panel1MinSize = 180;
            split.Panel2MinSize = 220;
            split.SplitterDistance = 360;

            Panel pLog = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 4, 0) };
            Label lblLog = new Label { Text = "변환 로그", Dock = DockStyle.Top, Height = 22, ForeColor = ColMuted, Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold) };
            _tp2lsLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9f),
                BackColor = Color.White,
                ForeColor = ColText
            };
            pLog.Controls.Add(_tp2lsLog);
            pLog.Controls.Add(lblLog);

            Panel pPrev = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 10, 0, 0) };
            Label lblPrev = new Label { Text = "마지막 변환 결과 미리보기 (.ls)", Dock = DockStyle.Top, Height = 22, ForeColor = ColMuted, Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold) };
            _tp2lsPreview = new TextBox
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
            pPrev.Controls.Add(_tp2lsPreview);
            pPrev.Controls.Add(lblPrev);

            split.Panel1.Controls.Add(pLog);
            split.Panel2.Controls.Add(pPrev);

            page.Controls.Add(split);
            page.Controls.Add(topCard);
        }

        private void BuildLs2TpTab(TabPage page)
        {
            Panel topCard = new Panel
            {
                Dock = DockStyle.Top,
                Height = 178,
                BackColor = ColCard,
                Padding = new Padding(14),
                BorderStyle = BorderStyle.FixedSingle
            };

            int y = 14;
            Label lIn = new Label { Text = "입력 (.ls 파일 또는 폴더)", Location = new Point(14, y + 5), Width = 160, ForeColor = ColText, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };
            _ls2tpInput = new TextBox { Location = new Point(178, y + 2), Width = 470, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Malgun Gothic", 9.2f) };
            Button bFile = MakeButton("파일 선택", false, 84);
            bFile.Location = new Point(656, y);
            bFile.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bFile.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog { Filter = "FANUC LS 파일 (*.ls)|*.ls|모든 파일 (*.*)|*.*", Title = "변환할 .ls 파일 선택" })
                {
                    if (ofd.ShowDialog() == DialogResult.OK)
                    {
                        _ls2tpInput.Text = ofd.FileName;
                        if (string.IsNullOrWhiteSpace(_ls2tpOutput.Text))
                            _ls2tpOutput.Text = Path.ChangeExtension(ofd.FileName, ".tp");
                    }
                }
            };
            Button bDir = MakeButton("폴더 선택", false, 84);
            bDir.Location = new Point(746, y);
            bDir.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bDir.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = ".ls 파일들이 있는 폴더를 선택하세요." })
                {
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        _ls2tpInput.Text = fbd.SelectedPath;
                        if (string.IsNullOrWhiteSpace(_ls2tpOutput.Text))
                            _ls2tpOutput.Text = Path.Combine(fbd.SelectedPath, "converted_tp");
                    }
                }
            };

            y += 40;
            Label lOut = new Label { Text = "출력 (.tp 파일 또는 폴더)", Location = new Point(14, y + 5), Width = 160, ForeColor = ColText, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };
            _ls2tpOutput = new TextBox { Location = new Point(178, y + 2), Width = 560, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Malgun Gothic", 9.2f) };
            Button bOutDir = MakeButton("경로 지정", false, 84);
            bOutDir.Location = new Point(746, y);
            bOutDir.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bOutDir.Click += (s, e) =>
            {
                if (File.Exists(_ls2tpInput.Text))
                {
                    using (SaveFileDialog sfd = new SaveFileDialog { Filter = "FANUC TP 파일 (*.tp)|*.tp", FileName = Path.GetFileNameWithoutExtension(_ls2tpInput.Text) + ".tp" })
                    {
                        if (sfd.ShowDialog() == DialogResult.OK) _ls2tpOutput.Text = sfd.FileName;
                    }
                }
                else
                {
                    using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "출력 .tp 파일을 저장할 폴더를 선택하세요." })
                    {
                        if (fbd.ShowDialog() == DialogResult.OK) _ls2tpOutput.Text = fbd.SelectedPath;
                    }
                }
            };

            y += 40;
            _ls2tpSkipNonProg = new CheckBox
            {
                Text = "로그성 .ls 제외",
                Checked = true,
                AutoSize = true,
                Location = new Point(14, y + 3),
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 9f)
            };
            _ls2tpLongName = new CheckBox
            {
                Text = "장문 헤더 (38B)",
                Checked = false,
                AutoSize = true,
                Location = new Point(145, y + 3),
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 9f)
            };
            _ls2tpUncompressed = new CheckBox
            {
                Text = "비압축 RAW 출력",
                Checked = false,
                AutoSize = true,
                Location = new Point(280, y + 3),
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 9f)
            };
            _ls2tpStrictMode = new CheckBox
            {
                Text = "엄격 모드 (비표준 옵션 구문 시 오류 발생 / 해제 시 범용 호환)",
                Checked = false,
                AutoSize = true,
                Location = new Point(425, y + 3),
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 9f)
            };

            y += 42;
            Button btnRun = MakeButton("▶  LS → TP 컴파일 실행", true, 190);
            btnRun.Height = 36;
            btnRun.Location = new Point(14, y);
            btnRun.Click += (s, e) => RunLs2Tp();

            _ls2tpProgress = new ProgressBar
            {
                Location = new Point(216, y + 6),
                Width = 614,
                Height = 24,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            topCard.Controls.AddRange(new Control[]
            {
                lIn, _ls2tpInput, bFile, bDir,
                lOut, _ls2tpOutput, bOutDir,
                _ls2tpSkipNonProg, _ls2tpLongName, _ls2tpUncompressed, _ls2tpStrictMode,
                btnRun, _ls2tpProgress
            });

            Panel logWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 0) };
            Label lblLog = new Label { Text = "컴파일 로그 (파일별 원본 / LZSS 압축 크기 및 결과)", Dock = DockStyle.Top, Height = 22, ForeColor = ColMuted, Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold) };
            _ls2tpLog = new TextBox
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
            logWrap.Controls.Add(_ls2tpLog);
            logWrap.Controls.Add(lblLog);

            page.Controls.Add(logWrap);
            page.Controls.Add(topCard);
        }

        private void BuildInspectorTab(TabPage page)
        {
            Panel topCard = new Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                BackColor = ColCard,
                Padding = new Padding(12),
                BorderStyle = BorderStyle.FixedSingle
            };

            Label lbl = new Label { Text = "분석 파일 (.tp / .ls)", Location = new Point(12, 20), Width = 130, ForeColor = ColText, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };
            _inspPath = new TextBox { Location = new Point(144, 17), Width = 380, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Malgun Gothic", 9.2f) };
            Button btnOpen = MakeButton("파일 열기", false, 84);
            btnOpen.Location = new Point(530, 14);
            btnOpen.Anchor = AnchorStyles.Top | AnchorStyles.Right;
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
                AutoSize = true,
                Location = new Point(622, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Font = new Font("Malgun Gothic", 8.8f)
            };
            _inspUseComments.CheckedChanged += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_inspCurrentFile) && File.Exists(_inspCurrentFile))
                    InspectFile(_inspCurrentFile);
            };

            _inspSaveLs = MakeButton("LS 저장", false, 72);
            _inspSaveLs.Location = new Point(706, 14);
            _inspSaveLs.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _inspSaveLs.Enabled = false;
            _inspSaveLs.Click += (s, e) => SaveInspectorAsLs();

            _inspSaveTp = MakeButton("TP 저장", true, 72);
            _inspSaveTp.Location = new Point(784, 14);
            _inspSaveTp.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _inspSaveTp.Enabled = false;
            _inspSaveTp.Click += (s, e) => SaveInspectorAsTp();

            topCard.Controls.AddRange(new Control[] { lbl, _inspPath, btnOpen, _inspUseComments, _inspSaveLs, _inspSaveTp });

            SplitContainer split = new SplitContainer
            {
                Size = new Size(900, 450),
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                BackColor = ColBg
            };
            split.Panel1MinSize = 180;
            split.Panel2MinSize = 260;
            split.SplitterDistance = 285;

            Panel leftWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 4, 0) };
            Label lMeta = new Label { Text = "바이너리 헤더 & 속성 분석", Dock = DockStyle.Top, Height = 22, ForeColor = ColMuted, Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold) };
            _inspMeta = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                Font = new Font("Malgun Gothic", 9f),
                BackColor = Color.White
            };
            _inspMeta.Columns.Add("항목", 112);
            _inspMeta.Columns.Add("값", 160);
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

        private void OnFormDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void OnFormDragDrop(object sender, DragEventArgs e)
        {
            string[] items = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (items == null || items.Length == 0) return;
            string p = items[0];

            if (Directory.Exists(p))
            {
                if (_tabs.SelectedIndex == 1)
                {
                    _ls2tpInput.Text = p;
                    _ls2tpOutput.Text = Path.Combine(p, "converted_tp");
                }
                else
                {
                    _tabs.SelectedIndex = 0;
                    _tp2lsInput.Text = p;
                    _tp2lsOutput.Text = Path.Combine(p, "converted_ls");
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
                    _tp2lsInput.Text = p;
                    _tp2lsOutput.Text = Path.ChangeExtension(p, ".ls");
                    InspectFile(p);
                    _tabs.SelectedIndex = 0;
                }
                else if (ext == ".ls")
                {
                    _tabs.SelectedIndex = 1;
                    _ls2tpInput.Text = p;
                    _ls2tpOutput.Text = Path.ChangeExtension(p, ".tp");
                }
                else
                {
                    _tabs.SelectedIndex = 2;
                    InspectFile(p);
                }
                _statusLabel.Text = "파일 로드됨: " + p;
            }
        }

        private void RunTp2Ls()
        {
            string input = _tp2lsInput.Text.Trim();
            string output = _tp2lsOutput.Text.Trim();

            if (string.IsNullOrEmpty(input) || (!File.Exists(input) && !Directory.Exists(input)))
            {
                MessageBox.Show("유효한 입력 .tp 파일 또는 폴더를 선택하세요.", "입력 오류", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _tp2lsLog.Clear();
            _tp2lsPreview.Clear();

            string cmtDir = null;
            if (_tp2lsAutoComments.Checked)
            {
                cmtDir = !string.IsNullOrWhiteSpace(_tp2lsCommentsDir.Text)
                    ? _tp2lsCommentsDir.Text.Trim()
                    : (Directory.Exists(input) ? input : Path.GetDirectoryName(input));
            }
            CommentTable comments = cmtDir != null ? CommentTable.LoadFromDirectory(cmtDir) : null;
            if (comments != null && comments.TotalCount > 0)
            {
                _tp2lsLog.AppendText(string.Format("[주석 로드] {0}개 항목 ({1})\r\n", comments.TotalCount, cmtDir));
            }

            if (Directory.Exists(input))
            {
                string outDir = string.IsNullOrEmpty(output) ? Path.Combine(input, "converted_ls") : output;
                Directory.CreateDirectory(outDir);
                string[] files = Directory.GetFiles(input, "*.tp");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                _tp2lsProgress.Minimum = 0;
                _tp2lsProgress.Maximum = Math.Max(1, files.Length);
                _tp2lsProgress.Value = 0;

                int ok = 0, fail = 0;
                string lastLs = "";
                foreach (string f in files)
                {
                    string name = Path.GetFileName(f);
                    string dst = Path.Combine(outDir, Path.GetFileNameWithoutExtension(f) + ".ls");
                    try
                    {
                        byte[] tpBytes = File.ReadAllBytes(f);
                        List<string> warns;
                        string ls = TpToLs.Convert(tpBytes, comments, out warns);
                        File.WriteAllText(dst, ls, new UTF8Encoding(false));
                        lastLs = ls;
                        ok++;
                        string wTag = warns.Count > 0 ? string.Format(" [경고 {0}건]", warns.Count) : "";
                        _tp2lsLog.AppendText(string.Format("[OK] {0,-30} ({1,5} B -> {2,6} B){3}\r\n", name, tpBytes.Length, ls.Length, wTag));
                        foreach (string w in warns) _tp2lsLog.AppendText("     ! " + w + "\r\n");
                    }
                    catch (Exception ex)
                    {
                        fail++;
                        _tp2lsLog.AppendText(string.Format("[FAIL] {0}: {1}\r\n", name, ex.Message));
                    }
                    _tp2lsProgress.Value = Math.Min(_tp2lsProgress.Maximum, _tp2lsProgress.Value + 1);
                    Application.DoEvents();
                }
                _tp2lsPreview.Text = lastLs;
                string summary = string.Format("완료: {0}/{1}개 변환 성공 ({2}건 실패) -> {3}", ok, files.Length, fail, outDir);
                _tp2lsLog.AppendText("\r\n" + summary + "\r\n");
                _statusLabel.Text = summary;
            }
            else
            {
                string dst = string.IsNullOrEmpty(output) ? Path.ChangeExtension(input, ".ls") : output;
                if (Directory.Exists(dst)) dst = Path.Combine(dst, Path.GetFileNameWithoutExtension(input) + ".ls");
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                _tp2lsProgress.Maximum = 1;
                _tp2lsProgress.Value = 0;
                try
                {
                    byte[] tpBytes = File.ReadAllBytes(input);
                    List<string> warns;
                    string ls = TpToLs.Convert(tpBytes, comments, out warns);
                    File.WriteAllText(dst, ls, new UTF8Encoding(false));
                    _tp2lsProgress.Value = 1;
                    _tp2lsPreview.Text = ls;
                    string msg = string.Format("[OK] {0} ({1} B) -> {2} ({3} B)", Path.GetFileName(input), tpBytes.Length, dst, ls.Length);
                    _tp2lsLog.AppendText(msg + "\r\n");
                    foreach (string w in warns) _tp2lsLog.AppendText("     ! " + w + "\r\n");
                    _statusLabel.Text = msg;
                }
                catch (Exception ex)
                {
                    _tp2lsLog.AppendText("[FAIL] " + ex.Message + "\r\n");
                    MessageBox.Show("변환 실패:\r\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void RunLs2Tp()
        {
            string input = _ls2tpInput.Text.Trim();
            string output = _ls2tpOutput.Text.Trim();

            if (string.IsNullOrEmpty(input) || (!File.Exists(input) && !Directory.Exists(input)))
            {
                MessageBox.Show("유효한 입력 .ls 파일 또는 폴더를 선택하세요.", "입력 오류", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _ls2tpLog.Clear();
            LsCompileOptions opts = new LsCompileOptions
            {
                LongName = _ls2tpLongName.Checked ? (bool?)true : null,
                Uncompressed = _ls2tpUncompressed.Checked,
                StrictMode = _ls2tpStrictMode.Checked
            };

            if (Directory.Exists(input))
            {
                string outDir = string.IsNullOrEmpty(output) ? Path.Combine(input, "converted_tp") : output;
                Directory.CreateDirectory(outDir);
                string[] files = Directory.GetFiles(input, "*.ls");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                _ls2tpProgress.Minimum = 0;
                _ls2tpProgress.Maximum = Math.Max(1, files.Length);
                _ls2tpProgress.Value = 0;

                int ok = 0, skipped = 0, fail = 0;
                foreach (string f in files)
                {
                    string name = Path.GetFileName(f);
                    string text = File.ReadAllText(f, Encoding.UTF8);
                    if (_ls2tpSkipNonProg.Checked && !LsToTp.IsProgramLs(text))
                    {
                        skipped++;
                        _ls2tpLog.AppendText(string.Format("[SKIP] {0,-30} (비프로그램 .ls 파일)\r\n", name));
                        _ls2tpProgress.Value = Math.Min(_ls2tpProgress.Maximum, _ls2tpProgress.Value + 1);
                        continue;
                    }
                    string dst = Path.Combine(outDir, Path.GetFileNameWithoutExtension(f) + ".tp");
                    try
                    {
                        List<string> warns;
                        byte[] raw = LsToTp.CompileRaw(text, opts, out warns);
                        byte[] tp = opts.Uncompressed ? raw : Lzss.Compress(raw);
                        File.WriteAllBytes(dst, tp);
                        ok++;
                        double ratio = raw.Length > 0 ? (100.0 * tp.Length / raw.Length) : 100.0;
                        string wTag = warns.Count > 0 ? string.Format(" [호환 {0}건]", warns.Count) : "";
                        _ls2tpLog.AppendText(string.Format("[OK]   {0,-30} LS {1,6} B -> RAW {2,5} B -> TP {3,5} B ({4:0.0}%){5}\r\n",
                            name, text.Length, raw.Length, tp.Length, ratio, wTag));
                        foreach (string w in warns) _ls2tpLog.AppendText("       ! " + w + "\r\n");
                    }
                    catch (Exception ex)
                    {
                        fail++;
                        _ls2tpLog.AppendText(string.Format("[FAIL] {0}: {1}\r\n", name, ex.Message));
                    }
                    _ls2tpProgress.Value = Math.Min(_ls2tpProgress.Maximum, _ls2tpProgress.Value + 1);
                    Application.DoEvents();
                }

                string summary = string.Format("완료: {0}개 컴파일 성공, {1}개 건너뜀, {2}건 실패 -> {3}", ok, skipped, fail, outDir);
                _ls2tpLog.AppendText("\r\n" + summary + "\r\n");
                _statusLabel.Text = summary;
            }
            else
            {
                string dst = string.IsNullOrEmpty(output) ? Path.ChangeExtension(input, ".tp") : output;
                if (Directory.Exists(dst)) dst = Path.Combine(dst, Path.GetFileNameWithoutExtension(input) + ".tp");
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                _ls2tpProgress.Maximum = 1;
                _ls2tpProgress.Value = 0;
                try
                {
                    string text = File.ReadAllText(input, Encoding.UTF8);
                    List<string> warns;
                    byte[] raw = LsToTp.CompileRaw(text, opts, out warns);
                    byte[] tp = opts.Uncompressed ? raw : Lzss.Compress(raw);
                    File.WriteAllBytes(dst, tp);
                    _ls2tpProgress.Value = 1;
                    string msg = string.Format("[OK] {0} ({1} B) -> {2} (RAW {3} B / TP {4} B)",
                        Path.GetFileName(input), text.Length, dst, raw.Length, tp.Length);
                    _ls2tpLog.AppendText(msg + "\r\n");
                    foreach (string w in warns) _ls2tpLog.AppendText("     ! " + w + "\r\n");
                    _statusLabel.Text = msg;
                }
                catch (Exception ex)
                {
                    _ls2tpLog.AppendText("[FAIL] " + ex.Message + "\r\n");
                    MessageBox.Show("컴파일 실패:\r\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void AddMeta(string key, string value)
        {
            ListViewItem item = new ListViewItem(key);
            item.SubItems.Add(value ?? "");
            _inspMeta.Items.Add(item);
        }

        private void InspectFile(string filePath)
        {
            _inspPath.Text = filePath;
            _inspCurrentFile = filePath;
            _inspMeta.Items.Clear();
            _inspCode.Clear();
            _inspCurrentLs = null;
            _inspSaveLs.Enabled = false;
            _inspSaveTp.Enabled = false;

            try
            {
                string ext = Path.GetExtension(filePath).ToLowerInvariant();
                if (ext == ".tp")
                {
                    byte[] tpBytes = File.ReadAllBytes(filePath);
                    ParsedTp p = TpToLs.Parse(tpBytes);
                    CommentTable comments = _inspUseComments.Checked
                        ? CommentTable.LoadFromDirectory(Path.GetDirectoryName(filePath))
                        : null;
                    string ls = TpToLs.Convert(tpBytes, comments);

                    AddMeta("파일 형식", "FANUC Binary (.tp)");
                    AddMeta("프로그램명", p.ProgName);
                    AddMeta("서브타입", string.IsNullOrEmpty(p.SubTypeName) ? "일반 TP" : p.SubTypeName);
                    AddMeta("헤더 모드", p.HdrType == 3 ? "장문 (38B)" : "단축 (14B)");
                    AddMeta("압축 크기", tpBytes.Length + " bytes");
                    AddMeta("원본 바이너리", p.Raw.Length + " bytes");
                    AddMeta("LZSS 압축률", string.Format("{0:0.1}%", 100.0 * tpBytes.Length / Math.Max(1, p.Raw.Length)));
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
                    _statusLabel.Text = "TP 분석 완료: " + Path.GetFileName(filePath);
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
                        ParsedTp p = TpToLs.Parse(raw);

                        AddMeta("파일 형식", "FANUC ASCII (.ls)");
                        AddMeta("프로그램명", p.ProgName);
                        AddMeta("서브타입", string.IsNullOrEmpty(p.SubTypeName) ? "일반 TP" : p.SubTypeName);
                        AddMeta("LS 크기", text.Length + " bytes");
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
                        AddMeta("파일 크기", text.Length + " bytes");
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
                Filter = "FANUC LS 파일 (*.ls)|*.ls",
                FileName = Path.GetFileNameWithoutExtension(_inspCurrentFile) + ".ls"
            })
            {
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, _inspCurrentLs, new UTF8Encoding(false));
                    _statusLabel.Text = "LS 저장 완료: " + sfd.FileName;
                }
            }
        }

        private void SaveInspectorAsTp()
        {
            if (string.IsNullOrEmpty(_inspCurrentLs)) return;
            using (SaveFileDialog sfd = new SaveFileDialog
            {
                Filter = "FANUC TP 파일 (*.tp)|*.tp",
                FileName = Path.GetFileNameWithoutExtension(_inspCurrentFile) + ".tp"
            })
            {
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    byte[] tp = LsToTp.Convert(_inspCurrentLs, null);
                    File.WriteAllBytes(sfd.FileName, tp);
                    _statusLabel.Text = string.Format("TP 저장 완료: {0} ({1} bytes)", sfd.FileName, tp.Length);
                }
            }
        }
    }
}
