'use strict';

const fs = require('fs');
const path = require('path');
const { decompressTP } = require('./lzss');

/**
 * Load register / I/O / payload comments from a FANUC backup directory
 * (numreg.vr, posreg.vr, sysvars.sv, summary.dg).
 *
 * Returns an object: { R: {}, PR: {}, DI: {}, DO: {}, GI: {}, GO: {}, UI: {}, UO: {}, RI: {}, RO: {}, AI: {}, AO: {}, PAYLOAD: {} }
 */
function loadCommentsFromDir(dir) {
  const comments = {
    R: {},
    PR: {},
    SR: {},
    DI: {},
    DO: {},
    GI: {},
    GO: {},
    UI: {},
    UO: {},
    RI: {},
    RO: {},
    AI: {},
    AO: {},
    SI: {},
    SO: {},
    F: {},
    M: {},
    PAYLOAD: {},
  };

  if (!dir || !fs.existsSync(dir)) return comments;

  // 1. numreg.vr -> R[...] comments
  const numregPath = path.join(dir, 'numreg.vr');
  if (fs.existsSync(numregPath)) {
    try {
      const raw = decompressTP(fs.readFileSync(numregPath));
      const marker = raw.indexOf(Buffer.from('$NUMREG\0'));
      if (marker !== -1) {
        // After "$NUMREG\0": 3 bytes type header + uint16 count + uint16 stride (28)
        const count = raw.readUInt16BE(marker + 11);
        const stride = raw.readUInt16BE(marker + 13);
        const base = marker + 15;
        if (stride >= 16 && count > 0 && count <= 2000) {
          for (let i = 0; i < count; i++) {
            const off = base + i * stride;
            if (off + stride > raw.length) break;
            // Comment is the last 16 bytes of the 28-byte record (offset +12..+28? No: wait in analyze_vr:
            // R[1] comment offset was 57, marker=42, marker+15=57! So comment is at offset 0 of each 28-byte entry!)
            const str = raw.subarray(off, off + 16).toString('ascii').replace(/\0[\s\S]*$/, '');
            if (str.length > 0) comments.R[i + 1] = str;
          }
        }
      }
    } catch (_) {
      // Ignore malformed optional file
    }
  }

  // 2. posreg.vr -> PR[...] comments
  const posregPath = path.join(dir, 'posreg.vr');
  if (fs.existsSync(posregPath)) {
    try {
      const raw = decompressTP(fs.readFileSync(posregPath));
      const marker = raw.indexOf(Buffer.from('$POSREG\0'));
      if (marker !== -1) {
        // After "$POSREG\0": 8 bytes header (40 25 02 00 01 23 f4 00 64 00 5c -> count=100, stride=92)
        // Search for 0x005c (stride 92) within 16 bytes after marker + 8
        let strideOff = -1;
        for (let k = marker + 8; k < marker + 24; k++) {
          if (raw.readUInt16BE(k) === 92 && raw.readUInt16BE(k - 2) >= 1 && raw.readUInt16BE(k - 2) <= 1000) {
            strideOff = k;
            break;
          }
        }
        if (strideOff !== -1) {
          const count = raw.readUInt16BE(strideOff - 2);
          const stride = raw.readUInt16BE(strideOff);
          const base = strideOff + 2;
          for (let i = 0; i < count; i++) {
            const off = base + i * stride;
            if (off + 16 > raw.length) break;
            const str = raw.subarray(off, off + 16).toString('ascii').replace(/\0[\s\S]*$/, '');
            if (str.length > 0) comments.PR[i + 1] = str;
          }
        }
      }
    } catch (_) {
      // Ignore
    }
  }

  // 3. sysvars.sv -> PAYLOAD[...] comments ($PLST_GRP1)
  const sysvarsPath = path.join(dir, 'sysvars.sv');
  if (fs.existsSync(sysvarsPath)) {
    try {
      const raw = decompressTP(fs.readFileSync(sysvarsPath));
      const marker = raw.indexOf(Buffer.from('$PLST_GRP1\0'));
      if (marker !== -1) {
        // Look for 00 0a 00 34 (count=10, stride=52) after marker
        const searchEnd = Math.min(raw.length, marker + 128);
        for (let k = marker + 11; k < searchEnd - 6; k++) {
          const cnt = raw.readUInt16BE(k);
          const stride = raw.readUInt16BE(k + 2);
          if (cnt >= 1 && cnt <= 32 && stride === 52 && raw[k + 4] === 0x11) {
            const base = k + 6;
            for (let i = 0; i < cnt; i++) {
              const off = base + i * stride;
              if (off + 16 > raw.length) break;
              const str = raw.subarray(off, off + 16).toString('ascii').replace(/\0[\s\S]*$/, '');
              if (str.length > 0) comments.PAYLOAD[i + 1] = str;
            }
            break;
          }
        }
      }
    } catch (_) {
      // Ignore
    }
  }

  // 4. summary.dg -> DI/DO/GI/GO/UI/UO/RI/RO/AI/AO comments
  const summaryPath = path.join(dir, 'summary.dg');
  if (fs.existsSync(summaryPath)) {
    try {
      const text = fs.readFileSync(summaryPath, 'utf8');
      const lines = text.split(/\r?\n/);
      // Parse the I/O comment summary lines:
      // e.g. "DIN[   1] OFF  MOVE SIGNAL" or "DOUT[  30]  GRIPPER ON" or "GIN[   5]    2  TOOL CURRENT STATUS"
      const ioMap = {
        DIN: 'DI', DOUT: 'DO',
        GIN: 'GI', GOUT: 'GO',
        UI: 'UI', UO: 'UO',
        RI: 'RI', RO: 'RO',
        AIN: 'AI', AOUT: 'AO',
        SI: 'SI', SO: 'SO',
      };
      // Prefer the dedicated comment table (lines without ON/OFF/value column) and fallback to status table
      for (const line of lines) {
        // Format in I/O status section: "DIN[   1] OFF  MOVE SIGNAL" or "UO[   7]  ON  At perch"
        let m = line.match(/^\s*(DIN|DOUT|RI|RO|UI|UO|SI|SO)\[\s*(\d+)\]\s+(?:ON|OFF)\s{1,2}(.+)$/);
        if (m) {
          const key = ioMap[m[1]];
          const idx = parseInt(m[2], 10);
          const cmt = m[3].replace(/\r$/, '');
          if (cmt.trim().length > 0 && !comments[key][idx]) {
            comments[key][idx] = cmt;
          }
          continue;
        }
        // Format for GIN/GOUT/AIN/AOUT in status section: "GIN[   5]    2  TOOL CURRENT STATUS"
        m = line.match(/^\s*(GIN|GOUT|AIN|AOUT)\[\s*(\d+)\]\s+-?\d+\s{1,2}(.+)$/);
        if (m) {
          const key = ioMap[m[1]];
          const idx = parseInt(m[2], 10);
          const cmt = m[3].replace(/\r$/, '');
          if (cmt.trim().length > 0 && !comments[key][idx]) {
            comments[key][idx] = cmt;
          }
        }
      }
    } catch (_) {
      // Ignore
    }
  }

  return comments;
}

module.exports = {
  loadCommentsFromDir,
};
