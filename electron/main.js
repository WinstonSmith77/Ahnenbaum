// Starts the standalone Ahnenbaum (the .NET program in Resources/server) and shows it in a window; closing the window ends both.
// For tests: the environment variables Database__Path and Backup__OneDrivePath are read by the .NET program,
// Desktop__Folder moves its settings and those of the window, AHNENBAUM_HIDDEN=1 keeps the window invisible and only looks for the guide.
const { app, BrowserWindow, dialog, Menu, session, shell } = require('electron');
const { spawn } = require('node:child_process');
const { existsSync } = require('node:fs');
const path = require('node:path');

const windows = process.platform === 'win32';
// The same folder as DesktopFolder.DefaultPath of the .NET program; Electron's own on Windows is another one (Roaming).
const folder = process.env.Desktop__Folder ?? path.join(windows ? process.env.LOCALAPPDATA : app.getPath('appData'), 'Ahnenbaum');
app.setPath('userData', path.join(folder, 'electron'));

let window = null;
let server = null;

function fail(message) {
    if (process.env.AHNENBAUM_HIDDEN) {
        console.error(message);
    } else {
        dialog.showErrorBox('Ahnenbaum', message);
    }
    app.exit(1);
}

// The guide in each language (Localization.Guides).
const guides = ['Guide.pdf', 'Anleitung.pdf', 'Vejledning.pdf'];

/** Opens one of the guides in the program for PDF files. */
async function openGuide(file) {
    const guide = path.join(process.resourcesPath, 'server', file);
    if (process.env.AHNENBAUM_HIDDEN) {
        console.log(`Guide ${existsSync(guide) ? 'found' : 'missing'}: ${guide}`);
        return;
    }
    const error = await shell.openPath(guide);
    if (error) {
        dialog.showErrorBox('Ahnenbaum', `${guide}\n\n${error}`);
    }
}

/** Starts the .NET program and returns its address. */
function startServer() {
    return new Promise((resolve, reject) => {
        server = spawn(path.join(process.resourcesPath, 'server', windows ? 'Ahnenbaum.Web.exe' : 'Ahnenbaum.Web'),
            [`--Desktop:Folder=${folder}`], { stdio: ['pipe', 'pipe', 'pipe'] });
        let output = '';
        let started = false;
        const read = data => {
            if (started) {
                return;
            }
            output += data;
            const address = /^Ahnenbaum address: (http:\/\/127\.0\.0\.1:\d+)\/?\r?$/m.exec(output);
            if (address) {
                started = true;
                resolve(address[1]);
            }
        };
        server.stdout.on('data', read);
        server.stderr.on('data', read);
        server.stdin.on('error', () => { }); // It ended before its input was closed.
        server.on('error', reject);
        server.on('exit', code => {
            if (!started) {
                reject(new Error(`The program ended with code ${code}.\n${output.slice(-2000)}`));
            } else if (code !== 0 && !quitting) {
                fail(`The program ended unexpectedly with code ${code}.`);
            }
            // Code 0 after the address: another Ahnenbaum was running already, and the window shows that one.
        });
    });
}

// The question before leaving a form with unsaved changes, in the languages of the UI.
const discardTexts = {
    en: { message: 'Discard changes?', detail: 'The changes have not been saved yet.', buttons: ['Discard', 'Cancel'] },
    de: { message: 'Änderungen verwerfen?', detail: 'Die Änderungen wurden noch nicht gespeichert.', buttons: ['Verwerfen', 'Abbrechen'] },
    da: { message: 'Kassér ændringer?', detail: 'Ændringerne er ikke gemt endnu.', buttons: ['Kassér', 'Annuller'] },
};

function openWindow(url) {
    window = new BrowserWindow({ width: 1400, height: 900, show: !process.env.AHNENBAUM_HIDDEN, title: 'Ahnenbaum', autoHideMenuBar: true }); // On Windows the Alt key shows the menu.
    const page = window.webContents;

    // Only the app itself is shown here, nothing from elsewhere.
    page.setWindowOpenHandler(details => {
        // The source of the map, which has to be named with a link; it opens in the browser.
        if (details.url === 'https://www.openstreetmap.org/copyright') {
            shell.openExternal(details.url);
        }
        const guide = guides.find(file => details.url === `${url}/${file}`);
        if (guide) {
            openGuide(guide);
        }
        return { action: 'deny' };
    });
    page.on('will-navigate', event => {
        if (new URL(event.url).origin !== url) {
            event.preventDefault();
        }
    });

    // A form with unsaved changes. Browsers ask here by themselves, Electron would just not close the window.
    let language = app.getLocale();
    page.on('did-finish-load', async () => {
        language = await page.executeJavaScript('document.documentElement.lang');
    });
    page.on('will-prevent-unload', event => {
        const texts = discardTexts[language.slice(0, 2)] ?? discardTexts.en;
        const leave = dialog.showMessageBoxSync(window, {
            type: 'question',
            ...texts,
            defaultId: 1,
            cancelId: 1,
        }) === 0;
        if (leave) {
            event.preventDefault(); // Ignores the page's wish to stay.
        }
    });
    window.on('closed', () => { window = null; });
    return window.loadURL(url);
}

let quitting = false;
if (!app.requestSingleInstanceLock()) {
    app.quit();
} else {
    app.on('second-instance', () => {
        if (window?.isMinimized()) {
            window.restore();
        }
        window?.focus();
    });
    app.on('window-all-closed', () => app.quit());
    app.on('will-quit', () => {
        quitting = true;
        server?.stdin.end(); // The .NET program ends with its input.
    });
    app.whenReady().then(async () => {
        Menu.setApplicationMenu(Menu.buildFromTemplate(
            [{ role: windows ? 'fileMenu' : 'appMenu' }, { role: 'editMenu' }, { role: 'viewMenu' }, { role: 'windowMenu' }]));
        // Saving exports to a chosen file is all the app needs.
        session.defaultSession.setPermissionRequestHandler((_, permission, answer) => answer(permission === 'fileSystem'));
        await openWindow(await startServer());
    }).catch(error => {
        fail(String(error.message ?? error));
    });
}
