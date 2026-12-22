/* Chiga app-shell service worker.
 *
 * Caches the static shell assets only. Every /api, /bff, /connect, /.well-known
 * and /health request bypasses the worker and goes straight to the network; no
 * ledger, customer or auth response is ever written to Cache Storage.
 */
const CACHE_PREFIX = 'chiga-shell-';
const CACHE_NAME = CACHE_PREFIX + 'v10';

const PRECACHE = [
    '/',
    '/index.html',
    '/app.js',
    '/screens.js',
    '/app.css',
    '/manifest.webmanifest',
    '/icons/icon-192.png',
    '/icons/icon-512.png',
    '/icons/apple-touch-icon.png',
];

const BYPASS_PREFIXES = ['/api', '/bff', '/connect', '/.well-known', '/health'];

function isBypass(pathname) {
    return BYPASS_PREFIXES.some(
        (prefix) => pathname === prefix || pathname.startsWith(prefix + '/'),
    );
}

self.addEventListener('install', (event) => {
    event.waitUntil((async () => {
        const cache = await caches.open(CACHE_NAME);
        await cache.addAll(PRECACHE.map((url) => new Request(url, { cache: 'reload' })));
    })());
});

self.addEventListener('activate', (event) => {
    event.waitUntil((async () => {
        const names = await caches.keys();
        await Promise.all(
            names
                .filter((name) => name.startsWith(CACHE_PREFIX) && name !== CACHE_NAME)
                .map((name) => caches.delete(name)),
        );
        await self.clients.claim();
    })());
});

self.addEventListener('message', (event) => {
    if (event.data && event.data.type === 'SKIP_WAITING') {
        self.skipWaiting();
    }
});

self.addEventListener('fetch', (event) => {
    const request = event.request;
    if (request.method !== 'GET') {
        return;
    }

    const url = new URL(request.url);
    if (url.origin !== self.location.origin) {
        return;
    }

    // API, auth, callbacks, health and the worker itself never enter a cache.
    if (isBypass(url.pathname) || url.pathname === '/sw.js') {
        return;
    }

    if (request.mode === 'navigate') {
        event.respondWith((async () => {
            const cache = await caches.open(CACHE_NAME);
            const shell = await cache.match('/index.html');
            if (shell) {
                return shell;
            }
            return fetch(request);
        })());
        return;
    }

    event.respondWith((async () => {
        const cache = await caches.open(CACHE_NAME);
        const cached = await cache.match(request, { ignoreSearch: true });
        if (cached) {
            return cached;
        }

        const response = await fetch(request);
        if (response && response.ok && response.type === 'basic' && !isBypass(url.pathname)) {
            cache.put(request, response.clone()).catch(() => {});
        }
        return response;
    })());
});
