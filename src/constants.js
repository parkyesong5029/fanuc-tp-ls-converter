'use strict';

// Program subtype (byte 3 of raw TP header)
const SUBTYPE_TO_NAME = {
  0x00: '',
  0x01: 'Cond',
  0x03: 'Macro',
};
const NAME_TO_SUBTYPE = {
  '': 0x00,
  'Cond': 0x01,
  'Macro': 0x03,
};

// PROTECT field (uint16 at Section 1 offset 0x34)
const PROTECT_TO_NAME = {
  0x0001: 'READ_WRITE',
  0x0002: 'READ',
  0x0004: 'WRITE',
};
const NAME_TO_PROTECT = {
  'READ_WRITE': 0x0001,
  'READ': 0x0002,
  'WRITE': 0x0004,
};

// Operand register / I/O opcodes
const OP_TO_REG = {
  0x03: 'R',
  0x04: 'PR',
  0x08: 'SR',
  0x0a: 'DI',
  0x0b: 'RI',
  0x0c: 'AI',
  0x0d: 'SI',
  0x0e: 'UI',
  0x0f: 'DO',
  0x10: 'RO',
  0x11: 'AO',
  0x12: 'SO',
  0x13: 'UO_ALT', // Note: UO uses 0x27 in R-30iB
  0x16: 'GI',
  0x17: 'GO',
  0x26: 'UI',
  0x27: 'UO',
  0x2a: 'F',
  0x2b: 'M',
  0x3e: 'AR',
};

const REG_TO_OP = {
  'R': 0x03,
  'PR': 0x04,
  'SR': 0x08,
  'DI': 0x0a,
  'RI': 0x0b,
  'AI': 0x0c,
  'SI': 0x0d,
  'UI': 0x26,
  'DO': 0x0f,
  'RO': 0x10,
  'AO': 0x11,
  'SO': 0x12,
  'UO': 0x27,
  'GI': 0x16,
  'GO': 0x17,
  'F': 0x2a,
  'M': 0x2b,
  'AR': 0x3e,
};

// Special keyword constants (0x32 <subbyte>)
const KW32_TO_NAME = {
  0x00: 'OFF',
  0x01: 'ON',
  0x07: 'LPOS',
  0x08: 'JPOS',
};
const NAME_TO_KW32 = {
  'OFF': 0x00,
  'ON': 0x01,
  'LPOS': 0x07,
  'JPOS': 0x08,
};

// Operators
const OP_TO_BINOP = {
  0x64: '=',
  0x65: '+',
  0x66: '-',
  0x67: '*',
  0x68: '/',
  0x69: 'DIV',
  0x6a: 'MOD',
  0x6b: '=',
  0x6c: '<>',
  0x6d: '<',
  0x6e: '<=',
  0x6f: '>',
  0x70: '>=',
  0x71: ' AND ',
  0x72: ' OR ',
};

const CMP_TO_OP = {
  '=': 0x6b,
  '<>': 0x6c,
  '<': 0x6d,
  '<=': 0x6e,
  '>': 0x6f,
  '>=': 0x70,
};

const ARITH_TO_OP = {
  '+': 0x65,
  '-': 0x66,
  '*': 0x67,
  '/': 0x68,
  'DIV': 0x69,
  'MOD': 0x6a,
};

// Motion types (byte 1 of 0xFE instruction)
const MTYPE_TO_NAME = {
  0x01: 'J',
  0x02: 'L',
  0x03: 'C',
  0x04: 'A',
};
const NAME_TO_MTYPE = {
  'J': 0x01,
  'L': 0x02,
  'C': 0x03,
  'A': 0x04,
};

// Speed units (low 6 bits of byte 7 in 0xFE; bit 6 (0x40) = indirect R[speed])
const SPEED_UNIT_TO_NAME = {
  0x00: '%',
  0x01: 'mm/sec',
  0x02: 'cm/min',
  0x03: 'sec',
  0x04: 'msec',
  0x05: 'inch/min',
  0x06: 'deg/sec',
};
const NAME_TO_SPEED_UNIT = {
  '%': 0x00,
  'mm/sec': 0x01,
  'cm/min': 0x02,
  'sec': 0x03,
  'msec': 0x04,
  'inch/min': 0x05,
  'deg/sec': 0x06,
};

// DOS / FANUC bit-packed 32-bit timestamp
function decodeFanucTimestamp(u32) {
  const year = ((u32 >>> 25) & 0x7f) + 1980;
  const month = (u32 >>> 21) & 0x0f;
  const day = (u32 >>> 16) & 0x1f;
  const hour = (u32 >>> 11) & 0x1f;
  const min = (u32 >>> 5) & 0x3f;
  const sec = (u32 & 0x1f) * 2;
  const yy = String(year % 100).padStart(2, '0');
  const mm = String(month).padStart(2, '0');
  const dd = String(day).padStart(2, '0');
  const hh = String(hour).padStart(2, '0');
  const mi = String(min).padStart(2, '0');
  const ss = String(sec).padStart(2, '0');
  return `DATE ${yy}-${mm}-${dd}  TIME ${hh}:${mi}:${ss}`;
}

function encodeFanucTimestamp(str) {
  const m = str.match(/DATE\s+(\d{2})-(\d{2})-(\d{2})\s+TIME\s+(\d{2}):(\d{2}):(\d{2})/);
  if (!m) return 0;
  const yy = parseInt(m[1], 10);
  const year = yy >= 80 ? 1900 + yy : 2000 + yy;
  const month = parseInt(m[2], 10);
  const day = parseInt(m[3], 10);
  const hour = parseInt(m[4], 10);
  const min = parseInt(m[5], 10);
  const sec = parseInt(m[6], 10);
  return (
    (((year - 1980) & 0x7f) << 25) |
    ((month & 0x0f) << 21) |
    ((day & 0x1f) << 16) |
    ((hour & 0x1f) << 11) |
    ((min & 0x3f) << 5) |
    ((Math.floor(sec / 2)) & 0x1f)
  ) >>> 0;
}

function decodeDefaultGroup(mask) {
  const parts = [];
  for (let g = 0; g < 5; g++) {
    parts.push((mask & (1 << g)) ? String(g + 1) : '*');
  }
  return parts.join(',');
}

function encodeDefaultGroup(str) {
  const parts = str.split(',').map(s => s.trim());
  let mask = 0;
  for (let g = 0; g < Math.min(5, parts.length); g++) {
    if (parts[g] !== '*' && parts[g] !== '') {
      mask |= (1 << g);
    }
  }
  return mask;
}

module.exports = {
  SUBTYPE_TO_NAME,
  NAME_TO_SUBTYPE,
  PROTECT_TO_NAME,
  NAME_TO_PROTECT,
  OP_TO_REG,
  REG_TO_OP,
  KW32_TO_NAME,
  NAME_TO_KW32,
  OP_TO_BINOP,
  CMP_TO_OP,
  ARITH_TO_OP,
  MTYPE_TO_NAME,
  NAME_TO_MTYPE,
  SPEED_UNIT_TO_NAME,
  NAME_TO_SPEED_UNIT,
  decodeFanucTimestamp,
  encodeFanucTimestamp,
  decodeDefaultGroup,
  encodeDefaultGroup,
};
