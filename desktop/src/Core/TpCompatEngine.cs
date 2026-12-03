using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace FanucConverter.Core
{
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

                Match m = ProgNameRx.Match(chunk);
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
            Match m = Regex.Match(body, @"\b" + axisName + @"\s*=\s*([+\-]?(?:\d+\.?\d*|\.\d+))", RegexOptions.IgnoreCase);
            if (!m.Success) return false;
            return float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out val);
        }

        private static byte[] BuildCommentBytes(string cmt)
        {
            if (string.IsNullOrEmpty(cmt)) return new byte[0];
            byte[] asc = Encoding.ASCII.GetBytes(cmt);
            int padLen = ((asc.Length + 2) / 2) * 2; // NUL-terminated + even-byte padded (real FANUC R-30iB)
            byte[] res = new byte[padLen];
            Array.Copy(asc, res, asc.Length);
            return res;
        }

        private static byte[] EncodeConfigBytes(string cfgStr)
        {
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

        private static bool HasExtendedPosFeatures(string lsText)
        {
            int posIdx = lsText.IndexOf("/POS", StringComparison.OrdinalIgnoreCase);
            if (posIdx < 0) return false;
            int endIdx = lsText.IndexOf("/END", posIdx, StringComparison.OrdinalIgnoreCase);
            string posSec = endIdx > posIdx ? lsText.Substring(posIdx + 4, endIdx - (posIdx + 4)) : lsText.Substring(posIdx + 4);
            return Regex.IsMatch(posSec, @"\bGP[2-9]\s*:|\bE[1-3]\s*=|\bJ[7-9]\s*=|\*{4,}", RegexOptions.IgnoreCase);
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
                Match mUf = UfRx.Match(body); if (mUf.Success) uf = ParseFrameNum(mUf.Groups[1].Value, 0);
                Match mUt = UtRx.Match(body); if (mUt.Success) ut = ParseFrameNum(mUt.Groups[1].Value, 1);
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
                    Match mCfg = CfgRx.Match(body);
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
                    // Uninitialized position record (real FANUC: 00 02 <u16 posNum>)
                    WriteU16BE(outBytes, 2);
                    WriteU16BE(outBytes, pnum);
                }
            }
            return outBytes.ToArray();
        }

        private static byte[] EncodeCleanSection4(string lsText)
        {
            Match m = FileNameRx.Match(lsText);
            if (!m.Success) return new byte[0];
            string fn = m.Groups[1].Value.Trim();
            if (string.IsNullOrEmpty(fn) || fn.IndexOf(' ') >= 0 || fn.Equals("LS_IMPORT", StringComparison.OrdinalIgnoreCase))
                return new byte[0];
            byte[] asc = Encoding.ASCII.GetBytes(fn);
            int padNameLen = ((asc.Length + 2) / 2) * 2;
            int totalStrLen = 4 + padNameLen;
            if (totalStrLen > 255) return new byte[0];
            var s4 = new List<byte> { 0x00, 0x00, 0x00, 0x00, (byte)totalStrLen, (byte)'L', (byte)'A', (byte)'N', (byte)'G' };
            s4.AddRange(asc);
            for (int i = asc.Length; i < padNameLen; i++) s4.Add(0x00);
            return s4.ToArray();
        }

        public static byte[] CompileLsToRaw(string lsText, LsCompileOptions opts, out List<string> warnings)
        {
            if (opts == null) opts = new LsCompileOptions();
            byte[] raw = LsToTp.CompileRaw(lsText, opts, out warnings);
            try
            {
                if (raw == null || raw.Length < 24) return raw;

                int hdrType = raw[2];
                int s1Pos = (hdrType == 3) ? 0x2A : 0x12;
                if (s1Pos + 5 >= raw.Length || raw[s1Pos] != 0xFF || raw[s1Pos + 1] != 0xFF || raw[s1Pos + 2] != 0x01)
                    return raw;

                int s1Len = ReadU16BE(raw, s1Pos + 3);
                int s2Pos = s1Pos + 5 + s1Len;
                if (s2Pos + 3 > raw.Length || raw[s2Pos] != 0xFF || raw[s2Pos + 1] != 0xFF || raw[s2Pos + 2] != 0x02)
                    return raw;

                // Patch OVERRIDE opcode (0x8A -> real FANUC 0x18 0x64)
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
                    if (p + 2 + ilen > raw.Length) return raw;
                    if (ilen >= 2 && raw[p + 2] == 0x8A)
                    {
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
                if (s3Pos < 0) return raw;

                // Locate original Section 3 end (Section 4 start) for fallback on extended multi-group/E-axis positions
                byte[] newS3;
                if (HasExtendedPosFeatures(lsText))
                {
                    ParsedTp parsedBase = TpToLs.Parse(raw);
                    newS3 = (parsedBase != null && parsedBase.Section3Pos != null) ? parsedBase.Section3Pos : EncodePositionsRealFanuc(lsText);
                }
                else
                {
                    newS3 = EncodePositionsRealFanuc(lsText);
                }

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

                return rebuilt.ToArray();
            }
            catch
            {
                return raw;
            }
        }

        public static byte[] CompileLsToTp(string lsText, LsCompileOptions opts, out List<string> warnings)
        {
            if (opts == null) opts = new LsCompileOptions();
            byte[] raw = CompileLsToRaw(lsText, opts, out warnings);
            return opts.Uncompressed ? raw : Lzss.Compress(raw);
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
                    if (warnings != null)
                        warnings.RemoveAll(w => w.IndexOf("0x18", StringComparison.OrdinalIgnoreCase) >= 0 || w.IndexOf("1864", StringComparison.OrdinalIgnoreCase) >= 0);
                }

                ParsedTp parsed = TpToLs.Parse(tpBytes);
                if (parsed != null && parsed.Section3Pos != null && parsed.Section3Pos.Length > 0)
                {
                    bool needsPosFix = false;
                    int off = 0;
                    byte[] s3 = parsed.Section3Pos;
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
}
