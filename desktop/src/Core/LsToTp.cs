using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FanucConverter.Core
{
    public class LsCompileOptions
    {
        public bool? LongName;
        public bool Uncompressed;
        public string FileNameOverride;
        public bool StrictMode;
    }

    public static class LsToTp
    {
        private static void WriteCString(List<byte> list, string s)
        {
            // Keep ASCII bytes clean; replace non-ASCII characters safely with '?' if any
            byte[] b = Encoding.ASCII.GetBytes(s);
            for (int i = 0; i < b.Length; i++) list.Add(b[i]);
            list.Add(0x00);
        }

        private static byte[] HexToBytes(string hex)
        {
            string clean = Regex.Replace(hex, @"\s+", "");
            if (clean.Length % 2 != 0) throw new InvalidOperationException("Odd hex length in RAW_TP_HEX");
            byte[] res = new byte[clean.Length / 2];
            for (int i = 0; i < res.Length; i++)
                res[i] = System.Convert.ToByte(clean.Substring(i * 2, 2), 16);
            return res;
        }

        private static void EncodeConstant(List<byte> list, double num, bool isFloat)
        {
            if (isFloat)
            {
                list.Add(0x01);
                list.Add(0x04);
                Lzss.WriteFloatBE(list, (float)num);
            }
            else
            {
                int iv = (int)num;
                if (iv >= -128 && iv <= 127)
                {
                    list.Add(0x01);
                    list.Add(0x01);
                    list.Add(unchecked((byte)(sbyte)iv));
                }
                else
                {
                    list.Add(0x01);
                    list.Add(0x02);
                    Lzss.WriteInt32BE(list, iv);
                }
            }
        }

        private static readonly Regex ReAfterBracketImmediate = new Regex(
            @"^(?:[=<>+\-*/,);]|%|mm/sec|cm/min|deg/sec|inch/min|msec|sec|\(sec\))",
            RegexOptions.IgnoreCase);

        private static readonly Regex ReAfterBracketWs = new Regex(
            @"^\s*(?:$|[=<>+\-*/,);]|(?:AND|OR|XOR|THEN|TO|DOWNTO|DIV|MOD|FINE|CNT\d*|CD\d*|CR\d*|Offset|Tool_Offset|Touch_Offset|VOFFSET|ACC\d*|PTH|INC|WJNT|RTCP|BREAK|LINEAR_DISTANCE|COOR|MROT|Skip|TIMEOUT|max_speed)\b|\d+(?:%|mm/sec|cm/min|deg/sec|inch/min|msec|sec)|R\[)",
            RegexOptions.IgnoreCase);

        private static int FindClosingBracket(string str, int openIdx)
        {
            int depth = 0;
            int i = openIdx;
            while (i < str.Length)
            {
                char ch = str[i];
                if (ch == '[') { depth++; i++; }
                else if (ch == ']')
                {
                    depth--;
                    if (depth == 0) return i;
                    i++;
                }
                else if (ch == ':' && depth == 1)
                {
                    i++;
                    while (i < str.Length)
                    {
                        if (str[i] == ']')
                        {
                            string rest = str.Substring(i + 1);
                            if (rest.Length == 0 || ReAfterBracketImmediate.IsMatch(rest) || ReAfterBracketWs.IsMatch(rest))
                                return i;
                        }
                        i++;
                    }
                    throw new InvalidOperationException("Unclosed bracket in: " + str);
                }
                else i++;
            }
            throw new InvalidOperationException("Unclosed bracket in: " + str);
        }

        private static ushort ParseIndexValue(string indexBody)
        {
            string s = indexBody.Trim();
            Match rm = Regex.Match(s, @"^R\[(\d+)(?::.*)?\]$", RegexOptions.IgnoreCase);
            if (rm.Success)
                return (ushort)(0x8000 | (int.Parse(rm.Groups[1].Value, CultureInfo.InvariantCulture) & 0x7FFF));

            Match nm = Regex.Match(s, @"^(\d+)(?::[\s\S]*)?$");
            if (nm.Success)
                return (ushort)(int.Parse(nm.Groups[1].Value, CultureInfo.InvariantCulture) & 0x7FFF);

            throw new InvalidOperationException("Cannot parse index: " + indexBody);
        }

        private static int FindIndexColon(string inside)
        {
            int depth = 0;
            for (int i = 0; i < inside.Length; i++)
            {
                if (inside[i] == '[') depth++;
                else if (inside[i] == ']') depth--;
                else if (inside[i] == ':' && depth == 0) return i;
            }
            return -1;
        }

        private static List<byte> EncodeExpr(string exprStr, bool assignMode)
        {
            List<byte> outBytes = new List<byte>();
            string s = exprStr.Trim();
            int i = 0;
            bool seenAssign = !assignMode;

            while (i < s.Length)
            {
                if (char.IsWhiteSpace(s[i])) { i++; continue; }

                // String literal '...'
                if (s[i] == '\'')
                {
                    int endQ = s.IndexOf('\'', i + 1);
                    if (endQ == -1) throw new InvalidOperationException("Unclosed string literal in: " + s);
                    outBytes.Add(0x1B);
                    WriteCString(outBytes, s.Substring(i + 1, endQ - i - 1));
                    i = endQ + 1;
                    continue;
                }

                // Unary logical NOT '!'
                if (s[i] == '!')
                {
                    outBytes.Add(0x76);
                    i++;
                    continue;
                }

                if (s[i] == '(')
                {
                    Match negLit = Regex.Match(s.Substring(i), @"^\((-\d+(?:\.\d+)?)\)");
                    if (negLit.Success)
                    {
                        string numText = negLit.Groups[1].Value;
                        EncodeConstant(outBytes, double.Parse(numText, CultureInfo.InvariantCulture), numText.Contains("."));
                        i += negLit.Length;
                        continue;
                    }
                    outBytes.Add(0x73);
                    i++;
                    continue;
                }
                if (s[i] == ')') { outBytes.Add(0x74); i++; continue; }

                if (i + 1 < s.Length)
                {
                    string two = s.Substring(i, 2);
                    if (two == "<>" || two == "<=" || two == ">=")
                    {
                        outBytes.Add(Constants.CmpToOp[two]);
                        i += 2;
                        continue;
                    }
                }

                if (s[i] == '=')
                {
                    if (!seenAssign) { outBytes.Add(0x64); seenAssign = true; }
                    else outBytes.Add(0x6B);
                    i++;
                    continue;
                }
                if (s[i] == '<' || s[i] == '>')
                {
                    outBytes.Add(Constants.CmpToOp[s[i].ToString()]);
                    i++;
                    continue;
                }
                if (s[i] == '+' || s[i] == '*' || s[i] == '/')
                {
                    outBytes.Add(Constants.ArithToOp[s[i].ToString()]);
                    i++;
                    continue;
                }
                if (s[i] == '-')
                {
                    string prevTrim = s.Substring(0, i).TrimEnd();
                    bool prevIsValue = prevTrim.Length > 0 &&
                        (prevTrim.EndsWith("]") || prevTrim.EndsWith(")") || char.IsDigit(prevTrim[prevTrim.Length - 1]));
                    if (!prevIsValue)
                    {
                        Match nm = Regex.Match(s.Substring(i), @"^-\d+(?:\.\d+)?");
                        if (nm.Success)
                        {
                            EncodeConstant(outBytes, double.Parse(nm.Value, CultureInfo.InvariantCulture), nm.Value.Contains("."));
                            i += nm.Length;
                            continue;
                        }
                    }
                    outBytes.Add(0x66);
                    i++;
                    continue;
                }

                if (s[i] == '$')
                {
                    Match vm = Regex.Match(s.Substring(i), @"^\$[A-Za-z0-9_.$[\],]+");
                    if (!vm.Success) throw new InvalidOperationException("Invalid system variable at: " + s.Substring(i));
                    outBytes.Add(0x1A);
                    WriteCString(outBytes, vm.Value);
                    i += vm.Length;
                    continue;
                }

                if (char.IsDigit(s[i]) || (s[i] == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
                {
                    Match nm = Regex.Match(s.Substring(i), @"^(?:\d+\.\d+|\.\d+|\d+)");
                    EncodeConstant(outBytes, double.Parse(nm.Value, CultureInfo.InvariantCulture), nm.Value.Contains("."));
                    i += nm.Length;
                    continue;
                }

                Match idm = Regex.Match(s.Substring(i), @"^[A-Za-z_][A-Za-z0-9_]*");
                if (idm.Success)
                {
                    string word = idm.Value;
                    string upper = word.ToUpperInvariant();
                    int afterWord = i + word.Length;

                    if (upper == "AND") { outBytes.Add(0x71); i = afterWord; continue; }
                    if (upper == "OR") { outBytes.Add(0x72); i = afterWord; continue; }
                    if (upper == "XOR") { outBytes.Add(0x75); i = afterWord; continue; }
                    if (upper == "DIV") { outBytes.Add(0x69); i = afterWord; continue; }
                    if (upper == "MOD") { outBytes.Add(0x6A); i = afterWord; continue; }

                    byte kwVal;
                    if (Constants.NameToKw32.TryGetValue(upper, out kwVal))
                    {
                        outBytes.Add(0x32);
                        outBytes.Add(kwVal);
                        i = afterWord;
                        // Handle PULSE,0.5sec
                        if (upper == "PULSE")
                        {
                            Match pm = Regex.Match(s.Substring(i), @"^\s*,\s*(\d*\.\d+|\d+)\s*sec", RegexOptions.IgnoreCase);
                            if (pm.Success)
                            {
                                ushort cs = (ushort)Math.Round(double.Parse(pm.Groups[1].Value, CultureInfo.InvariantCulture) * 100.0);
                                outBytes.Add(0x02);
                                Lzss.WriteUInt16BE(outBytes, cs);
                                i += pm.Length;
                            }
                        }
                        continue;
                    }

                    byte regOp;
                    if (Constants.RegToOp.TryGetValue(upper, out regOp) && afterWord < s.Length && s[afterWord] == '[')
                    {
                        int closeIdx = FindClosingBracket(s, afterWord);
                        string inside = s.Substring(afterWord + 1, closeIdx - afterWord - 1);
                        outBytes.Add(regOp);

                        if (upper == "PR")
                        {
                            // Strip optional GPn: prefix for PR[GP1:1,3]
                            string prInside = Regex.Replace(inside, @"^GP\d+:", "", RegexOptions.IgnoreCase);
                            int colonIdx = FindIndexColon(prInside);
                            string idxPart = (colonIdx == -1) ? prInside : prInside.Substring(0, colonIdx);
                            int commaIdx = idxPart.IndexOf(',');
                            if (commaIdx != -1)
                            {
                                ushort idx1 = ParseIndexValue(idxPart.Substring(0, commaIdx));
                                ushort idx2 = ParseIndexValue(idxPart.Substring(commaIdx + 1));
                                outBytes.Add(0x02); Lzss.WriteUInt16BE(outBytes, idx1);
                                outBytes.Add(0x02); Lzss.WriteUInt16BE(outBytes, idx2);
                            }
                            else
                            {
                                ushort idx1 = ParseIndexValue(idxPart);
                                outBytes.Add(0x02); Lzss.WriteUInt16BE(outBytes, idx1);
                            }
                        }
                        else
                        {
                            ushort idx = ParseIndexValue(inside);
                            outBytes.Add(0x02); Lzss.WriteUInt16BE(outBytes, idx);
                        }

                        i = closeIdx + 1;
                        continue;
                    }

                    throw new InvalidOperationException("Unknown identifier '" + word + "' in: " + s);
                }

                throw new InvalidOperationException("Unexpected char '" + s[i] + "' in: " + s);
            }

            return outBytes;
        }

        private static List<string> SplitCallArgs(string str)
        {
            List<string> args = new List<string>();
            StringBuilder cur = new StringBuilder();
            int depth = 0;
            bool inQuote = false;
            for (int i = 0; i < str.Length; i++)
            {
                char ch = str[i];
                if (ch == '\'') { inQuote = !inQuote; cur.Append(ch); }
                else if (!inQuote && ch == '[') { depth++; cur.Append(ch); }
                else if (!inQuote && ch == ']') { depth--; cur.Append(ch); }
                else if (!inQuote && depth == 0 && ch == ',') { args.Add(cur.ToString()); cur.Length = 0; }
                else cur.Append(ch);
            }
            if (cur.Length > 0) args.Add(cur.ToString());
            return args;
        }

        private static List<byte> EncodeCallAction(string str)
        {
            string s = Regex.Replace(str, @"^CALL\s+", "", RegexOptions.IgnoreCase).Trim();
            List<byte> outBytes = new List<byte> { 0x81 };

            if (Regex.IsMatch(s, @"^SR\[", RegexOptions.IgnoreCase))
            {
                int closeIdx = FindClosingBracket(s, 2);
                ushort idx = ParseIndexValue(s.Substring(3, closeIdx - 3));
                outBytes.Add(0x08); outBytes.Add(0x02);
                Lzss.WriteUInt16BE(outBytes, idx);
                return outBytes;
            }

            int parenIdx = s.IndexOf('(');
            string progName = (parenIdx == -1 ? s : s.Substring(0, parenIdx)).Trim();
            outBytes.Add(0x82);
            WriteCString(outBytes, progName);

            if (parenIdx != -1)
            {
                int closeParen = s.LastIndexOf(')');
                string argsStr = s.Substring(parenIdx + 1, closeParen - parenIdx - 1).Trim();
                List<string> args = argsStr.Length == 0 ? new List<string>() : SplitCallArgs(argsStr);
                outBytes.Add(0x3D);
                outBytes.Add((byte)args.Count);

                foreach (string rawArg in args)
                {
                    string arg = rawArg.Trim();
                    if (Regex.IsMatch(arg, @"^AR\[", RegexOptions.IgnoreCase))
                    {
                        int closeIdx = FindClosingBracket(arg, 2);
                        ushort idx = ParseIndexValue(arg.Substring(3, closeIdx - 3));
                        outBytes.Add(0x3E); outBytes.Add(0x02);
                        Lzss.WriteUInt16BE(outBytes, idx);
                    }
                    else if (Regex.IsMatch(arg, @"^-?\d+(?:\.\d+)?$"))
                    {
                        EncodeConstant(outBytes, double.Parse(arg, CultureInfo.InvariantCulture), arg.Contains("."));
                    }
                    else if (arg.Length >= 2 && arg.StartsWith("'") && arg.EndsWith("'"))
                    {
                        outBytes.Add(0x1E);
                        WriteCString(outBytes, arg.Substring(1, arg.Length - 2));
                    }
                    else
                    {
                        Match m = Regex.Match(arg, @"^([A-Za-z]+)\[");
                        byte regOp;
                        if (m.Success && Constants.RegToOp.TryGetValue(m.Groups[1].Value, out regOp))
                        {
                            int openPos = m.Groups[1].Value.Length;
                            int closeIdx = FindClosingBracket(arg, openPos);
                            ushort idx = ParseIndexValue(arg.Substring(openPos + 1, closeIdx - openPos - 1));
                            outBytes.Add(regOp); outBytes.Add(0x02);
                            Lzss.WriteUInt16BE(outBytes, idx);
                        }
                        else throw new InvalidOperationException("Unsupported CALL argument: " + arg);
                    }
                }
                outBytes.Add(0x40);
            }

            return outBytes;
        }

        private static List<byte> EncodeJmpAction(string str)
        {
            int openIdx = str.IndexOf('[');
            int closeIdx = FindClosingBracket(str, openIdx);
            ushort idx = ParseIndexValue(str.Substring(openIdx + 1, closeIdx - openIdx - 1));
            List<byte> outBytes = new List<byte> { 0x7E, 0x7F, 0x02 };
            Lzss.WriteUInt16BE(outBytes, idx);
            return outBytes;
        }

        private static List<byte> EncodeAction(string act, bool needsAssignSep)
        {
            string a = act.Trim();
            if (Regex.IsMatch(a, @"^JMP\s+LBL\[", RegexOptions.IgnoreCase)) return EncodeJmpAction(a);
            if (Regex.IsMatch(a, @"^CALL\s+", RegexOptions.IgnoreCase)) return EncodeCallAction(a);
            if (string.Equals(a, "PAUSE", StringComparison.OrdinalIgnoreCase)) return new List<byte> { 0x83 };
            if (string.Equals(a, "ABORT", StringComparison.OrdinalIgnoreCase)) return new List<byte> { 0x84 };
            if (string.Equals(a, "END", StringComparison.OrdinalIgnoreCase)) return new List<byte> { 0x85 };
            // Otherwise assignment action (e.g., IF R[1]=1,DO[1]=ON or R[2]=5)
            List<byte> res = new List<byte>();
            if (needsAssignSep) res.Add(0x77);
            res.AddRange(EncodeExpr(a, true));
            return res;
        }

        private static void ParseMotionTarget(string s, ref int i, out byte ptype, out ushort pidx)
        {
            string rem = s.Substring(i);
            if (Regex.IsMatch(rem, @"^PR\[", RegexOptions.IgnoreCase))
            {
                int closeIdx = FindClosingBracket(s, i + 2);
                ushort val = ParseIndexValue(s.Substring(i + 3, closeIdx - (i + 3)));
                if ((val & 0x8000) != 0) { ptype = 0x03; pidx = (ushort)(val & 0x7FFF); }
                else { ptype = 0x01; pidx = val; }
                i = closeIdx + 1;
            }
            else if (Regex.IsMatch(rem, @"^P\[", RegexOptions.IgnoreCase))
            {
                int closeIdx = FindClosingBracket(s, i + 1);
                ushort val = ParseIndexValue(s.Substring(i + 2, closeIdx - (i + 2)));
                if ((val & 0x8000) != 0) { ptype = 0x02; pidx = (ushort)(val & 0x7FFF); }
                else { ptype = 0x00; pidx = val; }
                i = closeIdx + 1;
            }
            else throw new InvalidOperationException("Expected P[...] or PR[...] in motion: " + rem);
        }

        private static List<byte> EncodeMotion(string str)
        {
            string s = str.Trim();
            byte mtype;
            if (!Constants.NameToMType.TryGetValue(s[0].ToString(), out mtype))
                throw new InvalidOperationException("Unknown motion type in: " + s);
            int i = 1;
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;

            byte ptype1;
            ushort pidx1;
            ParseMotionTarget(s, ref i, out ptype1, out pidx1);

            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;

            // Circular motion ('C') second target point: ": P[2]" or "P[2]"
            bool hasSecondPoint = false;
            byte ptype2 = 0;
            ushort pidx2 = 0;
            if (mtype == 0x03)
            {
                int save = i;
                if (i < s.Length && s[i] == ':')
                {
                    i++;
                    while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                }
                if (i < s.Length && Regex.IsMatch(s.Substring(i), @"^P(?:R)?\[", RegexOptions.IgnoreCase))
                {
                    ParseMotionTarget(s, ref i, out ptype2, out pidx2);
                    hasSecondPoint = true;
                    while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                }
                else
                {
                    i = save;
                }
            }

            // Speed: max_speed OR R[n]unit OR <num>unit
            ushort speedVal = 0;
            byte speedUnitByte;
            if (Regex.IsMatch(s.Substring(i), @"^max_speed\b", RegexOptions.IgnoreCase))
            {
                speedVal = 0;
                speedUnitByte = 0x07;
                i += "max_speed".Length;
            }
            else
            {
                bool speedIndirect = false;
                if (Regex.IsMatch(s.Substring(i), @"^R\[", RegexOptions.IgnoreCase))
                {
                    int closeIdx = FindClosingBracket(s, i + 1);
                    speedVal = (ushort)(ParseIndexValue(s.Substring(i + 2, closeIdx - (i + 2))) & 0x7FFF);
                    speedIndirect = true;
                    i = closeIdx + 1;
                }
                else
                {
                    Match sm = Regex.Match(s.Substring(i), @"^(\d+(?:\.\d+)?)");
                    if (!sm.Success) throw new InvalidOperationException("Expected speed in motion: " + s.Substring(i));
                    speedVal = (ushort)Math.Round(double.Parse(sm.Groups[1].Value, CultureInfo.InvariantCulture));
                    i += sm.Length;
                }

                Match um = Regex.Match(s.Substring(i), @"^(%|mm/sec|cm/min|deg/sec|inch/min|msec|sec)", RegexOptions.IgnoreCase);
                if (!um.Success) throw new InvalidOperationException("Expected speed unit in motion: " + s.Substring(i));
                speedUnitByte = (byte)(Constants.NameToSpeedUnit[um.Groups[1].Value] | (speedIndirect ? 0x40 : 0x00));
                i += um.Length;
            }

            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;

            // Termination: FINE | CNT<n> | CNT R[n] | CD<n> | CR<n>
            byte termType;
            byte termVal;
            string tRem = s.Substring(i);
            if (Regex.IsMatch(tRem, @"^FINE\b", RegexOptions.IgnoreCase))
            {
                termType = 0x00; termVal = 0x00; i += 4;
            }
            else if (Regex.IsMatch(tRem, @"^CNT", RegexOptions.IgnoreCase))
            {
                i += 3;
                Match cm = Regex.Match(s.Substring(i), @"^(\d+)");
                if (cm.Success)
                {
                    termType = 0x80;
                    termVal = byte.Parse(cm.Groups[1].Value, CultureInfo.InvariantCulture);
                    i += cm.Length;
                }
                else
                {
                    while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                    if (Regex.IsMatch(s.Substring(i), @"^R\[", RegexOptions.IgnoreCase))
                    {
                        int closeIdx = FindClosingBracket(s, i + 1);
                        termType = 0xC0;
                        termVal = (byte)(ParseIndexValue(s.Substring(i + 2, closeIdx - (i + 2))) & 0xFF);
                        i = closeIdx + 1;
                    }
                    else throw new InvalidOperationException("Invalid CNT in: " + s);
                }
            }
            else if (Regex.IsMatch(tRem, @"^CD(\d+)", RegexOptions.IgnoreCase))
            {
                Match cm = Regex.Match(tRem, @"^CD(\d+)", RegexOptions.IgnoreCase);
                termType = 0x40;
                termVal = byte.Parse(cm.Groups[1].Value, CultureInfo.InvariantCulture);
                i += cm.Length;
            }
            else if (Regex.IsMatch(tRem, @"^CR(\d+)", RegexOptions.IgnoreCase))
            {
                Match cm = Regex.Match(tRem, @"^CR(\d+)", RegexOptions.IgnoreCase);
                termType = 0x20;
                termVal = byte.Parse(cm.Groups[1].Value, CultureInfo.InvariantCulture);
                i += cm.Length;
            }
            else throw new InvalidOperationException("Expected FINE/CNT/CD/CR in motion: " + tRem);

            List<byte> outBytes = new List<byte> { 0xFE, mtype, ptype1 };
            Lzss.WriteUInt16BE(outBytes, pidx1);
            if (hasSecondPoint)
            {
                outBytes.Add(0xFE);
                outBytes.Add(ptype2);
                Lzss.WriteUInt16BE(outBytes, pidx2);
            }
            Lzss.WriteUInt16BE(outBytes, speedVal);
            outBytes.Add(speedUnitByte);
            outBytes.Add(termType);
            outBytes.Add(termVal);

            // Motion options
            while (i < s.Length)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                if (i >= s.Length) break;

                string rem = s.Substring(i);
                if (Regex.IsMatch(rem, @"^Offset,PR\[", RegexOptions.IgnoreCase))
                {
                    int openIdx = i + "Offset,PR".Length;
                    int closeIdx = FindClosingBracket(s, openIdx);
                    ushort prIdx = ParseIndexValue(s.Substring(openIdx + 1, closeIdx - openIdx - 1));
                    outBytes.Add(0xCD); outBytes.Add(0x04); outBytes.Add(0x02);
                    Lzss.WriteUInt16BE(outBytes, prIdx);
                    i = closeIdx + 1;
                }
                else if (Regex.IsMatch(rem, @"^Offset\b", RegexOptions.IgnoreCase))
                {
                    outBytes.Add(0xCD);
                    i += "Offset".Length;
                }
                else if (Regex.IsMatch(rem, @"^Tool_Offset,PR\[", RegexOptions.IgnoreCase))
                {
                    int openIdx = i + "Tool_Offset,PR".Length;
                    int closeIdx = FindClosingBracket(s, openIdx);
                    ushort prIdx = ParseIndexValue(s.Substring(openIdx + 1, closeIdx - openIdx - 1));
                    outBytes.Add(0xDB); outBytes.Add(0x04); outBytes.Add(0x02);
                    Lzss.WriteUInt16BE(outBytes, prIdx);
                    i = closeIdx + 1;
                }
                else if (Regex.IsMatch(rem, @"^Tool_Offset\b", RegexOptions.IgnoreCase))
                {
                    outBytes.Add(0xDB);
                    i += "Tool_Offset".Length;
                }
                else if (Regex.IsMatch(rem, @"^VOFFSET,VR\[", RegexOptions.IgnoreCase))
                {
                    int openIdx = i + "VOFFSET,VR".Length;
                    int closeIdx = FindClosingBracket(s, openIdx);
                    ushort vrIdx = ParseIndexValue(s.Substring(openIdx + 1, closeIdx - openIdx - 1));
                    outBytes.Add(0xDC); outBytes.Add(0x09); outBytes.Add(0x02);
                    Lzss.WriteUInt16BE(outBytes, vrIdx);
                    i = closeIdx + 1;
                }
                else if (Regex.IsMatch(rem, @"^VOFFSET\b", RegexOptions.IgnoreCase))
                {
                    outBytes.Add(0xDC);
                    i += "VOFFSET".Length;
                }
                else if (Regex.IsMatch(rem, @"^Touch_Offset,PR\[", RegexOptions.IgnoreCase))
                {
                    int openIdx = i + "Touch_Offset,PR".Length;
                    int closeIdx = FindClosingBracket(s, openIdx);
                    ushort prIdx = ParseIndexValue(s.Substring(openIdx + 1, closeIdx - openIdx - 1));
                    outBytes.Add(0xDD); outBytes.Add(0x04); outBytes.Add(0x02);
                    Lzss.WriteUInt16BE(outBytes, prIdx);
                    i = closeIdx + 1;
                }
                else if (Regex.IsMatch(rem, @"^ACC\s*R\[", RegexOptions.IgnoreCase))
                {
                    int openIdx = s.IndexOf('[', i);
                    int closeIdx = FindClosingBracket(s, openIdx);
                    ushort rIdx = (ushort)(0x8000 | (ParseIndexValue(s.Substring(openIdx + 1, closeIdx - openIdx - 1)) & 0x7FFF));
                    outBytes.Add(0xC9);
                    Lzss.WriteUInt16BE(outBytes, rIdx);
                    i = closeIdx + 1;
                }
                else if (Regex.IsMatch(rem, @"^ACC(\d+)", RegexOptions.IgnoreCase))
                {
                    Match am = Regex.Match(rem, @"^ACC(\d+)", RegexOptions.IgnoreCase);
                    outBytes.Add(0xC9);
                    Lzss.WriteUInt16BE(outBytes, ushort.Parse(am.Groups[1].Value, CultureInfo.InvariantCulture));
                    i += am.Length;
                }
                else if (Regex.IsMatch(rem, @"^Skip,LBL\[", RegexOptions.IgnoreCase))
                {
                    int openIdx = i + "Skip,LBL".Length;
                    int closeIdx = FindClosingBracket(s, openIdx);
                    ushort lblIdx = ParseIndexValue(s.Substring(openIdx + 1, closeIdx - openIdx - 1));
                    outBytes.Add(0xCE); outBytes.Add(0x02);
                    Lzss.WriteUInt16BE(outBytes, lblIdx);
                    i = closeIdx + 1;
                }
                else if (Regex.IsMatch(rem, @"^PTH\b", RegexOptions.IgnoreCase)) { outBytes.Add(0xCA); i += 3; }
                else if (Regex.IsMatch(rem, @"^INC\b", RegexOptions.IgnoreCase)) { outBytes.Add(0xCB); i += 3; }
                else if (Regex.IsMatch(rem, @"^WJNT\b", RegexOptions.IgnoreCase)) { outBytes.Add(0xCC); i += 4; }
                else if (Regex.IsMatch(rem, @"^RTCP\b", RegexOptions.IgnoreCase)) { outBytes.Add(0xCF); i += 4; }
                else if (Regex.IsMatch(rem, @"^BREAK\b", RegexOptions.IgnoreCase)) { outBytes.Add(0xD0); i += 5; }
                else if (Regex.IsMatch(rem, @"^LINEAR_DISTANCE\b", RegexOptions.IgnoreCase)) { outBytes.Add(0xD1); i += 15; }
                else if (Regex.IsMatch(rem, @"^COOR\b", RegexOptions.IgnoreCase)) { outBytes.Add(0xD2); i += 4; }
                else if (Regex.IsMatch(rem, @"^MROT\b", RegexOptions.IgnoreCase)) { outBytes.Add(0xD3); i += 4; }
                else throw new InvalidOperationException("Unsupported motion option: " + rem);
            }

            return outBytes;
        }

        private static int FindIfActionComma(string str)
        {
            int i = 0;
            int parenDepth = 0;
            while (i < str.Length)
            {
                if (str[i] == '[') { i = FindClosingBracket(str, i) + 1; continue; }
                if (str[i] == '(') { parenDepth++; i++; continue; }
                if (str[i] == ')') { parenDepth = Math.Max(0, parenDepth - 1); i++; continue; }
                if (str[i] == ',' && parenDepth == 0)
                {
                    return i;
                }
                i++;
            }
            return -1;
        }

        public static byte[] EncodeInstructionSafe(string rawBody, int lineNum, bool strictMode, List<string> warnings)
        {
            try
            {
                return EncodeInstruction(rawBody);
            }
            catch (Exception ex)
            {
                if (strictMode)
                    throw new InvalidOperationException(string.Format("Line {0} ({1}): {2}", lineNum, rawBody.Trim(), ex.Message), ex);

                string cleaned = Regex.Replace(rawBody, @";\s*$", "").Trim();
                if (warnings != null)
                    warnings.Add(string.Format("Line {0}: 비표준/옵션 구문 호환 주석 처리 -> \"{1}\" ({2})", lineNum, cleaned, ex.Message));

                List<byte> fallback = new List<byte> { 0x1E };
                WriteCString(fallback, cleaned);
                return fallback.ToArray();
            }
        }

        public static byte[] EncodeInstruction(string rawBody)
        {
            string body = Regex.Replace(rawBody, @";\s*$", "").Trim();
            if (body.Length == 0) return new byte[] { 0xFF };

            // Lossless raw bytecode round-trip directive: !RAW_TP_HEX:<hex>
            Match rawHexM = Regex.Match(body, @"^!RAW_TP_HEX:([0-9a-fA-F\s]+)$");
            if (rawHexM.Success)
            {
                return HexToBytes(rawHexM.Groups[1].Value);
            }

            // Commented-out instruction (//...)
            if (body.StartsWith("//"))
            {
                byte[] inner = EncodeInstruction(body.Substring(2));
                byte[] res = new byte[1 + inner.Length];
                res[0] = 0x48;
                Buffer.BlockCopy(inner, 0, res, 1, inner.Length);
                return res;
            }

            // Comment (!... or --eg:...)
            if (Regex.IsMatch(rawBody, @"^\s*!"))
            {
                int bangIdx = rawBody.IndexOf('!');
                int semiIdx = rawBody.LastIndexOf(';');
                string text = (semiIdx != -1) ? rawBody.Substring(bangIdx + 1, semiIdx - bangIdx - 1) : rawBody.Substring(bangIdx + 1);
                if (text.EndsWith(" ")) text = text.Substring(0, text.Length - 1);
                List<byte> res = new List<byte> { 0x1E };
                WriteCString(res, text);
                return res.ToArray();
            }
            if (body.StartsWith("--eg:"))
            {
                List<byte> res = new List<byte> { 0x1E };
                WriteCString(res, body);
                return res.ToArray();
            }

            // Motion (J / L / C / A followed by space and P[ or PR[)
            if (Regex.IsMatch(body, @"^[JLCA]\s+P(?:R)?\[", RegexOptions.IgnoreCase))
                return EncodeMotion(body).ToArray();

            // Simple keywords
            if (string.Equals(body, "PAUSE", StringComparison.OrdinalIgnoreCase)) return new byte[] { 0x83 };
            if (string.Equals(body, "ABORT", StringComparison.OrdinalIgnoreCase)) return new byte[] { 0x84 };
            if (string.Equals(body, "END", StringComparison.OrdinalIgnoreCase)) return new byte[] { 0x85 };
            if (string.Equals(body, "ELSE", StringComparison.OrdinalIgnoreCase)) return new byte[] { 0x49, 0x06 };
            if (string.Equals(body, "ENDIF", StringComparison.OrdinalIgnoreCase)) return new byte[] { 0x49, 0x07 };
            if (string.Equals(body, "ENDFOR", StringComparison.OrdinalIgnoreCase)) return new byte[] { 0x49, 0x0B };
            if (Regex.IsMatch(body, @"^LOCK\s+PREG$", RegexOptions.IgnoreCase)) return new byte[] { 0x8C };
            if (Regex.IsMatch(body, @"^UNLOCK\s+PREG$", RegexOptions.IgnoreCase)) return new byte[] { 0x8D };

            // RUN PROG
            if (Regex.IsMatch(body, @"^RUN\s+", RegexOptions.IgnoreCase))
            {
                string prog = Regex.Replace(body, @"^RUN\s+", "", RegexOptions.IgnoreCase).Trim();
                List<byte> res = new List<byte> { 0x86, 0x82 };
                WriteCString(res, prog);
                return res.ToArray();
            }

            // UALM[n]
            if (Regex.IsMatch(body, @"^UALM\[", RegexOptions.IgnoreCase))
            {
                int closeIdx = FindClosingBracket(body, 4);
                ushort idx = ParseIndexValue(body.Substring(5, closeIdx - 5));
                List<byte> res = new List<byte> { 0x88, 0x02 };
                Lzss.WriteUInt16BE(res, idx);
                return res.ToArray();
            }

            // MESSAGE[...]
            if (Regex.IsMatch(body, @"^MESSAGE\[", RegexOptions.IgnoreCase))
            {
                int endB = body.LastIndexOf(']');
                string msg = (endB > 8) ? body.Substring(8, endB - 8) : "";
                List<byte> res = new List<byte> { 0x89 };
                WriteCString(res, msg);
                return res.ToArray();
            }

            // OVERRIDE=50% or OVERRIDE=R[1]
            if (Regex.IsMatch(body, @"^OVERRIDE\s*=", RegexOptions.IgnoreCase))
            {
                string rhs = Regex.Replace(body, @"^OVERRIDE\s*=", "", RegexOptions.IgnoreCase).Trim().TrimEnd('%').Trim();
                List<byte> res = new List<byte> { 0x8A };
                res.AddRange(EncodeExpr(rhs, false));
                return res.ToArray();
            }

            // LBL[n] or LBL[n:comment]
            if (Regex.IsMatch(body, @"^LBL\[", RegexOptions.IgnoreCase))
            {
                int closeIdx = FindClosingBracket(body, 3);
                string inside = body.Substring(4, closeIdx - 4);
                int colonIdx = inside.IndexOf(':');
                ushort idx = ushort.Parse((colonIdx == -1 ? inside : inside.Substring(0, colonIdx)).Trim(), CultureInfo.InvariantCulture);
                string cmt = colonIdx == -1 ? "" : inside.Substring(colonIdx + 1);
                List<byte> res = new List<byte> { 0x80, 0x02 };
                Lzss.WriteUInt16BE(res, idx);
                WriteCString(res, cmt);
                return res.ToArray();
            }

            // JMP LBL[...]
            if (Regex.IsMatch(body, @"^JMP\s+LBL\[", RegexOptions.IgnoreCase))
                return EncodeJmpAction(body).ToArray();

            // CALL ...
            if (Regex.IsMatch(body, @"^CALL\s+", RegexOptions.IgnoreCase))
                return EncodeCallAction(body).ToArray();

            // UFRAME_NUM=... / UTOOL_NUM=... / UFRAME[n]=... / UTOOL[n]=...
            if (Regex.IsMatch(body, @"^UFRAME_NUM\s*=", RegexOptions.IgnoreCase))
            {
                string rhs = Regex.Replace(body, @"^UFRAME_NUM\s*=", "", RegexOptions.IgnoreCase);
                List<byte> res = new List<byte> { 0x20, 0x64 };
                res.AddRange(EncodeExpr(rhs, false));
                return res.ToArray();
            }
            if (Regex.IsMatch(body, @"^UTOOL_NUM\s*=", RegexOptions.IgnoreCase))
            {
                string rhs = Regex.Replace(body, @"^UTOOL_NUM\s*=", "", RegexOptions.IgnoreCase);
                List<byte> res = new List<byte> { 0x22, 0x64 };
                res.AddRange(EncodeExpr(rhs, false));
                return res.ToArray();
            }
            if (Regex.IsMatch(body, @"^(UFRAME|UTOOL)\[", RegexOptions.IgnoreCase))
            {
                bool isTool = body.StartsWith("UTOOL", StringComparison.OrdinalIgnoreCase);
                int openIdx = body.IndexOf('[');
                int closeIdx = FindClosingBracket(body, openIdx);
                ushort idx = ParseIndexValue(body.Substring(openIdx + 1, closeIdx - openIdx - 1));
                int eqIdx = body.IndexOf('=', closeIdx);
                string rhs = body.Substring(eqIdx + 1);
                List<byte> res = new List<byte> { isTool ? (byte)0x22 : (byte)0x20, 0x02 };
                Lzss.WriteUInt16BE(res, idx);
                res.Add(0x64);
                res.AddRange(EncodeExpr(rhs, false));
                return res.ToArray();
            }

            // PAYLOAD[n:...] or PAYLOAD[GPg:n:...]
            if (Regex.IsMatch(body, @"^PAYLOAD\[", RegexOptions.IgnoreCase))
            {
                int closeIdx = FindClosingBracket(body, 7);
                string inside = body.Substring(8, closeIdx - 8);
                byte group = 1;
                string rest = inside;
                Match gm = Regex.Match(rest, @"^GP(\d+):([\s\S]*)$", RegexOptions.IgnoreCase);
                if (gm.Success)
                {
                    group = byte.Parse(gm.Groups[1].Value, CultureInfo.InvariantCulture);
                    rest = gm.Groups[2].Value;
                }
                ushort idx = ParseIndexValue(rest);
                List<byte> res = new List<byte> { 0x95, group, 0x00, 0x02 };
                Lzss.WriteUInt16BE(res, idx);
                return res.ToArray();
            }

            // WAIT ...
            if (Regex.IsMatch(body, @"^WAIT\s+", RegexOptions.IgnoreCase))
            {
                string rest = Regex.Replace(body, @"^WAIT\s+", "", RegexOptions.IgnoreCase).Trim();
                Match tm = Regex.Match(rest, @"^(\d*\.\d+|\d+)\s*\(?sec\)?$", RegexOptions.IgnoreCase);
                if (tm.Success)
                {
                    ushort cs = (ushort)Math.Round(double.Parse(tm.Groups[1].Value, CultureInfo.InvariantCulture) * 100.0);
                    List<byte> res = new List<byte> { 0x7B, 0x02 };
                    Lzss.WriteUInt16BE(res, cs);
                    return res.ToArray();
                }
                Match rtm = Regex.Match(rest, @"^R\[(.*)\]\s*\(?sec\)?$", RegexOptions.IgnoreCase);
                if (rtm.Success)
                {
                    ushort idx = (ushort)(0x8000 | (ParseIndexValue(rtm.Groups[1].Value) & 0x7FFF));
                    List<byte> res = new List<byte> { 0x7B, 0x02 };
                    Lzss.WriteUInt16BE(res, idx);
                    return res.ToArray();
                }

                // WAIT <cond> TIMEOUT,LBL[n]
                Match toM = Regex.Match(rest, @"\s+TIMEOUT\s*,\s*LBL\[([^\]]+)\]$", RegexOptions.IgnoreCase);
                if (toM.Success)
                {
                    string cond = rest.Substring(0, toM.Index).Trim();
                    ushort lblIdx = ParseIndexValue(toM.Groups[1].Value);
                    List<byte> res = new List<byte> { 0x7C };
                    res.AddRange(EncodeExpr(cond, false));
                    res.Add(0x7D); res.Add(0x7F); res.Add(0x02);
                    Lzss.WriteUInt16BE(res, lblIdx);
                    return res.ToArray();
                }

                List<byte> wres = new List<byte> { 0x7C };
                wres.AddRange(EncodeExpr(rest, false));
                return wres.ToArray();
            }

            // FOR R[n]=a TO/DOWNTO b
            Match forM = Regex.Match(body, @"^FOR\s+([\s\S]+?)\s+(TO|DOWNTO)\s+([\s\S]+)$", RegexOptions.IgnoreCase);
            if (forM.Success)
            {
                bool isDown = string.Equals(forM.Groups[2].Value, "DOWNTO", StringComparison.OrdinalIgnoreCase);
                List<byte> res = new List<byte> { 0x49, 0x08 };
                res.AddRange(EncodeExpr(forM.Groups[1].Value, true));
                res.Add(0x49); res.Add(isDown ? (byte)0x0A : (byte)0x09);
                res.AddRange(EncodeExpr(forM.Groups[3].Value, false));
                return res.ToArray();
            }

            // SELECT R[n]=v,act | =v,act | ELSE,act
            if (Regex.IsMatch(body, @"^SELECT\s+", RegexOptions.IgnoreCase))
            {
                string rest = Regex.Replace(body, @"^SELECT\s+", "", RegexOptions.IgnoreCase).Trim();
                int commaIdx = FindIfActionComma(rest);
                if (commaIdx == -1) throw new InvalidOperationException("Missing comma in SELECT: " + body);
                List<byte> res = new List<byte> { 0x79 };
                res.AddRange(EncodeExpr(rest.Substring(0, commaIdx), false));
                res.AddRange(EncodeAction(rest.Substring(commaIdx + 1), false));
                return res.ToArray();
            }
            if (body.StartsWith("="))
            {
                int commaIdx = FindIfActionComma(body);
                if (commaIdx != -1)
                {
                    List<byte> res = new List<byte> { 0x79 };
                    res.AddRange(EncodeExpr(body.Substring(0, commaIdx), false));
                    res.AddRange(EncodeAction(body.Substring(commaIdx + 1), false));
                    return res.ToArray();
                }
            }
            if (Regex.IsMatch(body, @"^ELSE\s*,", RegexOptions.IgnoreCase))
            {
                string act = Regex.Replace(body, @"^ELSE\s*,", "", RegexOptions.IgnoreCase).Trim();
                List<byte> res = new List<byte> { 0x79, 0x49, 0x06 };
                res.AddRange(EncodeAction(act, false));
                return res.ToArray();
            }

            // Structured IF (...) THEN
            if (Regex.IsMatch(body, @"^IF\s+[\s\S]+\s+THEN$", RegexOptions.IgnoreCase))
            {
                string cond = Regex.Replace(Regex.Replace(body, @"^IF\s+", "", RegexOptions.IgnoreCase), @"\s+THEN$", "", RegexOptions.IgnoreCase).Trim();
                List<byte> res = new List<byte> { 0x49, 0x04 };
                res.AddRange(EncodeExpr(cond, false));
                res.Add(0x49); res.Add(0x05);
                return res.ToArray();
            }

            // Inline IF <cond>,<action>
            if (Regex.IsMatch(body, @"^IF\s+", RegexOptions.IgnoreCase))
            {
                string rest = Regex.Replace(body, @"^IF\s+", "", RegexOptions.IgnoreCase);
                int splitIdx = FindIfActionComma(rest);
                if (splitIdx == -1) throw new InvalidOperationException("Cannot find action comma in IF: " + body);
                string cond = rest.Substring(0, splitIdx).Trim();
                string act = rest.Substring(splitIdx + 1).Trim();
                List<byte> res = new List<byte> { 0x78 };
                res.AddRange(EncodeExpr(cond, false));
                res.AddRange(EncodeAction(act, true));
                return res.ToArray();
            }

            // Assignment (R[...]=..., PR[...]=..., SR[...]=..., DO[...]=..., TIMER[...]=..., $VAR=...)
            return EncodeExpr(body, true).ToArray();
        }

        private static byte[] EncodeConfig(string cfgStr)
        {
            // Support 3-letter ('N U T, 0, 0, 0') AND 2-letter ('N T, 0, 0, 0') / SCARA ('L U T, ...')
            Match m3 = Regex.Match(cfgStr, @"'\s*([FNL R])\s+([UDLR])\s+([TB])\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*'", RegexOptions.IgnoreCase);
            if (m3.Success)
            {
                byte flags = 0;
                string c1 = m3.Groups[1].Value.ToUpperInvariant();
                string c2 = m3.Groups[2].Value.ToUpperInvariant();
                string c3 = m3.Groups[3].Value.ToUpperInvariant();
                if (c1 == "F") flags |= 0x80;
                if (c1 == "L" || c2 == "L") flags |= 0x40;
                if (c2 == "U") flags |= 0x20;
                if (c3 == "T") flags |= 0x10;
                return new byte[]
                {
                    unchecked((byte)sbyte.Parse(m3.Groups[4].Value, CultureInfo.InvariantCulture)),
                    unchecked((byte)sbyte.Parse(m3.Groups[5].Value, CultureInfo.InvariantCulture)),
                    unchecked((byte)sbyte.Parse(m3.Groups[6].Value, CultureInfo.InvariantCulture)),
                    flags
                };
            }
            Match m2 = Regex.Match(cfgStr, @"'\s*([FN])\s+([TB])\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*'", RegexOptions.IgnoreCase);
            if (m2.Success)
            {
                byte flags = 0x20; // default U
                if (m2.Groups[1].Value.ToUpperInvariant() == "F") flags |= 0x80;
                if (m2.Groups[2].Value.ToUpperInvariant() == "T") flags |= 0x10;
                return new byte[]
                {
                    unchecked((byte)sbyte.Parse(m2.Groups[3].Value, CultureInfo.InvariantCulture)),
                    unchecked((byte)sbyte.Parse(m2.Groups[4].Value, CultureInfo.InvariantCulture)),
                    unchecked((byte)sbyte.Parse(m2.Groups[5].Value, CultureInfo.InvariantCulture)),
                    flags
                };
            }
            return new byte[] { 0x00, 0x00, 0x00, 0x30 };
        }

        private static float ParsePosFloat(string raw)
        {
            string s = raw.Trim();
            if (s.Contains("*")) return float.NaN;
            return float.Parse(s, CultureInfo.InvariantCulture);
        }

        private static byte[] EncodePositions(string posText, List<string> warnings)
        {
            List<byte> all = new List<byte>();
            MatchCollection matches = Regex.Matches(posText, @"P\[(\d+)(?::""([^""]*)"")?\]\{([\s\S]*?)\};");
            foreach (Match m in matches)
            {
                ushort pIdx = ushort.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                string posComment = m.Groups[2].Success ? m.Groups[2].Value : "";
                string body = m.Groups[3].Value;

                // Split by GPn: to support multi-group positions (GP1:, GP2:, ...)
                MatchCollection gpMatches = Regex.Matches(body, @"GP(\d+)\s*:");
                List<Tuple<byte, string>> groups = new List<Tuple<byte, string>>();
                if (gpMatches.Count == 0)
                {
                    groups.Add(Tuple.Create((byte)1, body));
                }
                else
                {
                    for (int g = 0; g < gpMatches.Count; g++)
                    {
                        byte gpNum = byte.Parse(gpMatches[g].Groups[1].Value, CultureInfo.InvariantCulture);
                        int start = gpMatches[g].Index + gpMatches[g].Length;
                        int end = (g + 1 < gpMatches.Count) ? gpMatches[g + 1].Index : body.Length;
                        groups.Add(Tuple.Create(gpNum, body.Substring(start, end - start)));
                    }
                }

                List<byte> recBody = new List<byte>();
                Lzss.WriteUInt16BE(recBody, pIdx);

                foreach (var grp in groups)
                {
                    byte gp = grp.Item1;
                    string gBody = grp.Item2;

                    Match ufm = Regex.Match(gBody, @"UF\s*:\s*(\d+|F)\s*,\s*UT\s*:\s*(\d+|F)", RegexOptions.IgnoreCase);
                    int uf = ufm.Success ? (ufm.Groups[1].Value.Equals("F", StringComparison.OrdinalIgnoreCase) ? 15 : int.Parse(ufm.Groups[1].Value, CultureInfo.InvariantCulture)) : 0;
                    int ut = ufm.Success ? (ufm.Groups[2].Value.Equals("F", StringComparison.OrdinalIgnoreCase) ? 15 : int.Parse(ufm.Groups[2].Value, CultureInfo.InvariantCulture)) : 1;
                    byte ufutByte = (byte)(((uf & 0x0F) << 4) | (ut & 0x0F));

                    Match cfgm = Regex.Match(gBody, @"CONFIG\s*:\s*('[^']*')", RegexOptions.IgnoreCase);
                    if (cfgm.Success || Regex.IsMatch(gBody, @"\bX\s*="))
                    {
                        List<byte> gpData = new List<byte> { 0x12, 0x00, ufutByte };
                        string[] axes = { "X", "Y", "Z", "W", "P", "R" };
                        foreach (string ax in axes)
                        {
                            Match am = Regex.Match(gBody, @"\b" + ax + @"\s*=\s*(\*+|-?\d*\.\d+|-?\d+)");
                            float val = am.Success ? ParsePosFloat(am.Groups[1].Value) : 0f;
                            Lzss.WriteFloatBE(gpData, val);
                        }
                        gpData.AddRange(cfgm.Success ? EncodeConfig(cfgm.Groups[1].Value) : new byte[] { 0, 0, 0, 0x30 });

                        // Extended axes E1..E3
                        for (int e = 1; e <= 3; e++)
                        {
                            Match em = Regex.Match(gBody, @"\bE" + e + @"\s*=\s*(\*+|-?\d*\.\d+|-?\d+)");
                            if (!em.Success) break;
                            Lzss.WriteFloatBE(gpData, ParsePosFloat(em.Groups[1].Value));
                        }

                        recBody.Add(gp);
                        Lzss.WriteUInt16BE(recBody, gpData.Count + 1); // gpLen includes gp byte
                        recBody.AddRange(gpData);
                    }
                    else if (Regex.IsMatch(gBody, @"\bJ1\s*="))
                    {
                        const double deg2rad = Math.PI / 180.0;
                        List<byte> gpData = new List<byte> { 0x19, 0x30, ufutByte };
                        for (int k = 1; k <= 9; k++)
                        {
                            Match jm = Regex.Match(gBody, @"\bJ" + k + @"\s*=\s*(\*+|-?\d*\.\d+|-?\d+)");
                            if (!jm.Success)
                            {
                                if (k <= 6) Lzss.WriteFloatBE(gpData, 0f);
                                else break;
                            }
                            else
                            {
                                float deg = ParsePosFloat(jm.Groups[1].Value);
                                Lzss.WriteFloatBE(gpData, float.IsNaN(deg) ? float.NaN : (float)(deg * deg2rad));
                            }
                        }
                        recBody.Add(gp);
                        Lzss.WriteUInt16BE(recBody, gpData.Count + 1);
                        recBody.AddRange(gpData);
                    }
                    else
                    {
                        if (warnings != null)
                            warnings.Add(string.Format("P[{0}] GP{1}: 인식되지 않은 좌표 형식 건너뜀", pIdx, gp));
                    }
                }

                // Append optional position comment cleanly (0x00 <len> <ascii>)
                if (!string.IsNullOrEmpty(posComment))
                {
                    byte[] cb = Encoding.ASCII.GetBytes(posComment);
                    int clen = Math.Min(250, cb.Length);
                    recBody.Add(0x00);
                    recBody.Add((byte)clen);
                    for (int k = 0; k < clen; k++) recBody.Add(cb[k]);
                }

                Lzss.WriteUInt16BE(all, recBody.Count);
                all.AddRange(recBody);
            }
            return all.ToArray();
        }

        private static byte[] EncodeSection4(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return new byte[0];
            byte[] nameBuf = Encoding.ASCII.GetBytes(fileName);
            int padNulls = (nameBuf.Length % 2 == 1) ? 1 : 2;
            int entryLen = 4 + nameBuf.Length + padNulls;
            byte[] res = new byte[5 + entryLen];
            res[4] = (byte)entryLen;
            Encoding.ASCII.GetBytes("LANG").CopyTo(res, 5);
            nameBuf.CopyTo(res, 9);
            return res;
        }

        private static string GetAttr(string attrText, string key, string defVal)
        {
            Match m = Regex.Match(attrText, @"^\s*" + key + @"\s*=\s*([^;]*);", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : defVal;
        }

        private static ushort GetTcd(string attrText, string key, ushort defVal)
        {
            Match m = Regex.Match(attrText, key + @"\s*=\s*(\d+)", RegexOptions.IgnoreCase);
            return m.Success ? ushort.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : defVal;
        }

        public static bool IsProgramLs(string lsText)
        {
            if (string.IsNullOrEmpty(lsText)) return false;
            string clean = lsText.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            return clean.StartsWith("/PROG", StringComparison.OrdinalIgnoreCase);
        }

        public static byte[] CompileRaw(string lsText, LsCompileOptions options, out List<string> warnings)
        {
            if (options == null) options = new LsCompileOptions();
            warnings = new List<string>();

            // Strip UTF-8 BOM if present
            string text = lsText.TrimStart('\uFEFF');
            string[] lines = text.Replace("\r\n", "\n").Split('\n');

            int progIdx = Array.FindIndex(lines, l => l.Trim().StartsWith("/PROG", StringComparison.OrdinalIgnoreCase));
            string progName = "UNTITLED";
            string subTypeName = "";
            if (progIdx != -1)
            {
                string progRest = Regex.Replace(lines[progIdx], @"^\s*/PROG\s+", "", RegexOptions.IgnoreCase).Trim();
                string[] progTokens = Regex.Split(progRest, @"\s+");
                if (progTokens.Length > 0 && progTokens[0].Length > 0) progName = progTokens[0];
                if (progTokens.Length > 1) subTypeName = progTokens[1];
            }
            else
            {
                warnings.Add("/PROG 헤더가 없어 기본 이름 'UNTITLED'를 사용합니다.");
            }

            int attrIdx = Array.FindIndex(lines, l => l.Trim().Equals("/ATTR", StringComparison.OrdinalIgnoreCase));
            int applIdx = Array.FindIndex(lines, l => l.Trim().Equals("/APPL", StringComparison.OrdinalIgnoreCase));
            int mnIdx = Array.FindIndex(lines, l => l.Trim().Equals("/MN", StringComparison.OrdinalIgnoreCase));
            int posIdx = Array.FindIndex(lines, l => l.Trim().Equals("/POS", StringComparison.OrdinalIgnoreCase));
            int endIdx = Array.FindIndex(lines, l => l.Trim().Equals("/END", StringComparison.OrdinalIgnoreCase));

            int attrEnd = (applIdx != -1) ? applIdx : (mnIdx != -1 ? mnIdx : lines.Length);
            string attrText = (attrIdx != -1 && attrEnd > attrIdx)
                ? string.Join("\n", lines, attrIdx + 1, attrEnd - attrIdx - 1)
                : "";

            string owner = GetAttr(attrText, "OWNER", "MNEDITOR");
            string comment = GetAttr(attrText, "COMMENT", "\"\"").Trim('"');
            uint progSize; uint.TryParse(GetAttr(attrText, "PROG_SIZE", "0"), out progSize);
            string create = GetAttr(attrText, "CREATE", "");
            string modified = GetAttr(attrText, "MODIFIED", "");
            string fileName = options.FileNameOverride != null ? options.FileNameOverride : GetAttr(attrText, "FILE_NAME", "");
            ushort version; ushort.TryParse(GetAttr(attrText, "VERSION", "0"), out version);
            uint memSize; uint.TryParse(GetAttr(attrText, "MEMORY_SIZE", "0"), out memSize);
            string protect = GetAttr(attrText, "PROTECT", "READ_WRITE");
            ushort stackSize = GetTcd(attrText, "STACK_SIZE", 0);
            ushort taskPriority = GetTcd(attrText, "TASK_PRIORITY", 50);
            ushort timeSlice = GetTcd(attrText, "TIME_SLICE", 0);
            ushort busyLampOff = GetTcd(attrText, "BUSY_LAMP_OFF", 0);
            ushort abortRequest = GetTcd(attrText, "ABORT_REQUEST", 0);
            ushort pauseRequest = GetTcd(attrText, "PAUSE_REQUEST", 0);
            string defaultGroup = GetAttr(attrText, "DEFAULT_GROUP", "1,*,*,*,*");

            // Parse /MN lines (supports numbered lines, multi-line wrapped lines, AND unnumbered lines!)
            int mnStart = (mnIdx != -1) ? mnIdx + 1 : (progIdx != -1 ? progIdx + 1 : 0);
            int mnEnd = (posIdx != -1) ? posIdx : ((endIdx != -1) ? endIdx : lines.Length);
            List<string> mnLines = new List<string>();
            bool lastWasNumbered = false;
            if (mnIdx != -1 || attrIdx == -1)
            {
                for (int i = mnStart; i < mnEnd; i++)
                {
                    string ln = lines[i];
                    string trimmed = ln.Trim();
                    if (trimmed.StartsWith("/")) continue;
                    Match lm = Regex.Match(ln, @"^\s*\d+:(.*)$");
                    if (lm.Success)
                    {
                        mnLines.Add(lm.Groups[1].Value);
                        lastWasNumbered = true;
                    }
                    else if (mnLines.Count > 0 && trimmed.Length > 0 &&
                             (trimmed.StartsWith(":") || (lastWasNumbered && !mnLines[mnLines.Count - 1].TrimEnd().EndsWith(";"))))
                    {
                        // Continuation of previous wrapped line (e.g., C P[1] \n : P[2] ... or wrapped numbered line)
                        mnLines[mnLines.Count - 1] += " " + trimmed;
                    }
                    else if (trimmed.Length > 0)
                    {
                        // Unnumbered instruction line
                        mnLines.Add(ln);
                        lastWasNumbered = false;
                    }
                }
            }

            List<byte> s2 = new List<byte>();
            for (int i = 0; i < mnLines.Count; i++)
            {
                byte[] ib = EncodeInstructionSafe(mnLines[i], i + 1, options.StrictMode, warnings);
                Lzss.WriteUInt16BE(s2, ib.Length);
                s2.AddRange(ib);
            }

            int posEnd = (endIdx != -1) ? endIdx : lines.Length;
            string posText = (posIdx != -1 && posEnd > posIdx)
                ? string.Join("\n", lines, posIdx + 1, posEnd - posIdx - 1)
                : "";
            byte[] s3 = EncodePositions(posText, warnings);
            byte[] s4 = EncodeSection4(fileName);

            bool useLongName = options.LongName.HasValue ? options.LongName.Value : (progName.Length > 8);
            byte hdrType = useLongName ? (byte)0x03 : (byte)0x01;
            byte subType;
            if (!Constants.NameToSubType.TryGetValue(subTypeName, out subType)) subType = 0x00;
            int nameFieldLen = useLongName ? 38 : 14;

            byte[] header = new byte[4 + nameFieldLen];
            header[2] = hdrType;
            header[3] = subType;
            byte[] progNameBytes = Encoding.ASCII.GetBytes(progName);
            Buffer.BlockCopy(progNameBytes, 0, header, 4, Math.Min(progNameBytes.Length, nameFieldLen - 2));

            byte[] s1 = new byte[76];
            byte[] ownerBytes = Encoding.ASCII.GetBytes(owner);
            Buffer.BlockCopy(ownerBytes, 0, s1, 0, Math.Min(ownerBytes.Length, 8));
            byte[] commentBytes = Encoding.ASCII.GetBytes(comment);
            Buffer.BlockCopy(commentBytes, 0, s1, 10, Math.Min(commentBytes.Length, 16));

            uint estProgSize = progSize != 0 ? progSize : (uint)(132 + s2.Count + s3.Length + s4.Length + mnLines.Count * 4);
            uint estMemSize = memSize != 0 ? memSize : (estProgSize + 360u);
            Lzss.WriteUInt32BE(s1, 0x1C, estProgSize);
            Lzss.WriteUInt32BE(s1, 0x20, Constants.EncodeFanucTimestamp(create));
            Lzss.WriteUInt32BE(s1, 0x24, Constants.EncodeFanucTimestamp(modified));
            Lzss.WriteUInt16BE(s1, 0x2C, version);
            Lzss.WriteUInt16BE(s1, 0x2E, (ushort)mnLines.Count);
            Lzss.WriteUInt32BE(s1, 0x30, estMemSize);

            ushort protVal;
            if (!Constants.NameToProtect.TryGetValue(protect, out protVal)) protVal = 0x0001;
            Lzss.WriteUInt16BE(s1, 0x34, protVal);
            Lzss.WriteUInt16BE(s1, 0x36, stackSize);
            Lzss.WriteUInt16BE(s1, 0x38, taskPriority);
            Lzss.WriteUInt16BE(s1, 0x3A, timeSlice);
            Lzss.WriteUInt16BE(s1, 0x3C, busyLampOff);
            Lzss.WriteUInt16BE(s1, 0x3E, abortRequest);
            Lzss.WriteUInt16BE(s1, 0x40, pauseRequest);
            Lzss.WriteUInt16BE(s1, 0x42, Constants.EncodeDefaultGroup(defaultGroup));
            Lzss.WriteUInt32BE(s1, 0x44, 0x00000000u);
            Lzss.WriteUInt32BE(s1, 0x48, 0x01000000u);

            List<byte> raw = new List<byte>(header.Length + 100 + s2.Count + s3.Length + s4.Length);
            raw.AddRange(header);
            raw.AddRange(new byte[] { 0xFF, 0xFF, 0x01, 0x00, 0x4C });
            raw.AddRange(s1);
            raw.AddRange(new byte[] { 0xFF, 0xFF, 0x02 });
            raw.AddRange(s2);
            raw.AddRange(new byte[] { 0xFF, 0xFF, 0x03 });
            raw.AddRange(s3);
            raw.AddRange(new byte[] { 0xFF, 0xFF, 0x04 });
            raw.AddRange(s4);
            raw.AddRange(new byte[] { 0xFF, 0xFF });
            return raw.ToArray();
        }

        public static byte[] CompileRaw(string lsText, LsCompileOptions options)
        {
            List<string> ignored;
            return CompileRaw(lsText, options, out ignored);
        }

        public static byte[] Convert(string lsText, LsCompileOptions options, out List<string> warnings)
        {
            byte[] raw = CompileRaw(lsText, options, out warnings);
            if (options != null && options.Uncompressed) return raw;
            return Lzss.Compress(raw);
        }

        public static byte[] Convert(string lsText, LsCompileOptions options)
        {
            List<string> ignored;
            return Convert(lsText, options, out ignored);
        }
    }
}
