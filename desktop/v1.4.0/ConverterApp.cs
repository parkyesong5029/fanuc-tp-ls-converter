using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using FanucConverter.Core;

[assembly: AssemblyTitle("FANUC TP <-> LS Converter")]
[assembly: AssemblyDescription("FANUC R-30iA/R-30iB TP <-> LS Bidirectional Converter (Multi-Program + Real Pendant Position/OVERRIDE Fix)")]
[assembly: AssemblyProduct("FANUC TP <-> LS Converter")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]

namespace FanucConverter.AppV13
{
    public static class TpCompatEngine
    {
        private static readonly Regex PosBlockRx = new Regex(
            @"P\[(\d+)(?:\s*:\s*""([^""]*)"")?\s*\]\s*\{([\s\S]*?)\}\s*;",
            RegexOptions.Compiled);
        private static readonly Regex UfRx = new Regex(@"UF\s*:\s*([0-9A-Fa-f]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex UtRx = new Regex(@"UT\s*:\s*([0-9A-Fa-f]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex CfgRx = new Regex(@"CONFIG\s*:\s*'([^']*)'", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex FileNameRx = new Regex(@"(?m)^\s*FILE_NAME\s*=\s*([^;]*);", RegexOptions.Compiled);
        private static readonly Regex RawOvrRx = new Regex(@"!RAW_TP_HEX:1864([0-9a-fA-F]+)\s*;", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static ushort ReadU16BE(byte[] b, int o) { return (ushort)((b[o] << 8) | b[o + 1]); }
        private static void WriteU16BE(List<byte> list, int v) { list.Add((byte)((v >> 8) & 0xFF)); list.Add((byte)(v & 0xFF)); }
        private static float ReadF32BE(byte[] b, int o)
        {
            byte[] a = new[] { b[o + 3], b[o + 2], b[o + 1], b[o] };
            return BitConverter.ToSingle(a, 0);
        }
        private static void WriteF32BE(List<byte> list, float v)
        {
            byte[] a = BitConverter.GetBytes(v);
            list.Add(a[3]); list.Add(a[2]); list.Add(a[1]); list.Add(a[0]);
        }

        private static int ParseFrameNum(string s, int defVal)
        {
            if (string.IsNullOrWhiteSpace(s)) return defVal;
            s = s.Trim().ToUpperInvariant();
            if (s == "F") return 15;
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? (v & 0x0F) : defVal;
        }

        private static bool TryExtractAxis(string body, string axisName, out float val)
        {
            val = 0f;
            var m = Regex.Match(body, @"\b" + axisName + @"\s*=\s*([+\-]?(?:\d+\.?\d*|\.\d+))", RegexOptions.IgnoreCase);
            if (!m.Success) return false;
            return float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out val);
        }

        private static byte[] BuildCommentBytes(string cmt)
        {
            if (string.IsNullOrEmpty(cmt)) return new byte[0];
            byte[] asc = Encoding.ASCII.GetBytes(cmt);
            int padLen = ((asc.Length + 2) / 2) * 2; // NUL-terminated + even-byte padded (matches real FANUC R-30iB)
            byte[] res = new byte[padLen];
            Array.Copy(asc, res, asc.Length);
            return res;
        }

        private static byte[] EncodeConfigBytes(string cfgStr)
        {
            // Returns [t1, t2, t3, cfgFlags]
            byte t1 = 0, t2 = 0, t3 = 0, flags = 0x30; // default N U T, 0, 0, 0
            if (string.IsNullOrWhiteSpace(cfgStr)) return new[] { t1, t2, t3, flags };
            string[] parts = cfgStr.Split(',');
            if (parts.Length >= 1)
            {
                string letters = parts[0].ToUpperInvariant();
                byte f = 0;
                if (letters.Contains("F")) f |= 0x80;
                if (letters.Contains("L")) f |= 0x40;
                if (letters.Contains("U")) f |= 0x20;
                if (letters.Contains("T")) f |= 0x10;
                flags = f;
            }
            int tv;
            if (parts.Length >= 2 && int.TryParse(parts[1].Trim(), out tv)) t1 = unchecked((byte)(sbyte)tv);
            if (parts.Length >= 3 && int.TryParse(parts[2].Trim(), out tv)) t2 = unchecked((byte)(sbyte)tv);
            if (parts.Length >= 4 && int.TryParse(parts[3].Trim(), out tv)) t3 = unchecked((byte)(sbyte)tv);
            return new[] { t1, t2, t3, flags };
        }

        private static byte[] EncodePositionsRealFanuc(string lsText)
        {
            var outBytes = new List<byte>();
            int posIdx = lsText.IndexOf("/POS", StringComparison.OrdinalIgnoreCase);
            if (posIdx < 0) return outBytes.ToArray();
            int endIdx = lsText.IndexOf("/END", posIdx, StringComparison.OrdinalIgnoreCase);
            string posSec = endIdx > posIdx ? lsText.Substring(posIdx + 4, endIdx - (posIdx + 4)) : lsText.Substring(posIdx + 4);

            foreach (Match m in PosBlockRx.Matches(posSec))
            {
                int pnum = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                string cmt = m.Groups[2].Success ? m.Groups[2].Value : "";
                string body = m.Groups[3].Value;

                int uf = 0, ut = 1;
                var mUf = UfRx.Match(body); if (mUf.Success) uf = ParseFrameNum(mUf.Groups[1].Value, 0);
                var mUt = UtRx.Match(body); if (mUt.Success) ut = ParseFrameNum(mUt.Groups[1].Value, 1);
                byte ufut = (byte)(((uf & 0x0F) << 4) | (ut & 0x0F));

                byte[] cmtBytes = BuildCommentBytes(cmt);
                byte flagByte = cmtBytes.Length > 0 ? (byte)0x21 : (byte)0x00;

                float j1, j2, j3, j4, j5, j6;
                float x, y, z, w, p, r;
                if (TryExtractAxis(body, "J1", out j1) && TryExtractAxis(body, "J2", out j2) && TryExtractAxis(body, "J3", out j3))
                {
                    TryExtractAxis(body, "J4", out j4);
                    TryExtractAxis(body, "J5", out j5);
                    TryExtractAxis(body, "J6", out j6);
                    const float D2R = (float)(Math.PI / 180.0);
                    int recLen = 32 + cmtBytes.Length;
                    WriteU16BE(outBytes, recLen);
                    WriteU16BE(outBytes, pnum);
                    outBytes.Add(0x01); outBytes.Add(flagByte);
                    outBytes.Add(0x1C); outBytes.Add(0x19); outBytes.Add(0x30); outBytes.Add(ufut);
                    WriteF32BE(outBytes, j1 * D2R); WriteF32BE(outBytes, j2 * D2R); WriteF32BE(outBytes, j3 * D2R);
                    WriteF32BE(outBytes, j4 * D2R); WriteF32BE(outBytes, j5 * D2R); WriteF32BE(outBytes, j6 * D2R);
                    outBytes.AddRange(cmtBytes);
                }
                else if (TryExtractAxis(body, "X", out x) && TryExtractAxis(body, "Y", out y) && TryExtractAxis(body, "Z", out z))
                {
                    TryExtractAxis(body, "W", out w);
                    TryExtractAxis(body, "P", out p);
                    TryExtractAxis(body, "R", out r);
                    var mCfg = CfgRx.Match(body);
                    byte[] cfg = EncodeConfigBytes(mCfg.Success ? mCfg.Groups[1].Value : "N U T, 0, 0, 0");
                    int recLen = 36 + cmtBytes.Length;
                    WriteU16BE(outBytes, recLen);
                    WriteU16BE(outBytes, pnum);
                    outBytes.Add(0x01); outBytes.Add(flagByte);
                    outBytes.Add(0x20); outBytes.Add(0x12); outBytes.Add(0x00); outBytes.Add(ufut);
                    WriteF32BE(outBytes, x); WriteF32BE(outBytes, y); WriteF32BE(outBytes, z);
                    WriteF32BE(outBytes, w); WriteF32BE(outBytes, p); WriteF32BE(outBytes, r);
                    outBytes.AddRange(cfg);
                    outBytes.AddRange(cmtBytes);
                }
                else
                {
                    // Uninitialized position record (matches real FANUC: 00 02 <u16 posNum>)
                    WriteU16BE(outBytes, 2);
                    WriteU16BE(outBytes, pnum);
                }
            }
            return outBytes.ToArray();
        }

        private static byte[] EncodeCleanSection4(string lsText)
        {
            var m = FileNameRx.Match(lsText);
            if (!m.Success) return new byte[0];
            string fn = m.Groups[1].Value.Trim();
            // Skip empty or invalid non-FANUC filenames containing spaces (e.g., "LS import")
            if (string.IsNullOrEmpty(fn) || fn.IndexOf(' ') >= 0 || fn.Equals("LS_IMPORT", StringComparison.OrdinalIgnoreCase))
                return new byte[0];
            byte[] asc = Encoding.ASCII.GetBytes(fn);
            int padNameLen = ((asc.Length + 2) / 2) * 2;
            int totalStrLen = 4 + padNameLen; // "LANG" + padded NUL-terminated name
            if (totalStrLen > 255) return new byte[0];
            var s4 = new List<byte> { 0x00, 0x00, 0x00, 0x00, (byte)totalStrLen, (byte)'L', (byte)'A', (byte)'N', (byte)'G' };
            s4.AddRange(asc);
            for (int i = asc.Length; i < padNameLen; i++) s4.Add(0x00);
            return s4.ToArray();
        }

        public static byte[] CompileLsToTp(string lsText, LsCompileOptions opts, out List<string> warnings)
        {
            if (opts == null) opts = new LsCompileOptions();
            byte[] baseTp = LsToTp.Convert(lsText, opts, out warnings);
            try
            {
                bool wasComp = Lzss.IsCompressed(baseTp);
                byte[] raw = wasComp ? Lzss.Decompress(baseTp) : baseTp;
                if (raw == null || raw.Length < 24) return baseTp;

                int hdrType = raw[2];
                int s1Pos = (hdrType == 3) ? 0x2A : 0x12;
                if (s1Pos + 5 >= raw.Length || raw[s1Pos] != 0xFF || raw[s1Pos + 1] != 0xFF || raw[s1Pos + 2] != 0x01)
                    return baseTp;

                int s1Len = ReadU16BE(raw, s1Pos + 3);
                int s2Pos = s1Pos + 5 + s1Len;
                if (s2Pos + 3 > raw.Length || raw[s2Pos] != 0xFF || raw[s2Pos + 1] != 0xFF || raw[s2Pos + 2] != 0x02)
                    return baseTp;

                // Walk Section 2 (instructions) and patch OVERRIDE opcode (0x8A -> 0x18 0x64)
                var newS2 = new List<byte>();
                int p = s2Pos + 3;
                int s3Pos = -1;
                while (p + 2 <= raw.Length)
                {
                    if (p + 3 <= raw.Length && raw[p] == 0xFF && raw[p + 1] == 0xFF && raw[p + 2] == 0x03)
                    {
                        s3Pos = p;
                        break;
                    }
                    int ilen = ReadU16BE(raw, p);
                    if (p + 2 + ilen > raw.Length) return baseTp;
                    if (ilen >= 2 && raw[p + 2] == 0x8A)
                    {
                        // Real FANUC OVERRIDE= opcode is 0x18 0x64 (e.g. OVERRIDE=80% -> 18 64 01 01 50, OVERRIDE=R[1] -> 18 64 03 02 00 01)
                        WriteU16BE(newS2, ilen + 1);
                        newS2.Add(0x18);
                        newS2.Add(0x64);
                        for (int k = 1; k < ilen; k++) newS2.Add(raw[p + 2 + k]);
                    }
                    else
                    {
                        for (int k = 0; k < 2 + ilen; k++) newS2.Add(raw[p + k]);
                    }
                    p += 2 + ilen;
                }
                if (s3Pos < 0) return baseTp;

                // Rebuild Section 3 (/POS) in 100% real FANUC R-30iB binary format
                byte[] newS3 = EncodePositionsRealFanuc(lsText);

                // Clean Section 4 (FILE_NAME / APPL)
                byte[] newS4 = EncodeCleanSection4(lsText);

                var rebuilt = new List<byte>(raw.Length + 64);
                for (int i = 0; i < s2Pos; i++) rebuilt.Add(raw[i]);
                rebuilt.Add(0xFF); rebuilt.Add(0xFF); rebuilt.Add(0x02);
                rebuilt.AddRange(newS2);
                rebuilt.Add(0xFF); rebuilt.Add(0xFF); rebuilt.Add(0x03);
                rebuilt.AddRange(newS3);
                rebuilt.Add(0xFF); rebuilt.Add(0xFF); rebuilt.Add(0x04);
                rebuilt.AddRange(newS4);
                rebuilt.Add(0xFF); rebuilt.Add(0xFF);

                byte[] finalRaw = rebuilt.ToArray();
                return opts.Uncompressed ? finalRaw : Lzss.Compress(finalRaw);
            }
            catch
            {
                return baseTp;
            }
        }

        private static string DecodePositionsRealFanuc(byte[] s3)
        {
            var sb = new StringBuilder();
            int off = 0;
            const double R2D = 180.0 / Math.PI;
            while (off + 2 <= s3.Length)
            {
                int rlen = ReadU16BE(s3, off);
                if (rlen == 0 || off + 2 + rlen > s3.Length) break;
                int pnum = ReadU16BE(s3, off + 2);
                if (rlen == 2)
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "P[{0}]{{\r\n   GP1:\r\n}};\r\n", pnum);
                }
                else if (rlen >= 32)
                {
                    byte flags = s3[off + 5];
                    byte dataLen = s3[off + 6];
                    byte type0 = s3[off + 7];
                    byte ufut = s3[off + 9];
                    int uf = (ufut >> 4) & 0x0F;
                    int ut = ufut & 0x0F;
                    string ufStr = uf == 15 ? "F" : uf.ToString(CultureInfo.InvariantCulture);
                    string utStr = ut == 15 ? "F" : ut.ToString(CultureInfo.InvariantCulture);

                    bool isJoint = (dataLen == 0x1C && type0 == 0x19);
                    int baseRecLen = isJoint ? 32 : 36;
                    string cmt = "";
                    if ((flags & 0x20) != 0 && rlen > baseRecLen)
                    {
                        int cStart = off + 2 + baseRecLen;
                        int cMax = rlen - baseRecLen;
                        int cLen = 0;
                        while (cLen < cMax && s3[cStart + cLen] != 0) cLen++;
                        if (cLen > 0) cmt = Encoding.ASCII.GetString(s3, cStart, cLen);
                    }
                    string pHdr = string.IsNullOrEmpty(cmt) ? ("P[" + pnum + "]") : ("P[" + pnum + ":\"" + cmt + "\"]");

                    if (isJoint)
                    {
                        double j1 = ReadF32BE(s3, off + 10) * R2D;
                        double j2 = ReadF32BE(s3, off + 14) * R2D;
                        double j3 = ReadF32BE(s3, off + 18) * R2D;
                        double j4 = ReadF32BE(s3, off + 22) * R2D;
                        double j5 = ReadF32BE(s3, off + 26) * R2D;
                        double j6 = ReadF32BE(s3, off + 30) * R2D;
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "{0}{{\r\n   GP1:\r\n\tUF : {1}, UT : {2},\t\r\n\tJ1= {3,9:F3} deg,\tJ2= {4,9:F3} deg,\tJ3= {5,9:F3} deg,\r\n\tJ4= {6,9:F3} deg,\tJ5= {7,9:F3} deg,\tJ6= {8,9:F3} deg\r\n}};\r\n",
                            pHdr, ufStr, utStr, j1, j2, j3, j4, j5, j6);
                    }
                    else if (rlen >= 36)
                    {
                        float x = ReadF32BE(s3, off + 10);
                        float y = ReadF32BE(s3, off + 14);
                        float z = ReadF32BE(s3, off + 18);
                        float w = ReadF32BE(s3, off + 22);
                        float pp = ReadF32BE(s3, off + 26);
                        float r = ReadF32BE(s3, off + 30);
                        sbyte t1 = unchecked((sbyte)s3[off + 34]);
                        sbyte t2 = unchecked((sbyte)s3[off + 35]);
                        sbyte t3 = unchecked((sbyte)s3[off + 36]);
                        byte cf = s3[off + 37];
                        string c1 = (cf & 0x80) != 0 ? "F" : "N";
                        string c2 = (cf & 0x20) != 0 ? "U" : "D";
                        string c3 = (cf & 0x10) != 0 ? "T" : "B";
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "{0}{{\r\n   GP1:\r\n\tUF : {1}, UT : {2},\t\tCONFIG : '{3} {4} {5}, {6}, {7}, {8}',\r\n\tX = {9,9:F3}  mm,\tY = {10,9:F3}  mm,\tZ = {11,9:F3}  mm,\r\n\tW = {12,9:F3} deg,\tP = {13,9:F3} deg,\tR = {14,9:F3} deg\r\n}};\r\n",
                            pHdr, ufStr, utStr, c1, c2, c3, t1, t2, t3, x, y, z, w, pp, r);
                    }
                }
                off += 2 + rlen;
            }
            return sb.ToString();
        }

        public static string DecompileTpToLs(byte[] tpBytes, CommentTable comments, out List<string> warnings)
        {
            string ls = TpToLs.Convert(tpBytes, comments, out warnings);
            try
            {
                // 1. Decode real FANUC OVERRIDE (0x18 0x64 ...) instead of !RAW_TP_HEX:1864...
                if (ls.IndexOf("!RAW_TP_HEX:1864", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ls = RawOvrRx.Replace(ls, m =>
                    {
                        string hx = m.Groups[1].Value;
                        if (hx.Length == 6 && hx.StartsWith("0101", StringComparison.OrdinalIgnoreCase))
                        {
                            int val = Convert.ToInt32(hx.Substring(4, 2), 16);
                            return "OVERRIDE=" + val + "% ;";
                        }
                        if (hx.Length == 12 && hx.StartsWith("0102", StringComparison.OrdinalIgnoreCase))
                        {
                            int val = Convert.ToInt32(hx.Substring(4, 8), 16);
                            return "OVERRIDE=" + val + "% ;";
                        }
                        if (hx.Length == 8 && hx.StartsWith("0302", StringComparison.OrdinalIgnoreCase))
                        {
                            int rIdx = Convert.ToInt32(hx.Substring(4, 4), 16);
                            string cmt = comments != null ? comments.Get("R", rIdx) : null;
                            return string.IsNullOrEmpty(cmt) ? ("OVERRIDE=R[" + rIdx + "] ;") : ("OVERRIDE=R[" + rIdx + ":" + cmt + "] ;");
                        }
                        return m.Value;
                    });
                }

                // 2. If Section 3 has commented (0x21) or uninitialized (len=2) positions that v1.2 core skipped, decode them cleanly
                var parsed = TpToLs.Parse(tpBytes);
                if (parsed != null && parsed.Section3Pos != null && parsed.Section3Pos.Length > 0)
                {
                    bool needsPosFix = false;
                    int off = 0;
                    var s3 = parsed.Section3Pos;
                    while (off + 2 <= s3.Length)
                    {
                        int rlen = ReadU16BE(s3, off);
                        if (rlen == 0 || off + 2 + rlen > s3.Length) break;
                        if (rlen == 2 || (rlen > 36 && (s3[off + 5] & 0x20) != 0) || (rlen >= 10 && (((s3[off + 9] >> 4) == 15) || ((s3[off + 9] & 15) == 15))))
                        {
                            needsPosFix = true;
                            break;
                        }
                        off += 2 + rlen;
                    }
                    if (needsPosFix)
                    {
                        int posIdx = ls.IndexOf("/POS", StringComparison.OrdinalIgnoreCase);
                        int endIdx = posIdx >= 0 ? ls.IndexOf("/END", posIdx, StringComparison.OrdinalIgnoreCase) : -1;
                        if (posIdx >= 0 && endIdx > posIdx)
                        {
                            string decodedPos = DecodePositionsRealFanuc(s3);
                            ls = ls.Substring(0, posIdx) + "/POS\r\n" + decodedPos + ls.Substring(endIdx);
                        }
                    }
                }
            }
            catch { }
            return ls;
        }
    }

    public static class MultiLsHelper
    {
        public class LsChunk
        {
            public string ProgramName;
            public string Content;
        }

        private static readonly Regex ProgSplitRx = new Regex(@"(?m)(?=^\s*/PROG\b)", RegexOptions.Compiled);
        private static readonly Regex ProgNameRx = new Regex(@"^\s*/PROG\s+([A-Za-z0-9_\-]+)", RegexOptions.Multiline | RegexOptions.Compiled);

        public static List<LsChunk> SplitPrograms(string lsText)
        {
            var result = new List<LsChunk>();
            if (string.IsNullOrWhiteSpace(lsText)) return result;

            string norm = lsText.TrimStart('\uFEFF');
            string[] parts = ProgSplitRx.Split(norm);
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string raw in parts)
            {
                string chunk = raw.Trim();
                if (string.IsNullOrEmpty(chunk)) continue;
                if (!LsToTp.IsProgramLs(chunk)) continue;

                var m = ProgNameRx.Match(chunk);
                string baseName = m.Success ? m.Groups[1].Value.Trim() : ("PROG_" + (result.Count + 1));
                foreach (char bad in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(bad, '_');
                string finalName = baseName;
                int dup = 2;
                while (usedNames.Contains(finalName)) { finalName = baseName + "_" + (dup++); }
                usedNames.Add(finalName);

                result.Add(new LsChunk { ProgramName = finalName, Content = chunk + "\r\n" });
            }
            return result;
        }
    }

    public class MainForm : Form
    {
        public const string APP_VERSION = "1.4.0";

        private class ConvertedItem
        {
            public string SourceDisplay;
            public string OutputFileName;
            public string SavedPath;
            public byte[] TpBytes;
            public string LsText;
            public int WarningCount;
            public List<string> Warnings = new List<string>();
            public string Status;
        }

        private TabControl tabs;
        private ToolTip tips;

        // TP -> LS controls
        private TextBox tbTpIn, tbTpOut, tbTpCmt;
        private CheckBox chkTpAutoCmt;
        private ListView lvTp;
        private TextBox tbTpLog;
        private Button btnTpSaveOne, btnTpSaveAll, btnTpSaveMerged, btnTpOpenDir;
        private string[] tpMultiInputs = null;
        private readonly List<ConvertedItem> tpItems = new List<ConvertedItem>();

        // LS -> TP controls
        private TextBox tbLsIn, tbLsOut;
        private CheckBox chkLsUncomp, chkLsStrict;
        private ListView lvLs;
        private TextBox tbLsLog;
        private Button btnLsSaveOne, btnLsSaveAll, btnLsInspect, btnLsOpenDir;
        private string[] lsMultiInputs = null;
        private readonly List<ConvertedItem> lsItems = new List<ConvertedItem>();

        // Inspector controls
        private TextBox tbInspIn, tbInspCode;
        private ListView lvInspMeta;
        private Button btnInspSaveLs, btnInspSaveTp;
        private byte[] inspTpBytes;
        private string inspLsText;
        private string inspBaseName = "PROGRAM";

        private string defaultSaveDir;

        public MainForm(string initialFile)
        {
            defaultSaveDir = LoadDefaultSaveDir();
            BuildUi();
            if (!string.IsNullOrEmpty(initialFile) && File.Exists(initialFile))
            {
                string ext = Path.GetExtension(initialFile).ToLowerInvariant();
                if (ext == ".tp") { tbTpIn.Text = initialFile; tabs.SelectedIndex = 0; InspectFile(initialFile); }
                else if (ext == ".ls") { tbLsIn.Text = initialFile; tabs.SelectedIndex = 1; }
            }
        }

        private static string GetSettingsFilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FanucTpLsConverter");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.txt");
        }

        private static string GetSystemDownloadsDir()
        {
            string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            return Directory.Exists(dl) ? dl : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        private static string LoadDefaultSaveDir()
        {
            try
            {
                string p = GetSettingsFilePath();
                if (File.Exists(p))
                {
                    string s = File.ReadAllText(p, Encoding.UTF8).Trim();
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            }
            catch { }
            return "";
        }

        private static void SaveDefaultSaveDir(string dir)
        {
            try { File.WriteAllText(GetSettingsFilePath(), dir ?? "", Encoding.UTF8); } catch { }
        }

        private void BuildUi()
        {
            this.Text = "FANUC TP <-> LS 변환기 v" + APP_VERSION + "  (멀티 프로그램 .LS 전체 변환 지원)";
            this.Size = new Size(940, 680);
            this.MinimumSize = new Size(820, 580);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Malgun Gothic", 9.5f);
            this.BackColor = Color.FromArgb(245, 247, 250);
            this.AllowDrop = true;
            this.DragEnter += OnFormDragEnter;
            this.DragDrop += OnFormDragDrop;

            tips = new ToolTip();

            // Header Banner
            var hdr = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Color.FromArgb(26, 32, 44), Padding = new Padding(14, 8, 14, 8) };
            var lblTitle = new Label
            {
                Text = "FANUC TP ↔ LS 변환기  v" + APP_VERSION,
                ForeColor = Color.FromArgb(245, 196, 0),
                Font = new Font("Malgun Gothic", 13.5f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(14, 7)
            };
            var lblSub = new Label
            {
                Text = "R-30iA / R-30iB 바이너리(.tp) ↔ ASCII(.ls) 양방향 변환 · 다중 /PROG 묶음(ALL_PROGRAMS.LS) 자동 분리 전체 변환",
                ForeColor = Color.FromArgb(190, 204, 220),
                Font = new Font("Malgun Gothic", 8.5f),
                AutoSize = true,
                Location = new Point(15, 32)
            };
            hdr.Controls.Add(lblTitle);
            hdr.Controls.Add(lblSub);

            tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
            var tp1 = new TabPage("  TP → LS 변환  ");
            var tp2 = new TabPage("  LS → TP 변환 (멀티 .LS 지원)  ");
            var tp3 = new TabPage("  파일 분석 / 미리보기  ");
            BuildTp2LsTab(tp1);
            BuildLs2TpTab(tp2);
            BuildInspectorTab(tp3);
            tabs.TabPages.Add(tp1);
            tabs.TabPages.Add(tp2);
            tabs.TabPages.Add(tp3);

            this.Controls.Add(tabs);
            this.Controls.Add(hdr);
        }

        private Button MakeBtn(string text, bool primary, int width)
        {
            var b = new Button
            {
                Text = text,
                Width = width,
                Height = 29,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Malgun Gothic", 9f, primary ? FontStyle.Bold : FontStyle.Regular),
                BackColor = primary ? Color.FromArgb(37, 99, 235) : Color.White,
                ForeColor = primary ? Color.White : Color.FromArgb(30, 41, 59)
            };
            b.FlatAppearance.BorderColor = primary ? Color.FromArgb(29, 78, 216) : Color.FromArgb(180, 192, 208);
            return b;
        }

        private Button MakeGreenBtn(string text, int width)
        {
            var b = MakeBtn(text, true, width);
            b.BackColor = Color.FromArgb(22, 163, 74);
            b.FlatAppearance.BorderColor = Color.FromArgb(21, 128, 61);
            return b;
        }

        private void BuildTp2LsTab(TabPage page)
        {
            page.BackColor = Color.FromArgb(248, 250, 252);
            page.Padding = new Padding(12);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 65));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 35));

            // Row 0: Input
            var pIn = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            pIn.Controls.Add(new Label { Text = "입력 (.tp / 폴더):", Width = 115, TextAlign = ContentAlignment.MiddleLeft, Height = 29 });
            tbTpIn = new TextBox { Width = 470, Height = 27, Margin = new Padding(0, 3, 6, 3) };
            var bFile = MakeBtn("파일 선택", false, 84);
            bFile.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Filter = "FANUC TP (*.tp)|*.tp|All (*.*)|*.*", Multiselect = true })
                {
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        tpMultiInputs = dlg.FileNames.Length > 1 ? dlg.FileNames : null;
                        tbTpIn.Text = dlg.FileNames.Length > 1 ? string.Join(";", dlg.FileNames) : dlg.FileName;
                    }
                }
            };
            var bDir = MakeBtn("폴더 선택", false, 84);
            bDir.Click += (s, e) =>
            {
                using (var dlg = new FolderBrowserDialog { Description = ".tp 파일이 있는 백업 폴더 선택" })
                {
                    if (dlg.ShowDialog() == DialogResult.OK) { tpMultiInputs = null; tbTpIn.Text = dlg.SelectedPath; }
                }
            };
            pIn.Controls.AddRange(new Control[] { tbTpIn, bFile, bDir });

            // Row 1: Output & Comments
            var pOut = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            pOut.Controls.Add(new Label { Text = "저장 폴더:", Width = 115, TextAlign = ContentAlignment.MiddleLeft, Height = 29 });
            tbTpOut = new TextBox { Width = 380, Height = 27, Text = defaultSaveDir, Margin = new Padding(0, 3, 6, 3) };
            var bOutDir = MakeBtn("위치 설정", false, 82);
            bOutDir.Click += (s, e) => ChooseSaveDir(tbTpOut);
            var bOutDl = MakeBtn("다운로드", false, 78);
            bOutDl.Click += (s, e) => { tbTpOut.Text = GetSystemDownloadsDir(); SaveDefaultSaveDir(tbTpOut.Text); };
            var bOutSrc = MakeBtn("원본폴더", false, 78);
            bOutSrc.Click += (s, e) => { tbTpOut.Text = ""; SaveDefaultSaveDir(""); };
            pOut.Controls.AddRange(new Control[] { tbTpOut, bOutDir, bOutDl, bOutSrc });

            // Row 2: Options + Run
            var pAct = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Padding = new Padding(0, 4, 0, 4) };
            chkTpAutoCmt = new CheckBox { Text = "백업 주석 자동복원(.vr/.sv/summary.dg)", Checked = true, AutoSize = true, Margin = new Padding(4, 6, 10, 0) };
            tbTpCmt = new TextBox { Width = 160, Height = 25, Margin = new Padding(0, 3, 6, 3) };
            tips.SetToolTip(tbTpCmt, "별도 주석 폴더 지정 시 입력 (비우면 입력 파일과 같은 폴더 자동 탐색)");
            var bRun = MakeBtn("▶ TP → LS 변환 실행", true, 165);
            bRun.Click += (s, e) => RunTp2Ls();
            btnTpSaveOne = MakeGreenBtn("선택 저장", 85); btnTpSaveOne.Enabled = false;
            btnTpSaveOne.Click += (s, e) => SaveSelectedTpItem();
            btnTpSaveAll = MakeGreenBtn("전체 저장", 85); btnTpSaveAll.Enabled = false;
            btnTpSaveAll.Click += (s, e) => SaveAllTpItems();
            btnTpSaveMerged = MakeBtn("ALL_PROGRAMS.LS 합치기", false, 162); btnTpSaveMerged.Enabled = false;
            btnTpSaveMerged.Click += (s, e) => SaveMergedAllProgramsLs();
            btnTpOpenDir = MakeBtn("폴더 열기", false, 80); btnTpOpenDir.Enabled = false;
            btnTpOpenDir.Click += (s, e) => { if (tpItems.Count > 0 && !string.IsNullOrEmpty(tpItems[0].SavedPath)) OpenInExplorer(Path.GetDirectoryName(tpItems[0].SavedPath)); };
            pAct.Controls.AddRange(new Control[] { chkTpAutoCmt, bRun, btnTpSaveOne, btnTpSaveAll, btnTpSaveMerged, btnTpOpenDir });

            // Row 3: Results ListView
            lvTp = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
            lvTp.Columns.Add("원본 파일", 210);
            lvTp.Columns.Add("변환 파일 (.ls)", 200);
            lvTp.Columns.Add("크기", 90);
            lvTp.Columns.Add("경고", 65);
            lvTp.Columns.Add("상태", 280);
            lvTp.SelectedIndexChanged += (s, e) => { btnTpSaveOne.Enabled = lvTp.SelectedIndices.Count > 0; };
            lvTp.DoubleClick += (s, e) =>
            {
                if (lvTp.SelectedIndices.Count == 0) return;
                var it = tpItems[lvTp.SelectedIndices[0]];
                if (it.TpBytes != null) { InspectTpBytes(it.TpBytes, it.OutputFileName, Path.GetDirectoryName(it.SavedPath ?? "")); tabs.SelectedIndex = 2; }
            };

            // Row 4: Log
            tbTpLog = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 9f), BackColor = Color.FromArgb(18, 22, 28), ForeColor = Color.FromArgb(203, 213, 225) };

            root.Controls.Add(pIn, 0, 0);
            root.Controls.Add(pOut, 0, 1);
            root.Controls.Add(pAct, 0, 2);
            root.Controls.Add(lvTp, 0, 3);
            root.Controls.Add(tbTpLog, 0, 4);
            page.Controls.Add(root);
        }

        private void BuildLs2TpTab(TabPage page)
        {
            page.BackColor = Color.FromArgb(248, 250, 252);
            page.Padding = new Padding(12);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 65));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 35));

            // Row 0: Input
            var pIn = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            pIn.Controls.Add(new Label { Text = "입력 (.ls / 폴더):", Width = 115, TextAlign = ContentAlignment.MiddleLeft, Height = 29 });
            tbLsIn = new TextBox { Width = 470, Height = 27, Margin = new Padding(0, 3, 6, 3) };
            var bFile = MakeBtn("파일 선택", false, 84);
            bFile.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Filter = "FANUC LS (*.ls;*.LS)|*.ls;*.LS|All (*.*)|*.*", Multiselect = true })
                {
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        lsMultiInputs = dlg.FileNames.Length > 1 ? dlg.FileNames : null;
                        tbLsIn.Text = dlg.FileNames.Length > 1 ? string.Join(";", dlg.FileNames) : dlg.FileName;
                    }
                }
            };
            var bDir = MakeBtn("폴더 선택", false, 84);
            bDir.Click += (s, e) =>
            {
                using (var dlg = new FolderBrowserDialog { Description = ".ls 파일이 있는 폴더 선택" })
                {
                    if (dlg.ShowDialog() == DialogResult.OK) { lsMultiInputs = null; tbLsIn.Text = dlg.SelectedPath; }
                }
            };
            pIn.Controls.AddRange(new Control[] { tbLsIn, bFile, bDir });

            // Row 1: Output
            var pOut = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
            pOut.Controls.Add(new Label { Text = "저장 폴더:", Width = 115, TextAlign = ContentAlignment.MiddleLeft, Height = 29 });
            tbLsOut = new TextBox { Width = 380, Height = 27, Text = defaultSaveDir, Margin = new Padding(0, 3, 6, 3) };
            var bOutDir = MakeBtn("위치 설정", false, 82);
            bOutDir.Click += (s, e) => ChooseSaveDir(tbLsOut);
            var bOutDl = MakeBtn("다운로드", false, 78);
            bOutDl.Click += (s, e) => { tbLsOut.Text = GetSystemDownloadsDir(); SaveDefaultSaveDir(tbLsOut.Text); };
            var bOutSrc = MakeBtn("원본폴더", false, 78);
            bOutSrc.Click += (s, e) => { tbLsOut.Text = ""; SaveDefaultSaveDir(""); };
            pOut.Controls.AddRange(new Control[] { tbLsOut, bOutDir, bOutDl, bOutSrc });

            // Row 2: Options + Run
            var pAct = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Padding = new Padding(0, 4, 0, 4) };
            chkLsUncomp = new CheckBox { Text = "비압축 RAW", AutoSize = true, Margin = new Padding(4, 6, 8, 0) };
            chkLsStrict = new CheckBox { Text = "엄격 모드", AutoSize = true, Margin = new Padding(0, 6, 12, 0) };
            var bRun = MakeBtn("▶ LS → TP 변환 실행", true, 165);
            bRun.Click += (s, e) => RunLs2Tp();
            btnLsSaveOne = MakeGreenBtn("선택 저장", 85); btnLsSaveOne.Enabled = false;
            btnLsSaveOne.Click += (s, e) => SaveSelectedLsItem();
            btnLsSaveAll = MakeGreenBtn("전체 일괄 저장", 108); btnLsSaveAll.Enabled = false;
            btnLsSaveAll.Click += (s, e) => SaveAllLsItems();
            btnLsInspect = MakeBtn("선택 미리보기", false, 102); btnLsInspect.Enabled = false;
            btnLsInspect.Click += (s, e) => InspectSelectedLsItem();
            btnLsOpenDir = MakeBtn("폴더 열기", false, 82); btnLsOpenDir.Enabled = false;
            btnLsOpenDir.Click += (s, e) => { if (lsItems.Count > 0 && !string.IsNullOrEmpty(lsItems[0].SavedPath)) OpenInExplorer(Path.GetDirectoryName(lsItems[0].SavedPath)); };
            pAct.Controls.AddRange(new Control[] { chkLsUncomp, chkLsStrict, bRun, btnLsSaveOne, btnLsSaveAll, btnLsInspect, btnLsOpenDir });

            // Row 3: Results ListView
            lvLs = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
            lvLs.Columns.Add("원본 .LS", 200);
            lvLs.Columns.Add("변환 결과 (.tp)", 200);
            lvLs.Columns.Add("크기", 90);
            lvLs.Columns.Add("경고", 65);
            lvLs.Columns.Add("상태 / 저장 경로", 300);
            lvLs.SelectedIndexChanged += (s, e) =>
            {
                bool has = lvLs.SelectedIndices.Count > 0;
                btnLsSaveOne.Enabled = has;
                btnLsInspect.Enabled = has;
            };
            lvLs.DoubleClick += (s, e) => InspectSelectedLsItem();

            // Row 4: Log
            tbLsLog = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 9f), BackColor = Color.FromArgb(18, 22, 28), ForeColor = Color.FromArgb(134, 239, 172) };

            root.Controls.Add(pIn, 0, 0);
            root.Controls.Add(pOut, 0, 1);
            root.Controls.Add(pAct, 0, 2);
            root.Controls.Add(lvLs, 0, 3);
            root.Controls.Add(tbLsLog, 0, 4);
            page.Controls.Add(root);
        }

        private void BuildInspectorTab(TabPage page)
        {
            page.BackColor = Color.FromArgb(248, 250, 252);
            page.Padding = new Padding(12);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var pTop = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Padding = new Padding(0, 0, 0, 6) };
            pTop.Controls.Add(new Label { Text = "분석 파일:", Width = 72, TextAlign = ContentAlignment.MiddleLeft, Height = 29 });
            tbInspIn = new TextBox { Width = 430, Height = 27, Margin = new Padding(0, 3, 6, 3) };
            var bOpen = MakeBtn("파일 열기", false, 84);
            bOpen.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Filter = "FANUC (*.tp;*.ls)|*.tp;*.ls|All (*.*)|*.*" })
                {
                    if (dlg.ShowDialog() == DialogResult.OK) InspectFile(dlg.FileName);
                }
            };
            btnInspSaveLs = MakeGreenBtn(".LS 저장", 88); btnInspSaveLs.Enabled = false;
            btnInspSaveLs.Click += (s, e) =>
            {
                if (string.IsNullOrEmpty(inspLsText)) return;
                using (var dlg = new SaveFileDialog { FileName = inspBaseName + ".ls", Filter = "FANUC LS (*.ls)|*.ls" })
                {
                    if (dlg.ShowDialog() == DialogResult.OK) File.WriteAllText(dlg.FileName, inspLsText, Encoding.UTF8);
                }
            };
            btnInspSaveTp = MakeGreenBtn(".TP 저장", 88); btnInspSaveTp.Enabled = false;
            btnInspSaveTp.Click += (s, e) =>
            {
                if (inspTpBytes == null) return;
                using (var dlg = new SaveFileDialog { FileName = inspBaseName + ".tp", Filter = "FANUC TP (*.tp)|*.tp" })
                {
                    if (dlg.ShowDialog() == DialogResult.OK) File.WriteAllBytes(dlg.FileName, inspTpBytes);
                }
            };
            pTop.Controls.AddRange(new Control[] { tbInspIn, bOpen, btnInspSaveLs, btnInspSaveTp });

            var split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 260 };
            lvInspMeta = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
            lvInspMeta.Columns.Add("항목", 110);
            lvInspMeta.Columns.Add("값", 145);
            tbInspCode = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9.5f), BackColor = Color.FromArgb(18, 22, 28), ForeColor = Color.FromArgb(226, 232, 240) };
            split.Panel1.Controls.Add(lvInspMeta);
            split.Panel2.Controls.Add(tbInspCode);

            root.Controls.Add(pTop, 0, 0);
            root.Controls.Add(split, 0, 1);
            page.Controls.Add(root);
        }

        private void ChooseSaveDir(TextBox target)
        {
            using (var dlg = new FolderBrowserDialog { Description = "변환된 파일이 저장될 폴더 선택" })
            {
                if (!string.IsNullOrEmpty(target.Text) && Directory.Exists(target.Text)) dlg.SelectedPath = target.Text;
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    target.Text = dlg.SelectedPath;
                    SaveDefaultSaveDir(dlg.SelectedPath);
                    tbTpOut.Text = dlg.SelectedPath;
                    tbLsOut.Text = dlg.SelectedPath;
                }
            }
        }

        private void OnFormDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        private void OnFormDragDrop(object sender, DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            string first = files[0];
            if (tabs.SelectedIndex == 2 && File.Exists(first)) { InspectFile(first); return; }
            bool hasLs = files.Any(f => File.Exists(f) && Path.GetExtension(f).Equals(".ls", StringComparison.OrdinalIgnoreCase));
            bool hasTp = files.Any(f => File.Exists(f) && Path.GetExtension(f).Equals(".tp", StringComparison.OrdinalIgnoreCase));
            if (hasLs && !hasTp)
            {
                tabs.SelectedIndex = 1;
                lsMultiInputs = files.Length > 1 ? files : null;
                tbLsIn.Text = files.Length > 1 ? string.Join(";", files) : first;
            }
            else if (hasTp && !hasLs)
            {
                tabs.SelectedIndex = 0;
                tpMultiInputs = files.Length > 1 ? files : null;
                tbTpIn.Text = files.Length > 1 ? string.Join(";", files) : first;
            }
            else if (tabs.SelectedIndex == 1)
            {
                lsMultiInputs = files.Length > 1 ? files : null;
                tbLsIn.Text = files.Length > 1 ? string.Join(";", files) : first;
            }
            else
            {
                tpMultiInputs = files.Length > 1 ? files : null;
                tbTpIn.Text = files.Length > 1 ? string.Join(";", files) : first;
            }
        }

        private List<string> CollectInputFiles(string inputText, string[] multiInputs, string extLower)
        {
            var list = new List<string>();
            if (multiInputs != null && multiInputs.Length > 0)
            {
                foreach (var p in multiInputs) if (File.Exists(p)) list.Add(p);
                return list;
            }
            string t = (inputText ?? "").Trim();
            if (string.IsNullOrEmpty(t)) return list;
            if (t.Contains(";"))
            {
                foreach (var p in t.Split(';').Select(x => x.Trim()).Where(File.Exists)) list.Add(p);
                return list;
            }
            if (Directory.Exists(t))
            {
                foreach (var f in Directory.GetFiles(t, "*." + extLower, SearchOption.TopDirectoryOnly).OrderBy(x => x))
                    list.Add(f);
            }
            else if (File.Exists(t))
            {
                list.Add(t);
            }
            return list;
        }

        private string ResolveOutDir(string outText, string firstSourceFile)
        {
            string o = (outText ?? "").Trim();
            if (!string.IsNullOrEmpty(o))
            {
                if (!Directory.Exists(o)) Directory.CreateDirectory(o);
                return o;
            }
            return Path.GetDirectoryName(firstSourceFile);
        }

        private void RunTp2Ls()
        {
            var files = CollectInputFiles(tbTpIn.Text, tpMultiInputs, "tp");
            if (files.Count == 0) { MessageBox.Show("변환할 .tp 파일 또는 폴더를 선택해 주세요.", "안내", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }

            lvTp.Items.Clear();
            tpItems.Clear();
            var log = new StringBuilder();
            string outDir = ResolveOutDir(tbTpOut.Text, files[0]);

            CommentTable comments = null;
            if (chkTpAutoCmt.Checked)
            {
                string cmtDir = !string.IsNullOrWhiteSpace(tbTpCmt.Text) && Directory.Exists(tbTpCmt.Text)
                    ? tbTpCmt.Text.Trim()
                    : Path.GetDirectoryName(files[0]);
                try
                {
                    comments = CommentTable.LoadFromDirectory(cmtDir);
                    log.AppendLine(string.Format("[주석] {0} 에서 {1}개 주석 로드", cmtDir, comments != null ? comments.TotalCount : 0));
                }
                catch { }
            }

            int ok = 0, err = 0;
            foreach (string f in files)
            {
                try
                {
                    byte[] tpBytes = File.ReadAllBytes(f);
                    List<string> warns;
                    string lsText = TpCompatEngine.DecompileTpToLs(tpBytes, comments, out warns);
                    string outName = Path.GetFileNameWithoutExtension(f) + ".ls";
                    string savePath = Path.Combine(outDir, outName);
                    File.WriteAllText(savePath, lsText, Encoding.UTF8);

                    var item = new ConvertedItem
                    {
                        SourceDisplay = Path.GetFileName(f),
                        OutputFileName = outName,
                        SavedPath = savePath,
                        TpBytes = tpBytes,
                        LsText = lsText,
                        WarningCount = warns != null ? warns.Count : 0,
                        Warnings = warns ?? new List<string>(),
                        Status = "완료 -> " + savePath
                    };
                    tpItems.Add(item);
                    var lvi = new ListViewItem(new[] { item.SourceDisplay, item.OutputFileName, lsText.Length + " B", item.WarningCount.ToString(), item.Status });
                    lvTp.Items.Add(lvi);
                    ok++;
                }
                catch (Exception ex)
                {
                    err++;
                    log.AppendLine("[오류] " + Path.GetFileName(f) + ": " + ex.Message);
                }
            }

            log.AppendLine(string.Format("=== TP → LS 변환 완료: 성공 {0}건 / 실패 {1}건 (저장 위치: {2}) ===", ok, err, outDir));
            tbTpLog.Text = log.ToString();
            btnTpSaveAll.Enabled = tpItems.Count > 0;
            btnTpSaveMerged.Enabled = tpItems.Count > 0;
            btnTpOpenDir.Enabled = tpItems.Count > 0;
        }

        private void RunLs2Tp()
        {
            var files = CollectInputFiles(tbLsIn.Text, lsMultiInputs, "ls");
            if (files.Count == 0) { MessageBox.Show("변환할 .ls 파일 또는 폴더를 선택해 주세요.", "안내", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }

            lvLs.Items.Clear();
            lsItems.Clear();
            var log = new StringBuilder();
            string outDir = ResolveOutDir(tbLsOut.Text, files[0]);

            var opts = new LsCompileOptions
            {
                Uncompressed = chkLsUncomp.Checked,
                StrictMode = chkLsStrict.Checked
            };

            int ok = 0, skipped = 0, err = 0;
            foreach (string f in files)
            {
                string srcName = Path.GetFileName(f);
                string text;
                try { text = File.ReadAllText(f, Encoding.UTF8); }
                catch (Exception ex) { err++; log.AppendLine("[읽기 오류] " + srcName + ": " + ex.Message); continue; }

                var chunks = MultiLsHelper.SplitPrograms(text);
                if (chunks.Count == 0)
                {
                    skipped++;
                    log.AppendLine("[건너뜀] " + srcName + " (유효한 /PROG 프로그램 없음)");
                    continue;
                }

                bool isMulti = chunks.Count > 1;
                if (isMulti)
                    log.AppendLine(string.Format("[멀티 .LS 자동 분리] {0} 내부에서 {1}개 프로그램 감지 -> 개별 .tp 변환 시작", srcName, chunks.Count));

                foreach (var ch in chunks)
                {
                    try
                    {
                        List<string> warns;
                        byte[] tpBytes = TpCompatEngine.CompileLsToTp(ch.Content, opts, out warns);
                        string outName = isMulti
                            ? (ch.ProgramName + ".tp")
                            : (Path.GetFileNameWithoutExtension(f) + ".tp");
                        string savePath = Path.Combine(outDir, outName);
                        File.WriteAllBytes(savePath, tpBytes);

                        var item = new ConvertedItem
                        {
                            SourceDisplay = isMulti ? (srcName + " [" + ch.ProgramName + "]") : srcName,
                            OutputFileName = outName,
                            SavedPath = savePath,
                            TpBytes = tpBytes,
                            LsText = ch.Content,
                            WarningCount = warns != null ? warns.Count : 0,
                            Warnings = warns ?? new List<string>(),
                            Status = "완료 -> " + savePath
                        };
                        lsItems.Add(item);
                        var lvi = new ListViewItem(new[] { item.SourceDisplay, item.OutputFileName, tpBytes.Length + " B", item.WarningCount.ToString(), item.Status });
                        lvLs.Items.Add(lvi);
                        ok++;
                        if (item.WarningCount > 0)
                            foreach (var w in item.Warnings) log.AppendLine("  [경고] " + outName + ": " + w);
                    }
                    catch (Exception ex)
                    {
                        err++;
                        log.AppendLine("[오류] " + srcName + " (" + ch.ProgramName + "): " + ex.Message);
                    }
                }
            }

            log.AppendLine(string.Format("=== LS → TP 변환 완료: 총 {0}개 프로그램 생성 / 건너뜀 {1} / 실패 {2} ===", ok, skipped, err));
            log.AppendLine("저장 폴더: " + outDir);
            tbLsLog.Text = log.ToString();
            btnLsSaveAll.Enabled = lsItems.Count > 0;
            btnLsOpenDir.Enabled = lsItems.Count > 0;
        }

        private void SaveSelectedTpItem()
        {
            if (lvTp.SelectedIndices.Count == 0) return;
            var it = tpItems[lvTp.SelectedIndices[0]];
            using (var dlg = new SaveFileDialog { FileName = it.OutputFileName, Filter = "FANUC LS (*.ls)|*.ls" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllText(dlg.FileName, it.LsText, Encoding.UTF8);
                    it.SavedPath = dlg.FileName;
                    lvTp.SelectedItems[0].SubItems[4].Text = "저장됨 -> " + dlg.FileName;
                }
            }
        }

        private void SaveAllTpItems()
        {
            if (tpItems.Count == 0) return;
            using (var dlg = new FolderBrowserDialog { Description = "전체 .ls 파일을 저장할 폴더 선택" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    for (int i = 0; i < tpItems.Count; i++)
                    {
                        string p = Path.Combine(dlg.SelectedPath, tpItems[i].OutputFileName);
                        File.WriteAllText(p, tpItems[i].LsText, Encoding.UTF8);
                        tpItems[i].SavedPath = p;
                        lvTp.Items[i].SubItems[4].Text = "저장됨 -> " + p;
                    }
                    MessageBox.Show(tpItems.Count + "개 .ls 파일을 저장했습니다.", "완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void SaveMergedAllProgramsLs()
        {
            if (tpItems.Count == 0) return;
            using (var dlg = new SaveFileDialog { FileName = "ALL_PROGRAMS.LS", Filter = "FANUC LS (*.LS)|*.LS" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    string merged = string.Join("\r\n", tpItems.Select(x => x.LsText.TrimEnd())) + "\r\n";
                    File.WriteAllText(dlg.FileName, merged, Encoding.UTF8);
                    MessageBox.Show(tpItems.Count + "개 프로그램을 하나로 합쳐 저장했습니다:\n" + dlg.FileName, "완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void SaveSelectedLsItem()
        {
            if (lvLs.SelectedIndices.Count == 0) return;
            var it = lsItems[lvLs.SelectedIndices[0]];
            using (var dlg = new SaveFileDialog { FileName = it.OutputFileName, Filter = "FANUC TP (*.tp)|*.tp" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllBytes(dlg.FileName, it.TpBytes);
                    it.SavedPath = dlg.FileName;
                    lvLs.SelectedItems[0].SubItems[4].Text = "저장됨 -> " + dlg.FileName;
                }
            }
        }

        private void SaveAllLsItems()
        {
            if (lsItems.Count == 0) return;
            using (var dlg = new FolderBrowserDialog { Description = "전체 .tp 파일을 저장할 폴더 선택" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    for (int i = 0; i < lsItems.Count; i++)
                    {
                        string p = Path.Combine(dlg.SelectedPath, lsItems[i].OutputFileName);
                        File.WriteAllBytes(p, lsItems[i].TpBytes);
                        lsItems[i].SavedPath = p;
                        lvLs.Items[i].SubItems[4].Text = "저장됨 -> " + p;
                    }
                    MessageBox.Show(lsItems.Count + "개 .tp 파일을 저장했습니다.", "완료", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void InspectSelectedLsItem()
        {
            if (lvLs.SelectedIndices.Count == 0) return;
            var it = lsItems[lvLs.SelectedIndices[0]];
            InspectTpBytes(it.TpBytes, it.OutputFileName, Path.GetDirectoryName(it.SavedPath ?? ""));
            tabs.SelectedIndex = 2;
        }

        private void AddMeta(string k, string v)
        {
            lvInspMeta.Items.Add(new ListViewItem(new[] { k, v ?? "" }));
        }

        private void InspectTpBytes(byte[] tpBytes, string displayName, string sourceDirHint)
        {
            try
            {
                var parsed = TpToLs.Parse(tpBytes);
                CommentTable cmts = !string.IsNullOrEmpty(sourceDirHint) && Directory.Exists(sourceDirHint)
                    ? CommentTable.LoadFromDirectory(sourceDirHint) : null;
                List<string> warns;
                string lsText = TpCompatEngine.DecompileTpToLs(tpBytes, cmts, out warns);

                inspTpBytes = tpBytes;
                inspLsText = lsText;
                inspBaseName = !string.IsNullOrEmpty(parsed.ProgName) ? parsed.ProgName : Path.GetFileNameWithoutExtension(displayName);
                tbInspIn.Text = displayName;
                lvInspMeta.Items.Clear();
                AddMeta("프로그램명", parsed.ProgName);
                AddMeta("파일명(LANG)", parsed.FileName);
                AddMeta("압축 크기", tpBytes.Length + " bytes");
                AddMeta("비압축 크기", (parsed.Raw != null ? parsed.Raw.Length : 0) + " bytes");
                AddMeta("라인 수", parsed.Attr != null ? parsed.Attr.LineCount.ToString() : "0");
                AddMeta("포인트 수", parsed.PositionCount.ToString());
                AddMeta("생성일", parsed.Attr != null ? parsed.Attr.Create : "");
                AddMeta("수정일", parsed.Attr != null ? parsed.Attr.Modified : "");
                AddMeta("그룹", parsed.Attr != null ? parsed.Attr.DefaultGroup : "");
                AddMeta("보호", parsed.Attr != null ? parsed.Attr.Protect : "");
                tbInspCode.Text = lsText.Replace("\r\n", "\n").Replace("\n", "\r\n");
                btnInspSaveLs.Enabled = true;
                btnInspSaveTp.Enabled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("분석 오류: " + ex.Message, "오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void InspectFile(string filePath)
        {
            if (!File.Exists(filePath)) return;
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext == ".tp")
            {
                InspectTpBytes(File.ReadAllBytes(filePath), filePath, Path.GetDirectoryName(filePath));
            }
            else if (ext == ".ls")
            {
                string txt = File.ReadAllText(filePath, Encoding.UTF8);
                var chunks = MultiLsHelper.SplitPrograms(txt);
                if (chunks.Count == 0) { MessageBox.Show("유효한 /PROG 프로그램이 없습니다.", "안내", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                List<string> warns;
                byte[] tp = TpCompatEngine.CompileLsToTp(chunks[0].Content, new LsCompileOptions(), out warns);
                InspectTpBytes(tp, filePath + (chunks.Count > 1 ? string.Format(" (1/{0}: {1})", chunks.Count, chunks[0].ProgramName) : ""), Path.GetDirectoryName(filePath));
                if (chunks.Count > 1) AddMeta("묶음 프로그램 수", chunks.Count + "개 (LS->TP 탭에서 전체 변환)");
            }
        }

        private static void OpenInExplorer(string dir)
        {
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                Process.Start("explorer.exe", "\"" + dir + "\"");
        }
    }

    internal static class AppRunner
    {
        public static int Run(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--version" || cmd == "-v")
                {
                    Console.WriteLine("FANUC TP <-> LS Converter v" + MainForm.APP_VERSION);
                    return 0;
                }
                if (cmd == "--tp2ls" && args.Length >= 3) return RunCliTp2Ls(args[1], args[2]);
                if (cmd == "--ls2tp" && args.Length >= 3) return RunCliLs2Tp(args[1], args[2], args.Any(a => a == "--uncompressed"));
            }

            Application.EnableVisualStyles();
            try { Application.SetCompatibleTextRenderingDefault(false); } catch { }
            string initFile = (args != null && args.Length == 1 && File.Exists(args[0])) ? args[0] : null;
            Application.Run(new MainForm(initFile));
            return 0;
        }

        private static int RunCliTp2Ls(string input, string output)
        {
            if (Directory.Exists(input))
            {
                if (!Directory.Exists(output)) Directory.CreateDirectory(output);
                var cmts = CommentTable.LoadFromDirectory(input);
                int ok = 0;
                foreach (var f in Directory.GetFiles(input, "*.tp"))
                {
                    List<string> w;
                    string ls = TpCompatEngine.DecompileTpToLs(File.ReadAllBytes(f), cmts, out w);
                    File.WriteAllText(Path.Combine(output, Path.GetFileNameWithoutExtension(f) + ".ls"), ls, Encoding.UTF8);
                    ok++;
                }
                Console.WriteLine("TP->LS converted " + ok + " files -> " + output);
                return 0;
            }
            else if (File.Exists(input))
            {
                var cmts = CommentTable.LoadFromDirectory(Path.GetDirectoryName(input));
                List<string> w;
                string ls = TpCompatEngine.DecompileTpToLs(File.ReadAllBytes(input), cmts, out w);
                string outPath = Directory.Exists(output) ? Path.Combine(output, Path.GetFileNameWithoutExtension(input) + ".ls") : output;
                string pdir = Path.GetDirectoryName(Path.GetFullPath(outPath));
                if (!string.IsNullOrEmpty(pdir) && !Directory.Exists(pdir)) Directory.CreateDirectory(pdir);
                File.WriteAllText(outPath, ls, Encoding.UTF8);
                Console.WriteLine("TP->LS converted: " + outPath);
                return 0;
            }
            Console.Error.WriteLine("Input not found: " + input);
            return 1;
        }

        private static int RunCliLs2Tp(string input, string output, bool uncompressed)
        {
            var opts = new LsCompileOptions { Uncompressed = uncompressed };
            var files = new List<string>();
            if (Directory.Exists(input)) files.AddRange(Directory.GetFiles(input, "*.ls"));
            else if (File.Exists(input)) files.Add(input);
            else { Console.Error.WriteLine("Input not found: " + input); return 1; }

            int totalProgs = 0;
            foreach (var f in files)
            {
                var chunks = MultiLsHelper.SplitPrograms(File.ReadAllText(f, Encoding.UTF8));
                if (chunks.Count == 0) continue;
                bool multi = chunks.Count > 1 || Directory.Exists(input) || Directory.Exists(output);
                string outDir = multi
                    ? (output.EndsWith(".tp", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(Path.GetFullPath(output)) : output)
                    : Path.GetDirectoryName(Path.GetFullPath(output));
                if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir)) Directory.CreateDirectory(outDir);

                foreach (var ch in chunks)
                {
                    List<string> w;
                    byte[] tp = TpCompatEngine.CompileLsToTp(ch.Content, opts, out w);
                    string outPath = (!multi && output.EndsWith(".tp", StringComparison.OrdinalIgnoreCase))
                        ? output
                        : Path.Combine(outDir, (chunks.Count > 1 ? ch.ProgramName : Path.GetFileNameWithoutExtension(f)) + ".tp");
                    File.WriteAllBytes(outPath, tp);
                    Console.WriteLine(string.Format("OK {0,-20} -> {1} ({2} bytes)", ch.ProgramName, outPath, tp.Length));
                    totalProgs++;
                }
            }
            Console.WriteLine("LS->TP converted total: " + totalProgs + " programs");
            return 0;
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
            {
                var req = new AssemblyName(e.Name);
                if (req.Name.Equals("FanucTpLsConverter", StringComparison.OrdinalIgnoreCase))
                {
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("FanucConverterCore.bin"))
                    {
                        if (s == null) return null;
                        byte[] buf = new byte[s.Length];
                        s.Read(buf, 0, buf.Length);
                        return Assembly.Load(buf);
                    }
                }
                return null;
            };
            return AppRunner.Run(args);
        }
    }
}
