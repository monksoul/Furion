import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';

const root = path.resolve(process.argv[2] ?? 'out');
const prefix = (process.argv[3] ?? '/furion').replace(/\/$/, '');
const baseHref = prefix + '/';
const port = Number(process.argv[4] ?? 4319);

function injectBase(html) {
  if (/<base\b(?:[^>"']|"[^"]*"|'[^']*')*>/i.test(html)) {
    return html.replace(/<base\b(?:[^>"']|"[^"]*"|'[^']*')*>/i, (tag) => {
      const href = /\s+href\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s/>]+))/i.exec(tag);
      const value = href ? (href[1] ?? href[2] ?? href[3]).trim() : '';
      if (value !== '' && value !== '/' && value !== './') return tag;
      if (href) return tag.replace(/\s+href\s*=\s*(?:"[^"]*"|'[^']*'|[^\s/>]+)/i, ` href="${baseHref}"`);
      return tag.replace(/\s*\/?>$/, ` href="${baseHref}">`);
    });
  }
  return html.replace(/<head\b[^>]*>/i, (head) => `${head}<base href="${baseHref}">`);
}

function sendHtml(file, status, response) {
  response.writeHead(status, { 'Content-Type': contentTypes.get('.html') });
  response.end(injectBase(fs.readFileSync(file, 'utf8')));
}

const contentTypes = new Map(
  Object.entries({
    '.html': 'text/html; charset=utf-8',
    '.js': 'text/javascript; charset=utf-8',
    '.mjs': 'text/javascript; charset=utf-8',
    '.css': 'text/css; charset=utf-8',
    '.json': 'application/json; charset=utf-8',
    '.txt': 'text/plain; charset=utf-8',
    '.svg': 'image/svg+xml',
    '.png': 'image/png',
    '.jpg': 'image/jpeg',
    '.webp': 'image/webp',
    '.ico': 'image/x-icon',
    '.woff': 'font/woff',
    '.woff2': 'font/woff2',
    '.map': 'application/json; charset=utf-8',
  }),
);

function resolveFile(urlPath) {
  const relativePath = decodeURIComponent(urlPath.slice(prefix.length));
  if (relativePath.includes('..')) return null;
  if (relativePath === '' || relativePath === '/') {
    return path.join(root, 'index.html');
  }
  const candidate = path.join(root, relativePath.replace(/^\//, ''));
  if (relativePath.endsWith('/')) {
    return path.join(candidate, 'index.html');
  }
  if (fs.existsSync(candidate) && fs.statSync(candidate).isDirectory()) {
    return path.join(candidate, 'index.html');
  }
  if (!path.extname(candidate)) {
    return path.join(candidate, 'index.html');
  }
  return candidate;
}

const server = http.createServer((request, response) => {
  const url = new URL(request.url ?? '/', 'http://127.0.0.1');
  if (url.pathname !== prefix && !url.pathname.startsWith(prefix + '/')) {
    response.writeHead(404).end('not found');
    return;
  }
  if (!url.pathname.endsWith('/')) {
    const relativePath = url.pathname.slice(prefix.length);
    if (relativePath === '' || path.extname(relativePath) === '') {
      response.writeHead(301, { Location: url.pathname + '/' + url.search });
      response.end();
      return;
    }
  }
  if (url.pathname === prefix || url.pathname === prefix + '/') {
    const index = path.join(root, 'index.html');
    if (!fs.existsSync(index)) {
      response.writeHead(404).end('no console index');
      return;
    }
    sendHtml(index, 200, response);
    return;
  }
  const file = resolveFile(url.pathname);
  if (file === null || !fs.existsSync(file) || fs.statSync(file).isDirectory()) {
    const notFoundFile = path.join(root, '404.html');
    if (fs.existsSync(notFoundFile) && !path.extname(url.pathname)) {
      sendHtml(notFoundFile, 404, response);
      return;
    }
    response.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' }).end('not found');
    return;
  }
  const ext = path.extname(file).toLowerCase();
  if (ext === '.html') {
    sendHtml(file, 200, response);
    return;
  }
  const type = contentTypes.get(ext) ?? 'application/octet-stream';
  response.writeHead(200, { 'Content-Type': type });
  fs.createReadStream(file).pipe(response);
});

server.listen(port, '127.0.0.1', () => {
  console.log('READY http://127.0.0.1:' + port + prefix + '/');
});
