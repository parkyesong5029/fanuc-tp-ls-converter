#!/usr/bin/env node
'use strict';

const fs = require('fs');
const path = require('path');
const { lsToTp } = require('../src');

function printUsage() {
  console.log(`
Usage:
  node bin/ls2tp.js <input.ls | inputDir> [output.tp | outputDir] [options]

Options:
  --long-name            Force 38-byte long program name header (hdrType=3)
  --uncompressed         Output raw uncompressed TP binary (without LZSS wrapper)
  -h, --help             Show this help
`.trim());
}

const args = process.argv.slice(2);
if (args.length === 0 || args.includes('-h') || args.includes('--help')) {
  printUsage();
  process.exit(0);
}

let longName;
let uncompressed = false;
const positional = [];

for (let i = 0; i < args.length; i++) {
  if (args[i] === '--long-name') {
    longName = true;
  } else if (args[i] === '--uncompressed') {
    uncompressed = true;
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
const opts = { uncompressed };
if (longName !== undefined) opts.longName = longName;

if (stat.isDirectory()) {
  const outDir = outputArg || inputPath;
  fs.mkdirSync(outDir, { recursive: true });
  const lsFiles = fs.readdirSync(inputPath).filter(f => f.toLowerCase().endsWith('.ls')).sort();
  let ok = 0;
  let skipped = 0;
  let fail = 0;
  for (const f of lsFiles) {
    const src = path.join(inputPath, f);
    const text = fs.readFileSync(src, 'utf8');
    // Skip non-program .ls files (e.g., errall.ls, logbook.ls, hist.ls)
    if (!text.trimStart().startsWith('/PROG')) {
      skipped++;
      continue;
    }
    const dst = path.join(outDir, f.replace(/\.ls$/i, '.tp'));
    try {
      const tp = lsToTp(text, opts);
      fs.writeFileSync(dst, tp);
      ok++;
    } catch (err) {
      console.error(`[FAIL] ${f}: ${err.message}`);
      fail++;
    }
  }
  console.log(`Converted ${ok} .ls programs -> .tp (${skipped} non-program .ls skipped, ${fail} failed) -> ${outDir}`);
  process.exit(fail > 0 ? 1 : 0);
} else {
  const dst = outputArg || inputPath.replace(/\.ls$/i, '.tp');
  const text = fs.readFileSync(inputPath, 'utf8');
  const tp = lsToTp(text, opts);
  fs.mkdirSync(path.dirname(dst), { recursive: true });
  fs.writeFileSync(dst, tp);
  console.log(`Converted: ${inputPath} -> ${dst} (${tp.length} bytes)`);
}
