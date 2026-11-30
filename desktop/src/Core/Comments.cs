using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace FanucConverter.Core
{
    public class CommentTable
    {
        private readonly Dictionary<string, Dictionary<int, string>> _map =
            new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);

        public CommentTable()
        {
            string[] keys = { "R", "PR", "SR", "DI", "DO", "GI", "GO", "UI", "UO", "RI", "RO", "AI", "AO", "SI", "SO", "F", "M", "PAYLOAD" };
            foreach (string k in keys)
            {
                _map[k] = new Dictionary<int, string>();
            }
        }

        public void Set(string regType, int index, string comment)
        {
            if (string.IsNullOrEmpty(comment)) return;
            Dictionary<int, string> dict;
            if (!_map.TryGetValue(regType, out dict))
            {
                dict = new Dictionary<int, string>();
                _map[regType] = dict;
            }
            dict[index] = comment;
        }

        public string Get(string regType, int index)
        {
            if (string.IsNullOrEmpty(regType)) return null;
            Dictionary<int, string> dict;
            string val;
            if (_map.TryGetValue(regType, out dict) && dict.TryGetValue(index, out val))
                return val;
            return null;
        }

        public int TotalCount
        {
            get
            {
                int sum = 0;
                foreach (var kv in _map) sum += kv.Value.Count;
                return sum;
            }
        }

        private static int IndexOfBytes(byte[] haystack, byte[] needle, int start = 0)
        {
            int limit = haystack.Length - needle.Length;
            for (int i = start; i <= limit; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j]) { match = false; break; }
                }
                if (match) return i;
            }
            return -1;
        }

        private static string ReadFixedAscii(byte[] buf, int offset, int maxLen)
        {
            int len = 0;
            while (len < maxLen && offset + len < buf.Length && buf[offset + len] != 0) len++;
            return len == 0 ? "" : Encoding.ASCII.GetString(buf, offset, len);
        }

        public static CommentTable LoadFromDirectory(string dir)
        {
            CommentTable table = new CommentTable();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return table;

            // 1. numreg.vr -> R[...]
            string numregPath = Path.Combine(dir, "numreg.vr");
            if (File.Exists(numregPath))
            {
                try
                {
                    byte[] raw = Lzss.Decompress(File.ReadAllBytes(numregPath));
                    int marker = IndexOfBytes(raw, Encoding.ASCII.GetBytes("$NUMREG\0"));
                    if (marker != -1 && marker + 15 < raw.Length)
                    {
                        int count = Lzss.ReadUInt16BE(raw, marker + 11);
                        int stride = Lzss.ReadUInt16BE(raw, marker + 13);
                        int baseOff = marker + 15;
                        if (stride >= 16 && count > 0 && count <= 2000)
                        {
                            for (int i = 0; i < count; i++)
                            {
                                int off = baseOff + i * stride;
                                if (off + stride > raw.Length) break;
                                string s = ReadFixedAscii(raw, off, 16);
                                if (s.Length > 0) table.Set("R", i + 1, s);
                            }
                        }
                    }
                }
                catch { }
            }

            // 2. posreg.vr -> PR[...]
            string posregPath = Path.Combine(dir, "posreg.vr");
            if (File.Exists(posregPath))
            {
                try
                {
                    byte[] raw = Lzss.Decompress(File.ReadAllBytes(posregPath));
                    int marker = IndexOfBytes(raw, Encoding.ASCII.GetBytes("$POSREG\0"));
                    if (marker != -1)
                    {
                        int strideOff = -1;
                        for (int k = marker + 8; k < Math.Min(raw.Length - 2, marker + 24); k++)
                        {
                            if (Lzss.ReadUInt16BE(raw, k) == 92)
                            {
                                int cnt = Lzss.ReadUInt16BE(raw, k - 2);
                                if (cnt >= 1 && cnt <= 1000) { strideOff = k; break; }
                            }
                        }
                        if (strideOff != -1)
                        {
                            int count = Lzss.ReadUInt16BE(raw, strideOff - 2);
                            int stride = Lzss.ReadUInt16BE(raw, strideOff);
                            int baseOff = strideOff + 2;
                            for (int i = 0; i < count; i++)
                            {
                                int off = baseOff + i * stride;
                                if (off + 16 > raw.Length) break;
                                string s = ReadFixedAscii(raw, off, 16);
                                if (s.Length > 0) table.Set("PR", i + 1, s);
                            }
                        }
                    }
                }
                catch { }
            }

            // 3. sysvars.sv -> PAYLOAD[...]
            string sysvarsPath = Path.Combine(dir, "sysvars.sv");
            if (File.Exists(sysvarsPath))
            {
                try
                {
                    byte[] raw = Lzss.Decompress(File.ReadAllBytes(sysvarsPath));
                    int marker = IndexOfBytes(raw, Encoding.ASCII.GetBytes("$PLST_GRP1\0"));
                    if (marker != -1)
                    {
                        int searchEnd = Math.Min(raw.Length - 6, marker + 128);
                        for (int k = marker + 11; k < searchEnd; k++)
                        {
                            int cnt = Lzss.ReadUInt16BE(raw, k);
                            int stride = Lzss.ReadUInt16BE(raw, k + 2);
                            if (cnt >= 1 && cnt <= 32 && stride == 52 && raw[k + 4] == 0x11)
                            {
                                int baseOff = k + 6;
                                for (int i = 0; i < cnt; i++)
                                {
                                    int off = baseOff + i * stride;
                                    if (off + 16 > raw.Length) break;
                                    string s = ReadFixedAscii(raw, off, 16);
                                    if (s.Length > 0) table.Set("PAYLOAD", i + 1, s);
                                }
                                break;
                            }
                        }
                    }
                }
                catch { }
            }

            // 4. summary.dg -> DI/DO/GI/GO/UI/UO/RI/RO/AI/AO/SI/SO
            string summaryPath = Path.Combine(dir, "summary.dg");
            if (File.Exists(summaryPath))
            {
                try
                {
                    var ioMap = new Dictionary<string, string>
                    {
                        { "DIN", "DI" }, { "DOUT", "DO" },
                        { "GIN", "GI" }, { "GOUT", "GO" },
                        { "UI", "UI" }, { "UO", "UO" },
                        { "RI", "RI" }, { "RO", "RO" },
                        { "AIN", "AI" }, { "AOUT", "AO" },
                        { "SI", "SI" }, { "SO", "SO" }
                    };

                    Regex reBool = new Regex(@"^\s*(DIN|DOUT|RI|RO|UI|UO|SI|SO)\[\s*(\d+)\]\s+(?:ON|OFF)\s{1,2}(.+)$");
                    Regex reNum = new Regex(@"^\s*(GIN|GOUT|AIN|AOUT)\[\s*(\d+)\]\s+-?\d+\s{1,2}(.+)$");

                    foreach (string line in File.ReadAllLines(summaryPath))
                    {
                        Match m = reBool.Match(line);
                        if (m.Success)
                        {
                            string key = ioMap[m.Groups[1].Value];
                            int idx = int.Parse(m.Groups[2].Value);
                            string cmt = m.Groups[3].Value.TrimEnd('\r');
                            if (cmt.Trim().Length > 0 && table.Get(key, idx) == null)
                                table.Set(key, idx, cmt);
                            continue;
                        }
                        m = reNum.Match(line);
                        if (m.Success)
                        {
                            string key = ioMap[m.Groups[1].Value];
                            int idx = int.Parse(m.Groups[2].Value);
                            string cmt = m.Groups[3].Value.TrimEnd('\r');
                            if (cmt.Trim().Length > 0 && table.Get(key, idx) == null)
                                table.Set(key, idx, cmt);
                        }
                    }
                }
                catch { }
            }

            return table;
        }
    }
}
