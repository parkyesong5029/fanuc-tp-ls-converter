'use strict';

const fs = require('fs');
const path = require('path');
const { execFileSync } = require('child_process');

const root = __dirname;
const projectRoot = path.dirname(root);
const srcDir = path.join(root, 'src');
const outBase = process.argv[3] || '';
const buildDir = outBase ? path.join(outBase, 'build') : path.join(root, 'build');
const distDir = outBase ? path.join(outBase, 'dist') : path.join(projectRoot, 'dist');
const csc = 'C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe';
const verifyDir = process.argv[2] || '';

if (!fs.existsSync(csc)) {
  throw new Error('C# compiler not found at ' + csc);
}

fs.mkdirSync(buildDir, { recursive: true });
fs.mkdirSync(distDir, { recursive: true });

function runCsc(args) {
  try {
    const out = execFileSync(csc, ['/nologo', '/optimize+', '/platform:anycpu', '/utf8output', ...args], {
      encoding: 'utf8',
      stdio: ['ignore', 'pipe', 'pipe'],
    });
    if (out.trim()) console.log(out.trim());
  } catch (err) {
    if (err.stdout) console.error(err.stdout.toString());
    if (err.stderr) console.error(err.stderr.toString());
    throw err;
  }
}

console.log('[1/5] Generating custom application icon (app.ico)...');
const iconGenExe = path.join(buildDir, 'IconGen.exe');
const iconPath = path.join(buildDir, 'app.ico');
runCsc([
  '/target:exe',
  `/out:${iconGenExe}`,
  '/r:System.dll',
  '/r:System.Drawing.dll',
  path.join(srcDir, 'IconGen.cs'),
]);
execFileSync(iconGenExe, [iconPath], { stdio: 'inherit' });
console.log(`  -> Generated ${iconPath} (${fs.statSync(iconPath).size} bytes)`);

console.log('[2/5] Compiling FanucTpLsConverter.exe...');
const appExe = path.join(distDir, 'FanucTpLsConverter.exe');
runCsc([
  '/target:winexe',
  `/win32icon:${iconPath}`,
  `/out:${appExe}`,
  '/r:System.dll',
  '/r:System.Core.dll',
  '/r:System.Drawing.dll',
  '/r:System.Windows.Forms.dll',
  path.join(srcDir, 'Core', 'Lzss.cs'),
  path.join(srcDir, 'Core', 'Constants.cs'),
  path.join(srcDir, 'Core', 'Comments.cs'),
  path.join(srcDir, 'Core', 'TpToLs.cs'),
  path.join(srcDir, 'Core', 'LsToTp.cs'),
  path.join(srcDir, 'Core', 'TpCompatEngine.cs'),
  path.join(srcDir, 'App', 'UiTheme.cs'),
  path.join(srcDir, 'App', 'MainForm.cs'),
  path.join(srcDir, 'App', 'Program.cs'),
]);
console.log(`  -> Built ${appExe} (${fs.statSync(appExe).size} bytes)`);

if (verifyDir && fs.existsSync(verifyDir)) {
  console.log(`[3/5] Verifying C# engine against ${verifyDir}...`);
  execFileSync(appExe, ['--verify', verifyDir], { stdio: 'inherit' });
  const resFile = path.join(distDir, 'verify_result.txt');
  if (fs.existsSync(resFile)) {
    console.log(fs.readFileSync(resFile, 'utf8').trim());
    fs.unlinkSync(resFile);
  }
} else {
  console.log('[3/5] Skipping verification (no verifyDir passed).');
}

console.log('[4/5] Compiling Uninstall.exe...');
const uninstExe = path.join(buildDir, 'Uninstall.exe');
runCsc([
  '/target:winexe',
  `/win32icon:${iconPath}`,
  `/out:${uninstExe}`,
  '/r:System.dll',
  '/r:System.Drawing.dll',
  '/r:System.Windows.Forms.dll',
  path.join(srcDir, 'Uninstaller', 'UninstallForm.cs'),
]);
console.log(`  -> Built ${uninstExe} (${fs.statSync(uninstExe).size} bytes)`);

console.log('[5/5] Packaging Windows Setup Wizard EXE (FanucTpLsConverter_Setup.exe)...');
const readmeTxt = path.join(buildDir, 'README.txt');
fs.copyFileSync(path.join(projectRoot, 'README.md'), readmeTxt);

const setupExe = path.join(distDir, 'FanucTpLsConverter_Setup.exe');
runCsc([
  '/target:winexe',
  `/win32icon:${iconPath}`,
  `/out:${setupExe}`,
  `/resource:${appExe},FanucTpLsConverter.exe`,
  `/resource:${uninstExe},Uninstall.exe`,
  `/resource:${readmeTxt},README.txt`,
  '/r:System.dll',
  '/r:System.Drawing.dll',
  '/r:System.Windows.Forms.dll',
  path.join(srcDir, 'Installer', 'WizardForm.cs'),
]);

console.log('');
console.log('==========================================');
console.log('BUILD SUCCESS!');
console.log(`  Standalone App : ${appExe} (${fs.statSync(appExe).size} bytes)`);
console.log(`  Setup Wizard   : ${setupExe} (${fs.statSync(setupExe).size} bytes)`);
console.log('==========================================');
