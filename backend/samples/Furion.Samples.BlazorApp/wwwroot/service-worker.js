// 最小 Blazor WebAssembly service worker 夹具：不缓存，只验证 PWA 注册与作用域。
self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', (event) => event.waitUntil(self.clients.claim()));
self.addEventListener('fetch', () => { });
