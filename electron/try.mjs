// Unpacks the package for this computer made by package.mjs and tries it out with a temporary database and an invisible window:
// the page is shown and answers, the guide is there, a second start leaves it alone, and closing the window ends everything.
import { execFileSync, spawn } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { archiveOf, ownRid, tar, targets } from './targets.mjs';

const output = path.join(path.dirname(import.meta.dirname), 'artifacts', 'electron');
const target = targets[ownRid];
const archive = target && existsSync(output) && archiveOf(ownRid, readdirSync(output));
if (!archive) {
    console.error('FAILED: there is no package for this computer to try out.');
    process.exit(1);
}
const temp = mkdtempSync(path.join(tmpdir(), 'ahnenbaum-try-'));
const env = {
    ...process.env,
    Database__Path: path.join(temp, 'data', 'test.abdb'),
    Backup__OneDrivePath: path.join(temp, 'onedrive'),
    Desktop__Folder: path.join(temp, 'desktop'),
    AHNENBAUM_HIDDEN: '1',
};
const wait = ms => new Promise(done => setTimeout(done, ms));

/** Waits until the check gives a value; its errors count as "not yet". Unless the app may end, that is a failure at once. */
async function until(what, check, { seconds = 30, mayEnd = false } = {}) {
    let last = '';
    for (const end = Date.now() + seconds * 1000; Date.now() < end; await wait(100)) {
        try {
            const value = await check();
            if (value) {
                return value;
            }
        } catch (error) {
            last = ` (${error.message})`;
        }
        if (!mayEnd && ended(app)) {
            throw new Error(`The app ended before this: ${what}.`);
        }
    }
    throw new Error(`Waited ${seconds} s in vain: ${what}${last}.`);
}

const ended = process => process.exitCode !== null || process.signalCode !== null;
let app = null;
let log = '';
try {
    mkdirSync(path.join(temp, 'app'));
    execFileSync(tar, ['-xf', path.join(output, archive), '-C', path.join(temp, 'app')]);
    const program = path.join(temp, 'app', target.app, target.program);

    app = spawn(program, ['--remote-debugging-port=0'], { env, stdio: ['ignore', 'pipe', 'pipe'] });
    app.stdout.on('data', data => { log += data; });
    app.stderr.on('data', data => { log += data; });
    const port = await until('the program starts', () => /DevTools listening on ws:\/\/127\.0\.0\.1:(\d+)/.exec(log)?.[1]);
    const page = await until('the window shows the app', async () =>
        (await (await fetch(`http://127.0.0.1:${port}/json/list`)).json()).find(t => t.type === 'page' && t.url.startsWith('http://127.0.0.1:')));
    const address = new URL(page.url).origin;

    // The window is driven by the protocol of the developer tools.
    const tools = new WebSocket(page.webSocketDebuggerUrl);
    await new Promise((done, fail) => { tools.onopen = done; tools.onerror = () => fail(new Error('No connection to the window.')); });
    const answers = new Map();
    tools.onmessage = message => {
        const answer = JSON.parse(message.data);
        answers.get(answer.id)?.(answer);
    };
    let id = 0;
    const evaluate = expression => new Promise((done, fail) => {
        const own = ++id;
        const timer = setTimeout(() => fail(new Error('the window does not answer')), 5000);
        answers.set(own, ({ result }) => {
            clearTimeout(timer);
            answers.delete(own);
            if (!result || result.exceptionDetails) {
                fail(new Error(result?.exceptionDetails?.exception?.description ?? 'no result'));
            } else {
                done(result.result.value);
            }
        });
        tools.send(JSON.stringify({ id: own, method: 'Runtime.evaluate', params: { expression, returnByValue: true } }));
    });

    await until('the start page is loaded', () => evaluate(`location.origin === '${address}' && document.readyState === 'complete'`));
    await evaluate(`location.href = '${address}/person/new'`);
    // Another field only appears if the page is connected to the .NET program.
    await until('a button of the page works', () => evaluate(`(() => {
        const fields = document.querySelectorAll('.first-name').length;
        if (fields === 1) { document.querySelector('.add-first-name').click(); }
        return fields > 1 && document.styleSheets.length > 0;
    })()`));

    for (const [culture, guide] of [['en', 'Guide.pdf'], ['da', 'Vejledning.pdf'], ['de', 'Anleitung.pdf']]) {
        await evaluate(`location.href = '${address}/culture/set?culture=${culture}&redirectUri=/'`);
        await until(`the button "Help" opens ${guide}`, async () => {
            await evaluate(`document.querySelector('.help a').click()`);
            await wait(300);
            return log.split(/\r?\n/).some(line => line.startsWith('Guide found: ') && line.endsWith(guide));
        });
    }

    const second = spawn(program, [], { env, stdio: 'ignore' });
    try {
        await until('a second start ends by itself', () => ended(second), { seconds: 15 });
    } finally {
        second.kill();
    }
    if (ended(app) || !(await fetch(address)).ok) {
        throw new Error('The second start disturbed the first one.');
    }

    await fetch(`http://127.0.0.1:${port}/json/close/${page.id}`);
    await until('closing the window ends the app', () => ended(app), { seconds: 15, mayEnd: true });
    await until('the .NET program ends too', () => fetch(address).then(() => false, () => true), { seconds: 15, mayEnd: true });
    console.log('Tried out: the window shows the app and its buttons work, also that of the guide, a second start leaves it alone, and closing the window ends the app.');
} catch (error) {
    const reason = path.join(temp, 'desktop', 'error.txt');
    console.error(`FAILED: ${error.message}\n${log.slice(-2000)}${existsSync(reason) ? readFileSync(reason, 'utf8') : ''}`);
    process.exitCode = 1;
} finally {
    if (app && !ended(app)) {
        app.kill('SIGKILL'); // The .NET program ends with it.
        await wait(1000);
    }
    rmSync(temp, { recursive: true, force: true, maxRetries: 5 });
}
