// The systems there are packages for, by the names .NET gives them.
import path from 'node:path';

export const targets = {
    // app: what is packed; program: what is started, as a path in it.
    'win-x64': { platform: 'win32', arch: 'x64', icon: 'icon.ico', extension: '.zip', app: 'Ahnenbaum', program: 'Ahnenbaum.exe' },
    'osx-arm64': { platform: 'darwin', arch: 'arm64', icon: 'icon.icns', extension: '.tar.gz', app: 'Ahnenbaum.app', program: 'Contents/MacOS/Ahnenbaum' },
};

/** The one for this computer, if there is one. */
export const ownRid = Object.keys(targets).find(rid => targets[rid].platform === process.platform && targets[rid].arch === process.arch);

export const archiveOf = (rid, files) => files.find(f => f.endsWith(`-${rid}${targets[rid].extension}`));

/** That of Windows can write zip files, unlike the one that Git brings along. */
export const tar = process.platform === 'win32' ? path.join(process.env.SystemRoot, 'System32', 'tar.exe') : 'tar';
