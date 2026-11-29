import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';

const root = path.resolve(process.argv[2] ?? 'out');
const prefix = (process.argv[3] ?? '/furion').replace(/\/$/, '');
const port = Number(process.argv[4] ?? 4319);

const contentTypes = new Map(Object.entries({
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
  '.map': 'application/json; charset=utf-8'
}));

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
  // 静态导出使用相对资源前缀（next.config.mjs 的 assetPrefix），目录路由必须带尾斜杠，
  // 否则浏览器会把 _next 静态资源解析到站点根而全部 404（页面停在加载面）。
  // 与 GitHub Pages 等静态宿主一致：无扩展名的目录路由先 301 到带尾斜杠的地址。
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
    response.writeHead(200, { 'Content-Type': contentTypes.get('.html') });
    fs.createReadStream(index).pipe(response);
    return;
  }
  const file = resolveFile(url.pathname);
  if (file === null || !fs.existsSync(file) || fs.statSync(file).isDirectory()) {
    // 静态托管用构建出的 404 页回答未知路由，与 GitHub Pages 等静态宿主一致。
    const notFoundFile = path.join(root, '404.html');
    if (fs.existsSync(notFoundFile) && !path.extname(url.pathname)) {
      response.writeHead(404, { 'Content-Type': contentTypes.get('.html') });
      fs.createReadStream(notFoundFile).pipe(response);
      return;
    }
    response.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' }).end('not found');
    return;
  }
  const type = contentTypes.get(path.extname(file).toLowerCase()) ?? 'application/octet-stream';
  response.writeHead(200, { 'Content-Type': type });
  fs.createReadStream(file).pipe(response);
});

server.listen(port, '127.0.0.1', () => {
  console.log('READY http://127.0.0.1:' + port + prefix + '/');
});
