'use strict';

const fs = require('fs');
const path = require('path');
const {
  decompressTP,
  compressTP,
  parseTP,
  tpToLs,
  lsToTp,
  lsToRawTp,
  loadCommentsFromDir,
} = require('../src');

const sampleDir = process.argv[2];
if (!sampleDir || !fs.existsSync(sampleDir)) {
  console.error('Usage: node test/verify.js <fanuc_backup_dir_with_tp_and_ls_files>');
  process.exit(1);
}

const tpFiles = fs.readdirSync(sampleDir).filter(f => f.endsWith('.tp')).sort();
const comments = loadCommentsFromDir(sampleDir);

console.log(`Verifying ${tpFiles.length} FANUC (TP, LS) pairs in: ${sampleDir}\n`);

let lzssOk = 0;
let attrOk = 0;
let totalInsns = 0;
let insnsExact = 0;
let insnDiffs = [];
let totalPos = 0;
let posOk = 0;
let posDiffs = [];
let tp2lsFilesExact = 0;
let tp2lsLineDiffs = [];
let roundTripInsnsExact = 0;

for (const f of tpFiles) {
  const origTpBuf = fs.readFileSync(path.join(sampleDir, f));
  const origLsText = fs.readFileSync(path.join(sampleDir, f.replace(/\.tp$/, '.ls')), 'utf8');
  const origParsed = parseTP(origTpBuf);

  // 1. LZSS compress -> decompress exactness
  const recomp = compressTP(origParsed.raw);
  const redecomp = decompressTP(recomp);
  if (redecomp.equals(origParsed.raw)) {
    lzssOk++;
  } else {
    console.error(`[LZSS FAIL] ${f}`);
  }

  // 2. LS -> TP compilation check
  const compiledRaw = lsToRawTp(origLsText, { longName: origParsed.hdrType === 3 });
  const compiledParsed = parseTP(compiledRaw);

  // Check Section 1 (ATTR, 76 bytes)
  const origS1Off = 4 + (origParsed.hdrType === 1 ? 14 : 38) + 5;
  const origS1 = origParsed.raw.subarray(origS1Off, origS1Off + 76);
  const compS1 = compiledRaw.subarray(origS1Off, origS1Off + 76);
  if (origS1.equals(compS1)) {
    attrOk++;
  } else {
    console.error(`[ATTR DIFF] ${f}`);
    console.error('  orig:', origS1.toString('hex'));
    console.error('  comp:', compS1.toString('hex'));
  }

  // Check Section 2 (MN instructions byte-for-byte)
  if (origParsed.insns.length !== compiledParsed.insns.length) {
    console.error(`[INSN COUNT DIFF] ${f}: orig=${origParsed.insns.length} comp=${compiledParsed.insns.length}`);
  }
  for (let i = 0; i < origParsed.insns.length; i++) {
    totalInsns++;
    if (origParsed.insns[i].equals(compiledParsed.insns[i])) {
      insnsExact++;
    } else {
      insnDiffs.push({
        file: f,
        line: i + 1,
        orig: origParsed.insns[i].toString('hex'),
        comp: compiledParsed.insns[i]?.toString('hex'),
      });
    }
  }

  // Check Section 3 (POS) - verify structure & float tolerance <= 0.001
  const origS3 = origParsed.s3;
  const compS3 = compiledParsed.s3;
  if (origS3.length !== compS3.length) {
    posDiffs.push(`${f}: s3 length mismatch orig=${origS3.length} comp=${compS3.length}`);
  } else {
    let p = 0;
    while (p < origS3.length) {
      const recLen = origS3.readUInt16BE(p);
      const oRec = origS3.subarray(p + 2, p + 2 + recLen);
      const cRec = compS3.subarray(p + 2, p + 2 + recLen);
      totalPos++;
      let ok = true;
      // Check pIdx, gp, gpLen, ufut
      if (oRec.readUInt16BE(0) !== cRec.readUInt16BE(0) || oRec[2] !== cRec[2] || oRec[7] !== cRec[7]) {
        ok = false;
        posDiffs.push(`${f} P[${oRec.readUInt16BE(0)}]: header mismatch`);
      }
      const kind = oRec[5] & 0x0f;
      if (kind === 2) {
        // 6 floats (X,Y,Z,W,P,R)
        for (let k = 0; k < 6; k++) {
          const ov = oRec.readFloatBE(8 + k * 4);
          const cv = cRec.readFloatBE(8 + k * 4);
          if (Math.abs(ov - cv) > 0.0011) {
            ok = false;
            posDiffs.push(`${f} P[${oRec.readUInt16BE(0)}] axis ${k}: orig=${ov} comp=${cv}`);
          }
        }
        // Check turns and config bits (ignoring bit 0 internal flag)
        if (
          oRec[32] !== cRec[32] ||
          oRec[33] !== cRec[33] ||
          oRec[34] !== cRec[34] ||
          (oRec[35] & 0xf0) !== (cRec[35] & 0xf0)
        ) {
          ok = false;
          posDiffs.push(`${f} P[${oRec.readUInt16BE(0)}] config mismatch: orig=${oRec.subarray(32, 36).toString('hex')} comp=${cRec.subarray(32, 36).toString('hex')}`);
        }
      } else if (kind === 9) {
        // 6 joint floats (rad) -> tolerance 0.001 deg = 0.000018 rad
        for (let k = 0; k < 6; k++) {
          const ov = oRec.readFloatBE(8 + k * 4);
          const cv = cRec.readFloatBE(8 + k * 4);
          if (Math.abs(ov - cv) > 0.00002) {
            ok = false;
            posDiffs.push(`${f} P[${oRec.readUInt16BE(0)}] J${k + 1}: orig=${ov} comp=${cv}`);
          }
        }
      }
      if (ok) posOk++;
      p += 2 + recLen;
    }
  }

  // 3. TP -> LS check (with comments)
  const decompLs = tpToLs(origTpBuf, { comments });
  const oLines = origLsText.replace(/\r\n/g, '\n').trimEnd().split('\n');
  const dLines = decompLs.replace(/\r\n/g, '\n').trimEnd().split('\n');
  let fileExact = oLines.length === dLines.length;
  const maxL = Math.max(oLines.length, dLines.length);
  for (let i = 0; i < maxL; i++) {
    if (oLines[i] !== dLines[i]) {
      fileExact = false;
      if (tp2lsLineDiffs.length < 30) {
        tp2lsLineDiffs.push({ file: f, line: i + 1, orig: oLines[i], got: dLines[i] });
      }
    }
  }
  if (fileExact) tp2lsFilesExact++;

  // 4. Full TP -> LS (standalone, NO external comments) -> TP round-trip
  const standaloneLs = tpToLs(origTpBuf);
  const rtTp = lsToTp(standaloneLs, { longName: origParsed.hdrType === 3 });
  const rtParsed = parseTP(rtTp);
  for (let i = 0; i < origParsed.insns.length; i++) {
    if (origParsed.insns[i].equals(rtParsed.insns[i])) {
      roundTripInsnsExact++;
    }
  }
}

console.log('================= VERIFICATION SUMMARY =================');
console.log(`1. LZSS Compress/Decompress exact : ${lzssOk}/${tpFiles.length} files`);
console.log(`2. LS -> TP Section 1 (ATTR) exact: ${attrOk}/${tpFiles.length} files`);
console.log(`3. LS -> TP Section 2 (MN) exact  : ${insnsExact}/${totalInsns} instructions`);
console.log(`4. LS -> TP Section 3 (POS) ok    : ${posOk}/${totalPos} positions`);
console.log(`5. TP -> LS exact line match      : ${tp2lsFilesExact}/${tpFiles.length} files`);
console.log(`6. TP -> LS -> TP round-trip exact: ${roundTripInsnsExact}/${totalInsns} instructions`);

if (insnDiffs.length > 0) {
  console.log(`\nFirst ${Math.min(10, insnDiffs.length)} LS->TP instruction diffs:`);
  for (const d of insnDiffs.slice(0, 10)) {
    console.log(`  [${d.file}:${d.line}] orig=${d.orig} comp=${d.comp}`);
  }
}
if (posDiffs.length > 0) {
  console.log(`\nPosition diffs (${posDiffs.length}):`);
  posDiffs.slice(0, 10).forEach(x => console.log(' ', x));
}
if (tp2lsLineDiffs.length > 0) {
  console.log(`\nFirst ${Math.min(20, tp2lsLineDiffs.length)} TP->LS line diffs:`);
  for (const d of tp2lsLineDiffs.slice(0, 20)) {
    console.log(`  [${d.file}:${d.line}]`);
    console.log(`    ORIG: ${JSON.stringify(d.orig)}`);
    console.log(`    GOT : ${JSON.stringify(d.got)}`);
  }
}

const allPassed =
  lzssOk === tpFiles.length &&
  attrOk === tpFiles.length &&
  insnsExact === totalInsns &&
  posOk === totalPos &&
  roundTripInsnsExact === totalInsns;

process.exit(allPassed ? 0 : 1);
