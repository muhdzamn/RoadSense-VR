'use strict';
const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');

const args = process.argv.slice(2);
function argument(name, fallback) {
  const index = args.indexOf(name);
  return index >= 0 && args[index + 1] ? args[index + 1] : fallback;
}
const root = path.resolve(argument('--root', 'Builds/WebGL'));
const port = Number(argument('--port', '8090'));
const server = http.createServer((request, response) => {
  let pathname;
  try { pathname = decodeURIComponent(new URL(request.url, 'http://localhost').pathname); }
  catch { response.writeHead(400); response.end(); return; }
  const relative = pathname === '/' ? '/index.html' : pathname;
  const filename = path.resolve(root, '.' + relative);
  if (filename !== root && !filename.startsWith(root + path.sep)) {
    response.writeHead(403); response.end(); return;
  }
  fs.stat(filename, (error, stat) => {
    if (error || !stat.isFile()) { response.writeHead(404); response.end('Not found'); return; }
    const headers = { 'cache-control': relative === '/index.html' ? 'no-cache' : 'public, max-age=3600' };
    if (filename.endsWith('.br') || filename.endsWith('.unityweb')) headers['content-encoding'] = 'br';
    else if (filename.endsWith('.gz')) headers['content-encoding'] = 'gzip';
    const uncompressed = filename.replace(/\.(br|gz|unityweb)$/, '');
    const extension = path.extname(uncompressed).toLowerCase();
    headers['content-type'] = {
      '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8',
      '.wasm': 'application/wasm', '.data': 'application/octet-stream',
      '.json': 'application/json', '.png': 'image/png', '.jpg': 'image/jpeg',
      '.ico': 'image/x-icon', '.css': 'text/css; charset=utf-8'
    }[extension] || 'application/octet-stream';
    headers['content-length'] = stat.size;
    response.writeHead(200, headers);
    if (request.method === 'HEAD') { response.end(); return; }
    const stream = fs.createReadStream(filename);
    stream.on('error', () => response.destroy());
    stream.pipe(response);
  });
});
server.listen(port, '127.0.0.1', () => console.log(`RoadSense WebGL: http://127.0.0.1:${port}/ (${root})`));
