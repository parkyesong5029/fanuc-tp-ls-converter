using System;
using System.Collections.Generic;

namespace FanucConverter.Core
{
    public static class Lzss
    {
        public const uint Magic = 0xFEEF0001u;
        private const int RingSize = 4096;
        private const int RingMask = RingSize - 1;
        private const int MaxMatch = 18;
        private const int MinMatch = 3;
        private const int InitPos = RingSize - MaxMatch; // 4078

        public static uint ReadUInt32BE(byte[] buf, int offset)
        {
            return ((uint)buf[offset] << 24)
                 | ((uint)buf[offset + 1] << 16)
                 | ((uint)buf[offset + 2] << 8)
                 | (uint)buf[offset + 3];
        }

        public static int ReadInt32BE(byte[] buf, int offset)
        {
            return (int)ReadUInt32BE(buf, offset);
        }

        public static ushort ReadUInt16BE(byte[] buf, int offset)
        {
            return (ushort)((buf[offset] << 8) | buf[offset + 1]);
        }

        public static float ReadFloatBE(byte[] buf, int offset)
        {
            byte[] tmp = new byte[4];
            tmp[0] = buf[offset + 3];
            tmp[1] = buf[offset + 2];
            tmp[2] = buf[offset + 1];
            tmp[3] = buf[offset];
            return BitConverter.ToSingle(tmp, 0);
        }

        public static void WriteUInt16BE(List<byte> list, int val)
        {
            list.Add((byte)((val >> 8) & 0xFF));
            list.Add((byte)(val & 0xFF));
        }

        public static void WriteUInt32BE(byte[] buf, int offset, uint val)
        {
            buf[offset] = (byte)((val >> 24) & 0xFF);
            buf[offset + 1] = (byte)((val >> 16) & 0xFF);
            buf[offset + 2] = (byte)((val >> 8) & 0xFF);
            buf[offset + 3] = (byte)(val & 0xFF);
        }

        public static void WriteUInt16BE(byte[] buf, int offset, ushort val)
        {
            buf[offset] = (byte)((val >> 8) & 0xFF);
            buf[offset + 1] = (byte)(val & 0xFF);
        }

        public static void WriteInt32BE(List<byte> list, int val)
        {
            list.Add((byte)((val >> 24) & 0xFF));
            list.Add((byte)((val >> 16) & 0xFF));
            list.Add((byte)((val >> 8) & 0xFF));
            list.Add((byte)(val & 0xFF));
        }

        public static void WriteFloatBE(List<byte> list, float val)
        {
            byte[] b = BitConverter.GetBytes(val);
            list.Add(b[3]);
            list.Add(b[2]);
            list.Add(b[1]);
            list.Add(b[0]);
        }

        public static bool IsCompressed(byte[] buf)
        {
            return buf != null && buf.Length >= 8 && ReadUInt32BE(buf, 0) == Magic;
        }

        public static byte[] Decompress(byte[] buf)
        {
            if (!IsCompressed(buf))
            {
                byte[] copy = new byte[buf.Length];
                Buffer.BlockCopy(buf, 0, copy, 0, buf.Length);
                return copy;
            }

            int expected = (int)ReadUInt32BE(buf, 4);
            byte[] ring = new byte[RingSize];
            int r = InitPos;
            byte[] output = new byte[expected];
            int outPos = 0;
            int p = 8;

            while (p < buf.Length && outPos < expected)
            {
                byte flags = buf[p++];
                for (int bit = 0; bit < 8 && p < buf.Length && outPos < expected; bit++)
                {
                    if (((flags >> bit) & 1) != 0)
                    {
                        byte b = buf[p++];
                        output[outPos++] = b;
                        ring[r] = b;
                        r = (r + 1) & RingMask;
                    }
                    else
                    {
                        if (p + 1 >= buf.Length)
                            throw new InvalidOperationException("Truncated LZSS match token at byte " + p);
                        byte b0 = buf[p++];
                        byte b1 = buf[p++];
                        int off = b0 | ((b1 & 0xF0) << 4);
                        int len = (b1 & 0x0F) + MinMatch;
                        for (int k = 0; k < len && outPos < expected; k++)
                        {
                            byte b = ring[(off + k) & RingMask];
                            output[outPos++] = b;
                            ring[r] = b;
                            r = (r + 1) & RingMask;
                        }
                    }
                }
            }

            if (outPos != expected)
                throw new InvalidOperationException(string.Format("LZSS size mismatch: expected {0}, decoded {1}", expected, outPos));

            return output;
        }

        public static byte[] Compress(byte[] input)
        {
            int n = input.Length;
            byte[] ring = new byte[RingSize];
            int r = InitPos;

            List<byte> outBytes = new List<byte>(n + 16);
            outBytes.Add(0xFE);
            outBytes.Add(0xEF);
            outBytes.Add(0x00);
            outBytes.Add(0x01);
            outBytes.Add((byte)((n >> 24) & 0xFF));
            outBytes.Add((byte)((n >> 16) & 0xFF));
            outBytes.Add((byte)((n >> 8) & 0xFF));
            outBytes.Add((byte)(n & 0xFF));

            byte[] block = new byte[16];
            int i = 0;
            while (i < n)
            {
                byte flags = 0;
                int blockLen = 0;

                for (int bit = 0; bit < 8 && i < n; bit++)
                {
                    int bestLen = 0;
                    int bestOff = 0;
                    int maxLen = Math.Min(MaxMatch, n - i);

                    if (maxLen >= MinMatch)
                    {
                        byte firstByte = input[i];
                        for (int dist = 1; dist < RingSize; dist++)
                        {
                            int startOff = (r - dist) & RingMask;
                            if (ring[startOff] != firstByte) continue;

                            int len = 1;
                            while (len < maxLen)
                            {
                                byte srcByte = (dist <= len)
                                    ? input[i + len - dist]
                                    : ring[(startOff + len) & RingMask];
                                if (srcByte != input[i + len]) break;
                                len++;
                            }

                            if (len >= MinMatch && len > bestLen)
                            {
                                bestLen = len;
                                bestOff = startOff;
                                if (bestLen == maxLen) break;
                            }
                        }
                    }

                    if (bestLen >= MinMatch)
                    {
                        block[blockLen++] = (byte)(bestOff & 0xFF);
                        block[blockLen++] = (byte)(((bestOff >> 4) & 0xF0) | ((bestLen - MinMatch) & 0x0F));
                        for (int k = 0; k < bestLen; k++)
                        {
                            ring[r] = input[i++];
                            r = (r + 1) & RingMask;
                        }
                    }
                    else
                    {
                        flags |= (byte)(1 << bit);
                        byte b = input[i++];
                        block[blockLen++] = b;
                        ring[r] = b;
                        r = (r + 1) & RingMask;
                    }
                }

                outBytes.Add(flags);
                for (int k = 0; k < blockLen; k++) outBytes.Add(block[k]);
            }

            return outBytes.ToArray();
        }
    }
}
