// Read-only host for the existing independent reference build.
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { join, extname, resolve } from 'node:path';
import worker from 'file:///D:/Workshop/AV-System/Forntend-lovable/dist/server/server.js';
const root = resolve('D:/Workshop/AV-System/Forntend-lovable/dist/client');
const types = { '.js': 'application/javascript', '.css': 'text/css', '.png': 'image/png', '.svg': 'image/svg+xml', '.woff2': 'font/woff2' };
createServer(async (req, res) => {
  try {
    const url = new URL(req.url, 'http://127.0.0.1:4319');
    const asset = resolve(join(root, decodeURIComponent(url.pathname)));
    if (!asset.startsWith(root + '/'.replace('/', '\\')) && asset !== root) {
      res.writeHead(403).end(); return;
    }
    try {
      const data = await readFile(asset);
      res.writeHead(200, { 'Content-Type': types[extname(asset)] || 'application/octet-stream' }); res.end(data); return;
    } catch {}
    const response = await worker.fetch(new Request(url), {}, { waitUntil() {} });
    res.writeHead(response.status, Object.fromEntries(response.headers));
    res.end(Buffer.from(await response.arrayBuffer()));
  } catch (error) { console.error(error); res.writeHead(500).end(String(error)); }
}).listen(4319, '127.0.0.1', () => console.log('Read-only reference: http://127.0.0.1:4319'));
