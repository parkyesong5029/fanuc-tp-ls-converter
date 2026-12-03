using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("FANUC TP <-> LS 변환기 v1.5.0 설치 마법사")]
[assembly: AssemblyProduct("FANUC TP <-> LS 변환기")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.5.0.0")]

namespace FanucConverter.Installer
{
    public class WizardForm : Form
    {
        private const string AppDisplayName = "FANUC TP ↔ LS 변환기";
        private const string AppFolderName = "FANUC TP-LS Converter";
        private const string AppVersion = "1.5.0";
        private const string Publisher = "FANUC TP-LS Tools";
        private const string RegUninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\FanucTpLsConverter";

        private static readonly Color ColDark = Color.FromArgb(15, 23, 42);
        private static readonly Color ColDarkMid = Color.FromArgb(30, 41, 59);
        private static readonly Color ColAccent = Color.FromArgb(245, 158, 11);
        private static readonly Color ColAccentDark = Color.FromArgb(217, 119, 6);
        private static readonly Color ColSuccess = Color.FromArgb(22, 163, 74);
        private static readonly Color ColBorder = Color.FromArgb(203, 213, 225);
        private static readonly Color ColText = Color.FromArgb(15, 23, 42);
        private static readonly Color ColMuted = Color.FromArgb(71, 85, 105);

        private int _step = 0; // 0=Welcome, 1=Path, 2=Options, 3=Installing, 4=Done
        private Panel _sidebar;
        private Panel[] _pages;

        private Button _btnBack;
        private Button _btnNext;
        private Button _btnCancel;

        private TextBox _txtPath;
        private Label _lblSpace;

        private CheckBox _chkDesktop;
        private CheckBox _chkStartMenu;
        private CheckBox _chkAssoc;
        private CheckBox _chkUninstallReg;

        private ProgressBar _progress;
        private Label _lblProgressStatus;
        private TextBox _txtInstallLog;

        private CheckBox _chkLaunchNow;
        private Label _lblDonePath;

        private bool _installedOk;

        private static readonly string[] StepNames = { "환영", "설치 경로", "추가 작업", "설치 진행", "완료" };

        public WizardForm()
        {
            Text = AppDisplayName + " v" + AppVersion + " 설치 마법사";
            Size = new Size(680, 490);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(248, 250, 252);
            Font = new Font("Malgun Gothic", 9.2f);
            DoubleBuffered = true;

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            BuildUi();
            ShowStep(0);
        }

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void BuildUi()
        {
            Panel footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 60,
                BackColor = Color.FromArgb(241, 245, 249)
            };
            footer.Paint += (s, e) =>
            {
                using (Pen p = new Pen(ColBorder))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            Label lblVer = new Label
            {
                Text = "Precision Setup Wizard · v" + AppVersion,
                ForeColor = ColMuted,
                Font = new Font("Segoe UI", 8.3f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(18, 22)
            };

            _btnBack = MakeBtn("이전", false);
            _btnBack.Location = new Point(368, 13);
            _btnBack.Click += (s, e) => { if (_step > 0 && _step < 3) ShowStep(_step - 1); };

            _btnNext = MakeBtn("다음", true);
            _btnNext.Location = new Point(464, 13);
            _btnNext.Click += OnNextClick;

            _btnCancel = MakeBtn("취소", false);
            _btnCancel.Location = new Point(564, 13);
            _btnCancel.Click += (s, e) =>
            {
                if (_step == 4) { Close(); return; }
                if (MessageBox.Show("설치를 취소하시겠습니까?", "설치 취소", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    Close();
            };

            footer.Controls.AddRange(new Control[] { lblVer, _btnBack, _btnNext, _btnCancel });

            _sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 196,
                BackColor = ColDark
            };
            _sidebar.Paint += OnSidebarPaint;

            Panel content = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(26, 22, 26, 18)
            };

            _pages = new Panel[5];
            _pages[0] = BuildWelcomePage();
            _pages[1] = BuildPathPage();
            _pages[2] = BuildOptionsPage();
            _pages[3] = BuildInstallPage();
            _pages[4] = BuildDonePage();

            foreach (Panel p in _pages)
            {
                p.Dock = DockStyle.Fill;
                p.Visible = false;
                content.Controls.Add(p);
            }

            Controls.Add(content);
            Controls.Add(_sidebar);
            Controls.Add(footer);
        }

        private void OnSidebarPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (_sidebar.ClientRectangle.Width <= 0 || _sidebar.ClientRectangle.Height <= 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            using (LinearGradientBrush gb = new LinearGradientBrush(
                _sidebar.ClientRectangle,
                ColDark,
                ColDarkMid,
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(gb, _sidebar.ClientRectangle);
            }

            using (SolidBrush ab = new SolidBrush(ColAccent))
            {
                g.FillRectangle(ab, _sidebar.Width - 3, 0, 3, _sidebar.Height);
            }

            // Rounded Emblem Badge
            Rectangle badge = new Rectangle(24, 26, 48, 48);
            using (GraphicsPath bp = RoundedRect(badge, 10))
            using (SolidBrush ab = new SolidBrush(ColAccent))
            {
                g.FillPath(ab, bp);
            }
            using (Font bf = new Font("Segoe UI", 12.5f, FontStyle.Bold))
            using (Font sf = new Font("Segoe UI", 8.8f, FontStyle.Bold))
            using (SolidBrush db = new SolidBrush(ColDark))
            using (StringFormat ctr = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString("TP", bf, db, new RectangleF(badge.X, badge.Y + 3, badge.Width, 22), ctr);
                g.DrawString("LS", sf, db, new RectangleF(badge.X, badge.Y + 24, badge.Width, 20), ctr);
            }

            using (Font tf = new Font("Malgun Gothic", 12.5f, FontStyle.Bold))
            using (SolidBrush wb = new SolidBrush(Color.FromArgb(248, 250, 252)))
            {
                g.DrawString("FANUC\nTP ↔ LS 변환기", tf, wb, 24, 86);
            }
            using (Font mf = new Font("Segoe UI", 8.2f, FontStyle.Bold))
            using (SolidBrush mb = new SolidBrush(ColAccent))
            {
                g.DrawString("VERSION " + AppVersion + " · R-30iB+", mf, mb, 25, 134);
            }

            // Visual Step Progress Rail
            int startY = 176;
            int stepGap = 36;
            for (int i = 0; i < StepNames.Length; i++)
            {
                int cy = startY + i * stepGap;
                bool done = i < _step;
                bool active = i == _step;

                if (i < StepNames.Length - 1)
                {
                    using (Pen lp = new Pen(done ? ColSuccess : Color.FromArgb(51, 65, 85), 2f))
                        g.DrawLine(lp, 34, cy + 12, 34, cy + stepGap - 6);
                }

                Rectangle dot = new Rectangle(26, cy, 16, 16);
                Color dotCol = done ? ColSuccess : (active ? ColAccent : Color.FromArgb(51, 65, 85));
                using (SolidBrush db = new SolidBrush(dotCol))
                    g.FillEllipse(db, dot);

                using (Font nf = new Font("Segoe UI", 7.8f, FontStyle.Bold))
                using (SolidBrush nb = new SolidBrush(done || active ? ColDark : Color.FromArgb(148, 163, 184)))
                using (StringFormat ctr = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString((i + 1).ToString(), nf, nb, dot, ctr);
                }

                using (Font slf = new Font("Malgun Gothic", 8.8f, active ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush slb = new SolidBrush(active ? Color.White : (done ? Color.FromArgb(134, 239, 172) : Color.FromArgb(148, 163, 184))))
                {
                    g.DrawString(StepNames[i], slf, slb, 50, cy - 1);
                }
            }
        }

        private Button MakeBtn(string text, bool primary)
        {
            Button b = new Button
            {
                Text = text,
                Size = new Size(90, 34),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                BackColor = primary ? ColAccent : Color.White,
                ForeColor = primary ? ColDark : ColText,
                Font = new Font("Malgun Gothic", 9.1f, primary ? FontStyle.Bold : FontStyle.Regular)
            };
            b.FlatAppearance.BorderColor = primary ? ColAccentDark : ColBorder;
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        private Label MakePageTitle(string title, string sub)
        {
            Label l = new Label
            {
                Text = title,
                Font = new Font("Malgun Gothic", 13.5f, FontStyle.Bold),
                ForeColor = ColText,
                Location = new Point(0, 2),
                Size = new Size(420, 30)
            };
            return l;
        }

        private Panel BuildWelcomePage()
        {
            Panel p = new Panel();
            p.Controls.Add(MakePageTitle("FANUC TP ↔ LS 변환기 v" + AppVersion + " 설치", ""));

            Label desc = new Label
            {
                Text =
                    "이 마법사는 컴퓨터에 'FANUC TP ↔ LS 변환기 v" + AppVersion + "'를 설치합니다.\r\n\r\n" +
                    "v" + AppVersion + " 주요 기능 및 개선 사항:\r\n" +
                    "  • 새로운 정밀 산업용 스튜디오 UI (라이트 / 다크 모드 전환 지원)\r\n" +
                    "  • 실기 FANUC R-30iB / R-30iB Plus 티치 펜던트 바이너리 호환\r\n" +
                    "    (OVERRIDE 0x18 0x64 · 주석/미초기화 포인트 · UF/UT=F 지원)\r\n" +
                    "  • 다중 /PROG 묶음(ALL_PROGRAMS.LS) 자동 분리 및 합치기\r\n" +
                    "  • 백업 주석(.vr / .sv / summary.dg) 자동 복원 및 코드 하이라이팅\r\n" +
                    "  • 별도 런타임 없이 Windows에서 즉시 실행\r\n\r\n" +
                    "계속하려면 [다음]을 클릭하세요.",
                Location = new Point(2, 46),
                Size = new Size(420, 290),
                ForeColor = ColText,
                Font = new Font("Malgun Gothic", 9.1f)
            };
            p.Controls.Add(desc);
            return p;
        }

        private Panel BuildPathPage()
        {
            Panel p = new Panel();
            p.Controls.Add(MakePageTitle("설치 위치 선택", ""));

            Label info = new Label
            {
                Text = "프로그램을 설치할 폴더를 선택하세요.\r\n기본 경로는 관리자 권한 없이 안전하게 설치되는 사용자 프로그램 폴더입니다.",
                Location = new Point(2, 44),
                Size = new Size(420, 44),
                ForeColor = ColMuted
            };

            string defaultDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "FanucTpLsConverter");

            Label lblDir = new Label
            {
                Text = "대상 폴더:",
                Location = new Point(2, 106),
                AutoSize = true,
                Font = new Font("Malgun Gothic", 9f, FontStyle.Bold),
                ForeColor = ColText
            };

            _txtPath = new TextBox
            {
                Text = defaultDir,
                Location = new Point(2, 130),
                Width = 326,
                Font = new Font("Malgun Gothic", 9.2f),
                BorderStyle = BorderStyle.FixedSingle
            };

            Button btnBrowse = MakeBtn("찾아보기...", false);
            btnBrowse.Location = new Point(334, 127);
            btnBrowse.Width = 86;
            btnBrowse.Height = 29;
            btnBrowse.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { SelectedPath = _txtPath.Text, Description = "설치할 폴더를 선택하세요." })
                {
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        string chosen = fbd.SelectedPath;
                        if (!chosen.EndsWith("FanucTpLsConverter", StringComparison.OrdinalIgnoreCase))
                            chosen = Path.Combine(chosen, "FanucTpLsConverter");
                        _txtPath.Text = chosen;
                    }
                }
            };

            _lblSpace = new Label
            {
                Text = "필요 디스크 공간: 약 250 KB (가벼운 네이티브 Windows 실행 파일)",
                Location = new Point(2, 178),
                Size = new Size(420, 24),
                ForeColor = ColMuted
            };

            p.Controls.AddRange(new Control[] { info, lblDir, _txtPath, btnBrowse, _lblSpace });
            return p;
        }

        private Panel BuildOptionsPage()
        {
            Panel p = new Panel();
            p.Controls.Add(MakePageTitle("추가 작업 선택", ""));

            Label info = new Label
            {
                Text = "설치 과정에서 수행할 추가 작업을 선택하세요.",
                Location = new Point(2, 44),
                Size = new Size(420, 24),
                ForeColor = ColMuted
            };

            _chkDesktop = new CheckBox { Text = "바탕 화면에 바로 가기 만들기", Checked = true, Location = new Point(8, 86), Size = new Size(400, 26), Cursor = Cursors.Hand };
            _chkStartMenu = new CheckBox { Text = "시작 메뉴 프로그램 그룹에 등록", Checked = true, Location = new Point(8, 120), Size = new Size(400, 26), Cursor = Cursors.Hand };
            _chkAssoc = new CheckBox { Text = "탐색기에서 .tp 파일 연결 등록 (더블클릭으로 분석기 열기)", Checked = true, Location = new Point(8, 154), Size = new Size(410, 26), Cursor = Cursors.Hand };
            _chkUninstallReg = new CheckBox { Text = "Windows '앱 및 기능(제어판)'에 제거 프로그램 등록", Checked = true, Location = new Point(8, 188), Size = new Size(410, 26), Cursor = Cursors.Hand };

            Label tip = new Label
            {
                Text = "모든 등록은 현재 사용자(HKCU) 영역에 안전하게 기록되며,\r\n제거 프로그램(Uninstall.exe) 실행 시 깔끔하게 원복됩니다.",
                Location = new Point(8, 240),
                Size = new Size(410, 44),
                ForeColor = ColMuted,
                Font = new Font("Malgun Gothic", 8.5f)
            };

            p.Controls.AddRange(new Control[] { info, _chkDesktop, _chkStartMenu, _chkAssoc, _chkUninstallReg, tip });
            return p;
        }

        private Panel BuildInstallPage()
        {
            Panel p = new Panel();
            p.Controls.Add(MakePageTitle("설치 진행 중...", ""));

            _lblProgressStatus = new Label { Text = "설치를 준비하는 중입니다...", Location = new Point(2, 46), Size = new Size(420, 22), ForeColor = ColText };
            _progress = new ProgressBar { Location = new Point(2, 74), Size = new Size(420, 20), Minimum = 0, Maximum = 100 };
            _txtInstallLog = new TextBox
            {
                Location = new Point(2, 108),
                Size = new Size(420, 220),
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.FixedSingle,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 8.6f),
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(134, 239, 172)
            };

            p.Controls.AddRange(new Control[] { _lblProgressStatus, _progress, _txtInstallLog });
            return p;
        }

        private Panel BuildDonePage()
        {
            Panel p = new Panel();
            p.Controls.Add(MakePageTitle("설치가 완료되었습니다!", ""));

            _lblDonePath = new Label { Text = "", Location = new Point(2, 50), Size = new Size(420, 84), ForeColor = ColText };
            _chkLaunchNow = new CheckBox
            {
                Text = "지금 FANUC TP ↔ LS 변환기 v" + AppVersion + " 실행",
                Checked = true,
                Location = new Point(4, 152),
                Size = new Size(390, 28),
                Cursor = Cursors.Hand,
                Font = new Font("Malgun Gothic", 9.5f, FontStyle.Bold)
            };
            Label note = new Label { Text = "설치 마법사를 종료하려면 [마침]을 클릭하세요.", Location = new Point(2, 212), Size = new Size(400, 24), ForeColor = ColMuted };

            p.Controls.AddRange(new Control[] { _lblDonePath, _chkLaunchNow, note });
            return p;
        }

        private void ShowStep(int step)
        {
            _step = step;
            for (int i = 0; i < _pages.Length; i++)
                _pages[i].Visible = (i == step);

            _sidebar.Invalidate();

            _btnBack.Enabled = (step == 1 || step == 2);
            _btnCancel.Enabled = (step != 3);

            if (step == 0 || step == 1) _btnNext.Text = "다음";
            else if (step == 2) _btnNext.Text = "설치 시작";
            else if (step == 3) { _btnNext.Text = "설치 중..."; _btnNext.Enabled = false; }
            else if (step == 4)
            {
                _btnNext.Text = "마침";
                _btnNext.Enabled = true;
                _btnBack.Visible = false;
                _btnCancel.Visible = false;
                _btnNext.Location = new Point(564, 13);
            }
        }

        private void OnNextClick(object sender, EventArgs e)
        {
            if (_step == 0) { ShowStep(1); return; }
            if (_step == 1)
            {
                if (string.IsNullOrWhiteSpace(_txtPath.Text))
                {
                    MessageBox.Show("설치 경로를 입력하세요.", "경로 확인", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                ShowStep(2);
                return;
            }
            if (_step == 2)
            {
                ShowStep(3);
                Application.DoEvents();
                PerformInstall(
                    _txtPath.Text.Trim(),
                    _chkDesktop.Checked,
                    _chkStartMenu.Checked,
                    _chkAssoc.Checked,
                    _chkUninstallReg.Checked,
                    false);
                if (_installedOk)
                {
                    _lblDonePath.Text = "FANUC TP ↔ LS 변환기 v" + AppVersion + "가 다음 위치에 성공적으로 설치되었습니다:\r\n\r\n" + _txtPath.Text.Trim();
                    ShowStep(4);
                }
                else
                {
                    _btnCancel.Enabled = true;
                    _btnCancel.Text = "닫기";
                }
                return;
            }
            if (_step == 4)
            {
                if (_chkLaunchNow.Checked)
                {
                    string exe = Path.Combine(_txtPath.Text.Trim(), "FanucTpLsConverter.exe");
                    if (File.Exists(exe)) Process.Start(exe);
                }
                Close();
            }
        }

        private void Log(string msg, int pct)
        {
            if (_lblProgressStatus != null) _lblProgressStatus.Text = msg;
            if (_progress != null) _progress.Value = Math.Min(100, Math.Max(0, pct));
            if (_txtInstallLog != null) _txtInstallLog.AppendText(msg + "\r\n");
            Application.DoEvents();
        }

        public static void ExtractResource(string resName, string destPath)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resName))
            {
                if (s == null) throw new InvalidOperationException("내장 리소스를 찾을 수 없습니다: " + resName);
                using (FileStream fs = File.Create(destPath))
                {
                    s.CopyTo(fs);
                }
            }
        }

        public bool PerformInstall(string targetDir, bool desktop, bool startMenu, bool assoc, bool uninstallReg, bool silent)
        {
            _installedOk = false;
            try
            {
                if (!silent) Log("실행 중인 이전 인스턴스 확인 중...", 5);
                foreach (Process proc in Process.GetProcessesByName("FanucTpLsConverter"))
                {
                    try { proc.Kill(); proc.WaitForExit(2000); } catch { }
                }

                if (!silent) Log("설치 디렉터리 생성 중: " + targetDir, 15);
                Directory.CreateDirectory(targetDir);

                string mainExe = Path.Combine(targetDir, "FanucTpLsConverter.exe");
                string uninstExe = Path.Combine(targetDir, "Uninstall.exe");
                string readmeTxt = Path.Combine(targetDir, "README.txt");

                if (!silent) Log("FanucTpLsConverter.exe (v" + AppVersion + ") 설치 중...", 35);
                ExtractResource("FanucTpLsConverter.exe", mainExe);

                if (!silent) Log("Uninstall.exe 설치 중...", 55);
                ExtractResource("Uninstall.exe", uninstExe);

                if (!silent) Log("README.txt 설치 중...", 65);
                ExtractResource("README.txt", readmeTxt);

                if (desktop)
                {
                    if (!silent) Log("바탕 화면 바로 가기 생성 중...", 75);
                    string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "FANUC TP-LS 변환기.lnk");
                    CreateShortcut(lnk, mainExe, targetDir, "FANUC TP ↔ LS 양방향 변환기 v" + AppVersion);
                }

                if (startMenu)
                {
                    if (!silent) Log("시작 메뉴 등록 중...", 82);
                    string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppFolderName);
                    Directory.CreateDirectory(smDir);
                    CreateShortcut(Path.Combine(smDir, "FANUC TP-LS 변환기.lnk"), mainExe, targetDir, "FANUC TP ↔ LS 양방향 변환기 v" + AppVersion);
                    CreateShortcut(Path.Combine(smDir, "제거 (Uninstall).lnk"), uninstExe, targetDir, "FANUC TP ↔ LS 변환기 제거");
                }

                if (assoc)
                {
                    if (!silent) Log(".tp 파일 탐색기 연결 등록 중 (HKCU)...", 90);
                    RegisterFileAssoc(".tp", "FanucTpLsConverter.TP", "FANUC Teach Pendant Binary Program", mainExe);
                }

                if (uninstallReg)
                {
                    if (!silent) Log("Windows 프로그램 추가/제거 정보 등록 중...", 96);
                    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RegUninstallKey))
                    {
                        key.SetValue("DisplayName", AppDisplayName);
                        key.SetValue("DisplayVersion", AppVersion);
                        key.SetValue("Publisher", Publisher);
                        key.SetValue("InstallLocation", targetDir);
                        key.SetValue("DisplayIcon", mainExe + ",0");
                        key.SetValue("UninstallString", "\"" + uninstExe + "\"");
                        key.SetValue("QuietUninstallString", "\"" + uninstExe + "\" /S");
                        key.SetValue("EstimatedSize", 260, RegistryValueKind.DWord);
                        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    }
                }

                if (!silent) Log("v" + AppVersion + " 설치가 완료되었습니다!", 100);
                _installedOk = true;
                return true;
            }
            catch (Exception ex)
            {
                if (!silent)
                {
                    Log("[오류] " + ex.Message, 0);
                    MessageBox.Show("설치 중 오류가 발생했습니다:\r\n" + ex.Message, "설치 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return false;
            }
        }

        private static void RegisterFileAssoc(string ext, string progId, string description, string exePath)
        {
            using (RegistryKey extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ext))
                extKey.SetValue("", progId);
            using (RegistryKey progKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + progId))
            {
                progKey.SetValue("", description);
                using (RegistryKey iconKey = progKey.CreateSubKey("DefaultIcon"))
                    iconKey.SetValue("", "\"" + exePath + "\",0");
                using (RegistryKey cmdKey = progKey.CreateSubKey(@"shell\open\command"))
                    cmdKey.SetValue("", "\"" + exePath + "\" \"%1\"");
            }
        }

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        public static void CreateShortcut(string lnkPath, string targetExe, string workDir, string desc)
        {
            IShellLinkW link = (IShellLinkW)new ShellLink();
            link.SetPath(targetExe);
            link.SetWorkingDirectory(workDir);
            link.SetDescription(desc);
            link.SetIconLocation(targetExe, 0);
            IPersistFile file = (IPersistFile)link;
            file.Save(lnkPath, false);
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool silent = false;
            string silentDir = null;
            foreach (string a in args)
            {
                if (a == "/S" || a == "/s") silent = true;
                else if (a.StartsWith("/D=", StringComparison.OrdinalIgnoreCase)) silentDir = a.Substring(3).Trim('"');
            }
            if (silent)
            {
                string dir = silentDir ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs",
                    "FanucTpLsConverter");
                WizardForm wf = new WizardForm();
                return wf.PerformInstall(dir, false, false, false, false, true) ? 0 : 1;
            }

            try
            {
                Application.Run(new WizardForm());
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("설치 마법사 실행 중 오류가 발생했습니다:\r\n" + ex.ToString(), "설치 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
