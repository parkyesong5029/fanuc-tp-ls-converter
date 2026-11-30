#!/usr/bin/env node
'use strict';

const fs = require('fs');
const path = require('path');
const { tpToLs, loadCommentsFromDir } = require('../src');

function printUsage() {
  console.log(`
Usage:
  node bin/tp2ls.js <input.tp | inputDir> [output.ls | outputDir] [options]

Options:
  --comments-dir <dir>   Load R/PR/IO/PAYLOAD comments from FANUC backup dir
                         (numreg.vr, posreg.vr, sysvars.sv, summary.dg)
  --no-auto-comments     Disable automatic comment loading from input directory
  -h, --help             Show this help
`.trim());
}

const args = process.argv.slice(2);
if (args.length === 0 || args.includes('-h') || args.includes('--help')) {
  printUsage();
  process.exit(0);
}

let commentsDir = null;
let autoComments = true;
const positional = [];

for (let i = 0; i < args.length; i++) {
  if (args[i] === '--comments-dir' && args[i + 1]) {
    commentsDir = args[++i];
  } else if (args[i] === '--no-auto-comments') {
    autoComments = false;
  } else {
    positional.push(args[i]);
  }
}

const inputPath = path.resolve(positional[0]);
const outputArg = positional[1] ? path.resolve(positional[1]) : null;

if (!fs.existsSync(inputPath)) {
  console.error(`Error: Input path not found: ${inputPath}`);
  process.exit(1);
}

const stat = fs.statSync(inputPath);
const cmtDirToUse = commentsDir || (autoComments ? (stat.isDirectory() ? inputPath : path.dirname(inputPath)) : null);
const comments = cmtDirToUse ? loadCommentsFromDir(cmtDirToUse) : null;

if (stat.isDirectory()) {
  const outDir = outputArg || inputPath;
  fs.mkdirSync(outDir, { recursive: true });
  const tpFiles = fs.readdirSync(inputPath).filter(f => f.toLowerCase().endsWith('.tp')).sort();
  let ok = 0;
  let fail = 0;
  for (const f of tpFiles) {
    const src = path.join(inputPath, f);
    const dst = path.join(outDir, f.replace(/\.tp$/i, '.ls'));
    try {
      const ls = tpToLs(fs.readFileSync(src), { comments });
      fs.writeFileSync(dst, ls, 'utf8');
      ok++;
    } catch (err) {
      console.error(`[FAIL] ${f}: ${err.message}`);
      fail++;
    }
  }
  console.log(`Converted ${ok}/${tpFiles.length} .tp files -> .ls (${fail} failed) -> ${outDir}`);
  process.exit(fail > 0 ? 1 : 0);
} else {
  const dst = outputArg || inputPath.replace(/\.tp$/i, '.ls');
  const ls = tpToLs(fs.readFileSync(inputPath), { comments });
  fs.mkdirSync(path.dirname(dst), { recursive: true });
  fs.writeFileSync(dst, ls, 'utf8');
  console.log(`Converted: ${inputPath} -> ${dst}`);
}
