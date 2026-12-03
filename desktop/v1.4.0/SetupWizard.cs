using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("FANUC TP <-> LS 변환기 v1.4.0 설치 마법사")]
[assembly: AssemblyProduct("FANUC TP <-> LS 변환기")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]

namespace FanucConverter.InstallerV13
{
    public class SetupForm : Form
    {
        public const string APP_NAME = "FANUC TP ↔ LS 변환기";
        public const string APP_VER = "1.4.0";

        private TextBox tbDir;
        private CheckBox chkDesk, chkStart, chkAssoc, chkLaunch;
        private ProgressBar bar;
        private Label lblStatus;
        private Button btnInstall, btnClose;

        public SetupForm()
        {
            this.Text = APP_NAME + " v" + APP_VER + " 설치 마법사";
            this.Size = new Size(520, 390);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Malgun Gothic", 9.5f);
            this.BackColor = Color.FromArgb(248, 250, 252);

            var hdr = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Color.FromArgb(26, 32, 44) };
            hdr.Controls.Add(new Label
            {
                Text = APP_NAME + "  v" + APP_VER,
                ForeColor = Color.FromArgb(245, 196, 0),
                Font = new Font("Malgun Gothic", 14f, FontStyle.Bold),
                AutoSize = true, Location = new Point(18, 12)
            });
            hdr.Controls.Add(new Label
            {
                Text = "실제 화낙 펜던트 호환 업그레이드 (포지션/주석/OVERRIDE 바이너리 수정 + 멀티 .LS 분리)",
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = new Font("Malgun Gothic", 8.8f),
                AutoSize = true, Location = new Point(19, 40)
            });

            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20) };
            body.Controls.Add(new Label { Text = "설치 경로:", Location = new Point(20, 18), AutoSize = true, Font = new Font("Malgun Gothic", 9.5f, FontStyle.Bold) });

            string defDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "FanucTpLsConverter");
            tbDir = new TextBox { Text = defDir, Location = new Point(20, 42), Width = 370 };
            var btnBrowse = new Button { Text = "찾아보기...", Location = new Point(398, 40), Width = 86, Height = 26 };
            btnBrowse.Click += (s, e) =>
            {
                using (var dlg = new FolderBrowserDialog { SelectedPath = tbDir.Text })
                {
                    if (dlg.ShowDialog() == DialogResult.OK) tbDir.Text = dlg.SelectedPath;
                }
            };

            chkDesk = new CheckBox { Text = "바탕 화면 바로 가기 생성", Checked = true, Location = new Point(22, 82), AutoSize = true };
            chkStart = new CheckBox { Text = "시작 메뉴 바로 가기 생성", Checked = true, Location = new Point(22, 108), AutoSize = true };
            chkAssoc = new CheckBox { Text = ".tp 파일 연결 등록", Checked = true, Location = new Point(22, 134), AutoSize = true };
            chkLaunch = new CheckBox { Text = "설치 완료 후 바로 실행", Checked = true, Location = new Point(22, 160), AutoSize = true };

            lblStatus = new Label { Text = "설치 버튼을 누르면 v" + APP_VER + "로 설치(또는 업그레이드)됩니다.", Location = new Point(20, 198), Width = 460, ForeColor = Color.FromArgb(51, 65, 85) };
            bar = new ProgressBar { Location = new Point(20, 224), Width = 464, Height = 18, Minimum = 0, Maximum = 100 };

            btnInstall = new Button
            {
                Text = "설치 / 업그레이드 (v" + APP_VER + ")",
                Location = new Point(216, 256), Width = 178, Height = 34,
                BackColor = Color.FromArgb(37, 99, 235), ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat, Font = new Font("Malgun Gothic", 9.5f, FontStyle.Bold), Cursor = Cursors.Hand
            };
            btnInstall.Click += (s, e) => DoInstall(false);

            btnClose = new Button { Text = "취소", Location = new Point(402, 256), Width = 82, Height = 34 };
            btnClose.Click += (s, e) => this.Close();

            body.Controls.AddRange(new Control[] { tbDir, btnBrowse, chkDesk, chkStart, chkAssoc, chkLaunch, lblStatus, bar, btnInstall, btnClose });
            this.Controls.Add(body);
            this.Controls.Add(hdr);
        }

        private static void ExtractResource(string resName, string destPath)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
            {
                if (s == null) throw new Exception("내장 리소스를 찾을 수 없습니다: " + resName);
                using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                {
                    s.CopyTo(fs);
                }
            }
        }

        public static void InstallCore(string installDir, bool createDesk, bool createStart, bool regAssoc, Action<int, string> progress)
        {
            if (progress != null) progress(15, "설치 폴더 준비 중...");
            Directory.CreateDirectory(installDir);

            // Kill running instance if any
            foreach (var p in Process.GetProcessesByName("FanucTpLsConverter"))
            {
                try { p.Kill(); p.WaitForExit(2000); } catch { }
            }

            string exePath = Path.Combine(installDir, "FanucTpLsConverter.exe");
            string uninstPath = Path.Combine(installDir, "Uninstall.exe");
            string readmePath = Path.Combine(installDir, "README.txt");

            if (progress != null) progress(40, "FanucTpLsConverter.exe (v" + APP_VER + ") 복사 중...");
            ExtractResource("FanucTpLsConverter.exe", exePath);
            ExtractResource("Uninstall.exe", uninstPath);
            ExtractResource("README.txt", readmePath);

            if (progress != null) progress(70, "바로 가기 및 프로그램 정보 등록 중...");
            if (createDesk)
            {
                string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "FANUC TP-LS 변환기.lnk");
                CreateShortcut(lnk, exePath, installDir, APP_NAME + " v" + APP_VER);
            }
            if (createStart)
            {
                string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "FANUC TP-LS 변환기");
                Directory.CreateDirectory(smDir);
                CreateShortcut(Path.Combine(smDir, "FANUC TP-LS 변환기.lnk"), exePath, installDir, APP_NAME + " v" + APP_VER);
                CreateShortcut(Path.Combine(smDir, "제거.lnk"), uninstPath, installDir, APP_NAME + " 제거");
            }

            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\FanucTpLsConverter"))
            {
                key.SetValue("DisplayName", APP_NAME);
                key.SetValue("DisplayVersion", APP_VER);
                key.SetValue("Publisher", "FANUC TP-LS Converter");
                key.SetValue("InstallLocation", installDir);
                key.SetValue("DisplayIcon", exePath);
                key.SetValue("UninstallString", "\"" + uninstPath + "\"");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }

            if (regAssoc)
            {
                try
                {
                    using (var k1 = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.tp")) k1.SetValue("", "FanucTpLsConverter.tp");
                    using (var k2 = Registry.CurrentUser.CreateSubKey(@"Software\Classes\FanucTpLsConverter.tp")) k2.SetValue("", "FANUC TP Binary Program");
                    using (var k3 = Registry.CurrentUser.CreateSubKey(@"Software\Classes\FanucTpLsConverter.tp\shell\open\command")) k3.SetValue("", "\"" + exePath + "\" \"%1\"");
                }
                catch { }
            }

            if (progress != null) progress(100, "v" + APP_VER + " 설치 완료!");
        }

        private void DoInstall(bool silent)
        {
            try
            {
                btnInstall.Enabled = false;
                string dir = tbDir.Text.Trim();
                InstallCore(dir, chkDesk.Checked, chkStart.Checked, chkAssoc.Checked, (pct, msg) =>
                {
                    bar.Value = pct;
                    lblStatus.Text = msg;
                    Application.DoEvents();
                });
                btnClose.Text = "완료";
                if (!silent)
                {
                    MessageBox.Show(APP_NAME + " v" + APP_VER + " 설치가 완료되었습니다!", "설치 완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    if (chkLaunch.Checked) Process.Start(Path.Combine(dir, "FanucTpLsConverter.exe"));
                    this.Close();
                }
            }
            catch (Exception ex)
            {
                btnInstall.Enabled = true;
                MessageBox.Show("설치 오류: " + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void CreateShortcut(string lnkPath, string targetPath, string workDir, string desc)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            dynamic shell = Activator.CreateInstance(t);
            dynamic sc = shell.CreateShortcut(lnkPath);
            sc.TargetPath = targetPath;
            sc.WorkingDirectory = workDir;
            sc.Description = desc;
            sc.Save();
            Marshal.FinalReleaseComObject(sc);
            Marshal.FinalReleaseComObject(shell);
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0 && (args[0] == "/S" || args[0] == "--silent"))
            {
                string defDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "FanucTpLsConverter");
                SetupForm.InstallCore(defDir, true, true, true, null);
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
            return 0;
        }
    }
}
