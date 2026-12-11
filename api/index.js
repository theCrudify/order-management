// Starts the published ASP.NET Core app once per warm instance and proxies every request to it.
const { spawn } = require('node:child_process');
const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');

const SRC = path.join(__dirname, '..', 'app');
const DST = '/tmp/oms-app';
const EXE = 'OrderManagement.Api';
const PORT = 5000;
let starting = null;

const ping = () => new Promise(resolve => {
  const r = http.get({ host: '127.0.0.1', port: PORT, path: '/health/live', timeout: 500 }, res => { res.resume(); resolve(res.statusCode === 200); });
  r.on('error', () => resolve(false));
  r.on('timeout', () => { r.destroy(); resolve(false); });
});

function start() {
  if (starting) return starting;
  starting = (async () => {
    if (!fs.existsSync(path.join(DST, EXE))) fs.cpSync(SRC, DST, { recursive: true });
    fs.chmodSync(path.join(DST, EXE), 0o755);
    const child = spawn(path.join(DST, EXE), [], {
      cwd: DST,
      stdio: 'inherit',
      env: { ...process.env, ASPNETCORE_URLS: `http://127.0.0.1:${PORT}`, HOME: '/tmp', DOTNET_SYSTEM_GLOBALIZATION_INVARIANT: '1' },
    });
    child.on('exit', code => { console.error(`dotnet exited with ${code}`); starting = null; });
    for (let i = 0; i < 600; i++) {
      if (await ping()) return;
      await new Promise(r => setTimeout(r, 100));
    }
    throw new Error('the .NET app did not start within 60 s');
  })();
  starting.catch(() => { starting = null; });
  return starting;
}

module.exports = async (req, res) => {
  try { await start(); } catch (e) { res.statusCode = 503; res.end(String(e)); return; }
  const upstream = http.request({ host: '127.0.0.1', port: PORT, method: req.method, path: req.url, headers: req.headers }, r => {
    res.writeHead(r.statusCode, r.headers);
    r.pipe(res);
  });
  upstream.on('error', e => { if (!res.headersSent) res.statusCode = 502; res.end(String(e)); });
  req.pipe(upstream);
};
