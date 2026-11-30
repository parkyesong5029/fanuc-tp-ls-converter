'use strict';

/**
 * FANUC TP / VR LZSS compression and decompression.
 *
 * File wrapper format:
 *   Bytes 0..3 : Magic header 0xFE 0xEF 0x00 0x01
 *   Bytes 4..7 : Uncompressed payload length (uint32 big-endian)
 *   Bytes 8..  : Okumura-style LZSS bitstream
 *                - 4096-byte ring buffer, zero-initialized
 *                - Initial write position r = 4078 (4096 - 18)
 *                - Flag byte read LSB-first:
 *                    bit = 1 -> 1 literal byte
 *                    bit = 0 -> 2-byte back-reference:
 *                               offset = b0 | ((b1 & 0xF0) << 4)
 *                               length = (b1 & 0x0F) + 3   (range 3..18)
 */

const MAGIC = 0xfeef0001;
const RING_SIZE = 4096;
const RING_MASK = RING_SIZE - 1;
const MAX_MATCH = 18;
const MIN_MATCH = 3;
const INIT_POS = RING_SIZE - MAX_MATCH; // 4078

function isCompressedTP(buf) {
  return buf.length >= 8 && buf.readUInt32BE(0) === MAGIC;
}

function decompressTP(buf) {
  if (!isCompressedTP(buf)) {
    return Buffer.from(buf);
  }
  const expected = buf.readUInt32BE(4);
  const ring = Buffer.alloc(RING_SIZE, 0);
  let r = INIT_POS;
  const out = Buffer.allocUnsafe(expected);
  let outPos = 0;
  let p = 8;

  while (p < buf.length && outPos < expected) {
    const flags = buf[p++];
    for (let bit = 0; bit < 8 && p < buf.length && outPos < expected; bit++) {
      if ((flags >> bit) & 1) {
        const b = buf[p++];
        out[outPos++] = b;
        ring[r] = b;
        r = (r + 1) & RING_MASK;
      } else {
        if (p + 1 >= buf.length) {
          throw new Error(`Truncated LZSS match token at byte ${p}`);
        }
        const b0 = buf[p++];
        const b1 = buf[p++];
        const off = b0 | ((b1 & 0xf0) << 4);
        const len = (b1 & 0x0f) + MIN_MATCH;
        for (let k = 0; k < len && outPos < expected; k++) {
          const b = ring[(off + k) & RING_MASK];
          out[outPos++] = b;
          ring[r] = b;
          r = (r + 1) & RING_MASK;
        }
      }
    }
  }

  if (outPos !== expected) {
    throw new Error(`LZSS size mismatch: expected ${expected} bytes, decoded ${outPos} bytes`);
  }
  return out;
}

function compressTP(rawBuf) {
  const input = Buffer.isBuffer(rawBuf) ? rawBuf : Buffer.from(rawBuf);
  const n = input.length;
  const ring = Buffer.alloc(RING_SIZE, 0);
  let r = INIT_POS;

  // Build hash chains (3-byte trigram -> ring positions) for fast matching,
  // also allow matching the pre-initialized zero region before INIT_POS.
  const outChunks = [];
  const header = Buffer.allocUnsafe(8);
  header.writeUInt32BE(MAGIC, 0);
  header.writeUInt32BE(n, 4);
  outChunks.push(header);

  // Track which ring slots are valid match sources (initially the whole zero-filled ring is valid!)
  let i = 0;
  while (i < n) {
    let flags = 0;
    const block = [];

    for (let bit = 0; bit < 8 && i < n; bit++) {
      let bestLen = 0;
      let bestOff = 0;
      const maxLen = Math.min(MAX_MATCH, n - i);

      if (maxLen >= MIN_MATCH) {
        const firstByte = input[i];
        const secondByte = input[i + 1];
        const thirdByte = input[i + 2];

        // Search backwards up to 4095 positions in the ring buffer
        for (let dist = 1; dist < RING_SIZE; dist++) {
          const startOff = (r - dist) & RING_MASK;
          if (ring[startOff] !== firstByte) continue;

          // Simulate exact LZSS copy byte-by-byte (handles self-overlapping matches dist <= len)
          let len = 1;
          while (len < maxLen) {
            const srcByte = dist <= len
              ? input[i + len - dist]
              : ring[(startOff + len) & RING_MASK];
            if (srcByte !== input[i + len]) break;
            len++;
          }

          if (len >= MIN_MATCH && len > bestLen) {
            bestLen = len;
            bestOff = startOff;
            if (bestLen === maxLen) break;
          }
        }
      }

      if (bestLen >= MIN_MATCH) {
        // Emit 2-byte match (flag bit = 0)
        const b0 = bestOff & 0xff;
        const b1 = ((bestOff >> 4) & 0xf0) | ((bestLen - MIN_MATCH) & 0x0f);
        block.push(b0, b1);
        for (let k = 0; k < bestLen; k++) {
          ring[r] = input[i++];
          r = (r + 1) & RING_MASK;
        }
      } else {
        // Emit literal (flag bit = 1)
        flags |= (1 << bit);
        const b = input[i++];
        block.push(b);
        ring[r] = b;
        r = (r + 1) & RING_MASK;
      }
    }

    outChunks.push(Buffer.from([flags, ...block]));
  }

  return Buffer.concat(outChunks);
}

module.exports = {
  MAGIC,
  isCompressedTP,
  decompressTP,
  compressTP,
};
