// Builds the .NET program and packs it with Electron into artifacts/electron, for the system given as win-x64 or osx-arm64
// (default: this computer's). The Windows package can be made on macOS too, the macOS one only there, as it has to be signed.
import { packager } from '@electron/packager';
import { execFileSync } from 'node:child_process';
import { cpSync, mkdirSync, mkdtempSync, readdirSync, rmSync, statSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { archiveOf, ownRid, tar, targets } from './targets.mjs';

const rid = process.argv[2] ?? ownRid;
const target = targets[rid];
if (!target || (target.platform === 'darwin' && process.platform !== 'darwin')) {
    console.error(`FAILED: cannot make a package for "${rid}" here; known are ${Object.keys(targets).join(' and ')}, the latter only on macOS.`);
    process.exit(1);
}

const here = import.meta.dirname;
const root = path.dirname(here);
const output = path.join(root, 'artifacts', 'electron');
const temp = mkdtempSync(path.join(tmpdir(), 'ahnenbaum-electron-'));
// COPYFILE_DISABLE: no "._" files with the attributes of macOS in the archives.
const run = (program, ...args) => execFileSync(program, args,
    { cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'inherit'], env: { ...process.env, COPYFILE_DISABLE: '1' } });

if (run('git', 'status', '--porcelain')) {
    console.log('Warning: there are uncommitted changes; they are in the package, but the version number does not show it.');
}

try {
    // The same version as in Ahnenbaum.Web.csproj.
    const majorMinor = run('dotnet', 'msbuild', 'src/Ahnenbaum.Web', '-getProperty:VersionMajorMinor').trim();
    const version = `${majorMinor}.${run('git', 'rev-list', '--count', 'HEAD').trim()}`;

    const server = path.join(temp, 'server');
    run('dotnet', 'publish', 'src/Ahnenbaum.Web', '-c', 'Release', '-r', rid, '-p:DesktopApp=true', '-o', server);

    const [packed] = await packager({
        dir: here,
        out: temp,
        name: 'Ahnenbaum',
        platform: target.platform,
        arch: target.arch,
        appBundleId: 'local.ahnenbaum.electron',
        appVersion: version,
        icon: path.join(root, 'src', 'Ahnenbaum.Web', target.icon),
        extraResource: [server],
        // main.js needs no packages, they are only for building.
        ignore: [/^\/node_modules($|\/)/, /^\/(package|targets|try)\.mjs$/, /^\/package-lock\.json$/, /^\/README\.md$/],
        asar: true,
    });

    // Only the last package for each system is kept, with its app unpacked next to it.
    mkdirSync(output, { recursive: true });
    const old = archiveOf(rid, readdirSync(output));
    if (old) {
        rmSync(path.join(output, old));
    }
    const folder = path.join(output, path.basename(packed));
    rmSync(folder, { recursive: true, force: true });
    mkdirSync(folder);
    const app = path.join(folder, target.app);
    if (target.platform === 'darwin') {
        // Packing changed the bundle, so it needs a new signature (without a certificate) to start on Apple Silicon.
        run('codesign', '--force', '--deep', '--sign', '-', path.join(packed, target.app));
        run('ditto', path.join(packed, target.app), app);
    } else {
        cpSync(packed, app, { recursive: true }); // Not moved: the temporary folder may be on another drive.
    }

    const archive = path.join(output, `ahnenbaum-electron-${version}-${rid}${target.extension}`);
    // -a: the kind of archive follows from its name.
    run(tar, '-a', '-cf', archive, '-C', folder, target.app);
    console.log(`${archive} (${Math.round(statSync(archive).size / 1024 / 1024)} MB)`);
    console.log(app);
} finally {
    rmSync(temp, { recursive: true, force: true });
}
