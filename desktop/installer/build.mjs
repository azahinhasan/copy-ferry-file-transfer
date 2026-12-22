// Builds the Windows files into installable/, named after <Version> in CopyFerry.App.csproj:
//   CopyFerry-Setup-<version>.exe     the installer (Inno Setup 6), what releases and in-app updates use
//   CopyFerry-<version>-portable.exe  the same app as one exe that runs from anywhere without installing
import {execFileSync} from 'node:child_process';
import {copyFileSync, existsSync, mkdirSync, readFileSync, rmSync} from 'node:fs';
import {dirname, join} from 'node:path';
import {fileURLToPath} from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const out = join(here, '..', '..', 'installable');
const app = join(here, '..', 'CopyFerry.App');
const run = (file, args) => execFileSync(file, args, {stdio: 'inherit'});

const version = readFileSync(join(app, 'CopyFerry.App.csproj'), 'utf8').match(/<Version>([^<]+)<\/Version>/)?.[1];
if (!version) throw new Error('No <Version> in CopyFerry.App.csproj');

const publish = join(here, 'obj', 'publish');
run('dotnet', ['publish', app, '-c', 'Release', '-r', 'win-x64', '--self-contained',
  '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true',
  '-p:DebugType=none', '-o', publish]);
mkdirSync(out, {recursive: true});
copyFileSync(join(publish, 'CopyFerry.exe'), join(out, `CopyFerry-${version}-portable.exe`));

const iscc = [process.env.ISCC, join(process.env.LOCALAPPDATA ?? '', 'Programs', 'Inno Setup 6', 'ISCC.exe'),
  join(process.env['ProgramFiles(x86)'] ?? '', 'Inno Setup 6', 'ISCC.exe'), join(process.env.ProgramFiles ?? '', 'Inno Setup 6', 'ISCC.exe')]
  .find(p => p && existsSync(p));
if (!iscc) throw new Error('Inno Setup 6 not found. Install it from https://jrsoftware.org/isdl.php or set ISCC to ISCC.exe.');
run(iscc, ['/Q', `/DAppVersion=${version}`, join(here, 'CopyFerry.iss')]);

// Files from older builds, before the names carried the version.
for (const old of ['CopyFerry.exe', 'CopyFerry-Setup.exe']) {
  try {
    rmSync(join(out, old), {force: true});
  } catch {
    console.warn(`installable/${old} is running, so it was left in place. Close it and delete it by hand.`);
  }
}
console.log(`\nBuilt installable/CopyFerry-Setup-${version}.exe and installable/CopyFerry-${version}-portable.exe`);
