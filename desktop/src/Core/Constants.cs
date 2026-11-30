using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace FanucConverter.Core
{
    public static class Constants
    {
        public static readonly Dictionary<byte, string> SubTypeToName = new Dictionary<byte, string>
        {
            { 0x00, "" },
            { 0x01, "Cond" },
            { 0x02, "Karel" },
            { 0x03, "Macro" }
        };

        public static readonly Dictionary<string, byte> NameToSubType = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
        {
            { "", 0x00 },
            { "Cond", 0x01 },
            { "Karel", 0x02 },
            { "Macro", 0x03 }
        };

        public static readonly Dictionary<ushort, string> ProtectToName = new Dictionary<ushort, string>
        {
            { 0x0001, "READ_WRITE" },
            { 0x0002, "READ" },
            { 0x0004, "WRITE" }
        };

        public static readonly Dictionary<string, ushort> NameToProtect = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            { "READ_WRITE", 0x0001 },
            { "READ", 0x0002 },
            { "WRITE", 0x0004 }
        };

        public static readonly Dictionary<byte, string> OpToReg = new Dictionary<byte, string>
        {
            { 0x03, "R" },
            { 0x04, "PR" },
            { 0x05, "PL" },
            { 0x06, "TIMER" },
            { 0x07, "TIMER_OVERFLOW" },
            { 0x08, "SR" },
            { 0x09, "VR" },
            { 0x0A, "DI" },
            { 0x0B, "RI" },
            { 0x0C, "AI" },
            { 0x0D, "SI" },
            { 0x0E, "UI" },
            { 0x0F, "DO" },
            { 0x10, "RO" },
            { 0x11, "AO" },
            { 0x12, "SO" },
            { 0x13, "WI" },
            { 0x14, "WO" },
            { 0x15, "WSI" },
            { 0x16, "GI" },
            { 0x17, "GO" },
            { 0x18, "WSO" },
            { 0x26, "UI" },
            { 0x27, "UO" },
            { 0x2A, "F" },
            { 0x2B, "M" },
            { 0x3E, "AR" }
        };

        public static readonly Dictionary<string, byte> RegToOp = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
        {
            { "R", 0x03 },
            { "PR", 0x04 },
            { "PL", 0x05 },
            { "TIMER", 0x06 },
            { "TIMER_OVERFLOW", 0x07 },
            { "SR", 0x08 },
            { "VR", 0x09 },
            { "DI", 0x0A },
            { "RI", 0x0B },
            { "AI", 0x0C },
            { "SI", 0x0D },
            { "UI", 0x26 },
            { "DO", 0x0F },
            { "RO", 0x10 },
            { "AO", 0x11 },
            { "SO", 0x12 },
            { "WI", 0x13 },
            { "WO", 0x14 },
            { "WSI", 0x15 },
            { "GI", 0x16 },
            { "GO", 0x17 },
            { "WSO", 0x18 },
            { "UO", 0x27 },
            { "F", 0x2A },
            { "M", 0x2B },
            { "AR", 0x3E }
        };

        public static readonly Dictionary<byte, string> Kw32ToName = new Dictionary<byte, string>
        {
            { 0x00, "OFF" },
            { 0x01, "ON" },
            { 0x02, "PULSE" },
            { 0x03, "START" },
            { 0x04, "STOP" },
            { 0x05, "RESET" },
            { 0x07, "LPOS" },
            { 0x08, "JPOS" }
        };

        public static readonly Dictionary<string, byte> NameToKw32 = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
        {
            { "OFF", 0x00 },
            { "ON", 0x01 },
            { "PULSE", 0x02 },
            { "START", 0x03 },
            { "STOP", 0x04 },
            { "RESET", 0x05 },
            { "LPOS", 0x07 },
            { "JPOS", 0x08 }
        };

        public static readonly Dictionary<byte, string> OpToBinOp = new Dictionary<byte, string>
        {
            { 0x64, "=" },
            { 0x65, "+" },
            { 0x66, "-" },
            { 0x67, "*" },
            { 0x68, "/" },
            { 0x69, " DIV " },
            { 0x6A, " MOD " },
            { 0x6B, "=" },
            { 0x6C, "<>" },
            { 0x6D, "<" },
            { 0x6E, "<=" },
            { 0x6F, ">" },
            { 0x70, ">=" },
            { 0x71, " AND " },
            { 0x72, " OR " },
            { 0x75, " XOR " }
        };

        public static readonly Dictionary<string, byte> CmpToOp = new Dictionary<string, byte>
        {
            { "=", 0x6B },
            { "<>", 0x6C },
            { "<", 0x6D },
            { "<=", 0x6E },
            { ">", 0x6F },
            { ">=", 0x70 }
        };

        public static readonly Dictionary<string, byte> ArithToOp = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
        {
            { "+", 0x65 },
            { "-", 0x66 },
            { "*", 0x67 },
            { "/", 0x68 },
            { "DIV", 0x69 },
            { "MOD", 0x6A }
        };

        public static readonly Dictionary<byte, string> MTypeToName = new Dictionary<byte, string>
        {
            { 0x01, "J" },
            { 0x02, "L" },
            { 0x03, "C" },
            { 0x04, "A" }
        };

        public static readonly Dictionary<string, byte> NameToMType = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
        {
            { "J", 0x01 },
            { "L", 0x02 },
            { "C", 0x03 },
            { "A", 0x04 }
        };

        public static readonly Dictionary<byte, string> SpeedUnitToName = new Dictionary<byte, string>
        {
            { 0x00, "%" },
            { 0x01, "mm/sec" },
            { 0x02, "cm/min" },
            { 0x03, "sec" },
            { 0x04, "msec" },
            { 0x05, "inch/min" },
            { 0x06, "deg/sec" },
            { 0x07, "max_speed" }
        };

        public static readonly Dictionary<string, byte> NameToSpeedUnit = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
        {
            { "%", 0x00 },
            { "mm/sec", 0x01 },
            { "cm/min", 0x02 },
            { "sec", 0x03 },
            { "msec", 0x04 },
            { "inch/min", 0x05 },
            { "deg/sec", 0x06 },
            { "max_speed", 0x07 }
        };

        public static string DecodeFanucTimestamp(uint u32)
        {
            int year = (int)((u32 >> 25) & 0x7F) + 1980;
            int month = (int)((u32 >> 21) & 0x0F);
            int day = (int)((u32 >> 16) & 0x1F);
            int hour = (int)((u32 >> 11) & 0x1F);
            int min = (int)((u32 >> 5) & 0x3F);
            int sec = (int)(u32 & 0x1F) * 2;
            return string.Format("DATE {0:D2}-{1:D2}-{2:D2}  TIME {3:D2}:{4:D2}:{5:D2}",
                year % 100, month, day, hour, min, sec);
        }

        public static uint EncodeFanucTimestamp(string str)
        {
            if (string.IsNullOrEmpty(str)) return EncodeDateTime(DateTime.Now);
            Match m = Regex.Match(str, @"DATE\s+(\d{2})-(\d{2})-(\d{2})\s+TIME\s+(\d{2}):(\d{2}):(\d{2})");
            if (!m.Success) return EncodeDateTime(DateTime.Now);
            int yy = int.Parse(m.Groups[1].Value);
            int year = yy >= 80 ? 1900 + yy : 2000 + yy;
            int month = int.Parse(m.Groups[2].Value);
            int day = int.Parse(m.Groups[3].Value);
            int hour = int.Parse(m.Groups[4].Value);
            int min = int.Parse(m.Groups[5].Value);
            int sec = int.Parse(m.Groups[6].Value);
            return (uint)((((year - 1980) & 0x7F) << 25)
                        | ((month & 0x0F) << 21)
                        | ((day & 0x1F) << 16)
                        | ((hour & 0x1F) << 11)
                        | ((min & 0x3F) << 5)
                        | ((sec / 2) & 0x1F));
        }

        public static uint EncodeDateTime(DateTime dt)
        {
            return (uint)((((dt.Year - 1980) & 0x7F) << 25)
                        | ((dt.Month & 0x0F) << 21)
                        | ((dt.Day & 0x1F) << 16)
                        | ((dt.Hour & 0x1F) << 11)
                        | ((dt.Minute & 0x3F) << 5)
                        | ((dt.Second / 2) & 0x1F));
        }

        public static string DecodeDefaultGroup(ushort mask)
        {
            string[] parts = new string[5];
            for (int g = 0; g < 5; g++)
            {
                parts[g] = ((mask & (1 << g)) != 0) ? (g + 1).ToString() : "*";
            }
            return string.Join(",", parts);
        }

        public static ushort EncodeDefaultGroup(string str)
        {
            if (string.IsNullOrEmpty(str)) return 1;
            string[] parts = str.Split(',');
            ushort mask = 0;
            for (int g = 0; g < Math.Min(5, parts.Length); g++)
            {
                string t = parts[g].Trim();
                if (t != "*" && t.Length > 0) mask |= (ushort)(1 << g);
            }
            return mask;
        }
    }
}
