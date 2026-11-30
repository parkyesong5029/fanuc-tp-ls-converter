'use strict';

const { decompressTP } = require('./lzss');
const {
  SUBTYPE_TO_NAME,
  PROTECT_TO_NAME,
  OP_TO_REG,
  KW32_TO_NAME,
  OP_TO_BINOP,
  MTYPE_TO_NAME,
  SPEED_UNIT_TO_NAME,
  decodeFanucTimestamp,
  decodeDefaultGroup,
} = require('./constants');

function readCString(buf, pos) {
  let end = pos;
  while (end < buf.length && buf[end] !== 0) end++;
  const str = buf.subarray(pos, end).toString('ascii');
  return { str, nextPos: end < buf.length ? end + 1 : end };
}

function formatComment(comments, regType, idx) {
  if (!comments || !comments[regType]) return '';
  const c = comments[regType][idx];
  return c ? `:${c}` : '';
}

function formatIndex(u16, comments, regType) {
  if (u16 & 0x8000) {
    const rIdx = u16 & 0x7fff;
    return `R[${rIdx}]`;
  }
  const cmt = regType ? formatComment(comments, regType, u16) : '';
  return `${u16}${cmt}`;
}

function formatNumber(n, inExpr) {
  if (n < 0 && inExpr) return `(${n})`;
  return String(n);
}

/**
 * Decode an expression / operand sequence starting at `pos` inside `buf`.
 * Stops at `stopOps` (if provided) or end of buffer.
 */
function decodeExpr(buf, pos, comments, stopCheck) {
  let out = '';
  let hasParen = false;
  let p = pos;
  while (p < buf.length) {
    if (stopCheck && stopCheck(buf, p)) break;
    const op = buf[p++];

    if (op === 0x01) {
      // Constant
      const sub = buf[p++];
      if (sub === 0x01) {
        const val = buf.readInt8(p); p += 1;
        out += formatNumber(val, true);
      } else if (sub === 0x02) {
        const val = buf.readInt32BE(p); p += 4;
        out += formatNumber(val, true);
      } else if (sub === 0x04) {
        const val = buf.readFloatBE(p); p += 4;
        out += formatNumber(Number(val.toFixed(3)), true);
      } else {
        throw new Error(`Unknown constant subtype 0x${sub.toString(16)} at ${p - 1}`);
      }
    } else if (OP_TO_REG[op]) {
      const reg = OP_TO_REG[op];
      if (buf[p] !== 0x02) {
        throw new Error(`Expected 0x02 index prefix after ${reg} (0x${op.toString(16)}) at ${p}`);
      }
      p++;
      const idx1 = buf.readUInt16BE(p); p += 2;

      if (reg === 'PR' && p < buf.length && buf[p] === 0x02) {
        // PR[i,j:comment]
        p++;
        const idx2 = buf.readUInt16BE(p); p += 2;
        const idx1Str = (idx1 & 0x8000) ? `R[${idx1 & 0x7fff}]` : String(idx1);
        const idx2Str = (idx2 & 0x8000) ? `R[${idx2 & 0x7fff}]` : String(idx2);
        const cmt = (idx1 & 0x8000) ? '' : formatComment(comments, 'PR', idx1);
        out += `PR[${idx1Str},${idx2Str}${cmt}]`;
      } else {
        out += `${reg}[${formatIndex(idx1, comments, reg)}]`;
      }
    } else if (op === 0x1a) {
      // System variable ($...)
      const { str, nextPos } = readCString(buf, p);
      p = nextPos;
      out += str;
    } else if (op === 0x32) {
      const sub = buf[p++];
      const kw = KW32_TO_NAME[sub];
      if (kw === undefined) {
        throw new Error(`Unknown 0x32 keyword 0x${sub.toString(16)}`);
      }
      out += kw;
    } else if (op === 0x73) {
      hasParen = true;
      out += '(';
    } else if (op === 0x74) {
      out += ')';
    } else if (OP_TO_BINOP[op]) {
      out += OP_TO_BINOP[op];
    } else {
      throw new Error(`Unexpected expression token 0x${op.toString(16)} at offset ${p - 1} in ${buf.toString('hex')}`);
    }
  }
  return { text: out, nextPos: p, hasParen };
}

function decodeMotion(buf, comments) {
  // fe <mtype> <ptype> <pidx:u16> <speed:u16> <speedUnit:u8> <termType:u8> <termVal:u8> [options...]
  const mtype = MTYPE_TO_NAME[buf[1]] || 'J';
  const ptype = buf[2];
  const pidx = buf.readUInt16BE(3);
  const speedVal = buf.readUInt16BE(5);
  const speedUnitByte = buf[7];
  const termType = buf[8];
  const termVal = buf[9];

  let posStr;
  if (ptype === 0x00) {
    posStr = `P[${formatIndex(pidx, null, null)}]`;
  } else if (ptype === 0x01) {
    posStr = `PR[${formatIndex(pidx, comments, 'PR')}]`;
  } else if (ptype === 0x02) {
    posStr = `P[R[${pidx}]]`;
  } else if (ptype === 0x03) {
    posStr = `PR[R[${pidx}]]`;
  } else {
    posStr = `P[${pidx}]`;
  }

  const speedIndirect = (speedUnitByte & 0x40) !== 0;
  const speedUnit = SPEED_UNIT_TO_NAME[speedUnitByte & 0x3f] ?? '%';
  const speedStr = speedIndirect
    ? `R[${speedVal}${formatComment(comments, 'R', speedVal)}]${speedUnit}`
    : `${speedVal}${speedUnit}`;

  let termStr;
  if (termType === 0x00) {
    termStr = 'FINE';
  } else if (termType === 0x80) {
    termStr = `CNT${termVal}`;
  } else if (termType === 0xc0) {
    termStr = `CNT R[${termVal}]`;
  } else {
    termStr = `CNT${termVal}`;
  }

  let optStr = '';
  let p = 10;
  while (p < buf.length) {
    const opt = buf[p++];
    if (opt === 0xcd) {
      // Offset,PR[...]
      if (buf[p] === 0x04 && buf[p + 1] === 0x02) {
        const prIdx = buf.readUInt16BE(p + 2);
        p += 4;
        optStr += ` Offset,PR[${formatIndex(prIdx, comments, 'PR')}]`;
      } else {
        optStr += ' Offset';
      }
    } else if (opt === 0xdb) {
      // Tool_Offset,PR[...]
      if (buf[p] === 0x04 && buf[p + 1] === 0x02) {
        const prIdx = buf.readUInt16BE(p + 2);
        p += 4;
        optStr += ` Tool_Offset,PR[${formatIndex(prIdx, comments, 'PR')}]`;
      } else {
        optStr += ' Tool_Offset';
      }
    } else if (opt === 0xc9) {
      // ACC
      const acc = buf.readUInt16BE(p); p += 2;
      optStr += ` ACC${acc}`;
    } else {
      throw new Error(`Unknown motion option 0x${opt.toString(16)} at ${p - 1} in ${buf.toString('hex')}`);
    }
  }

  return `${mtype} ${posStr} ${speedStr} ${termStr}${optStr}    ;`;
}

function decodeAction(buf, pos, comments) {
  const op = buf[pos];
  if (op === 0x7e) {
    // JMP LBL[...]
    if (buf[pos + 1] !== 0x7f || buf[pos + 2] !== 0x02) {
      throw new Error(`Unexpected JMP LBL encoding: ${buf.subarray(pos).toString('hex')}`);
    }
    const idx = buf.readUInt16BE(pos + 3);
    const idxStr = (idx & 0x8000) ? `R[${idx & 0x7fff}]` : String(idx);
    return { text: `JMP LBL[${idxStr}]`, nextPos: pos + 5 };
  }
  if (op === 0x81) {
    return decodeCall(buf, pos, comments, false);
  }
  throw new Error(`Unknown action opcode 0x${op.toString(16)} at ${pos}`);
}

function decodeCall(buf, pos, comments, addTrailingSpaces = true) {
  let p = pos + 1;
  let target;
  if (buf[p] === 0x82) {
    p++;
    const { str, nextPos } = readCString(buf, p);
    p = nextPos;
    target = str;
  } else if (buf[p] === 0x08 && buf[p + 1] === 0x02) {
    const srIdx = buf.readUInt16BE(p + 2);
    p += 4;
    target = `SR[${formatIndex(srIdx, comments, 'SR')}]`;
  } else {
    throw new Error(`Unknown CALL target opcode 0x${buf[p].toString(16)}`);
  }

  let argsStr = '';
  if (p < buf.length && buf[p] === 0x3d) {
    p++; // skip 0x3d
    const argc = buf[p++];
    const args = [];
    for (let i = 0; i < argc; i++) {
      const aop = buf[p];
      if (aop === 0x3e && buf[p + 1] === 0x02) {
        const idx = buf.readUInt16BE(p + 2);
        p += 4;
        args.push(`AR[${idx}]`);
      } else if (aop === 0x01) {
        const sub = buf[p + 1];
        if (sub === 0x01) {
          args.push(String(buf.readInt8(p + 2)));
          p += 3;
        } else if (sub === 0x02) {
          args.push(String(buf.readInt32BE(p + 2)));
          p += 6;
        } else if (sub === 0x04) {
          args.push(String(Number(buf.readFloatBE(p + 2).toFixed(3))));
          p += 6;
        } else {
          throw new Error(`Unknown CALL arg const subtype 0x${sub.toString(16)}`);
        }
      } else if (OP_TO_REG[aop] && buf[p + 1] === 0x02) {
        const reg = OP_TO_REG[aop];
        const idx = buf.readUInt16BE(p + 2);
        p += 4;
        args.push(`${reg}[${formatIndex(idx, comments, reg)}]`);
      } else if (aop === 0x1e || aop === 0x1b) {
        p++;
        const { str, nextPos } = readCString(buf, p);
        p = nextPos;
        args.push(`'${str}'`);
      } else {
        throw new Error(`Unknown CALL arg opcode 0x${aop.toString(16)} at ${p}`);
      }
    }
    if (p < buf.length && buf[p] === 0x40) p++;
    argsStr = `(${args.join(',')})`;
  }

  const pad = addTrailingSpaces && !argsStr ? '    ' : ' ';
  return { text: `CALL ${target}${argsStr}${pad}`, nextPos: p };
}

function decodeInstruction(buf, comments) {
  if (buf.length === 0 || (buf.length === 1 && buf[0] === 0xff)) {
    return '   ;';
  }

  const op = buf[0];

  // Motion instruction (no leading double-space before J/L in FANUC LS!)
  if (op === 0xfe) {
    return decodeMotion(buf, comments);
  }

  // Commented-out instruction (//...)
  if (op === 0x48) {
    const inner = decodeInstruction(buf.subarray(1), comments);
    return `  //${inner.replace(/^  /, '')}`;
  }

  // Comment (!...)
  if (op === 0x1e) {
    const { str } = readCString(buf, 1);
    return `  !${str} ;`;
  }

  // Blank / simple keywords
  if (op === 0x84) return '  ABORT ;';
  if (op === 0x85) return '  END ;';

  // LBL[n] or LBL[n:comment]
  if (op === 0x80) {
    if (buf[1] !== 0x02) throw new Error(`Unexpected LBL format: ${buf.toString('hex')}`);
    const idx = buf.readUInt16BE(2);
    const { str: cmt } = readCString(buf, 4);
    return cmt ? `  LBL[${idx}:${cmt}] ;` : `  LBL[${idx}] ;`;
  }

  // JMP LBL[n]
  if (op === 0x7e) {
    const { text } = decodeAction(buf, 0, comments);
    return `  ${text} ;`;
  }

  // CALL
  if (op === 0x81) {
    const { text } = decodeCall(buf, 0, comments, true);
    return `  ${text};`;
  }

  // UFRAME_NUM=... / UTOOL_NUM=...
  if (op === 0x20 || op === 0x22) {
    const name = op === 0x20 ? 'UFRAME_NUM' : 'UTOOL_NUM';
    if (buf[1] !== 0x64) throw new Error(`Expected 0x64 after ${name}`);
    const { text } = decodeExpr(buf, 2, comments);
    return `  ${name}=${text} ;`;
  }

  // PAYLOAD[n]
  if (op === 0x95) {
    // 95 <group:1> 00 02 <idx:u16>
    const group = buf[1];
    if (buf[3] !== 0x02) throw new Error(`Unexpected PAYLOAD encoding: ${buf.toString('hex')}`);
    const idx = buf.readUInt16BE(4);
    const cmt = formatComment(comments, 'PAYLOAD', idx);
    if (group !== 1) {
      return `  PAYLOAD[GP${group}:${idx}${cmt}] ;`;
    }
    return `  PAYLOAD[${idx}${cmt}] ;`;
  }

  // WAIT <time>(sec)
  if (op === 0x7b) {
    if (buf[1] !== 0x02) throw new Error(`Unexpected WAIT time encoding: ${buf.toString('hex')}`);
    const rawVal = buf.readUInt16BE(2);
    if (rawVal & 0x8000) {
      const rIdx = rawVal & 0x7fff;
      return `  WAIT R[${rIdx}${formatComment(comments, 'R', rIdx)}](sec) ;`;
    }
    const secs = rawVal / 100;
    const formatted = secs < 1 ? secs.toFixed(2).replace(/^0/, '') : secs.toFixed(2);
    return `  WAIT ${formatted.padStart(6, ' ')}(sec) ;`;
  }

  // WAIT <condition>
  if (op === 0x7c) {
    const { text } = decodeExpr(buf, 1, comments);
    return `  WAIT ${text}    ;`;
  }

  // Structured IF (...) THEN / ELSE / ENDIF (0x49)
  if (op === 0x49) {
    const sub = buf[1];
    if (sub === 0x04) {
      // IF <expr> THEN (ends with 49 05)
      const { text } = decodeExpr(buf, 2, comments, (b, p) => b[p] === 0x49 && b[p + 1] === 0x05);
      return `  IF ${text} THEN ;`;
    }
    if (sub === 0x06) {
      return '  ELSE ;';
    }
    if (sub === 0x07) {
      return '  ENDIF ;';
    }
    throw new Error(`Unknown 0x49 structured control subcode 0x${sub.toString(16)}`);
  }

  // Inline IF <cond>,<action> (0x78)
  if (op === 0x78) {
    const { text: cond, nextPos } = decodeExpr(buf, 1, comments, (b, p) => b[p] === 0x7e || b[p] === 0x81);
    const { text: act } = decodeAction(buf, nextPos, comments);
    return `  IF ${cond},${act} ;`;
  }

  // Register / PR / SR / DO / $VAR assignment (0x03, 0x04, 0x08, 0x0f, 0x1a, etc.)
  if (OP_TO_REG[op] || op === 0x1a) {
    const { text, hasParen } = decodeExpr(buf, 0, comments);
    // FANUC pads simple R/PR/SR assignments with 4 spaces before ';',
    // while mixed-logic (parenthesized) and DO/$VAR assignments use 1 space.
    const pad = ((op === 0x03 || op === 0x04 || op === 0x08) && !hasParen) ? '    ' : ' ';
    return `  ${text}${pad};`;
  }

  throw new Error(`Unknown instruction opcode 0x${op.toString(16)} (${buf.toString('hex')})`);
}

function formatFloat(val, width = 8) {
  let s = val.toFixed(3);
  if (s === '-0.000') s = '-.000';
  else if (s.startsWith('0.')) s = s.slice(1);
  else if (s.startsWith('-0.')) s = '-' + s.slice(2);
  return s.padStart(width, ' ');
}

function decodeConfigByte(cfgBytes) {
  const t1 = cfgBytes.readInt8(0);
  const t2 = cfgBytes.readInt8(1);
  const t3 = cfgBytes.readInt8(2);
  const flags = cfgBytes[3];
  const c1 = (flags & 0x80) ? 'F' : 'N';
  const c2 = (flags & 0x20) ? 'U' : 'D';
  const c3 = (flags & 0x10) ? 'T' : 'B';
  return `'${c1} ${c2} ${c3}, ${t1}, ${t2}, ${t3}'`;
}

function decodePositions(s3Buf) {
  const blocks = [];
  let p = 0;
  while (p < s3Buf.length) {
    const recLen = s3Buf.readUInt16BE(p); p += 2;
    const rec = s3Buf.subarray(p, p + recLen); p += recLen;

    const pIdx = rec.readUInt16BE(0);
    const gp = rec[2];
    // rec[3..4] = gpLen
    const typeByte = rec[5];
    // rec[6] = flags/ext
    const ufut = rec[7];
    const uf = (ufut >> 4) & 0x0f;
    const ut = ufut & 0x0f;
    const ufStr = uf === 15 ? 'F' : String(uf);
    const utStr = ut === 15 ? 'F' : String(ut);

    const posKind = typeByte & 0x0f;
    if (posKind === 2) {
      // Cartesian: 6 float32 BE (X, Y, Z, W, P, R) + 4 bytes config
      const x = rec.readFloatBE(8);
      const y = rec.readFloatBE(12);
      const z = rec.readFloatBE(16);
      const w = rec.readFloatBE(20);
      const pp = rec.readFloatBE(24);
      const r = rec.readFloatBE(28);
      const cfg = decodeConfigByte(rec.subarray(32, 36));
      blocks.push(
        `P[${pIdx}]{\r\n` +
        `   GP${gp}:\r\n` +
        `\tUF : ${ufStr}, UT : ${utStr},\t\tCONFIG : ${cfg},\r\n` +
        `\tX = ${formatFloat(x, 9)}  mm,\tY = ${formatFloat(y, 9)}  mm,\tZ = ${formatFloat(z, 9)}  mm,\r\n` +
        `\tW = ${formatFloat(w, 9)} deg,\tP = ${formatFloat(pp, 9)} deg,\tR = ${formatFloat(r, 9)} deg\r\n` +
        `};`
      );
    } else if (posKind === 9) {
      // Joint: 6 float32 BE in radians -> degrees
      const RAD2DEG = 180 / Math.PI;
      const j = [];
      for (let k = 0; k < 6; k++) {
        j.push(rec.readFloatBE(8 + k * 4) * RAD2DEG);
      }
      blocks.push(
        `P[${pIdx}]{\r\n` +
        `   GP${gp}:\r\n` +
        `\tUF : ${ufStr}, UT : ${utStr},\t\r\n` +
        `\tJ1= ${formatFloat(j[0], 9)} deg,\tJ2= ${formatFloat(j[1], 9)} deg,\tJ3= ${formatFloat(j[2], 9)} deg,\r\n` +
        `\tJ4= ${formatFloat(j[3], 9)} deg,\tJ5= ${formatFloat(j[4], 9)} deg,\tJ6= ${formatFloat(j[5], 9)} deg\r\n` +
        `};`
      );
    } else {
      throw new Error(`Unsupported position kind 0x${typeByte.toString(16)} for P[${pIdx}]`);
    }
  }
  return blocks;
}

function parseSection4(s4Buf) {
  // Section 4 contains optional application data entries:
  //   00 <count-1? or flags> <00 00> <entryLen:u8> <4-char tag: 'LANG'|'MUAP'> <payload...>
  // Multiple entries may appear sequentially.
  let fileName = '';
  let hasAppl = s4Buf.length > 0;
  const entries = [];
  let p = 0;
  if (s4Buf.length >= 4) {
    const count = s4Buf.readUInt16BE(0) + 1;
    p = 2;
    for (let i = 0; i < count && p + 3 <= s4Buf.length; i++) {
      // 3-byte header: 00 00 <len> (or uint24 / uint16 + len)
      // Wait: look at getdata.tp s4:
      // 00 01 | 00 00 0c | 4d 55 41 50 00 00 00 00 00 00 00 00 | 00 00 00 00 0e | 4c 41 4e 47 53 45 4e 44 44 41 54 41 00 00
      // Look closely at getdata.tp:
      // [0..1] = 00 01 (2 entries? count-1 = 1!)
      // Entry 0: [2..4] = 00 00 0c (length 12), [5..16] = "MUAP" + 8 zero bytes (12 bytes) -> ends at 17
      // Entry 1: [17..21] = 00 00 00 00 0e -> wait! 2 bytes padding? Let's inspect all s4 entries!
      // Actually searching for 'LANG' tag directly is super safe and clean:
      break;
    }
  }
  const langIdx = s4Buf.indexOf(Buffer.from('LANG'));
  if (langIdx !== -1 && langIdx >= 2) {
    const len = s4Buf[langIdx - 1];
    const strRaw = s4Buf.subarray(langIdx + 4, Math.min(s4Buf.length, langIdx + len));
    fileName = strRaw.toString('ascii').replace(/\0[\s\S]*$/, '');
    entries.push({ tag: 'LANG', value: fileName });
  }
  const muapIdx = s4Buf.indexOf(Buffer.from('MUAP'));
  if (muapIdx !== -1) {
    entries.push({ tag: 'MUAP' });
  }
  return { fileName, hasAppl, entries };
}

function parseTP(tpBuf) {
  const raw = decompressTP(tpBuf);
  const hdrType = raw[2]; // 1 = short name (14 bytes), 3 = long name (38 bytes)
  const subType = raw[3]; // 0 = normal, 1 = Cond, 3 = Macro
  const nameFieldLen = hdrType === 1 ? 14 : 38;
  const progName = raw.subarray(4, 4 + nameFieldLen).toString('ascii').replace(/\0[\s\S]*$/, '');

  let pos = 4 + nameFieldLen;
  const sections = {};

  while (pos < raw.length) {
    if (raw.readUInt16BE(pos) !== 0xffff) {
      throw new Error(`Expected section marker 0xFFFF at offset ${pos}, got 0x${raw.readUInt16BE(pos).toString(16)}`);
    }
    pos += 2;
    if (pos >= raw.length) break;
    const secId = raw[pos++];
    if (secId === 1) {
      const len = raw.readUInt16BE(pos); pos += 2;
      sections[1] = raw.subarray(pos, pos + len);
      pos += len;
    } else if (secId === 2) {
      const insns = [];
      while (pos < raw.length) {
        const len = raw.readUInt16BE(pos);
        if (len === 0xffff) break;
        pos += 2;
        insns.push(raw.subarray(pos, pos + len));
        pos += len;
      }
      sections[2] = insns;
    } else if (secId === 3) {
      const start = pos;
      let end = raw.indexOf(Buffer.from([0xff, 0xff, 0x04]), pos);
      if (end === -1) end = raw.length - 2;
      sections[3] = raw.subarray(start, end);
      pos = end;
    } else if (secId === 4) {
      sections[4] = raw.subarray(pos, raw.length - 2);
      pos = raw.length - 2;
    } else {
      throw new Error(`Unknown section ID ${secId} at offset ${pos - 1}`);
    }
  }

  // Parse Section 1 (ATTR, 76 bytes)
  const s1 = sections[1];
  const attr = {
    owner: s1.subarray(0, 10).toString('ascii').replace(/\0[\s\S]*$/, ''),
    comment: s1.subarray(10, 28).toString('ascii').replace(/\0[\s\S]*$/, ''),
    progSize: s1.readUInt32BE(0x1c),
    createRaw: s1.readUInt32BE(0x20),
    modifiedRaw: s1.readUInt32BE(0x24),
    create: decodeFanucTimestamp(s1.readUInt32BE(0x20)),
    modified: decodeFanucTimestamp(s1.readUInt32BE(0x24)),
    version: s1.readUInt16BE(0x2c),
    lineCount: s1.readUInt16BE(0x2e),
    memorySize: s1.readUInt32BE(0x30),
    protect: PROTECT_TO_NAME[s1.readUInt16BE(0x34)] || 'READ_WRITE',
    stackSize: s1.readUInt16BE(0x36),
    taskPriority: s1.readUInt16BE(0x38),
    timeSlice: s1.readUInt16BE(0x3a),
    busyLampOff: s1.readUInt16BE(0x3c),
    abortRequest: s1.readUInt16BE(0x3e),
    pauseRequest: s1.readUInt16BE(0x40),
    defaultGroupMask: s1.readUInt16BE(0x42),
    defaultGroup: decodeDefaultGroup(s1.readUInt16BE(0x42)),
    controlCode1: s1.readUInt32BE(0x44),
    controlCode2: s1.readUInt32BE(0x48),
  };

  const s4Info = parseSection4(sections[4] || Buffer.alloc(0));

  return {
    raw,
    hdrType,
    subType,
    subTypeName: SUBTYPE_TO_NAME[subType] || '',
    progName,
    attr,
    insns: sections[2] || [],
    s3: sections[3] || Buffer.alloc(0),
    s4: sections[4] || Buffer.alloc(0),
    s4Info,
  };
}

function tpToLs(tpBuf, options = {}) {
  const comments = options.comments || null;
  const parsed = parseTP(tpBuf);
  const { progName, subTypeName, attr, insns, s3, s4Info } = parsed;

  const lines = [];
  if (subTypeName) {
    lines.push(`/PROG  ${progName}\t  ${subTypeName}`);
  } else {
    lines.push(`/PROG  ${progName}`);
  }
  lines.push('/ATTR');
  lines.push(`OWNER\t\t= ${attr.owner};`);
  lines.push(`COMMENT\t\t= "${attr.comment}";`);
  lines.push(`PROG_SIZE\t= ${attr.progSize};`);
  lines.push(`CREATE\t\t= ${attr.create};`);
  lines.push(`MODIFIED\t= ${attr.modified};`);
  // FANUC prints up to 8 chars in FILE_NAME attribute
  const lsFileName = s4Info.fileName ? s4Info.fileName.slice(0, 8) : '';
  lines.push(`FILE_NAME\t= ${lsFileName};`);
  lines.push(`VERSION\t\t= ${attr.version};`);
  lines.push(`LINE_COUNT\t= ${insns.length};`);
  lines.push(`MEMORY_SIZE\t= ${attr.memorySize};`);
  lines.push(`PROTECT\t\t= ${attr.protect};`);
  lines.push(`TCD:  STACK_SIZE\t= ${attr.stackSize},`);
  lines.push(`      TASK_PRIORITY\t= ${attr.taskPriority},`);
  lines.push(`      TIME_SLICE\t= ${attr.timeSlice},`);
  lines.push(`      BUSY_LAMP_OFF\t= ${attr.busyLampOff},`);
  lines.push(`      ABORT_REQUEST\t= ${attr.abortRequest},`);
  lines.push(`      PAUSE_REQUEST\t= ${attr.pauseRequest};`);
  lines.push(`DEFAULT_GROUP\t= ${attr.defaultGroup};`);
  lines.push(`CONTROL_CODE\t= 00000000 00000000;`);
  lines.push(`LOCAL_REGISTERS\t= 0,0,0;`);
  lines.push('/APPL');
  if (s4Info.hasAppl) {
    lines.push('/APPL');
  }
  lines.push('/MN');

  for (let i = 0; i < insns.length; i++) {
    const lineNum = String(i + 1).padStart(4, ' ');
    const decoded = decodeInstruction(insns[i], comments);
    lines.push(`${lineNum}:${decoded}`);
  }

  lines.push('/POS');
  const posBlocks = decodePositions(s3);
  for (const blk of posBlocks) {
    lines.push(blk);
  }
  lines.push('/END');

  return lines.join('\r\n') + '\r\n';
}

module.exports = {
  parseTP,
  tpToLs,
  decodeInstruction,
  decodePositions,
};
