'use strict';

const { compressTP } = require('./lzss');
const {
  NAME_TO_SUBTYPE,
  NAME_TO_PROTECT,
  REG_TO_OP,
  NAME_TO_KW32,
  CMP_TO_OP,
  ARITH_TO_OP,
  NAME_TO_MTYPE,
  NAME_TO_SPEED_UNIT,
  encodeFanucTimestamp,
  encodeDefaultGroup,
} = require('./constants');

function writeU16(arr, val) {
  arr.push((val >> 8) & 0xff, val & 0xff);
}

function writeI32(arr, val) {
  const b = Buffer.allocUnsafe(4);
  b.writeInt32BE(val, 0);
  arr.push(b[0], b[1], b[2], b[3]);
}

function writeF32(arr, val) {
  const b = Buffer.allocUnsafe(4);
  b.writeFloatBE(val, 0);
  arr.push(b[0], b[1], b[2], b[3]);
}

function writeCString(arr, str) {
  const b = Buffer.from(str, 'ascii');
  for (let i = 0; i < b.length; i++) arr.push(b[i]);
  arr.push(0x00);
}

function encodeIntConstant(arr, num) {
  if (!Number.isInteger(num)) {
    arr.push(0x01, 0x04);
    writeF32(arr, num);
  } else if (num >= -128 && num <= 127) {
    arr.push(0x01, 0x01, num & 0xff);
  } else {
    arr.push(0x01, 0x02);
    writeI32(arr, num);
  }
}

/**
 * Find the closing ']' of a FANUC register reference whose comment may contain
 * nested brackets (e.g., DI[14:CAM[IN]INT'L]=OFF or R[12:TOOL[X]]).
 */
function findClosingBracket(str, openIdx) {
  // First scan until ':' or ']' (handling nested R[...] inside index like LBL[R[160]])
  let depth = 0;
  let i = openIdx;
  while (i < str.length) {
    const ch = str[i];
    if (ch === '[') {
      depth++;
      i++;
    } else if (ch === ']') {
      depth--;
      if (depth === 0) return i;
      i++;
    } else if (ch === ':' && depth === 1) {
      // Comment starts here! Scan until a ']' followed by a valid FANUC delimiter/keyword or end-of-string.
      i++;
      while (i < str.length) {
        if (str[i] === ']') {
          const rest = str.slice(i + 1);
          if (
            rest.length === 0 ||
            /^[=<>+\-*/,);]/.test(rest) ||
            /^(%|mm\/sec|cm\/min|deg\/sec|inch\/min|msec|sec|\(sec\))/.test(rest) ||
            /^\s*(?:$|[=<>+\-*/,);]|(?:AND|OR|THEN|DIV|MOD|FINE|CNT\d*|Offset|Tool_Offset|ACC\d+|TIMEOUT)\b|\d+(?:%|mm\/sec|cm\/min|deg\/sec|inch\/min|msec|sec)|R\[)/.test(rest)
          ) {
            return i;
          }
        }
        i++;
      }
      throw new Error(`Unclosed bracket in: ${str}`);
    } else {
      i++;
    }
  }
  throw new Error(`Unclosed bracket in: ${str}`);
}

/**
 * Parse a FANUC index string: "160", "160:COMMENT", "R[160]", "R[160:CMT]"
 * Returns uint16 (with bit 15 = 0x8000 set for indirect R[...]).
 */
function parseIndexValue(indexBody) {
  const s = indexBody.trim();
  const rMatch = s.match(/^R\[(\d+)(?::.*)?\]$/);
  if (rMatch) {
    return 0x8000 | (parseInt(rMatch[1], 10) & 0x7fff);
  }
  const nMatch = s.match(/^(\d+)(?::[\s\S]*)?$/);
  if (nMatch) {
    return parseInt(nMatch[1], 10) & 0x7fff;
  }
  throw new Error(`Cannot parse index: "${indexBody}"`);
}

/**
 * Encode a FANUC expression (RHS of assignment, condition in IF/WAIT, etc.).
 * `mode`: 'assign' (uses 0x64 for '=') or 'cond' (uses 0x6b for '=').
 */
function encodeExpr(exprStr, mode = 'cond') {
  const out = [];
  const s = exprStr.trim();
  let i = 0;
  let seenAssign = mode !== 'assign';

  while (i < s.length) {
    if (/\s/.test(s[i])) {
      i++;
      continue;
    }

    // Parentheses — special case: negative literal in parens like (-650) or (-120)
    if (s[i] === '(') {
      const negLit = s.slice(i).match(/^\((-\d+(?:\.\d+)?)\)/);
      if (negLit) {
        encodeIntConstant(out, Number(negLit[1]));
        i += negLit[0].length;
        continue;
      }
      out.push(0x73);
      i++;
      continue;
    }
    if (s[i] === ')') {
      out.push(0x74);
      i++;
      continue;
    }

    // Two-character comparison operators
    const two = s.slice(i, i + 2);
    if (two === '<>' || two === '<=' || two === '>=') {
      out.push(CMP_TO_OP[two]);
      i += 2;
      continue;
    }

    // Single-character operators
    if (s[i] === '=') {
      if (!seenAssign) {
        out.push(0x64);
        seenAssign = true;
      } else {
        out.push(0x6b);
      }
      i++;
      continue;
    }
    if (s[i] === '<' || s[i] === '>') {
      out.push(CMP_TO_OP[s[i]]);
      i++;
      continue;
    }
    if (s[i] === '+' || s[i] === '*' || s[i] === '/') {
      out.push(ARITH_TO_OP[s[i]]);
      i++;
      continue;
    }
    if (s[i] === '-') {
      // Distinguish unary negative number vs binary subtraction
      const prevIsValue = out.length > 0 && (
        // After ')' or after an operand/constant, '-' is subtraction
        s.slice(0, i).trimEnd().endsWith(']') ||
        s.slice(0, i).trimEnd().endsWith(')') ||
        /\d$/.test(s.slice(0, i).trimEnd())
      );
      if (!prevIsValue) {
        const numMatch = s.slice(i).match(/^-\d+(?:\.\d+)?/);
        if (numMatch) {
          encodeIntConstant(out, Number(numMatch[0]));
          i += numMatch[0].length;
          continue;
        }
      }
      out.push(ARITH_TO_OP['-']);
      i++;
      continue;
    }

    // System variable ($...)
    if (s[i] === '$') {
      const m = s.slice(i).match(/^\$[A-Za-z0-9_.$[\]]+/);
      if (!m) throw new Error(`Invalid system variable at "${s.slice(i)}"`);
      out.push(0x1a);
      writeCString(out, m[0]);
      i += m[0].length;
      continue;
    }

    // Numeric literal
    if (/\d/.test(s[i])) {
      const m = s.slice(i).match(/^\d+(?:\.\d+)?/);
      encodeIntConstant(out, Number(m[0]));
      i += m[0].length;
      continue;
    }

    // Identifiers / Keywords / Registers
    const idMatch = s.slice(i).match(/^[A-Za-z_][A-Za-z0-9_]*/);
    if (idMatch) {
      const word = idMatch[0];
      const afterWord = i + word.length;

      // Logical / arithmetic keywords
      if (word === 'AND') { out.push(0x71); i = afterWord; continue; }
      if (word === 'OR') { out.push(0x72); i = afterWord; continue; }
      if (word === 'DIV') { out.push(0x69); i = afterWord; continue; }
      if (word === 'MOD') { out.push(0x6a); i = afterWord; continue; }

      // Keyword constants (ON, OFF, LPOS, JPOS)
      if (NAME_TO_KW32[word] !== undefined) {
        out.push(0x32, NAME_TO_KW32[word]);
        i = afterWord;
        continue;
      }

      // Register / I/O with bracketed index
      if (REG_TO_OP[word] !== undefined && s[afterWord] === '[') {
        const closeIdx = findClosingBracket(s, afterWord);
        const inside = s.slice(afterWord + 1, closeIdx);
        out.push(REG_TO_OP[word]);

        if (word === 'PR') {
          // Check for PR[i,j] or PR[i,j:comment]
          // Split index part before comment ':'
          const colonIdx = findIndexColon(inside);
          const idxPart = colonIdx === -1 ? inside : inside.slice(0, colonIdx);
          const commaIdx = idxPart.indexOf(',');
          if (commaIdx !== -1) {
            const idx1 = parseIndexValue(idxPart.slice(0, commaIdx));
            const idx2 = parseIndexValue(idxPart.slice(commaIdx + 1));
            out.push(0x02); writeU16(out, idx1);
            out.push(0x02); writeU16(out, idx2);
          } else {
            const idx1 = parseIndexValue(idxPart);
            out.push(0x02); writeU16(out, idx1);
          }
        } else {
          const idx = parseIndexValue(inside);
          out.push(0x02); writeU16(out, idx);
        }

        i = closeIdx + 1;
        continue;
      }

      throw new Error(`Unknown identifier "${word}" in expression "${s}"`);
    }

    throw new Error(`Unexpected character "${s[i]}" at position ${i} in "${s}"`);
  }

  return out;
}

function findIndexColon(inside) {
  let depth = 0;
  for (let i = 0; i < inside.length; i++) {
    if (inside[i] === '[') depth++;
    else if (inside[i] === ']') depth--;
    else if (inside[i] === ':' && depth === 0) return i;
  }
  return -1;
}

function encodeCallAction(str) {
  // CALL PROG_NAME or CALL PROG_NAME(arg1,arg2,...) or CALL SR[1]
  const s = str.replace(/^CALL\s+/, '').trim();
  const out = [0x81];

  if (s.startsWith('SR[')) {
    const closeIdx = findClosingBracket(s, 2);
    const idx = parseIndexValue(s.slice(3, closeIdx));
    out.push(0x08, 0x02);
    writeU16(out, idx);
    return out;
  }

  const parenIdx = s.indexOf('(');
  const progName = (parenIdx === -1 ? s : s.slice(0, parenIdx)).trim();
  out.push(0x82);
  writeCString(out, progName);

  if (parenIdx !== -1) {
    const closeParen = s.lastIndexOf(')');
    const argsStr = s.slice(parenIdx + 1, closeParen).trim();
    const args = argsStr.length === 0 ? [] : splitCallArgs(argsStr);
    out.push(0x3d, args.length);
    for (const rawArg of args) {
      const arg = rawArg.trim();
      if (/^AR\[/.test(arg)) {
        const closeIdx = findClosingBracket(arg, 2);
        const idx = parseIndexValue(arg.slice(3, closeIdx));
        out.push(0x3e, 0x02);
        writeU16(out, idx);
      } else if (/^-?\d+(?:\.\d+)?$/.test(arg)) {
        encodeIntConstant(out, Number(arg));
      } else if (/^'(.*)'$/.test(arg)) {
        const strVal = arg.slice(1, -1);
        out.push(0x1e);
        writeCString(out, strVal);
      } else {
        const m = arg.match(/^([A-Za-z]+)\[/);
        if (m && REG_TO_OP[m[1]] !== undefined) {
          const closeIdx = findClosingBracket(arg, m[1].length);
          const idx = parseIndexValue(arg.slice(m[1].length + 1, closeIdx));
          out.push(REG_TO_OP[m[1]], 0x02);
          writeU16(out, idx);
        } else {
          throw new Error(`Unsupported CALL argument: "${arg}"`);
        }
      }
    }
    out.push(0x40);
  }

  return out;
}

function splitCallArgs(str) {
  const args = [];
  let cur = '';
  let depth = 0;
  let inQuote = false;
  for (let i = 0; i < str.length; i++) {
    const ch = str[i];
    if (ch === "'") {
      inQuote = !inQuote;
      cur += ch;
    } else if (!inQuote && ch === '[') {
      depth++;
      cur += ch;
    } else if (!inQuote && ch === ']') {
      depth--;
      cur += ch;
    } else if (!inQuote && depth === 0 && ch === ',') {
      args.push(cur);
      cur = '';
    } else {
      cur += ch;
    }
  }
  if (cur.length > 0) args.push(cur);
  return args;
}

function encodeJmpAction(str) {
  const m = str.match(/^JMP\s+LBL\[/);
  if (!m) throw new Error(`Invalid JMP syntax: "${str}"`);
  const openIdx = str.indexOf('[');
  const closeIdx = findClosingBracket(str, openIdx);
  const idx = parseIndexValue(str.slice(openIdx + 1, closeIdx));
  const out = [0x7e, 0x7f, 0x02];
  writeU16(out, idx);
  return out;
}

function encodeMotion(str) {
  // e.g. "J P[1] 100% CNT50" or "L P[3] 2000mm/sec CNT50 Offset,PR[17:Z+300]"
  // or "L P[3] R[10:VAR SPEED]mm/sec FINE"
  let i = 0;
  const s = str.trim();
  const mtypeCh = s[0];
  const mtype = NAME_TO_MTYPE[mtypeCh];
  if (!mtype) throw new Error(`Unknown motion type in "${s}"`);
  i = 1;
  while (i < s.length && /\s/.test(s[i])) i++;

  // Position target: P[...] or PR[...]
  let ptype;
  let pidx;
  if (s.startsWith('PR[', i)) {
    const closeIdx = findClosingBracket(s, i + 2);
    const inside = s.slice(i + 3, closeIdx);
    const val = parseIndexValue(inside);
    if (val & 0x8000) {
      ptype = 0x03;
      pidx = val & 0x7fff;
    } else {
      ptype = 0x01;
      pidx = val;
    }
    i = closeIdx + 1;
  } else if (s.startsWith('P[', i)) {
    const closeIdx = findClosingBracket(s, i + 1);
    const inside = s.slice(i + 2, closeIdx);
    const val = parseIndexValue(inside);
    if (val & 0x8000) {
      ptype = 0x02;
      pidx = val & 0x7fff;
    } else {
      ptype = 0x00;
      pidx = val;
    }
    i = closeIdx + 1;
  } else {
    throw new Error(`Expected P[...] or PR[...] in motion: "${s}"`);
  }

  while (i < s.length && /\s/.test(s[i])) i++;

  // Speed: either R[n:...]unit or <num>unit
  let speedVal;
  let speedIndirect = false;
  if (s.startsWith('R[', i)) {
    const closeIdx = findClosingBracket(s, i + 1);
    speedVal = parseIndexValue(s.slice(i + 2, closeIdx)) & 0x7fff;
    speedIndirect = true;
    i = closeIdx + 1;
  } else {
    const sm = s.slice(i).match(/^(\d+)/);
    if (!sm) throw new Error(`Expected speed in motion: "${s.slice(i)}"`);
    speedVal = parseInt(sm[1], 10);
    i += sm[0].length;
  }

  const unitMatch = s.slice(i).match(/^(%|mm\/sec|cm\/min|deg\/sec|inch\/min|msec|sec)/);
  if (!unitMatch) throw new Error(`Expected speed unit in motion: "${s.slice(i)}"`);
  const speedUnitByte = NAME_TO_SPEED_UNIT[unitMatch[1]] | (speedIndirect ? 0x40 : 0x00);
  i += unitMatch[0].length;

  while (i < s.length && /\s/.test(s[i])) i++;

  // Termination: FINE or CNT<n> or CNT R[n]
  let termType;
  let termVal;
  if (s.startsWith('FINE', i)) {
    termType = 0x00;
    termVal = 0x00;
    i += 4;
  } else if (s.startsWith('CNT', i)) {
    i += 3;
    const cm = s.slice(i).match(/^(\d+)/);
    if (cm) {
      termType = 0x80;
      termVal = parseInt(cm[1], 10);
      i += cm[0].length;
    } else {
      while (i < s.length && /\s/.test(s[i])) i++;
      if (s.startsWith('R[', i)) {
        const closeIdx = findClosingBracket(s, i + 1);
        termType = 0xc0;
        termVal = parseIndexValue(s.slice(i + 2, closeIdx)) & 0x7fff;
        i = closeIdx + 1;
      } else {
        throw new Error(`Invalid CNT value in "${s}"`);
      }
    }
  } else {
    throw new Error(`Expected FINE or CNT in motion: "${s.slice(i)}"`);
  }

  const out = [0xfe, mtype, ptype];
  writeU16(out, pidx);
  writeU16(out, speedVal);
  out.push(speedUnitByte, termType, termVal);

  // Motion options
  while (i < s.length) {
    while (i < s.length && /\s/.test(s[i])) i++;
    if (i >= s.length) break;

    if (s.startsWith('Offset,PR[', i)) {
      const openIdx = i + 'Offset,PR'.length;
      const closeIdx = findClosingBracket(s, openIdx);
      const prIdx = parseIndexValue(s.slice(openIdx + 1, closeIdx));
      out.push(0xcd, 0x04, 0x02);
      writeU16(out, prIdx);
      i = closeIdx + 1;
    } else if (s.startsWith('Tool_Offset,PR[', i)) {
      const openIdx = i + 'Tool_Offset,PR'.length;
      const closeIdx = findClosingBracket(s, openIdx);
      const prIdx = parseIndexValue(s.slice(openIdx + 1, closeIdx));
      out.push(0xdb, 0x04, 0x02);
      writeU16(out, prIdx);
      i = closeIdx + 1;
    } else if (s.startsWith('ACC', i)) {
      const am = s.slice(i).match(/^ACC(\d+)/);
      if (!am) throw new Error(`Invalid ACC option in "${s.slice(i)}"`);
      out.push(0xc9);
      writeU16(out, parseInt(am[1], 10));
      i += am[0].length;
    } else {
      throw new Error(`Unsupported motion option at "${s.slice(i)}" in "${s}"`);
    }
  }

  return out;
}

function encodeInstruction(rawBody) {
  // Strip trailing ';' and outer whitespace
  const body = rawBody.replace(/;\s*$/, '').trim();

  // Blank line
  if (body.length === 0) {
    return Buffer.from([0xff]);
  }

  // Commented-out instruction (//...)
  if (body.startsWith('//')) {
    const inner = encodeInstruction(body.slice(2));
    return Buffer.concat([Buffer.from([0x48]), inner]);
  }

  // Comment (!...) — preserve exact trailing spaces before ' ;'!
  // Note: in LS format, `   1:  !Get Data Macro ;` has ` !Get Data Macro ` -> strip only the single space before `;`
  if (/^\s*!/.test(rawBody)) {
    const bangIdx = rawBody.indexOf('!');
    const semiIdx = rawBody.lastIndexOf(';');
    let text = semiIdx !== -1 ? rawBody.slice(bangIdx + 1, semiIdx) : rawBody.slice(bangIdx + 1);
    if (text.endsWith(' ')) text = text.slice(0, -1);
    const out = [0x1e];
    writeCString(out, text);
    return Buffer.from(out);
  }

  // Motion (J / L / C / A followed by space and P[ or PR[)
  if (/^[JLCA]\s+P(?:R)?\[/.test(body)) {
    return Buffer.from(encodeMotion(body));
  }

  // Simple keywords
  if (body === 'ABORT') return Buffer.from([0x84]);
  if (body === 'END') return Buffer.from([0x85]);
  if (body === 'ELSE') return Buffer.from([0x49, 0x06]);
  if (body === 'ENDIF') return Buffer.from([0x49, 0x07]);

  // LBL[n] or LBL[n:comment]
  if (body.startsWith('LBL[')) {
    const closeIdx = findClosingBracket(body, 3);
    const inside = body.slice(4, closeIdx);
    const colonIdx = inside.indexOf(':');
    const idx = parseInt(colonIdx === -1 ? inside : inside.slice(0, colonIdx), 10);
    const cmt = colonIdx === -1 ? '' : inside.slice(colonIdx + 1);
    const out = [0x80, 0x02];
    writeU16(out, idx);
    writeCString(out, cmt);
    return Buffer.from(out);
  }

  // JMP LBL[...]
  if (/^JMP\s+LBL\[/.test(body)) {
    return Buffer.from(encodeJmpAction(body));
  }

  // CALL ...
  if (/^CALL\s+/.test(body)) {
    return Buffer.from(encodeCallAction(body));
  }

  // UFRAME_NUM=... / UTOOL_NUM=...
  if (body.startsWith('UFRAME_NUM=')) {
    return Buffer.from([0x20, 0x64, ...encodeExpr(body.slice('UFRAME_NUM='.length), 'cond')]);
  }
  if (body.startsWith('UTOOL_NUM=')) {
    return Buffer.from([0x22, 0x64, ...encodeExpr(body.slice('UTOOL_NUM='.length), 'cond')]);
  }

  // PAYLOAD[n:...] or PAYLOAD[GPg:n:...]
  if (body.startsWith('PAYLOAD[')) {
    const closeIdx = findClosingBracket(body, 7);
    const inside = body.slice(8, closeIdx);
    let group = 1;
    let rest = inside;
    const gm = rest.match(/^GP(\d+):([\s\S]*)$/);
    if (gm) {
      group = parseInt(gm[1], 10);
      rest = gm[2];
    }
    const idx = parseIndexValue(rest);
    const out = [0x95, group, 0x00, 0x02];
    writeU16(out, idx);
    return Buffer.from(out);
  }

  // WAIT ...
  if (/^WAIT\s+/.test(body)) {
    const rest = body.replace(/^WAIT\s+/, '').trim();
    // WAIT .50(sec) or WAIT 1.00(sec) or WAIT R[1](sec)
    const timeMatch = rest.match(/^(\d*\.\d+|\d+)\s*\(sec\)$/);
    if (timeMatch) {
      const centisecs = Math.round(parseFloat(timeMatch[1]) * 100);
      const out = [0x7b, 0x02];
      writeU16(out, centisecs);
      return Buffer.from(out);
    }
    const rTimeMatch = rest.match(/^R\[(.*)\]\s*\(sec\)$/);
    if (rTimeMatch) {
      const idx = parseIndexValue(rTimeMatch[1]);
      const out = [0x7b, 0x02];
      writeU16(out, 0x8000 | (idx & 0x7fff));
      return Buffer.from(out);
    }
    // WAIT <condition>
    return Buffer.from([0x7c, ...encodeExpr(rest, 'cond')]);
  }

  // Structured IF (...) THEN
  if (/^IF\s+[\s\S]+\s+THEN$/.test(body)) {
    const cond = body.replace(/^IF\s+/, '').replace(/\s+THEN$/, '').trim();
    return Buffer.from([0x49, 0x04, ...encodeExpr(cond, 'cond'), 0x49, 0x05]);
  }

  // Inline IF <cond>,<action>
  if (/^IF\s+/.test(body)) {
    const rest = body.replace(/^IF\s+/, '');
    // Find comma outside brackets separating condition and action (JMP LBL[...] or CALL ...)
    const splitIdx = findIfActionComma(rest);
    if (splitIdx === -1) {
      throw new Error(`Cannot find action comma in IF statement: "${body}"`);
    }
    const cond = rest.slice(0, splitIdx).trim();
    const act = rest.slice(splitIdx + 1).trim();
    let actBytes;
    if (/^JMP\s+LBL\[/.test(act)) {
      actBytes = encodeJmpAction(act);
    } else if (/^CALL\s+/.test(act)) {
      actBytes = encodeCallAction(act);
    } else {
      throw new Error(`Unsupported IF action: "${act}"`);
    }
    return Buffer.from([0x78, ...encodeExpr(cond, 'cond'), ...actBytes]);
  }

  // Assignment (R[...]=..., PR[...]=..., SR[...]=..., DO[...]=..., $VAR=...)
  return Buffer.from(encodeExpr(body, 'assign'));
}

function findIfActionComma(str) {
  let i = 0;
  while (i < str.length) {
    if (str[i] === '[') {
      i = findClosingBracket(str, i) + 1;
      continue;
    }
    if (str[i] === ',') {
      const after = str.slice(i + 1).trim();
      if (/^(JMP\s+LBL|CALL\s+)/.test(after)) return i;
    }
    i++;
  }
  return -1;
}

function encodeConfig(cfgStr) {
  // e.g. "'N U T, 0, 0, 0'"
  const m = cfgStr.match(/'\s*([FN])\s+([UD])\s+([TB])\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*,\s*(-?\d+)\s*'/);
  if (!m) throw new Error(`Invalid CONFIG: ${cfgStr}`);
  let flags = 0x00;
  if (m[1] === 'F') flags |= 0x80;
  if (m[2] === 'U') flags |= 0x20;
  if (m[3] === 'T') flags |= 0x10;
  const b = Buffer.alloc(4);
  b.writeInt8(parseInt(m[4], 10), 0);
  b.writeInt8(parseInt(m[5], 10), 1);
  b.writeInt8(parseInt(m[6], 10), 2);
  b[3] = flags;
  return b;
}

function encodePositions(posText) {
  const chunks = [];
  const blockRe = /P\[(\d+)(?::"[^"]*")?\]\{([\s\S]*?)\};/g;
  let m;
  while ((m = blockRe.exec(posText)) !== null) {
    const pIdx = parseInt(m[1], 10);
    const body = m[2];
    const gpMatch = body.match(/GP(\d+)\s*:/);
    const gp = gpMatch ? parseInt(gpMatch[1], 10) : 1;

    const ufutMatch = body.match(/UF\s*:\s*(\d+|F)\s*,\s*UT\s*:\s*(\d+|F)/);
    const uf = ufutMatch ? (ufutMatch[1] === 'F' ? 15 : parseInt(ufutMatch[1], 10)) : 0;
    const ut = ufutMatch ? (ufutMatch[2] === 'F' ? 15 : parseInt(ufutMatch[2], 10)) : 1;
    const ufutByte = ((uf & 0x0f) << 4) | (ut & 0x0f);

    const cfgMatch = body.match(/CONFIG\s*:\s*('[^']*')/);
    if (cfgMatch) {
      // Cartesian
      const getVal = (axis) => {
        const am = body.match(new RegExp(`\\b${axis}\\s*=\\s*(-?\\d*\\.\\d+|-?\\d+)\\s*(?:mm|deg)`));
        if (!am) throw new Error(`Missing axis ${axis} in P[${pIdx}]`);
        return parseFloat(am[1]);
      };
      const out = [];
      writeU16(out, 36); // recLen
      writeU16(out, pIdx);
      out.push(gp);
      writeU16(out, 32); // gpLen
      out.push(0x12, 0x00, ufutByte);
      writeF32(out, getVal('X'));
      writeF32(out, getVal('Y'));
      writeF32(out, getVal('Z'));
      writeF32(out, getVal('W'));
      writeF32(out, getVal('P'));
      writeF32(out, getVal('R'));
      const cfg = encodeConfig(cfgMatch[1]);
      out.push(cfg[0], cfg[1], cfg[2], cfg[3]);
      chunks.push(Buffer.from(out));
    } else if (/\bJ1\s*=/.test(body)) {
      // Joint (degrees -> radians)
      const DEG2RAD = Math.PI / 180;
      const out = [];
      writeU16(out, 32); // recLen
      writeU16(out, pIdx);
      out.push(gp);
      writeU16(out, 28); // gpLen
      out.push(0x19, 0x30, ufutByte);
      for (let k = 1; k <= 6; k++) {
        const jm = body.match(new RegExp(`\\bJ${k}\\s*=\\s*(-?\\d*\\.\\d+|-?\\d+)\\s*deg`));
        if (!jm) throw new Error(`Missing J${k} in P[${pIdx}]`);
        writeF32(out, parseFloat(jm[1]) * DEG2RAD);
      }
      chunks.push(Buffer.from(out));
    } else {
      throw new Error(`Unrecognized position format for P[${pIdx}]`);
    }
  }
  return Buffer.concat(chunks);
}

function encodeSection4(fileName) {
  if (!fileName) return Buffer.alloc(0);
  // Format: 00 00 00 00 <len:u8> "LANG" <fileName> \0 [padding to even length]
  const nameBuf = Buffer.from(fileName, 'ascii');
  // Look at real FANUC samples:
  // TEST (4): 0000 0000 0a 4c414e47 54455354 00 00 -> len=10 (4+4+2), total 15 bytes
  // GRIPPER_ON (10): 0000 0000 10 4c414e47 475249505045525f4f4e 00 00 -> len=16 (4+10+2), total 21 bytes
  // JOB_CAM_SWAGING (15): 0000 0000 14 4c414e47 4a4f425f43414d5f53574147494e47 00 -> len=20 (4+15+1), total 25 bytes
  // Notice len is ALWAYS even: 4 + nameLen + (1 if odd else 2)!
  const padNulls = (nameBuf.length % 2 === 1) ? 1 : 2;
  const entryLen = 4 + nameBuf.length + padNulls;
  const out = Buffer.alloc(5 + entryLen, 0);
  out[4] = entryLen;
  out.write('LANG', 5, 'ascii');
  nameBuf.copy(out, 9);
  return out;
}

function parseLsText(lsText) {
  const lines = lsText.split(/\r?\n/);

  // 1. /PROG line
  const progIdx = lines.findIndex(l => l.trim().startsWith('/PROG'));
  if (progIdx === -1) throw new Error('Missing /PROG header in .ls file');
  const progRest = lines[progIdx].replace(/^\s*\/PROG\s+/, '').trim();
  const progTokens = progRest.split(/\s+/);
  const progName = progTokens[0];
  const subTypeName = progTokens[1] || '';

  // 2. Locate section indices
  const attrIdx = lines.findIndex(l => l.trim() === '/ATTR');
  const applIdx = lines.findIndex(l => l.trim() === '/APPL');
  const mnIdx = lines.findIndex(l => l.trim() === '/MN');
  const posIdx = lines.findIndex(l => l.trim() === '/POS');
  const endIdx = lines.findIndex(l => l.trim() === '/END');

  if (mnIdx === -1) throw new Error('Missing /MN section in .ls file');

  // 3. Parse /ATTR
  const attrEnd = applIdx !== -1 ? applIdx : mnIdx;
  const attrText = attrIdx !== -1 ? lines.slice(attrIdx + 1, attrEnd).join('\n') : '';

  const getAttr = (key, def = '') => {
    const m = attrText.match(new RegExp(`^\\s*${key}\\s*=\\s*([^;]*);`, 'm'));
    return m ? m[1].trim() : def;
  };
  const getTcd = (key, def = 0) => {
    const m = attrText.match(new RegExp(`${key}\\s*=\\s*(\\d+)`));
    return m ? parseInt(m[1], 10) : def;
  };

  const commentRaw = getAttr('COMMENT', '""');
  const comment = commentRaw.replace(/^"/, '').replace(/"$/, '');

  const attr = {
    owner: getAttr('OWNER', 'MNEDITOR'),
    comment,
    progSize: parseInt(getAttr('PROG_SIZE', '0'), 10) || 0,
    create: getAttr('CREATE', ''),
    modified: getAttr('MODIFIED', ''),
    fileName: getAttr('FILE_NAME', ''),
    version: parseInt(getAttr('VERSION', '0'), 10) || 0,
    lineCount: parseInt(getAttr('LINE_COUNT', '0'), 10) || 0,
    memorySize: parseInt(getAttr('MEMORY_SIZE', '0'), 10) || 0,
    protect: getAttr('PROTECT', 'READ_WRITE'),
    stackSize: getTcd('STACK_SIZE', 0),
    taskPriority: getTcd('TASK_PRIORITY', 50),
    timeSlice: getTcd('TIME_SLICE', 0),
    busyLampOff: getTcd('BUSY_LAMP_OFF', 0),
    abortRequest: getTcd('ABORT_REQUEST', 0),
    pauseRequest: getTcd('PAUSE_REQUEST', 0),
    defaultGroup: getAttr('DEFAULT_GROUP', '1,*,*,*,*'),
  };

  // 4. Parse /MN lines (joining any continuation lines)
  const mnEnd = posIdx !== -1 ? posIdx : (endIdx !== -1 ? endIdx : lines.length);
  const mnLines = [];
  for (let i = mnIdx + 1; i < mnEnd; i++) {
    const line = lines[i];
    const lm = line.match(/^\s*\d+:(.*)$/);
    if (lm) {
      mnLines.push(lm[1]);
    } else if (mnLines.length > 0 && line.trim().length > 0) {
      mnLines[mnLines.length - 1] += ' ' + line.trim();
    }
  }

  // 5. Parse /POS
  const posEnd = endIdx !== -1 ? endIdx : lines.length;
  const posText = posIdx !== -1 ? lines.slice(posIdx + 1, posEnd).join('\n') : '';

  return { progName, subTypeName, attr, mnLines, posText };
}

function lsToRawTp(lsText, options = {}) {
  const { progName, subTypeName, attr, mnLines, posText } = parseLsText(lsText);

  // Encode instructions (Section 2)
  const insnBufs = mnLines.map((line, idx) => {
    try {
      return encodeInstruction(line);
    } catch (err) {
      throw new Error(`Line ${idx + 1} (${line.trim()}): ${err.message}`);
    }
  });

  const s2Chunks = [];
  for (const ib of insnBufs) {
    const lenBuf = Buffer.allocUnsafe(2);
    lenBuf.writeUInt16BE(ib.length, 0);
    s2Chunks.push(lenBuf, ib);
  }
  const s2Buf = Buffer.concat(s2Chunks);

  // Encode positions (Section 3)
  const s3Buf = encodePositions(posText);

  // Encode Section 4 (APPL / LANG)
  const s4Buf = encodeSection4(options.fileName !== undefined ? options.fileName : attr.fileName);

  // Header (4 bytes + 14 or 38 bytes program name)
  const useLongName = options.longName !== undefined ? options.longName : (progName.length > 8);
  const hdrType = useLongName ? 0x03 : 0x01;
  const subType = NAME_TO_SUBTYPE[subTypeName] ?? 0x00;
  const nameFieldLen = useLongName ? 38 : 14;
  const headerBuf = Buffer.alloc(4 + nameFieldLen, 0);
  headerBuf[2] = hdrType;
  headerBuf[3] = subType;
  headerBuf.write(progName.slice(0, nameFieldLen - 2), 4, 'ascii');

  // Section 1 (ATTR, 76 bytes)
  const s1 = Buffer.alloc(76, 0);
  s1.write(attr.owner.slice(0, 8), 0, 'ascii');
  s1.write(attr.comment.slice(0, 16), 10, 'ascii');

  // Compute default PROG_SIZE / MEMORY_SIZE if omitted in source .ls
  const estProgSize = attr.progSize || (132 + s2Buf.length + s3Buf.length + s4Buf.length + insnBufs.length * 4);
  const estMemSize = attr.memorySize || (estProgSize + 360);
  s1.writeUInt32BE(estProgSize, 0x1c);

  const nowTs = () => {
    const d = new Date();
    return (
      (((d.getFullYear() - 1980) & 0x7f) << 25) |
      (((d.getMonth() + 1) & 0x0f) << 21) |
      ((d.getDate() & 0x1f) << 16) |
      ((d.getHours() & 0x1f) << 11) |
      ((d.getMinutes() & 0x3f) << 5) |
      (Math.floor(d.getSeconds() / 2) & 0x1f)
    ) >>> 0;
  };
  s1.writeUInt32BE(attr.create ? encodeFanucTimestamp(attr.create) : nowTs(), 0x20);
  s1.writeUInt32BE(attr.modified ? encodeFanucTimestamp(attr.modified) : nowTs(), 0x24);
  s1.writeUInt16BE(attr.version, 0x2c);
  s1.writeUInt16BE(insnBufs.length, 0x2e);
  s1.writeUInt32BE(estMemSize, 0x30);
  s1.writeUInt16BE(NAME_TO_PROTECT[attr.protect] ?? 0x0001, 0x34);
  s1.writeUInt16BE(attr.stackSize, 0x36);
  s1.writeUInt16BE(attr.taskPriority, 0x38);
  s1.writeUInt16BE(attr.timeSlice, 0x3a);
  s1.writeUInt16BE(attr.busyLampOff, 0x3c);
  s1.writeUInt16BE(attr.abortRequest, 0x3e);
  s1.writeUInt16BE(attr.pauseRequest, 0x40);
  s1.writeUInt16BE(encodeDefaultGroup(attr.defaultGroup), 0x42);
  s1.writeUInt32BE(0x00000000, 0x44);
  s1.writeUInt32BE(0x01000000, 0x48);

  return Buffer.concat([
    headerBuf,
    Buffer.from([0xff, 0xff, 0x01, 0x00, 0x4c]),
    s1,
    Buffer.from([0xff, 0xff, 0x02]),
    s2Buf,
    Buffer.from([0xff, 0xff, 0x03]),
    s3Buf,
    Buffer.from([0xff, 0xff, 0x04]),
    s4Buf,
    Buffer.from([0xff, 0xff]),
  ]);
}

function lsToTp(lsText, options = {}) {
  const raw = lsToRawTp(lsText, options);
  if (options.uncompressed) return raw;
  return compressTP(raw);
}

module.exports = {
  parseLsText,
  encodeInstruction,
  encodePositions,
  lsToRawTp,
  lsToTp,
};
