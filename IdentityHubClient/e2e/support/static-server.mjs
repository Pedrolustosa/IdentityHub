import { createReadStream, existsSync, statSync } from 'node:fs';
import { createServer } from 'node:http';
import { extname, join, normalize, relative, isAbsolute } from 'node:path';
import { contentSecurityPolicy } from './csp.ts';
import { API_ORIGIN, CLIENT_DIST, CLIENT_HOST, CLIENT_PORT } from './env.mjs';

const MIME_TYPES = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.webmanifest': 'application/manifest+json; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.ico': 'image/x-icon',
  '.webp': 'image/webp',
  '.woff2': 'font/woff2',
  '.txt': 'text/plain; charset=utf-8',
};

const NO_STORE = new Set(['/index.html', '/config.json']);
const csp = contentSecurityPolicy(API_ORIGIN);

function baseHeaders(path) {
  return {
    'Content-Security-Policy': csp,
    'X-Content-Type-Options': 'nosniff',
    'Referrer-Policy': 'no-referrer',
    'Cache-Control': NO_STORE.has(path) ? 'no-store' : 'no-cache',
  };
}

function resolveFile(pathname) {
  const target = normalize(join(CLIENT_DIST, decodeURIComponent(pathname)));
  const rel = relative(CLIENT_DIST, target);
  if (rel.startsWith('..') || isAbsolute(rel)) {
    return null;
  }
  return existsSync(target) && statSync(target).isFile() ? target : null;
}

function send(response, status, path, type, body) {
  response.writeHead(status, { ...baseHeaders(path), 'Content-Type': type });
  response.end(body);
}

function sendFile(response, file, path) {
  response.writeHead(200, {
    ...baseHeaders(path),
    'Content-Type': MIME_TYPES[extname(file).toLowerCase()] ?? 'application/octet-stream',
  });
  createReadStream(file).pipe(response);
}

if (!existsSync(join(CLIENT_DIST, 'index.html'))) {
  console.error('Client build not found. Run "npm run build" before "npm run e2e".');
  process.exit(1);
}

const server = createServer((request, response) => {
  const { pathname } = new URL(request.url ?? '/', 'http://localhost');

  if (request.method !== 'GET' && request.method !== 'HEAD') {
    send(response, 405, pathname, 'text/plain; charset=utf-8', 'Method Not Allowed');
    return;
  }

  if (pathname === '/config.json') {
    send(response, 200, pathname, MIME_TYPES['.json'], JSON.stringify({ apiUrl: API_ORIGIN }));
    return;
  }

  const file = resolveFile(pathname === '/' ? '/index.html' : pathname);
  if (file) {
    sendFile(response, file, pathname === '/' ? '/index.html' : pathname);
    return;
  }

  if (extname(pathname) === '') {
    sendFile(response, join(CLIENT_DIST, 'index.html'), '/index.html');
    return;
  }

  send(response, 404, pathname, 'text/plain; charset=utf-8', 'Not Found');
});

server.listen(CLIENT_PORT, CLIENT_HOST, () => {
  console.log(`E2E client serving the production build on ${CLIENT_HOST}:${CLIENT_PORT}.`);
});

for (const signal of ['SIGINT', 'SIGTERM', 'SIGHUP']) {
  process.on(signal, () => server.close(() => process.exit(0)));
}
