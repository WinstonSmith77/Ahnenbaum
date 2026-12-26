// Builds the .NET program and packs it with Electron into artifacts/electron (macOS on Apple Silicon only).
import { packager } from '@electron/packager';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, rmSync, statSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';

const here = import.meta.dirname;
const root = path.dirname(here);
const output = path.join(root, 'artifacts', 'electron');
const temp = mkdtempSync(path.join(tmpdir(), 'ahnenbaum-electron-'));
const run = (program, ...args) => execFileSync(program, args, { cwd: root, encoding: 'utf8', stdio: ['ignore', 'pipe', 'inherit'] });

if (run('git', 'status', '--porcelain')) {
    console.log('Warning: there are uncommitted changes; they are in the package, but the version number does not show it.');
}

try {
    // The same version as in Ahnenbaum.Web.csproj.
    const majorMinor = run('dotnet', 'msbuild', 'src/Ahnenbaum.Web', '-getProperty:VersionMajorMinor').trim();
    const version = `${majorMinor}.${run('git', 'rev-list', '--count', 'HEAD').trim()}`;

    const server = path.join(temp, 'server');
    run('dotnet', 'publish', 'src/Ahnenbaum.Web', '-c', 'Release', '-r', 'osx-arm64', '-p:DesktopApp=true', '-o', server);

    rmSync(output, { recursive: true, force: true });
    const [folder] = await packager({
        dir: here,
        out: output,
        name: 'Ahnenbaum',
        platform: 'darwin',
        arch: 'arm64',
        appBundleId: 'local.ahnenbaum.electron',
        appVersion: version,
        icon: path.join(root, 'src', 'Ahnenbaum.Web', 'icon.icns'),
        extraResource: [server],
        ignore: [/^\/(package|try)\.mjs$/, /^\/package-lock\.json$/, /^\/README\.md$/],
        asar: true,
    });
    // Packing changed the bundle, so it needs a new signature (without a certificate) to start on Apple Silicon.
    run('codesign', '--force', '--deep', '--sign', '-', path.join(folder, 'Ahnenbaum.app'));

    const archive = path.join(output, `ahnenbaum-electron-${version}-osx-arm64.tar.gz`);
    run('tar', '-czf', archive, '-C', folder, 'Ahnenbaum.app');
    console.log(`${archive} (${Math.round(statSync(archive).size / 1024 / 1024)} MB)`);
    console.log(path.join(folder, 'Ahnenbaum.app'));
} finally {
    rmSync(temp, { recursive: true, force: true });
}
