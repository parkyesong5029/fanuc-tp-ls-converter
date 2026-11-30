using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;
using FanucConverter.Core;

namespace FanucConverter.App
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--verify")
            {
                return RunVerify(args[1]);
            }
            if (args.Length >= 2 && (args[0] == "--tp2ls" || args[0] == "--ls2tp"))
            {
                return RunCli(args);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) =>
            {
                MessageBox.Show("오류가 발생했습니다:\r\n" + e.Exception.Message, "FANUC TP ↔ LS 변환기 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            try
            {
                string initialFile = (args.Length == 1 && File.Exists(args[0])) ? args[0] : null;
                Application.Run(new MainForm(initialFile));
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("프로그램 시작 중 오류가 발생했습니다:\r\n" + ex.ToString(), "시작 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static bool RunUniversalTests(StringBuilder report)
        {
            int passed = 0;
            int total = 0;

            Action<string, Func<bool>> check = (name, fn) =>
            {
                total++;
                try
                {
                    if (fn())
                    {
                        passed++;
                    }
                    else
                    {
                        report.AppendLine("[UNIVERSAL FAIL] " + name);
                    }
                }
                catch (Exception ex)
                {
                    report.AppendLine("[UNIVERSAL EX] " + name + ": " + ex.Message);
                }
            };

            // 1. Minimal hand-written LS (BOM, no /ATTR, no /APPL, no /POS, lowercase, unnumbered, missing ';')
            check("Minimal hand-written LS", () =>
            {
                string ls = "\uFEFF/prog MINI_TEST\n/mn\n  r[1]=10\n  do[1]=on\n  wait .50(sec)\n  call sub1\n";
                List<string> w;
                byte[] tp = LsToTp.Convert(ls, new LsCompileOptions { StrictMode = true }, out w);
                string back = TpToLs.Convert(tp, null);
                return back.Contains("R[1]=10") && back.Contains("DO[1]=ON") && back.Contains("CALL sub1") && w.Count == 0;
            });

            // 2. Extended flow control (FOR/TO/DOWNTO/ENDFOR, SELECT, ELSE, PAUSE, RUN, UALM, MESSAGE, OVERRIDE, LOCK/UNLOCK PREG, UFRAME/UTOOL, WAIT TIMEOUT)
            check("Extended flow control", () =>
            {
                string ls =
                    "/PROG FLOW_ALL\r\n/MN\r\n" +
                    "  1:  LBL[10:START] ;\r\n" +
                    "  2:  FOR R[1]=1 TO 10 ;\r\n" +
                    "  3:  FOR R[2]=5 DOWNTO 1 ;\r\n" +
                    "  4:  IF (R[1]=5) THEN ;\r\n" +
                    "  5:  DO[1]=ON ;\r\n" +
                    "  6:  ELSE ;\r\n" +
                    "  7:  DO[1]=OFF ;\r\n" +
                    "  8:  ENDIF ;\r\n" +
                    "  9:  ENDFOR ;\r\n" +
                    " 10:  ENDFOR ;\r\n" +
                    " 11:  SELECT R[1]=1,JMP LBL[10] ;\r\n" +
                    " 12:         =2,CALL SUB_A ;\r\n" +
                    " 13:         ELSE,ABORT ;\r\n" +
                    " 14:  IF DI[1]=ON,DO[2]=ON ;\r\n" +
                    " 15:  IF DI[2]=ON,PAUSE ;\r\n" +
                    " 16:  WAIT DI[3]=ON TIMEOUT,LBL[10] ;\r\n" +
                    " 17:  RUN BG_TASK ;\r\n" +
                    " 18:  UALM[1] ;\r\n" +
                    " 19:  MESSAGE[CYCLE DONE] ;\r\n" +
                    " 20:  OVERRIDE=50% ;\r\n" +
                    " 21:  LOCK PREG ;\r\n" +
                    " 22:  UNLOCK PREG ;\r\n" +
                    " 23:  UFRAME[1]=PR[1] ;\r\n" +
                    " 24:  UTOOL[2]=PR[2] ;\r\n" +
                    "/POS\r\n/END\r\n";
                List<string> w1, w2;
                byte[] tp = LsToTp.Convert(ls, new LsCompileOptions { StrictMode = true }, out w1);
                string back = TpToLs.Convert(tp, null, out w2);
                byte[] tp2 = LsToTp.Convert(back, new LsCompileOptions { StrictMode = true });
                return BytesEqual(Lzss.Decompress(tp), Lzss.Decompress(tp2)) && w1.Count == 0 && w2.Count == 0;
            });

            // 3. Extended expressions & I/O (XOR, DIV, MOD, !, float, string, PULSE, TIMER, all IO types, indirect R[R[1]])
            check("Extended expressions & all IO", () =>
            {
                string ls =
                    "/PROG EXPR_ALL\r\n/MN\r\n" +
                    "  1:  R[1]=(R[2] DIV 3+R[3] MOD 2) ;\r\n" +
                    "  2:  R[4]=3.14 ;\r\n" +
                    "  3:  SR[1]='HELLO' ;\r\n" +
                    "  4:  DO[1]=PULSE,0.5sec ;\r\n" +
                    "  5:  RO[1]=ON ;\r\n" +
                    "  6:  AO[1]=100 ;\r\n" +
                    "  7:  GO[1]=R[R[1]] ;\r\n" +
                    "  8:  F[1]=(!DI[1] XOR RI[1]=ON) ;\r\n" +
                    "  9:  TIMER[1]=START ;\r\n" +
                    " 10:  TIMER[1]=STOP ;\r\n" +
                    " 11:  TIMER[1]=RESET ;\r\n" +
                    " 12:  WO[1]=ON ;\r\n" +
                    " 13:  M[5]=ON ;\r\n" +
                    "/POS\r\n/END\r\n";
                List<string> w1, w2;
                byte[] tp = LsToTp.Convert(ls, new LsCompileOptions { StrictMode = true }, out w1);
                string back = TpToLs.Convert(tp, null, out w2);
                byte[] tp2 = LsToTp.Convert(back, new LsCompileOptions { StrictMode = true });
                return BytesEqual(Lzss.Decompress(tp), Lzss.Decompress(tp2)) && w1.Count == 0 && w2.Count == 0;
            });

            // 4. Extended motion (C 2-point circular, A, max_speed, cm/min, deg/sec, CNT R[1], CD, CR, ACC, PTH, INC, WJNT, RTCP, BREAK, Skip, VOFFSET, Touch_Offset)
            check("Extended motion & options", () =>
            {
                string ls =
                    "/PROG MOTN_ALL\r\n/MN\r\n" +
                    "  1:J P[1] 100% CNT R[1] ACC80 PTH ;\r\n" +
                    "  2:L P[R[2]] 500cm/min CD50 Offset,PR[1] INC WJNT ;\r\n" +
                    "  3:L PR[R[3]] max_speed CR20 Tool_Offset RTCP BREAK ;\r\n" +
                    "  4:C P[1]\r\n    : P[2] 100mm/sec FINE Skip,LBL[50] ;\r\n" +
                    "  5:A P[3] 90deg/sec FINE VOFFSET,VR[1] Touch_Offset,PR[2] COOR MROT ;\r\n" +
                    "/POS\r\n/END\r\n";
                List<string> w1, w2;
                byte[] tp = LsToTp.Convert(ls, new LsCompileOptions { StrictMode = true }, out w1);
                string back = TpToLs.Convert(tp, null, out w2);
                byte[] tp2 = LsToTp.Convert(back, new LsCompileOptions { StrictMode = true });
                return BytesEqual(Lzss.Decompress(tp), Lzss.Decompress(tp2)) && w1.Count == 0 && w2.Count == 0;
            });

            // 5. Complex /POS (Multi-group GP1+GP2, E1/E2 extended axes, 7-axis joint, P comment, negative turns, ********, UF:F UT:F)
            check("Complex POS (multi-group, E1/E2, J7, comment, ********)", () =>
            {
                string ls =
                    "/PROG POS_ALL\r\n/MN\r\n  1:J P[1] 100% FINE ;\r\n/POS\r\n" +
                    "P[1:\"PICK_POS\"]{\r\n" +
                    "   GP1:\r\n" +
                    "\tUF : F, UT : F,\t\tCONFIG : 'F D B, -1, 2, -3',\r\n" +
                    "\tX =   100.500  mm,\tY =  -200.250  mm,\tZ =   300.000  mm,\r\n" +
                    "\tW =   180.000 deg,\tP =    10.000 deg,\tR =   -45.000 deg,\r\n" +
                    "\tE1=   500.000  mm,\tE2=    25.500  mm\r\n" +
                    "   GP2:\r\n" +
                    "\tUF : 0, UT : 1,\t\r\n" +
                    "\tJ1=    10.000 deg,\tJ2=    20.000 deg,\tJ3=   -30.000 deg,\r\n" +
                    "\tJ4=     0.000 deg,\tJ5=    45.000 deg,\tJ6=   -90.000 deg,\r\n" +
                    "\tJ7=    15.000 deg\r\n" +
                    "};\r\n" +
                    "P[2]{\r\n" +
                    "   GP1:\r\n" +
                    "\tUF : 1, UT : 1,\t\tCONFIG : 'N T, 0, 0, 0',\r\n" +
                    "\tX =  ********  mm,\tY =  ********  mm,\tZ =  ********  mm,\r\n" +
                    "\tW =  ******** deg,\tP =  ******** deg,\tR =  ******** deg\r\n" +
                    "};\r\n/END\r\n";
                List<string> w1, w2;
                byte[] tp = LsToTp.Convert(ls, new LsCompileOptions { StrictMode = true }, out w1);
                string back = TpToLs.Convert(tp, null, out w2);
                return back.Contains("P[1:\"PICK_POS\"]") &&
                       back.Contains("GP1:") && back.Contains("GP2:") &&
                       back.Contains("E1=") && back.Contains("E2=") &&
                       back.Contains("J7=") &&
                       back.Contains("'F D B, -1, 2, -3'") &&
                       back.Contains("UF : F, UT : F") &&
                       back.Contains("********") &&
                       w1.Count == 0 && w2.Count == 0;
            });

            // 6. Proprietary vendor LS instructions (Universal Compatible Mode vs Strict Mode)
            check("Proprietary vendor LS fallback & Strict Mode", () =>
            {
                string ls =
                    "/PROG VENDOR_OPT\r\n/MN\r\n" +
                    "  1:  SPOT[S=1] ;\r\n" +
                    "  2:  Weld Start[1,1] ;\r\n" +
                    "  3:  VISION RUN_FIND 'CAM1' ;\r\n" +
                    "  4:  DO[1]=ON ;\r\n" +
                    "/POS\r\n/END\r\n";
                List<string> wCompat;
                byte[] tp = LsToTp.Convert(ls, new LsCompileOptions { StrictMode = false }, out wCompat);
                string back = TpToLs.Convert(tp, null);

                bool strictThrew = false;
                try { LsToTp.Convert(ls, new LsCompileOptions { StrictMode = true }); }
                catch { strictThrew = true; }

                return wCompat.Count == 3 && back.Contains("SPOT[S=1]") && back.Contains("DO[1]=ON") && strictThrew;
            });

            // 7. Exotic TP: uncompressed raw TP + unknown proprietary opcode 0xB7 lossless !RAW_TP_HEX round-trip
            check("Exotic TP unknown opcode lossless round-trip", () =>
            {
                byte[] baseRaw = LsToTp.CompileRaw("/PROG EXOTIC\r\n/MN\r\n  1:  END ;\r\n/POS\r\n/END\r\n", null);
                // Replace instruction [00 01 85] with [00 04 B7 12 34 56]
                List<byte> mod = new List<byte>();
                int mnPos = -1;
                for (int i = 0; i < baseRaw.Length - 3; i++)
                {
                    if (baseRaw[i] == 0xFF && baseRaw[i + 1] == 0xFF && baseRaw[i + 2] == 0x02) { mnPos = i + 3; break; }
                }
                for (int i = 0; i < mnPos; i++) mod.Add(baseRaw[i]);
                mod.Add(0x00); mod.Add(0x04); mod.Add(0xB7); mod.Add(0x12); mod.Add(0x34); mod.Add(0x56);
                for (int i = mnPos + 3; i < baseRaw.Length; i++) mod.Add(baseRaw[i]);
                byte[] exoticRaw = mod.ToArray();

                // Decompile uncompressed raw TP
                List<string> wDecomp;
                string ls = TpToLs.Convert(exoticRaw, null, out wDecomp);
                // Recompile back to TP
                byte[] recompRaw = LsToTp.CompileRaw(ls, new LsCompileOptions { StrictMode = true });
                ParsedTp p = TpToLs.Parse(recompRaw);

                return wDecomp.Count == 1 &&
                       ls.Contains("!RAW_TP_HEX:b7123456 ;") &&
                       p.Instructions.Count == 1 &&
                       BytesEqual(p.Instructions[0], new byte[] { 0xB7, 0x12, 0x34, 0x56 });
            });

            // 8. Exotic TP: float bytes containing 0xFF 0xFF 0x04 inside Section 3 POS
            check("Section 3 POS containing 0xFF 0xFF 0x04 float bytes", () =>
            {
                byte[] baseRaw = LsToTp.CompileRaw(
                    "/PROG FFFF04\r\n/MN\r\n  1:J P[1] 100% FINE ;\r\n/POS\r\n" +
                    "P[1]{\r\n   GP1:\r\n\tUF : 1, UT : 1,\t\tCONFIG : 'N U T, 0, 0, 0',\r\n" +
                    "\tX = 1.000 mm,\tY = 2.000 mm,\tZ = 3.000 mm,\r\n" +
                    "\tW = 0.000 deg,\tP = 0.000 deg,\tR = 0.000 deg\r\n};\r\n/END\r\n", null);
                // Inject 0xFF 0xFF 0x04 inside X float in Section 3
                for (int i = 0; i < baseRaw.Length - 20; i++)
                {
                    if (baseRaw[i] == 0xFF && baseRaw[i + 1] == 0xFF && baseRaw[i + 2] == 0x03)
                    {
                        // recLen(2) pIdx(2) gp(1) gpLen(2) hdr(3) => X float at i+3+10
                        baseRaw[i + 3 + 10] = 0x3F;
                        baseRaw[i + 3 + 11] = 0xFF;
                        baseRaw[i + 3 + 12] = 0xFF;
                        baseRaw[i + 3 + 13] = 0x04;
                        break;
                    }
                }
                ParsedTp parsed = TpToLs.Parse(baseRaw);
                return parsed.PositionCount == 1 && parsed.Section3Pos.Length == 38 && parsed.Warnings.Count == 0;
            });

            report.AppendLine(string.Format("6. Universal Tests : {0}/{1}", passed, total));
            return passed == total;
        }

        private static int RunVerify(string sampleDir)
        {
            string[] tpFiles = Directory.GetFiles(sampleDir, "*.tp");
            Array.Sort(tpFiles, StringComparer.OrdinalIgnoreCase);
            CommentTable comments = CommentTable.LoadFromDirectory(sampleDir);

            int lzssOk = 0, attrOk = 0, totalInsns = 0, insnsExact = 0, rtInsnsExact = 0, totalPos = 0, posOk = 0;
            StringBuilder report = new StringBuilder();
            report.AppendLine(string.Format("C# Engine Verification ({0} files) in {1}", tpFiles.Length, sampleDir));

            foreach (string tpPath in tpFiles)
            {
                string f = Path.GetFileName(tpPath);
                string lsPath = Path.ChangeExtension(tpPath, ".ls");
                byte[] origTp = File.ReadAllBytes(tpPath);
                string origLs = File.ReadAllText(lsPath, Encoding.UTF8);

                ParsedTp origParsed = TpToLs.Parse(origTp);

                byte[] recomp = Lzss.Compress(origParsed.Raw);
                byte[] redecomp = Lzss.Decompress(recomp);
                if (BytesEqual(redecomp, origParsed.Raw)) lzssOk++;
                else report.AppendLine("[LZSS FAIL] " + f);

                byte[] compRaw = LsToTp.CompileRaw(origLs, new LsCompileOptions { LongName = origParsed.HdrType == 3, StrictMode = true });
                ParsedTp compParsed = TpToLs.Parse(compRaw);

                int s1Off = 4 + (origParsed.HdrType == 1 ? 14 : 38) + 5;
                bool s1Same = true;
                for (int k = 0; k < 76; k++)
                {
                    if (origParsed.Raw[s1Off + k] != compRaw[s1Off + k]) { s1Same = false; break; }
                }
                if (s1Same) attrOk++;
                else report.AppendLine("[ATTR DIFF] " + f);

                for (int i = 0; i < origParsed.Instructions.Count; i++)
                {
                    totalInsns++;
                    if (i < compParsed.Instructions.Count && BytesEqual(origParsed.Instructions[i], compParsed.Instructions[i]))
                        insnsExact++;
                    else
                        report.AppendLine(string.Format("[INSN DIFF] {0}:{1}", f, i + 1));
                }

                byte[] oS3 = origParsed.Section3Pos;
                byte[] cS3 = compParsed.Section3Pos;
                if (oS3.Length == cS3.Length)
                {
                    int p = 0;
                    while (p + 2 <= oS3.Length)
                    {
                        int recLen = Lzss.ReadUInt16BE(oS3, p);
                        totalPos++;
                        bool ok = true;
                        int kind = oS3[p + 2 + 5] & 0x0F;
                        if (kind == 2)
                        {
                            for (int k = 0; k < 6; k++)
                            {
                                float ov = Lzss.ReadFloatBE(oS3, p + 2 + 8 + k * 4);
                                float cv = Lzss.ReadFloatBE(cS3, p + 2 + 8 + k * 4);
                                if (Math.Abs(ov - cv) > 0.0011f) ok = false;
                            }
                        }
                        else if (kind == 9)
                        {
                            for (int k = 0; k < 6; k++)
                            {
                                float ov = Lzss.ReadFloatBE(oS3, p + 2 + 8 + k * 4);
                                float cv = Lzss.ReadFloatBE(cS3, p + 2 + 8 + k * 4);
                                if (Math.Abs(ov - cv) > 0.00002f) ok = false;
                            }
                        }
                        if (ok) posOk++;
                        p += 2 + recLen;
                    }
                }

                string decompLs = TpToLs.Convert(origTp, comments);
                byte[] rtTp = LsToTp.Convert(decompLs, new LsCompileOptions { LongName = origParsed.HdrType == 3, StrictMode = true });
                ParsedTp rtParsed = TpToLs.Parse(rtTp);
                for (int i = 0; i < origParsed.Instructions.Count; i++)
                {
                    if (i < rtParsed.Instructions.Count && BytesEqual(origParsed.Instructions[i], rtParsed.Instructions[i]))
                        rtInsnsExact++;
                }
            }

            report.AppendLine(string.Format("1. LZSS exact      : {0}/{1}", lzssOk, tpFiles.Length));
            report.AppendLine(string.Format("2. ATTR exact      : {0}/{1}", attrOk, tpFiles.Length));
            report.AppendLine(string.Format("3. MN exact        : {0}/{1}", insnsExact, totalInsns));
            report.AppendLine(string.Format("4. POS ok          : {0}/{1}", posOk, totalPos));
            report.AppendLine(string.Format("5. Round-trip MN   : {0}/{1}", rtInsnsExact, totalInsns));

            bool universalPass = RunUniversalTests(report);

            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "verify_result.txt"), report.ToString(), Encoding.UTF8);

            bool pass = (lzssOk == tpFiles.Length && attrOk == tpFiles.Length &&
                         insnsExact == totalInsns && posOk == totalPos &&
                         rtInsnsExact == totalInsns && universalPass);
            return pass ? 0 : 1;
        }

        private static int RunCli(string[] args)
        {
            string mode = args[0];
            string input = Path.GetFullPath(args[1]);
            string output = args.Length >= 3 ? Path.GetFullPath(args[2]) : null;

            if (mode == "--tp2ls")
            {
                CommentTable comments = CommentTable.LoadFromDirectory(Directory.Exists(input) ? input : Path.GetDirectoryName(input));
                if (Directory.Exists(input))
                {
                    string outDir = output ?? input;
                    Directory.CreateDirectory(outDir);
                    foreach (string f in Directory.GetFiles(input, "*.tp"))
                    {
                        string dst = Path.Combine(outDir, Path.GetFileNameWithoutExtension(f) + ".ls");
                        File.WriteAllText(dst, TpToLs.Convert(File.ReadAllBytes(f), comments), new UTF8Encoding(false));
                    }
                }
                else
                {
                    string dst = output ?? Path.ChangeExtension(input, ".ls");
                    File.WriteAllText(dst, TpToLs.Convert(File.ReadAllBytes(input), comments), new UTF8Encoding(false));
                }
                return 0;
            }
            else if (mode == "--ls2tp")
            {
                if (Directory.Exists(input))
                {
                    string outDir = output ?? input;
                    Directory.CreateDirectory(outDir);
                    foreach (string f in Directory.GetFiles(input, "*.ls"))
                    {
                        string text = File.ReadAllText(f, Encoding.UTF8);
                        if (!LsToTp.IsProgramLs(text)) continue;
                        string dst = Path.Combine(outDir, Path.GetFileNameWithoutExtension(f) + ".tp");
                        File.WriteAllBytes(dst, LsToTp.Convert(text, null));
                    }
                }
                else
                {
                    string dst = output ?? Path.ChangeExtension(input, ".tp");
                    File.WriteAllBytes(dst, LsToTp.Convert(File.ReadAllText(input, Encoding.UTF8), null));
                }
                return 0;
            }
            return 1;
        }
    }
}
