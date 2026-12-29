// Opens an exported browser game in Chrome without a window and waits for its first scene: node scripts/try-web.mjs <folder>
// Fails when the page says that something went wrong, or says nothing for two minutes. Needs Node.js 22+ and Chrome (CHROME: its path).
import { spawn } from 'node:child_process';
import { createReadStream, existsSync, mkdtempSync, rmSync, statSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { extname, join, normalize, resolve } from 'node:path';

const root = resolve(process.argv[2] ?? '.');
const types = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.wasm': 'application/wasm', '.json': 'application/json' };
const server = createServer((request, response) => {
    const path = decodeURIComponent(new URL(request.url, 'http://x').pathname);
    const file = join(root, normalize(path.endsWith('/') ? path + 'index.html' : path));
    if (!file.startsWith(root) || !existsSync(file) || !statSync(file).isFile()) {
        response.writeHead(404).end();
        return;
    }
    response.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream', 'content-length': statSync(file).size });
    if (request.method === 'HEAD') response.end();
    else createReadStream(file).pipe(response);
});
await new Promise(done => server.listen(0, '127.0.0.1', done));
const address = `http://127.0.0.1:${server.address().port}/`;

const profile = mkdtempSync(join(tmpdir(), 'try-web-'));
const chrome = spawn(process.env.CHROME ?? 'google-chrome', ['--headless=new', '--no-sandbox', '--no-first-run', '--use-angle=swiftshader', '--enable-unsafe-swiftshader',
    '--window-size=1280,720', '--remote-debugging-port=0', `--user-data-dir=${profile}`, 'about:blank'], { stdio: ['ignore', 'ignore', 'pipe'] });
const said = [];
let problem = null;
try {
    const port = await new Promise((done, failed) => {
        let text = '';
        chrome.on('error', failed);
        chrome.on('exit', code => failed(new Error(`Chrome ended with code ${code}.\n${text}`)));
        chrome.stderr.on('data', part => { text += part; const m = /ws:\/\/127\.0\.0\.1:(\d+)\//.exec(text); if (m) done(m[1]); });
        setTimeout(() => failed(new Error(`Chrome did not start.\n${text}`)), 30_000).unref();
    });
    const tab = (await (await fetch(`http://127.0.0.1:${port}/json/list`)).json()).find(t => t.type === 'page');
    const socket = new WebSocket(tab.webSocketDebuggerUrl);
    await new Promise((done, failed) => { socket.onopen = done; socket.onerror = failed; });
    let last = 0;
    const waiting = new Map();
    const send = (method, params = {}) => new Promise(done => { waiting.set(++last, done); socket.send(JSON.stringify({ id: last, method, params })); });
    socket.onmessage = event => {
        const message = JSON.parse(event.data);
        if (message.id) { waiting.get(message.id)?.(message.result); waiting.delete(message.id); }
        else if (message.method === 'Runtime.consoleAPICalled') said.push(`${message.params.type}: ${message.params.args.map(a => a.value ?? a.description).join(' ')}`);
        else if (message.method === 'Runtime.exceptionThrown') said.push(`exception: ${message.params.exceptionDetails.exception?.description ?? message.params.exceptionDetails.text}`);
    };
    await send('Runtime.enable');
    await send('Page.enable');
    await send('Page.navigate', { url: address });
    // The start screen goes when a frame of the game is behind it; "Try again" comes when the start failed.
    const look = `(() => { const s = document.getElementById('brls-status'), r = document.getElementById('brls-retry');
        return !s ? 'waiting' : s.hidden ? 'plays' : r && !r.hidden ? 'failed: ' + document.getElementById('brls-text').textContent : 'waiting'; })()`;
    const state = async () => (await send('Runtime.evaluate', { expression: look }))?.result?.value ?? 'waiting';
    const pause = ms => new Promise(done => setTimeout(done, ms));
    const end = Date.now() + 120_000;
    let now;
    while ((now = await state()) === 'waiting' && Date.now() < end) await pause(250);
    if (now === 'plays') { await pause(3000); now = await state(); } // and goes on
    if (now !== 'plays') problem = now === 'waiting' ? 'The game did not start within two minutes.' : now;
} catch (e) {
    problem = e.message;
} finally {
    chrome.removeAllListeners('exit');
    const ended = new Promise(done => chrome.once('exit', done));
    if (chrome.exitCode === null && chrome.kill()) await ended;
    server.closeAllConnections();
    server.close();
    rmSync(profile, { recursive: true, force: true, maxRetries: 5 });
}
if (problem) {
    console.error(`${problem}\n${said.join('\n')}`);
    process.exit(1);
}
console.log('The browser game plays.');
