using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("FANUC TP <-> LS Converter")]
[assembly: AssemblyDescription("FANUC TP <-> LS Converter v1.4.0 (AES-256 Protected)")]
[assembly: AssemblyProduct("FANUC TP <-> LS Converter")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]

namespace _L
{
    internal static class _C
    {
        [DllImport("kernel32.dll")]
        private static extern bool IsDebuggerPresent();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CheckRemoteDebuggerPresent(IntPtr hProcess, ref bool isDebuggerPresent);

        internal static bool _D()
        {
            try
            {
                if (Debugger.IsAttached) return true;
                if (IsDebuggerPresent()) return true;
                bool rem = false;
                if (CheckRemoteDebuggerPresent(Process.GetCurrentProcess().Handle, ref rem) && rem) return true;
            }
            catch { }
            return false;
        }

        internal static byte[] _K(byte[] pwd, byte[] salt, int iters, int dkLen)
        {
            byte[] res = new byte[dkLen];
            int blocks = (dkLen + 31) / 32;
            using (var hmac = new HMACSHA256(pwd))
            {
                int pos = 0;
                for (int b = 1; b <= blocks; b++)
                {
                    byte[] sb = new byte[salt.Length + 4];
                    Buffer.BlockCopy(salt, 0, sb, 0, salt.Length);
                    sb[salt.Length] = (byte)(b >> 24);
                    sb[salt.Length + 1] = (byte)(b >> 16);
                    sb[salt.Length + 2] = (byte)(b >> 8);
                    sb[salt.Length + 3] = (byte)b;

                    byte[] u = hmac.ComputeHash(sb);
                    byte[] t = (byte[])u.Clone();
                    for (int i = 1; i < iters; i++)
                    {
                        u = hmac.ComputeHash(u);
                        for (int j = 0; j < 32; j++) t[j] ^= u[j];
                    }
                    int take = Math.Min(32, dkLen - pos);
                    Buffer.BlockCopy(t, 0, res, pos, take);
                    pos += take;
                }
            }
            return res;
        }

        internal static bool _Eq(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= (a[i] ^ b[i]);
            return diff == 0;
        }

        internal static byte[] _Sign(byte[] key, byte[] data)
        {
            using (var h = new HMACSHA256(key)) return h.ComputeHash(data);
        }

        internal static uint _U32(byte[] b, int o)
        {
            return ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
        }

        internal static long _I64(byte[] b, int o)
        {
            long v = 0;
            for (int i = 0; i < 8; i++) v = (v << 8) | b[o + i];
            return v;
        }
    }

    internal sealed class _P
    {
        public string BuildId;
        public int TrialDays;
        public long MaxExpiryUnix;
        public int Iterations;
        public byte[] Salt;
        public byte[] Iv;
        public byte[] Cipher;
        public byte[] Mac;
        public byte[] AuthHeader;

        public static _P Load()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("_P.dat"))
            {
                if (s == null) throw new InvalidOperationException("Protected payload missing.");
                byte[] buf = new byte[s.Length];
                int read = 0;
                while (read < buf.Length)
                {
                    int n = s.Read(buf, read, buf.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                // Format:
                // [0..3]   Magic "FTL4"
                // [4..11]  BuildId (8 bytes -> 16 hex)
                // [12..15] TrialDays (u32 BE, 0 = unlimited)
                // [16..23] MaxExpiryUnix (i64 BE, 0 = unlimited)
                // [24..27] Iterations (u32 BE)
                // [28..43] Salt (16 bytes)
                // [44..59] IV (16 bytes)
                // [60..N-33] Ciphertext (AES-256-CBC PKCS7)
                // [N-32..N-1] HMAC-SHA256 over [0..N-33]
                if (buf.Length < 108 || buf[0] != 'F' || buf[1] != 'T' || buf[2] != 'L' || buf[3] != '4')
                    throw new InvalidOperationException("Corrupted package header.");

                var p = new _P();
                p.BuildId = BitConverter.ToString(buf, 4, 8).Replace("-", "").ToLowerInvariant();
                p.TrialDays = (int)_C._U32(buf, 12);
                p.MaxExpiryUnix = _C._I64(buf, 16);
                p.Iterations = (int)_C._U32(buf, 24);
                p.Salt = new byte[16]; Buffer.BlockCopy(buf, 28, p.Salt, 0, 16);
                p.Iv = new byte[16]; Buffer.BlockCopy(buf, 44, p.Iv, 0, 16);
                int cLen = buf.Length - 60 - 32;
                p.Cipher = new byte[cLen]; Buffer.BlockCopy(buf, 60, p.Cipher, 0, cLen);
                p.Mac = new byte[32]; Buffer.BlockCopy(buf, buf.Length - 32, p.Mac, 0, 32);
                p.AuthHeader = new byte[buf.Length - 32]; Buffer.BlockCopy(buf, 0, p.AuthHeader, 0, buf.Length - 32);
                return p;
            }
        }

        public bool TryUnlock(string pin, out byte[] appBytes, out byte[] coreBytes, out string errMsg, out string infoMsg)
        {
            appBytes = null; coreBytes = null; errMsg = null; infoMsg = null;

            if (_C._D())
            {
                errMsg = "디버거/분석 도구가 감지되어 실행이 차단되었습니다.";
                return false;
            }

            byte[] pinBytes = Encoding.UTF8.GetBytes(pin ?? "");
            byte[] dk = null, encKey = null, macKey = null, plain = null;
            try
            {
                dk = _C._K(pinBytes, Salt, Iterations, 64);
                encKey = new byte[32]; macKey = new byte[32];
                Buffer.BlockCopy(dk, 0, encKey, 0, 32);
                Buffer.BlockCopy(dk, 32, macKey, 0, 32);

                byte[] expectedMac = _C._Sign(macKey, AuthHeader);
                if (!_C._Eq(expectedMac, Mac))
                {
                    errMsg = "비밀번호가 올바르지 않거나 파일이 변조되었습니다.";
                    return false;
                }

                // License / Expiry check (anti-rollback, dual-store HMAC-signed)
                string licErr, licInfo;
                if (!CheckLicense(macKey, out licErr, out licInfo))
                {
                    errMsg = licErr;
                    return false;
                }
                infoMsg = licInfo;

                // AES-256-CBC decrypt in RAM only
                byte[] gzipBytes;
                using (var aes = Aes.Create())
                {
                    aes.KeySize = 256;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = encKey;
                    aes.IV = Iv;
                    using (var ms = new MemoryStream())
                    using (var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Write))
                    {
                        cs.Write(Cipher, 0, Cipher.Length);
                        cs.FlushFinalBlock();
                        gzipBytes = ms.ToArray();
                    }
                }

                // GZip decompress in RAM
                using (var inMs = new MemoryStream(gzipBytes))
                using (var gz = new GZipStream(inMs, CompressionMode.Decompress))
                using (var outMs = new MemoryStream())
                {
                    gz.CopyTo(outMs);
                    plain = outMs.ToArray();
                }

                // Unpack bundle: [4-byte appLen][appBytes][4-byte coreLen][coreBytes]
                if (plain.Length < 8) { errMsg = "패키지 손상"; return false; }
                int appLen = (int)_C._U32(plain, 0);
                if (appLen <= 0 || 4 + appLen + 4 > plain.Length) { errMsg = "패키지 구조 손상"; return false; }
                int coreLen = (int)_C._U32(plain, 4 + appLen);
                if (coreLen <= 0 || 8 + appLen + coreLen > plain.Length) { errMsg = "코어 구조 손상"; return false; }

                appBytes = new byte[appLen];
                coreBytes = new byte[coreLen];
                Buffer.BlockCopy(plain, 4, appBytes, 0, appLen);
                Buffer.BlockCopy(plain, 8 + appLen, coreBytes, 0, coreLen);
                return true;
            }
            catch (Exception ex)
            {
                errMsg = "복호화 오류: " + ex.Message;
                return false;
            }
            finally
            {
                if (pinBytes != null) Array.Clear(pinBytes, 0, pinBytes.Length);
                if (dk != null) Array.Clear(dk, 0, dk.Length);
                if (encKey != null) Array.Clear(encKey, 0, encKey.Length);
                if (macKey != null) Array.Clear(macKey, 0, macKey.Length);
                if (plain != null) Array.Clear(plain, 0, plain.Length);
            }
        }

        private bool CheckLicense(byte[] macKey, out string errMsg, out string infoMsg)
        {
            errMsg = null; infoMsg = "";
            long nowUnix = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

            if (MaxExpiryUnix > 0 && nowUnix > MaxExpiryUnix)
            {
                var expDt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(MaxExpiryUnix).ToLocalTime();
                errMsg = string.Format("이 파일의 최대 사용 기한({0:yyyy-MM-dd})이 만료되었습니다.\n배포자에게 새 버전을 요청해 주세요.", expDt);
                return false;
            }

            if (TrialDays <= 0)
            {
                infoMsg = "라이선스 인증됨";
                return true;
            }

            byte[] licKey = _C._Sign(macKey, Encoding.UTF8.GetBytes("LIC|" + BuildId + "|" + Environment.MachineName));
            string filePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FanucTpLsConverter", ".lic_" + BuildId);
            string regSub = @"Software\FanucTpLsConverter";
            string regVal = "L_" + BuildId;

            long f1, l1, f2, l2;
            bool ok1 = TryReadLicFile(filePath, licKey, out f1, out l1);
            bool ok2 = TryReadLicReg(regSub, regVal, licKey, out f2, out l2);

            long firstRun = nowUnix;
            long lastSeen = nowUnix;
            if (ok1 && ok2)
            {
                firstRun = Math.Min(f1, f2);
                lastSeen = Math.Max(l1, l2);
            }
            else if (ok1)
            {
                firstRun = f1; lastSeen = l1;
            }
            else if (ok2)
            {
                firstRun = f2; lastSeen = l2;
            }

            // Anti-clock-rollback check (allow 10 min tolerance for NTP drift)
            if (nowUnix + 600 < lastSeen)
            {
                errMsg = "시스템 날짜/시간이 이전으로 되돌려진 것이 감지되었습니다.\nPC 시간을 정상으로 맞춘 뒤 다시 실행해 주세요.";
                return false;
            }

            long trialEnd = firstRun + (long)TrialDays * 86400L;
            if (MaxExpiryUnix > 0 && MaxExpiryUnix < trialEnd) trialEnd = MaxExpiryUnix;

            if (nowUnix > trialEnd)
            {
                var endDt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(trialEnd).ToLocalTime();
                errMsg = string.Format("사용 기간({0}일)이 만료되었습니다. (만료일: {1:yyyy-MM-dd HH:mm})\n배포자에게 새 파일을 요청해 주세요.", TrialDays, endDt);
                return false;
            }

            lastSeen = Math.Max(lastSeen, nowUnix);
            WriteLicBoth(filePath, regSub, regVal, licKey, firstRun, lastSeen);

            double remDays = Math.Max(0, (trialEnd - nowUnix) / 86400.0);
            infoMsg = string.Format("사용 가능 (남은 기간: 약 {0:F1}일)", remDays);
            return true;
        }

        private static string PackLic(byte[] licKey, long firstRun, long lastSeen)
        {
            string payload = firstRun + "|" + lastSeen;
            byte[] sig = _C._Sign(licKey, Encoding.UTF8.GetBytes(payload));
            return payload + "|" + BitConverter.ToString(sig).Replace("-", "").ToLowerInvariant();
        }

        private static bool UnpackLic(string raw, byte[] licKey, out long firstRun, out long lastSeen)
        {
            firstRun = 0; lastSeen = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string[] parts = raw.Trim().Split('|');
            if (parts.Length != 3) return false;
            if (!long.TryParse(parts[0], out firstRun) || !long.TryParse(parts[1], out lastSeen)) return false;
            string expected = PackLic(licKey, firstRun, lastSeen);
            return string.Equals(raw.Trim(), expected, StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryReadLicFile(string path, byte[] licKey, out long f, out long l)
        {
            f = 0; l = 0;
            try
            {
                if (!File.Exists(path)) return false;
                return UnpackLic(File.ReadAllText(path, Encoding.UTF8), licKey, out f, out l);
            }
            catch { return false; }
        }

        private static bool TryReadLicReg(string subKey, string valName, byte[] licKey, out long f, out long l)
        {
            f = 0; l = 0;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(subKey, false))
                {
                    if (k == null) return false;
                    var v = k.GetValue(valName) as string;
                    return UnpackLic(v, licKey, out f, out l);
                }
            }
            catch { return false; }
        }

        private static void WriteLicBoth(string filePath, string subKey, string valName, byte[] licKey, long f, long l)
        {
            string packed = PackLic(licKey, f, l);
            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                if (File.Exists(filePath)) File.SetAttributes(filePath, FileAttributes.Normal);
                File.WriteAllText(filePath, packed, Encoding.UTF8);
                File.SetAttributes(filePath, FileAttributes.Hidden);
            }
            catch { }
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(subKey))
                {
                    if (k != null) k.SetValue(valName, packed, RegistryValueKind.String);
                }
            }
            catch { }
        }
    }

    internal sealed class _PinForm : Form
    {
        private readonly _P pkg;
        private TextBox tbPin;
        private Label lblErr;
        private Button btnOk;
        private int failCount = 0;

        public byte[] AppBytes { get; private set; }
        public byte[] CoreBytes { get; private set; }

        public _PinForm(_P pkg)
        {
            this.pkg = pkg;
            this.Text = "FANUC TP ↔ LS 변환기 v1.4.0 — 보안 잠금";
            this.Size = new Size(430, 290);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Malgun Gothic", 9.5f);
            this.BackColor = Color.FromArgb(15, 23, 42);
            this.ForeColor = Color.White;

            var hdr = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Color.FromArgb(30, 41, 59) };
            hdr.Controls.Add(new Label
            {
                Text = "🔒 FANUC TP ↔ LS 변환기 v1.4.0",
                ForeColor = Color.FromArgb(245, 196, 0),
                Font = new Font("Malgun Gothic", 12.5f, FontStyle.Bold),
                AutoSize = true, Location = new Point(18, 11)
            });
            string sub = pkg.TrialDays > 0
                ? string.Format("AES-256 암호화 보호 · 첫 실행 후 {0}일 사용 가능", pkg.TrialDays)
                : "AES-256 암호화 보호됨";
            hdr.Controls.Add(new Label
            {
                Text = sub,
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Malgun Gothic", 8.5f),
                AutoSize = true, Location = new Point(20, 38)
            });

            var lblPrompt = new Label
            {
                Text = "실행 비밀번호(6자리)를 입력하세요:",
                ForeColor = Color.FromArgb(226, 232, 240),
                Location = new Point(28, 84), AutoSize = true
            };

            tbPin = new TextBox
            {
                Location = new Point(28, 110), Width = 358, Height = 34,
                Font = new Font("Consolas", 16f, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Center,
                UseSystemPasswordChar = true,
                MaxLength = 16,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.FromArgb(245, 196, 0),
                BorderStyle = BorderStyle.FixedSingle
            };

            lblErr = new Label
            {
                Text = "",
                ForeColor = Color.FromArgb(248, 113, 113),
                Font = new Font("Malgun Gothic", 8.8f),
                Location = new Point(28, 152), Size = new Size(360, 40)
            };

            btnOk = new Button
            {
                Text = "🔓 잠금 해제 및 실행",
                Location = new Point(28, 198), Width = 240, Height = 38,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(245, 196, 0),
                ForeColor = Color.FromArgb(15, 23, 42),
                Font = new Font("Malgun Gothic", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnOk.FlatAppearance.BorderSize = 0;
            btnOk.Click += (s, e) => TrySubmit();

            var btnCancel = new Button
            {
                Text = "닫기",
                Location = new Point(278, 198), Width = 108, Height = 38,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(51, 65, 85),
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };

            this.Controls.AddRange(new Control[] { hdr, lblPrompt, tbPin, lblErr, btnOk, btnCancel });
            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
            this.Shown += (s, e) => tbPin.Focus();
        }

        private void TrySubmit()
        {
            string pin = tbPin.Text.Trim();
            if (string.IsNullOrEmpty(pin))
            {
                lblErr.Text = "비밀번호를 입력해 주세요.";
                tbPin.Focus();
                return;
            }
            btnOk.Enabled = false;
            lblErr.ForeColor = Color.FromArgb(148, 163, 184);
            lblErr.Text = "복호화 확인 중...";
            Application.DoEvents();

            byte[] a, c; string err, info;
            if (pkg.TryUnlock(pin, out a, out c, out err, out info))
            {
                AppBytes = a;
                CoreBytes = c;
                this.DialogResult = DialogResult.OK;
                this.Close();
                return;
            }

            failCount++;
            lblErr.ForeColor = Color.FromArgb(248, 113, 113);
            lblErr.Text = err;
            tbPin.Clear();
            if (failCount >= 5)
            {
                lblErr.Text = "비밀번호 5회 오류 — 3초 후 다시 시도할 수 있습니다.";
                Application.DoEvents();
                Thread.Sleep(3000);
                failCount = 0;
            }
            btnOk.Enabled = true;
            tbPin.Focus();
        }
    }

    internal static class _Entry
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (_C._D())
            {
                MessageBox.Show("보안 정책에 의해 분석 도구 환경에서는 실행할 수 없습니다.", "보안 경고", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 9;
            }

            _P pkg;
            try { pkg = _P.Load(); }
            catch (Exception ex)
            {
                MessageBox.Show("프로그램 파일이 손상되었습니다: " + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 2;
            }

            // Optional CLI unlock (--pin <PIN> --ls2tp/--tp2ls ...)
            string cliPin = null;
            var passArgs = new System.Collections.Generic.List<string>();
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--pin" && i + 1 < args.Length) { cliPin = args[++i]; }
                    else { passArgs.Add(args[i]); }
                }
            }

            byte[] appBytes = null, coreBytes = null;
            if (cliPin != null && passArgs.Count > 0)
            {
                string err, info;
                if (!pkg.TryUnlock(cliPin, out appBytes, out coreBytes, out err, out info))
                {
                    Console.Error.WriteLine("UNLOCK_FAILED: " + err);
                    return 3;
                }
            }
            else
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var dlg = new _PinForm(pkg))
                {
                    if (dlg.ShowDialog() != DialogResult.OK || dlg.AppBytes == null || dlg.CoreBytes == null)
                        return 0;
                    appBytes = dlg.AppBytes;
                    coreBytes = dlg.CoreBytes;
                }
            }

            // Load core and app strictly in memory (zero plaintext files on disk)
            Assembly coreAsm = Assembly.Load(coreBytes);
            Array.Clear(coreBytes, 0, coreBytes.Length);

            AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
            {
                var req = new AssemblyName(e.Name);
                if (req.Name.Equals("FanucTpLsConverter", StringComparison.OrdinalIgnoreCase))
                    return coreAsm;
                return null;
            };

            Assembly appAsm = Assembly.Load(appBytes);
            Array.Clear(appBytes, 0, appBytes.Length);

            Type runner = appAsm.GetType("FanucConverter.AppV13.AppRunner", true);
            MethodInfo runM = runner.GetMethod("Run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            object ret = runM.Invoke(null, new object[] { passArgs.ToArray() });
            return ret is int ? (int)ret : 0;
        }
    }
}
