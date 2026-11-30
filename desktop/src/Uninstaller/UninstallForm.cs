using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FanucConverter.Uninstaller
{
    static class Program
    {
        private const string AppName = "FANUC TP-LS Converter";
        private const string RegUninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\FanucTpLsConverter";

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool silent = args.Length > 0 && (args[0] == "/S" || args[0] == "/s" || args[0] == "--silent");
            string installDir = Path.GetDirectoryName(Application.ExecutablePath);

            if (!silent)
            {
                DialogResult res = MessageBox.Show(
                    "FANUC TP ↔ LS 변환기를 컴퓨터에서 완전히 제거하시겠습니까?\r\n\r\n설치 경로: " + installDir,
                    "FANUC TP ↔ LS 변환기 제거",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (res != DialogResult.Yes) return 0;
            }

            try
            {
                // 1. Remove Desktop shortcut
                string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "FANUC TP-LS 변환기.lnk");
                if (File.Exists(desktopLnk)) File.Delete(desktopLnk);

                // 2. Remove Start Menu folder
                string startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
                if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, true);

                // 3. Remove HKCU Uninstall registry key
                Registry.CurrentUser.DeleteSubKeyTree(RegUninstallKey, false);

                // 4. Remove HKCU file associations if registered by us
                RemoveAssocIfOurs(".tp", "FanucTpLsConverter.TP");
                RemoveAssocIfOurs(".ls", "FanucTpLsConverter.LS");
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\FanucTpLsConverter.TP", false);
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\FanucTpLsConverter.LS", false);

                // 5. Delete payload files except running Uninstall.exe
                string mainExe = Path.Combine(installDir, "FanucTpLsConverter.exe");
                if (File.Exists(mainExe)) File.Delete(mainExe);
                string readme = Path.Combine(installDir, "README.txt");
                if (File.Exists(readme)) File.Delete(readme);

                // 6. Schedule self-cleanup of Uninstall.exe and install directory
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = string.Format("/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{0}\"", installDir),
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true
                };
                Process.Start(psi);

                if (!silent)
                {
                    MessageBox.Show("FANUC TP ↔ LS 변환기가 성공적으로 제거되었습니다.", "제거 완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return 0;
            }
            catch (Exception ex)
            {
                if (!silent)
                {
                    MessageBox.Show("제거 중 오류가 발생했습니다:\r\n" + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return 1;
            }
        }

        private static void RemoveAssocIfOurs(string ext, string progId)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + ext, false))
                {
                    if (key != null && (key.GetValue("") as string) == progId)
                    {
                        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + ext, false);
                    }
                }
            }
            catch { }
        }
    }
}
