// Builds installable/CopyFerry-<version>.apk, named after versionName in android/app/build.gradle.
// The release build carries the JS bundle, so it runs without Metro.
import {execFileSync} from 'node:child_process';
import {copyFileSync, mkdirSync, readFileSync, rmSync} from 'node:fs';
import {dirname, join} from 'node:path';
import {fileURLToPath} from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const android = join(here, 'android');
const out = join(here, '..', 'installable');

const version = readFileSync(join(android, 'app', 'build.gradle'), 'utf8').match(/versionName\s+"([^"]+)"/)?.[1];
if (!version) throw new Error('No versionName in android/app/build.gradle');

const [cmd, args] = process.platform === 'win32'
  ? ['cmd.exe', ['/d', '/c', join(android, 'gradlew.bat'), 'assembleRelease']] // a .bat needs cmd
  : [join(android, 'gradlew'), ['assembleRelease']];
execFileSync(cmd, args, {cwd: android, stdio: 'inherit'});

mkdirSync(out, {recursive: true});
copyFileSync(join(android, 'app', 'build', 'outputs', 'apk', 'release', 'app-release.apk'), join(out, `CopyFerry-${version}.apk`));
rmSync(join(out, 'CopyFerry.apk'), {force: true}); // from older builds, before the name carried the version
console.log(`\nBuilt installable/CopyFerry-${version}.apk`);
