using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FanucConverter.Core
{
    public class TpAttr
    {
        public string Owner;
        public string Comment;
        public uint ProgSize;
        public uint CreateRaw;
        public uint ModifiedRaw;
        public string Create;
        public string Modified;
        public ushort Version;
        public ushort LineCount;
        public uint MemorySize;
        public string Protect;
        public ushort StackSize;
        public ushort TaskPriority;
        public ushort TimeSlice;
        public ushort BusyLampOff;
        public ushort AbortRequest;
        public ushort PauseRequest;
        public ushort DefaultGroupMask;
        public string DefaultGroup;
        public uint ControlCode1;
        public uint ControlCode2;
    }

    public class ParsedTp
    {
        public byte[] Raw;
        public int CompressedLength;
        public byte HdrType;
        public byte SubType;
        public string SubTypeName;
        public string ProgName;
        public TpAttr Attr;
        public List<byte[]> Instructions;
        public byte[] Section3Pos;
        public byte[] Section4Appl;
        public string FileName;
        public bool HasAppl;
        public int PositionCount;
        public List<string> Warnings;
    }

    public static class TpToLs
    {
        private static string ReadCString(byte[] buf, int pos, out int nextPos)
        {
            int end = pos;
            while (end < buf.Length && buf[end] != 0) end++;
            string str = Encoding.ASCII.GetString(buf, pos, end - pos);
            nextPos = (end < buf.Length) ? end + 1 : end;
            return str;
        }

        private static string ReadFixedAscii(byte[] buf, int offset, int maxLen)
        {
            if (offset >= buf.Length) return "";
            int len = 0;
            while (len < maxLen && offset + len < buf.Length && buf[offset + len] != 0) len++;
            return len == 0 ? "" : Encoding.ASCII.GetString(buf, offset, len);
        }

        private static int IndexOfPattern(byte[] buf, byte[] pat, int start)
        {
            int limit = buf.Length - pat.Length;
            for (int i = start; i <= limit; i++)
            {
                bool ok = true;
                for (int j = 0; j < pat.Length; j++)
                {
                    if (buf[i + j] != pat[j]) { ok = false; break; }
                }
                if (ok) return i;
            }
            return -1;
        }

        private static byte[] Slice(byte[] src, int offset, int length)
        {
            if (length <= 0 || offset >= src.Length) return new byte[0];
            int safeLen = Math.Min(length, src.Length - offset);
            byte[] dst = new byte[safeLen];
            Buffer.BlockCopy(src, offset, dst, 0, safeLen);
            return dst;
        }

        private static string BytesToHex(byte[] buf)
        {
            StringBuilder sb = new StringBuilder(buf.Length * 2);
            for (int i = 0; i < buf.Length; i++) sb.Append(buf[i].ToString("x2"));
            return sb.ToString();
        }

        private static string FormatComment(CommentTable comments, string regType, int idx)
        {
            if (comments == null || string.IsNullOrEmpty(regType)) return "";
            string c = comments.Get(regType, idx);
            return string.IsNullOrEmpty(c) ? "" : (":" + c);
        }

        private static string FormatIndex(ushort u16, CommentTable comments, string regType)
        {
            if ((u16 & 0x8000) != 0)
            {
                return string.Format("R[{0}]", u16 & 0x7FFF);
            }
            return u16.ToString(CultureInfo.InvariantCulture) + FormatComment(comments, regType, u16);
        }

        private static string FormatNumber(double n, bool isInt)
        {
            string s = isInt
                ? ((int)n).ToString(CultureInfo.InvariantCulture)
                : Math.Round(n, 3).ToString("0.###", CultureInfo.InvariantCulture);
            if (n < 0) return "(" + s + ")";
            return s;
        }

        private static string DecodeExpr(byte[] buf, int pos, CommentTable comments,
            Func<byte[], int, bool> stopCheck, out int nextPos, out bool hasParen)
        {
            StringBuilder sb = new StringBuilder();
            hasParen = false;
            int p = pos;

            while (p < buf.Length)
            {
                if (stopCheck != null && stopCheck(buf, p)) break;
                byte op = buf[p++];

                if (op == 0x01)
                {
                    if (p >= buf.Length) throw new InvalidOperationException("Truncated constant");
                    byte sub = buf[p++];
                    if (sub == 0x01)
                    {
                        sbyte val = unchecked((sbyte)buf[p++]);
                        sb.Append(FormatNumber(val, true));
                    }
                    else if (sub == 0x02)
                    {
                        int val = Lzss.ReadInt32BE(buf, p); p += 4;
                        sb.Append(FormatNumber(val, true));
                    }
                    else if (sub == 0x03)
                    {
                        short val = unchecked((short)Lzss.ReadUInt16BE(buf, p)); p += 2;
                        sb.Append(FormatNumber(val, true));
                    }
                    else if (sub == 0x04)
                    {
                        float val = Lzss.ReadFloatBE(buf, p); p += 4;
                        sb.Append(FormatNumber(val, false));
                    }
                    else
                    {
                        throw new InvalidOperationException("Unknown constant subtype 0x" + sub.ToString("X2"));
                    }
                }
                else if (Constants.OpToReg.ContainsKey(op))
                {
                    string reg = Constants.OpToReg[op];
                    if (p + 2 >= buf.Length || buf[p] != 0x02)
                        throw new InvalidOperationException("Expected 0x02 after " + reg);
                    p++;
                    ushort idx1 = Lzss.ReadUInt16BE(buf, p); p += 2;

                    if (reg == "PR" && p + 2 < buf.Length && buf[p] == 0x02)
                    {
                        p++;
                        ushort idx2 = Lzss.ReadUInt16BE(buf, p); p += 2;
                        string idx1Str = ((idx1 & 0x8000) != 0) ? ("R[" + (idx1 & 0x7FFF) + "]") : idx1.ToString(CultureInfo.InvariantCulture);
                        string idx2Str = ((idx2 & 0x8000) != 0) ? ("R[" + (idx2 & 0x7FFF) + "]") : idx2.ToString(CultureInfo.InvariantCulture);
                        string cmt = ((idx1 & 0x8000) != 0) ? "" : FormatComment(comments, "PR", idx1);
                        sb.AppendFormat("PR[{0},{1}{2}]", idx1Str, idx2Str, cmt);
                    }
                    else
                    {
                        sb.AppendFormat("{0}[{1}]", reg, FormatIndex(idx1, comments, reg));
                    }
                }
                else if (op == 0x1A)
                {
                    int np;
                    string s = ReadCString(buf, p, out np);
                    p = np;
                    sb.Append(s);
                }
                else if (op == 0x1B)
                {
                    // String literal inside expression
                    int np;
                    string s = ReadCString(buf, p, out np);
                    p = np;
                    sb.Append('\'').Append(s).Append('\'');
                }
                else if (op == 0x32)
                {
                    byte sub = buf[p++];
                    string kw;
                    if (!Constants.Kw32ToName.TryGetValue(sub, out kw))
                        throw new InvalidOperationException("Unknown 0x32 keyword 0x" + sub.ToString("X2"));
                    sb.Append(kw);
                    // PULSE optional duration: 0x32 0x02 0x02 <centisecs:u16>
                    if (sub == 0x02 && p + 2 < buf.Length && buf[p] == 0x02)
                    {
                        ushort cs = Lzss.ReadUInt16BE(buf, p + 1);
                        p += 3;
                        sb.AppendFormat(",{0}sec", (cs / 100.0).ToString("0.0#", CultureInfo.InvariantCulture));
                    }
                }
                else if (op == 0x73)
                {
                    hasParen = true;
                    sb.Append('(');
                }
                else if (op == 0x74)
                {
                    sb.Append(')');
                }
                else if (op == 0x76)
                {
                    sb.Append('!');
                }
                else if (Constants.OpToBinOp.ContainsKey(op))
                {
                    sb.Append(Constants.OpToBinOp[op]);
                }
                else
                {
                    throw new InvalidOperationException("Unexpected expression token 0x" + op.ToString("X2"));
                }
            }

            nextPos = p;
            return sb.ToString();
        }

        private static string FormatMotionTarget(byte ptype, ushort pidx, CommentTable comments)
        {
            if (ptype == 0x00) return "P[" + FormatIndex(pidx, null, null) + "]";
            if (ptype == 0x01) return "PR[" + FormatIndex(pidx, comments, "PR") + "]";
            if (ptype == 0x02) return "P[R[" + pidx + "]]";
            if (ptype == 0x03) return "PR[R[" + pidx + "]]";
            return "P[" + pidx + "]";
        }

        private static string DecodeMotion(byte[] buf, CommentTable comments)
        {
            if (buf.Length < 10)
                throw new InvalidOperationException("Truncated motion instruction");

            string mtype;
            if (!Constants.MTypeToName.TryGetValue(buf[1], out mtype)) mtype = "J";
            byte ptype = buf[2];
            ushort pidx = Lzss.ReadUInt16BE(buf, 3);
            int p = 5;

            string posStr = FormatMotionTarget(ptype, pidx, comments);

            // Circular motion ('C') has an optional second target point (via/destination):
            // Layout when Circular (mtype == "C" && buf.Length >= 13 && second target marker 0x00..0x03):
            // Note: standard single-point motion has speed at offset 5. For 2-point C motion we encode
            // [0xFE, 0x03, ptype1, pidx1:u16, 0x03, ptype2, pidx2:u16, speed:u16, unit, termType, termVal, opts...]
            if (buf[1] == 0x03 && buf.Length >= 13 && buf[5] == 0xFE)
            {
                byte ptype2 = buf[6];
                ushort pidx2 = Lzss.ReadUInt16BE(buf, 7);
                posStr = posStr + "\r\n    :  " + FormatMotionTarget(ptype2, pidx2, comments);
                p = 9;
            }

            ushort speedVal = Lzss.ReadUInt16BE(buf, p); p += 2;
            byte speedUnitByte = buf[p++];
            byte termType = buf[p++];
            byte termVal = buf[p++];

            bool speedIndirect = (speedUnitByte & 0x40) != 0;
            byte unitCode = (byte)(speedUnitByte & 0x3F);
            string speedUnit;
            if (!Constants.SpeedUnitToName.TryGetValue(unitCode, out speedUnit)) speedUnit = "%";

            string speedStr;
            if (unitCode == 0x07) speedStr = "max_speed";
            else if (speedIndirect)
                speedStr = string.Format("R[{0}{1}]{2}", speedVal, FormatComment(comments, "R", speedVal), speedUnit);
            else
                speedStr = string.Format("{0}{1}", speedVal, speedUnit);

            string termStr;
            if (termType == 0x00) termStr = "FINE";
            else if (termType == 0x80) termStr = "CNT" + termVal;
            else if (termType == 0xC0) termStr = "CNT R[" + termVal + "]";
            else if (termType == 0x40) termStr = "CD" + termVal;
            else if (termType == 0x20) termStr = "CR" + termVal;
            else termStr = "CNT" + termVal;

            StringBuilder optSb = new StringBuilder();
            while (p < buf.Length)
            {
                byte opt = buf[p++];
                if (opt == 0xCD)
                {
                    if (p + 3 < buf.Length && buf[p] == 0x04 && buf[p + 1] == 0x02)
                    {
                        ushort prIdx = Lzss.ReadUInt16BE(buf, p + 2);
                        p += 4;
                        optSb.Append(" Offset,PR[").Append(FormatIndex(prIdx, comments, "PR")).Append(']');
                    }
                    else optSb.Append(" Offset");
                }
                else if (opt == 0xDB)
                {
                    if (p + 3 < buf.Length && buf[p] == 0x04 && buf[p + 1] == 0x02)
                    {
                        ushort prIdx = Lzss.ReadUInt16BE(buf, p + 2);
                        p += 4;
                        optSb.Append(" Tool_Offset,PR[").Append(FormatIndex(prIdx, comments, "PR")).Append(']');
                    }
                    else optSb.Append(" Tool_Offset");
                }
                else if (opt == 0xDC)
                {
                    if (p + 3 < buf.Length && buf[p] == 0x09 && buf[p + 1] == 0x02)
                    {
                        ushort vrIdx = Lzss.ReadUInt16BE(buf, p + 2);
                        p += 4;
                        optSb.Append(" VOFFSET,VR[").Append(FormatIndex(vrIdx, comments, "VR")).Append(']');
                    }
                    else optSb.Append(" VOFFSET");
                }
                else if (opt == 0xDD)
                {
                    if (p + 3 < buf.Length && buf[p] == 0x04 && buf[p + 1] == 0x02)
                    {
                        ushort prIdx = Lzss.ReadUInt16BE(buf, p + 2);
                        p += 4;
                        optSb.Append(" Touch_Offset,PR[").Append(FormatIndex(prIdx, comments, "PR")).Append(']');
                    }
                    else optSb.Append(" Touch_Offset");
                }
                else if (opt == 0xC9)
                {
                    ushort acc = Lzss.ReadUInt16BE(buf, p); p += 2;
                    if ((acc & 0x8000) != 0) optSb.Append(" ACC R[").Append(acc & 0x7FFF).Append(']');
                    else optSb.Append(" ACC").Append(acc);
                }
                else if (opt == 0xCA) optSb.Append(" PTH");
                else if (opt == 0xCB) optSb.Append(" INC");
                else if (opt == 0xCC) optSb.Append(" WJNT");
                else if (opt == 0xCF) optSb.Append(" RTCP");
                else if (opt == 0xD0) optSb.Append(" BREAK");
                else if (opt == 0xD1) optSb.Append(" LINEAR_DISTANCE");
                else if (opt == 0xD2) optSb.Append(" COOR");
                else if (opt == 0xD3) optSb.Append(" MROT");
                else if (opt == 0xCE)
                {
                    if (p + 2 < buf.Length && buf[p] == 0x02)
                    {
                        ushort lbl = Lzss.ReadUInt16BE(buf, p + 1);
                        p += 3;
                        optSb.Append(" Skip,LBL[").Append(FormatIndex(lbl, null, null)).Append(']');
                    }
                    else optSb.Append(" Skip");
                }
                else
                {
                    throw new InvalidOperationException("Unknown motion option 0x" + opt.ToString("X2"));
                }
            }

            return string.Format("{0} {1} {2} {3}{4}    ;", mtype, posStr, speedStr, termStr, optSb.ToString());
        }

        private static string DecodeCall(byte[] buf, int pos, CommentTable comments, bool addTrailingSpaces, out int nextPos)
        {
            int p = pos + 1;
            string target;
            if (buf[p] == 0x82)
            {
                p++;
                int np;
                target = ReadCString(buf, p, out np);
                p = np;
            }
            else if (buf[p] == 0x08 && buf[p + 1] == 0x02)
            {
                ushort srIdx = Lzss.ReadUInt16BE(buf, p + 2);
                p += 4;
                target = "SR[" + FormatIndex(srIdx, comments, "SR") + "]";
            }
            else
            {
                throw new InvalidOperationException("Unknown CALL target opcode 0x" + buf[p].ToString("X2"));
            }

            string argsStr = "";
            if (p < buf.Length && buf[p] == 0x3D)
            {
                p++;
                int argc = buf[p++];
                List<string> args = new List<string>(argc);
                for (int i = 0; i < argc; i++)
                {
                    byte aop = buf[p];
                    if (aop == 0x3E && buf[p + 1] == 0x02)
                    {
                        ushort idx = Lzss.ReadUInt16BE(buf, p + 2);
                        p += 4;
                        args.Add("AR[" + idx + "]");
                    }
                    else if (aop == 0x01)
                    {
                        byte sub = buf[p + 1];
                        if (sub == 0x01) { args.Add(unchecked((sbyte)buf[p + 2]).ToString(CultureInfo.InvariantCulture)); p += 3; }
                        else if (sub == 0x02) { args.Add(Lzss.ReadInt32BE(buf, p + 2).ToString(CultureInfo.InvariantCulture)); p += 6; }
                        else if (sub == 0x03) { args.Add(unchecked((short)Lzss.ReadUInt16BE(buf, p + 2)).ToString(CultureInfo.InvariantCulture)); p += 4; }
                        else if (sub == 0x04) { args.Add(Math.Round(Lzss.ReadFloatBE(buf, p + 2), 3).ToString("0.###", CultureInfo.InvariantCulture)); p += 6; }
                        else throw new InvalidOperationException("Unknown CALL arg const subtype 0x" + sub.ToString("X2"));
                    }
                    else if (Constants.OpToReg.ContainsKey(aop) && buf[p + 1] == 0x02)
                    {
                        string reg = Constants.OpToReg[aop];
                        ushort idx = Lzss.ReadUInt16BE(buf, p + 2);
                        p += 4;
                        args.Add(reg + "[" + FormatIndex(idx, comments, reg) + "]");
                    }
                    else if (aop == 0x1E || aop == 0x1B)
                    {
                        p++;
                        int np;
                        string s = ReadCString(buf, p, out np);
                        p = np;
                        args.Add("'" + s + "'");
                    }
                    else
                    {
                        throw new InvalidOperationException("Unknown CALL arg opcode 0x" + aop.ToString("X2"));
                    }
                }
                if (p < buf.Length && buf[p] == 0x40) p++;
                argsStr = "(" + string.Join(",", args.ToArray()) + ")";
            }

            string pad = (addTrailingSpaces && argsStr.Length == 0) ? "    " : " ";
            nextPos = p;
            return "CALL " + target + argsStr + pad;
        }

        private static string DecodeAction(byte[] buf, int pos, CommentTable comments, out int nextPos)
        {
            byte op = buf[pos];
            if (op == 0x7E)
            {
                if (pos + 4 >= buf.Length || buf[pos + 1] != 0x7F || buf[pos + 2] != 0x02)
                    throw new InvalidOperationException("Unexpected JMP LBL encoding");
                ushort idx = Lzss.ReadUInt16BE(buf, pos + 3);
                string idxStr = ((idx & 0x8000) != 0) ? ("R[" + (idx & 0x7FFF) + "]") : idx.ToString(CultureInfo.InvariantCulture);
                nextPos = pos + 5;
                return "JMP LBL[" + idxStr + "]";
            }
            if (op == 0x81) return DecodeCall(buf, pos, comments, false, out nextPos).TrimEnd();
            if (op == 0x83) { nextPos = pos + 1; return "PAUSE"; }
            if (op == 0x84) { nextPos = pos + 1; return "ABORT"; }
            if (op == 0x85) { nextPos = pos + 1; return "END"; }
            if (Constants.OpToReg.ContainsKey(op) || op == 0x1A)
            {
                bool hp;
                return DecodeExpr(buf, pos, comments, null, out nextPos, out hp);
            }
            throw new InvalidOperationException("Unknown action opcode 0x" + op.ToString("X2"));
        }

        public static string DecodeInstructionSafe(byte[] buf, CommentTable comments, int lineNum, List<string> warnings)
        {
            try
            {
                return DecodeInstruction(buf, comments);
            }
            catch (Exception ex)
            {
                if (warnings != null)
                {
                    warnings.Add(string.Format("Line {0}: 미지원 바이트코드(0x{1}) -> !RAW_TP_HEX 로 무손실 보존 ({2})",
                        lineNum, buf.Length > 0 ? buf[0].ToString("X2") : "EMPTY", ex.Message));
                }
                return "  !RAW_TP_HEX:" + BytesToHex(buf) + " ;";
            }
        }

        public static string DecodeInstruction(byte[] buf, CommentTable comments)
        {
            if (buf.Length == 0 || (buf.Length == 1 && buf[0] == 0xFF))
                return "   ;";

            byte op = buf[0];

            if (op == 0xFE) return DecodeMotion(buf, comments);

            if (op == 0x48)
            {
                string inner = DecodeInstruction(Slice(buf, 1, buf.Length - 1), comments);
                if (inner.StartsWith("  ")) inner = inner.Substring(2);
                return "  //" + inner;
            }

            if (op == 0x1E)
            {
                int np;
                string s = ReadCString(buf, 1, out np);
                return "  !" + s + " ;";
            }

            if (op == 0x83) return "  PAUSE ;";
            if (op == 0x84) return "  ABORT ;";
            if (op == 0x85) return "  END ;";

            if (op == 0x86 && buf.Length > 2 && buf[1] == 0x82)
            {
                int np;
                string prog = ReadCString(buf, 2, out np);
                return "  RUN " + prog + " ;";
            }

            if (op == 0x88 && buf.Length >= 4 && buf[1] == 0x02)
            {
                ushort idx = Lzss.ReadUInt16BE(buf, 2);
                return "  UALM[" + FormatIndex(idx, null, null) + "] ;";
            }

            if (op == 0x89)
            {
                int np;
                string msg = ReadCString(buf, 1, out np);
                return "  MESSAGE[" + msg + "] ;";
            }

            if (op == 0x8A)
            {
                int np; bool hp;
                string expr = DecodeExpr(buf, 1, comments, null, out np, out hp);
                if (buf[1] == 0x01) return "  OVERRIDE=" + expr + "% ;";
                return "  OVERRIDE=" + expr + " ;";
            }

            if (op == 0x8C) return "  LOCK PREG ;";
            if (op == 0x8D) return "  UNLOCK PREG ;";

            if (op == 0x80)
            {
                if (buf.Length < 4 || buf[1] != 0x02) throw new InvalidOperationException("Unexpected LBL format");
                ushort idx = Lzss.ReadUInt16BE(buf, 2);
                int np;
                string cmt = (buf.Length > 4) ? ReadCString(buf, 4, out np) : "";
                return cmt.Length > 0 ? string.Format("  LBL[{0}:{1}] ;", idx, cmt) : string.Format("  LBL[{0}] ;", idx);
            }

            if (op == 0x7E)
            {
                int np;
                return "  " + DecodeAction(buf, 0, comments, out np) + " ;";
            }

            if (op == 0x81)
            {
                int np;
                return "  " + DecodeCall(buf, 0, comments, true, out np) + ";";
            }

            if (op == 0x20 || op == 0x22)
            {
                string name = (op == 0x20) ? "UFRAME_NUM" : "UTOOL_NUM";
                if (buf.Length > 2 && buf[1] == 0x64)
                {
                    int np; bool hp;
                    string expr = DecodeExpr(buf, 2, comments, null, out np, out hp);
                    return "  " + name + "=" + expr + " ;";
                }
                if (buf.Length >= 5 && buf[1] == 0x02)
                {
                    // UFRAME[n]=PR[m] or UTOOL[n]=PR[m]
                    string baseName = (op == 0x20) ? "UFRAME" : "UTOOL";
                    ushort idx = Lzss.ReadUInt16BE(buf, 2);
                    int np; bool hp;
                    string rhs = DecodeExpr(buf, 5, comments, null, out np, out hp);
                    return string.Format("  {0}[{1}]={2} ;", baseName, FormatIndex(idx, null, null), rhs);
                }
                throw new InvalidOperationException("Unexpected UFRAME/UTOOL encoding");
            }

            if (op == 0x95)
            {
                byte group = buf[1];
                ushort idx = Lzss.ReadUInt16BE(buf, 4);
                string cmt = ((idx & 0x8000) == 0) ? FormatComment(comments, "PAYLOAD", idx) : "";
                string idxStr = FormatIndex(idx, null, null);
                if (group != 1)
                    return string.Format("  PAYLOAD[GP{0}:{1}{2}] ;", group, idxStr, cmt);
                return string.Format("  PAYLOAD[{0}{1}] ;", idxStr, cmt);
            }

            if (op == 0x7B)
            {
                ushort rawVal = Lzss.ReadUInt16BE(buf, 2);
                if ((rawVal & 0x8000) != 0)
                {
                    int rIdx = rawVal & 0x7FFF;
                    return string.Format("  WAIT R[{0}{1}](sec) ;", rIdx, FormatComment(comments, "R", rIdx));
                }
                double secs = rawVal / 100.0;
                string formatted = secs.ToString("0.00", CultureInfo.InvariantCulture);
                if (secs < 1.0 && formatted.StartsWith("0")) formatted = formatted.Substring(1);
                return "  WAIT " + formatted.PadLeft(6, ' ') + "(sec) ;";
            }

            if (op == 0x7C)
            {
                int np; bool hp;
                string expr = DecodeExpr(buf, 1, comments, (b, p) => b[p] == 0x7D, out np, out hp);
                if (np < buf.Length && buf[np] == 0x7D && np + 4 < buf.Length && buf[np + 1] == 0x7F && buf[np + 2] == 0x02)
                {
                    ushort lbl = Lzss.ReadUInt16BE(buf, np + 3);
                    return string.Format("  WAIT {0} TIMEOUT,LBL[{1}] ;", expr, FormatIndex(lbl, null, null));
                }
                return "  WAIT " + expr + "    ;";
            }

            if (op == 0x49)
            {
                byte sub = buf[1];
                if (sub == 0x04)
                {
                    int np; bool hp;
                    string expr = DecodeExpr(buf, 2, comments, (b, p) => p + 1 < b.Length && b[p] == 0x49 && b[p + 1] == 0x05, out np, out hp);
                    return "  IF " + expr + " THEN ;";
                }
                if (sub == 0x06) return "  ELSE ;";
                if (sub == 0x07) return "  ENDIF ;";
                if (sub == 0x08)
                {
                    // FOR R[n]=a TO/DOWNTO b
                    int np; bool hp;
                    string initExpr = DecodeExpr(buf, 2, comments, (b, p) => p + 1 < b.Length && b[p] == 0x49 && (b[p + 1] == 0x09 || b[p + 1] == 0x0A), out np, out hp);
                    string dirKw = (np + 1 < buf.Length && buf[np + 1] == 0x0A) ? "DOWNTO" : "TO";
                    int np2; bool hp2;
                    string limitExpr = DecodeExpr(buf, np + 2, comments, null, out np2, out hp2);
                    return string.Format("  FOR {0} {1} {2} ;", initExpr, dirKw, limitExpr);
                }
                if (sub == 0x0B) return "  ENDFOR ;";
                throw new InvalidOperationException("Unknown 0x49 subcode 0x" + sub.ToString("X2"));
            }

            if (op == 0x79)
            {
                // SELECT R[n]=val,act  |  =val,act  |  ELSE,act
                if (buf.Length > 2 && buf[1] == 0x49 && buf[2] == 0x06)
                {
                    int np;
                    string act = DecodeAction(buf, 3, comments, out np);
                    return "         ELSE," + act + " ;";
                }
                int np1; bool hp1;
                string lhs = DecodeExpr(buf, 1, comments, (b, p) => b[p] == 0x7E || b[p] == 0x81 || b[p] == 0x83 || b[p] == 0x84 || b[p] == 0x85, out np1, out hp1);
                int np2;
                string act2 = DecodeAction(buf, np1, comments, out np2);
                if (buf[1] == 0x6B) return "         " + lhs + "," + act2 + " ;";
                return "  SELECT " + lhs + "," + act2 + " ;";
            }

            if (op == 0x78)
            {
                int np; bool hp;
                string cond = DecodeExpr(buf, 1, comments, (b, p) =>
                    b[p] == 0x7E || b[p] == 0x81 || b[p] == 0x83 || b[p] == 0x84 || b[p] == 0x85 || b[p] == 0x77, out np, out hp);
                if (np < buf.Length && buf[np] == 0x77) np++; // explicit comma separator before assignment action
                int np2;
                string act = DecodeAction(buf, np, comments, out np2);
                return "  IF " + cond + "," + act + " ;";
            }

            if (Constants.OpToReg.ContainsKey(op) || op == 0x1A)
            {
                int np; bool hasParen;
                string expr = DecodeExpr(buf, 0, comments, null, out np, out hasParen);
                string pad = ((op == 0x03 || op == 0x04 || op == 0x08) && !hasParen) ? "    " : " ";
                return "  " + expr + pad + ";";
            }

            throw new InvalidOperationException("Unknown instruction opcode 0x" + op.ToString("X2"));
        }

        private static string FormatFloat(double val, int width)
        {
            if (double.IsNaN(val) || double.IsInfinity(val))
                return "********".PadLeft(width, ' ');
            string s = val.ToString("0.000", CultureInfo.InvariantCulture);
            if (s == "-0.000") s = "-.000";
            else if (s.StartsWith("0.")) s = s.Substring(1);
            else if (s.StartsWith("-0.")) s = "-" + s.Substring(2);
            return s.PadLeft(width, ' ');
        }

        private static string DecodeConfig(byte[] rec, int offset)
        {
            sbyte t1 = unchecked((sbyte)rec[offset]);
            sbyte t2 = unchecked((sbyte)rec[offset + 1]);
            sbyte t3 = unchecked((sbyte)rec[offset + 2]);
            byte flags = rec[offset + 3];
            char c1 = ((flags & 0x80) != 0) ? 'F' : 'N';
            char c2 = ((flags & 0x20) != 0) ? 'U' : 'D';
            char c3 = ((flags & 0x10) != 0) ? 'T' : 'B';
            return string.Format("'{0} {1} {2}, {3}, {4}, {5}'", c1, c2, c3, t1, t2, t3);
        }

        public static List<string> DecodePositions(byte[] s3Buf, List<string> warnings)
        {
            List<string> blocks = new List<string>();
            int p = 0;
            while (p + 2 <= s3Buf.Length)
            {
                int recLen = Lzss.ReadUInt16BE(s3Buf, p);
                if (recLen == 0xFFFF || recLen == 0) break;
                p += 2;
                if (p + recLen > s3Buf.Length) break;
                byte[] rec = Slice(s3Buf, p, recLen);
                p += recLen;

                try
                {
                    ushort pIdx = Lzss.ReadUInt16BE(rec, 0);
                    StringBuilder sb = new StringBuilder();
                    string posComment = "";

                    int gpOff = 2;
                    List<string> groupBlocks = new List<string>();

                    while (gpOff + 6 <= rec.Length)
                    {
                        // Check if trailing position comment marker 0xFF/0x00 or ASCII string
                        byte gp = rec[gpOff];
                        if (gp == 0 || gp > 8)
                        {
                            // Optional trailing comment: 0x00 <len:u8> <ascii>
                            if (gp == 0 && gpOff + 2 <= rec.Length)
                            {
                                int clen = rec[gpOff + 1];
                                if (clen > 0 && gpOff + 2 + clen <= rec.Length)
                                {
                                    posComment = ReadFixedAscii(rec, gpOff + 2, clen);
                                }
                            }
                            break;
                        }

                        int gpLen = Lzss.ReadUInt16BE(rec, gpOff + 1);
                        int dataStart = gpOff + 3;
                        // gpLen includes the 1-byte gp field itself -> data bytes = gpLen - 1
                        int dataBytes = gpLen - 1;
                        if (dataBytes < 3 || dataStart + dataBytes > rec.Length) break;

                        byte typeByte = rec[dataStart];
                        byte ufut = rec[dataStart + 2];
                        int uf = (ufut >> 4) & 0x0F;
                        int ut = ufut & 0x0F;
                        string ufStr = (uf == 15) ? "F" : uf.ToString(CultureInfo.InvariantCulture);
                        string utStr = (ut == 15) ? "F" : ut.ToString(CultureInfo.InvariantCulture);

                        int kind = typeByte & 0x0F;
                        if (kind == 2 && dataBytes >= 31)
                        {
                            float x = Lzss.ReadFloatBE(rec, dataStart + 3);
                            float y = Lzss.ReadFloatBE(rec, dataStart + 7);
                            float z = Lzss.ReadFloatBE(rec, dataStart + 11);
                            float w = Lzss.ReadFloatBE(rec, dataStart + 15);
                            float pp = Lzss.ReadFloatBE(rec, dataStart + 19);
                            float r = Lzss.ReadFloatBE(rec, dataStart + 23);
                            string cfg = DecodeConfig(rec, dataStart + 27);

                            StringBuilder gsb = new StringBuilder();
                            gsb.AppendFormat("   GP{0}:\r\n", gp);
                            gsb.AppendFormat("\tUF : {0}, UT : {1},\t\tCONFIG : {2},\r\n", ufStr, utStr, cfg);
                            gsb.AppendFormat("\tX = {0}  mm,\tY = {1}  mm,\tZ = {2}  mm,\r\n",
                                FormatFloat(x, 9), FormatFloat(y, 9), FormatFloat(z, 9));
                            gsb.AppendFormat("\tW = {0} deg,\tP = {1} deg,\tR = {2} deg",
                                FormatFloat(w, 9), FormatFloat(pp, 9), FormatFloat(r, 9));

                            // Extended axes E1, E2, E3 if present
                            int extCount = (dataBytes - 31) / 4;
                            if (extCount > 0)
                            {
                                gsb.Append(",\r\n\t");
                                for (int e = 0; e < extCount; e++)
                                {
                                    float ev = Lzss.ReadFloatBE(rec, dataStart + 31 + e * 4);
                                    if (e > 0) gsb.Append(",\t");
                                    gsb.AppendFormat("E{0}= {1}  mm", e + 1, FormatFloat(ev, 9));
                                }
                            }
                            groupBlocks.Add(gsb.ToString());
                        }
                        else if (kind == 9 && dataBytes >= 27)
                        {
                            const double rad2deg = 180.0 / Math.PI;
                            int jCount = (dataBytes - 3) / 4;
                            double[] j = new double[jCount];
                            for (int k = 0; k < jCount; k++)
                                j[k] = Lzss.ReadFloatBE(rec, dataStart + 3 + k * 4) * rad2deg;

                            StringBuilder gsb = new StringBuilder();
                            gsb.AppendFormat("   GP{0}:\r\n", gp);
                            gsb.AppendFormat("\tUF : {0}, UT : {1},\t\r\n", ufStr, utStr);
                            gsb.AppendFormat("\tJ1= {0} deg,\tJ2= {1} deg,\tJ3= {2} deg,\r\n",
                                FormatFloat(j[0], 9), FormatFloat(j[1], 9), FormatFloat(j[2], 9));
                            gsb.AppendFormat("\tJ4= {0} deg,\tJ5= {1} deg,\tJ6= {2} deg",
                                FormatFloat(j[3], 9), FormatFloat(j[4], 9), FormatFloat(j[5], 9));

                            if (jCount > 6)
                            {
                                gsb.Append(",\r\n\t");
                                for (int k = 6; k < jCount; k++)
                                {
                                    if (k > 6) gsb.Append(",\t");
                                    gsb.AppendFormat("J{0}= {1} deg", k + 1, FormatFloat(j[k], 9));
                                }
                            }
                            groupBlocks.Add(gsb.ToString());
                        }
                        else
                        {
                            if (warnings != null)
                                warnings.Add(string.Format("P[{0}] GP{1}: 미지원 좌표 포맷(0x{2:X2}, {3}B) 건너뜀", pIdx, gp, typeByte, dataBytes));
                        }

                        gpOff = dataStart + dataBytes;
                    }

                    if (groupBlocks.Count > 0)
                    {
                        string hdr = string.IsNullOrEmpty(posComment)
                            ? string.Format("P[{0}]{{\r\n", pIdx)
                            : string.Format("P[{0}:\"{1}\"]{{\r\n", pIdx, posComment);
                        sb.Append(hdr);
                        sb.Append(string.Join("\r\n", groupBlocks.ToArray()));
                        sb.Append("\r\n};");
                        blocks.Add(sb.ToString());
                    }
                }
                catch (Exception ex)
                {
                    if (warnings != null)
                        warnings.Add("POS 레코드 디코딩 경고: " + ex.Message);
                }
            }
            return blocks;
        }

        public static ParsedTp Parse(byte[] tpBuf)
        {
            byte[] raw = Lzss.Decompress(tpBuf);
            List<string> warnings = new List<string>();

            if (raw.Length < 10)
                throw new InvalidOperationException("TP 파일 데이터가 너무 짧습니다 (" + raw.Length + " bytes)");

            byte hdrType = raw[2];
            byte subType = raw[3];

            // Dynamically locate Section 1 (0xFF 0xFF 0x01) so ANY header size (14B, 38B, legacy, future) works!
            int sec1Marker = IndexOfPattern(raw, new byte[] { 0xFF, 0xFF, 0x01 }, 4);
            if (sec1Marker == -1 || sec1Marker > 160)
                throw new InvalidOperationException("유효한 FANUC TP 헤더가 아닙니다 (섹션 1 마커 0xFFFF01 없음)");

            int nameFieldLen = sec1Marker - 4;
            string progName = ReadFixedAscii(raw, 4, nameFieldLen);

            int pos = sec1Marker;
            byte[] s1 = null;
            List<byte[]> s2 = new List<byte[]>();
            byte[] s3 = new byte[0];
            byte[] s4 = new byte[0];

            while (pos + 2 <= raw.Length)
            {
                ushort marker = Lzss.ReadUInt16BE(raw, pos);
                if (marker != 0xFFFF)
                {
                    warnings.Add(string.Format("오프셋 {0}에서 예상치 못한 바이트 0x{1:X4} 발견", pos, marker));
                    break;
                }
                pos += 2;
                if (pos >= raw.Length) break;
                byte secId = raw[pos++];

                if (secId == 1)
                {
                    int len = Lzss.ReadUInt16BE(raw, pos); pos += 2;
                    s1 = Slice(raw, pos, len);
                    pos += len;
                }
                else if (secId == 2)
                {
                    while (pos + 2 <= raw.Length)
                    {
                        ushort len = Lzss.ReadUInt16BE(raw, pos);
                        if (len == 0xFFFF) break;
                        pos += 2;
                        s2.Add(Slice(raw, pos, len));
                        pos += len;
                    }
                }
                else if (secId == 3)
                {
                    // Parse Section 3 record-by-record using each record's uint16 length!
                    // This prevents any float value containing bytes 0xFF 0xFF 0x04 from breaking parsing!
                    int start = pos;
                    while (pos + 2 <= raw.Length)
                    {
                        ushort recLen = Lzss.ReadUInt16BE(raw, pos);
                        if (recLen == 0xFFFF) break;
                        if (pos + 2 + recLen > raw.Length)
                        {
                            warnings.Add("섹션 3(POS) 레코드 길이 초과 — 안전하게 중단");
                            break;
                        }
                        pos += 2 + recLen;
                    }
                    s3 = Slice(raw, start, pos - start);
                }
                else if (secId == 4)
                {
                    int endPos = (raw.Length >= 2 && raw[raw.Length - 2] == 0xFF && raw[raw.Length - 1] == 0xFF)
                        ? raw.Length - 2
                        : raw.Length;
                    s4 = Slice(raw, pos, Math.Max(0, endPos - pos));
                    pos = endPos;
                }
                else
                {
                    // Skip unknown future section safely until next 0xFFFF
                    warnings.Add("미지원 섹션 ID " + secId + " 건너뜀");
                    int nextMarker = IndexOfPattern(raw, new byte[] { 0xFF, 0xFF }, pos);
                    if (nextMarker == -1) break;
                    pos = nextMarker;
                }
            }

            // Build TpAttr safely regardless of Section 1 length (68B / 72B / 76B+)
            if (s1 == null) s1 = new byte[76];
            Func<int, ushort> u16 = off => (off + 2 <= s1.Length) ? Lzss.ReadUInt16BE(s1, off) : (ushort)0;
            Func<int, uint> u32 = off => (off + 4 <= s1.Length) ? Lzss.ReadUInt32BE(s1, off) : 0u;

            string protect;
            if (!Constants.ProtectToName.TryGetValue(u16(0x34), out protect))
                protect = "READ_WRITE";

            TpAttr attr = new TpAttr
            {
                Owner = ReadFixedAscii(s1, 0, 10),
                Comment = ReadFixedAscii(s1, 10, 18),
                ProgSize = u32(0x1C),
                CreateRaw = u32(0x20),
                ModifiedRaw = u32(0x24),
                Create = Constants.DecodeFanucTimestamp(u32(0x20)),
                Modified = Constants.DecodeFanucTimestamp(u32(0x24)),
                Version = u16(0x2C),
                LineCount = u16(0x2E),
                MemorySize = u32(0x30),
                Protect = protect,
                StackSize = u16(0x36),
                TaskPriority = u16(0x38),
                TimeSlice = u16(0x3A),
                BusyLampOff = u16(0x3C),
                AbortRequest = u16(0x3E),
                PauseRequest = u16(0x40),
                DefaultGroupMask = u16(0x42),
                DefaultGroup = Constants.DecodeDefaultGroup(u16(0x42)),
                ControlCode1 = u32(0x44),
                ControlCode2 = u32(0x48)
            };
            if (string.IsNullOrEmpty(attr.Owner)) attr.Owner = "MNEDITOR";

            string fileName = "";
            int langIdx = IndexOfPattern(s4, Encoding.ASCII.GetBytes("LANG"), 0);
            if (langIdx >= 2)
            {
                int entryLen = s4[langIdx - 1];
                int maxStrLen = Math.Min(s4.Length - (langIdx + 4), Math.Max(0, entryLen - 4));
                fileName = ReadFixedAscii(s4, langIdx + 4, maxStrLen);
            }

            int posCount = 0;
            int pp = 0;
            while (pp + 2 <= s3.Length)
            {
                int rl = Lzss.ReadUInt16BE(s3, pp);
                if (rl == 0xFFFF || rl == 0) break;
                pp += 2 + rl;
                posCount++;
            }

            string subName;
            if (!Constants.SubTypeToName.TryGetValue(subType, out subName)) subName = "";

            return new ParsedTp
            {
                Raw = raw,
                CompressedLength = tpBuf.Length,
                HdrType = hdrType,
                SubType = subType,
                SubTypeName = subName,
                ProgName = progName,
                Attr = attr,
                Instructions = s2,
                Section3Pos = s3,
                Section4Appl = s4,
                FileName = fileName,
                HasAppl = s4.Length > 0,
                PositionCount = posCount,
                Warnings = warnings
            };
        }

        public static string Convert(byte[] tpBuf, CommentTable comments, out List<string> warnings)
        {
            ParsedTp parsed = Parse(tpBuf);
            warnings = parsed.Warnings;
            StringBuilder sb = new StringBuilder();

            if (!string.IsNullOrEmpty(parsed.SubTypeName))
                sb.AppendFormat("/PROG  {0}\t  {1}\r\n", parsed.ProgName, parsed.SubTypeName);
            else
                sb.AppendFormat("/PROG  {0}\r\n", parsed.ProgName);

            sb.AppendLine("/ATTR");
            sb.AppendFormat("OWNER\t\t= {0};\r\n", parsed.Attr.Owner);
            sb.AppendFormat("COMMENT\t\t= \"{0}\";\r\n", parsed.Attr.Comment);
            sb.AppendFormat("PROG_SIZE\t= {0};\r\n", parsed.Attr.ProgSize);
            sb.AppendFormat("CREATE\t\t= {0};\r\n", parsed.Attr.Create);
            sb.AppendFormat("MODIFIED\t= {0};\r\n", parsed.Attr.Modified);
            string lsFileName = parsed.FileName.Length > 8 ? parsed.FileName.Substring(0, 8) : parsed.FileName;
            sb.AppendFormat("FILE_NAME\t= {0};\r\n", lsFileName);
            sb.AppendFormat("VERSION\t\t= {0};\r\n", parsed.Attr.Version);
            sb.AppendFormat("LINE_COUNT\t= {0};\r\n", parsed.Instructions.Count);
            sb.AppendFormat("MEMORY_SIZE\t= {0};\r\n", parsed.Attr.MemorySize);
            sb.AppendFormat("PROTECT\t\t= {0};\r\n", parsed.Attr.Protect);
            sb.AppendFormat("TCD:  STACK_SIZE\t= {0},\r\n", parsed.Attr.StackSize);
            sb.AppendFormat("      TASK_PRIORITY\t= {0},\r\n", parsed.Attr.TaskPriority);
            sb.AppendFormat("      TIME_SLICE\t= {0},\r\n", parsed.Attr.TimeSlice);
            sb.AppendFormat("      BUSY_LAMP_OFF\t= {0},\r\n", parsed.Attr.BusyLampOff);
            sb.AppendFormat("      ABORT_REQUEST\t= {0},\r\n", parsed.Attr.AbortRequest);
            sb.AppendFormat("      PAUSE_REQUEST\t= {0};\r\n", parsed.Attr.PauseRequest);
            sb.AppendFormat("DEFAULT_GROUP\t= {0};\r\n", parsed.Attr.DefaultGroup);
            sb.AppendLine("CONTROL_CODE\t= 00000000 00000000;");
            sb.AppendLine("LOCAL_REGISTERS\t= 0,0,0;");
            sb.AppendLine("/APPL");
            if (parsed.HasAppl) sb.AppendLine("/APPL");
            sb.AppendLine("/MN");

            for (int i = 0; i < parsed.Instructions.Count; i++)
            {
                string lineNum = (i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(4, ' ');
                sb.Append(lineNum).Append(':').Append(DecodeInstructionSafe(parsed.Instructions[i], comments, i + 1, warnings)).Append("\r\n");
            }

            sb.AppendLine("/POS");
            foreach (string blk in DecodePositions(parsed.Section3Pos, warnings))
            {
                sb.Append(blk).Append("\r\n");
            }
            sb.AppendLine("/END");
            return sb.ToString();
        }

        public static string Convert(byte[] tpBuf, CommentTable comments)
        {
            List<string> ignored;
            return Convert(tpBuf, comments, out ignored);
        }
    }
}
