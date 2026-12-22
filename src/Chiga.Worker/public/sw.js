/* Chiga app-shell service worker.
 *
 * Caches the static shell assets only, and only as the offline fallback: every
 * request tries the network first so a renamed or rebuilt shell replaces the
 * cached copy without waiting for a cache version bump. Every /api, /bff,
 * /connect, /.well-known and /health request bypasses the worker and goes
 * straight to the network; no ledger, customer or auth response is ever
 * written to Cache Storage.
 *
 * A new worker takes over as soon as it is installed (`skipWaiting`), clears
 * the previous shell caches and claims its windows. Signed-out access windows
 * (`/platform`, `/login`, `/setup`) are navigated once so a stale cached
 * sign-in cannot linger; signed-in windows keep the operator `Reload` strip
 * and are never reloaded mid-form.
 */
const CACHE_PREFIX = 'chiga-shell-';
const CACHE_NAME = CACHE_PREFIX + 'v12';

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

const ACCESS_PATHS = ['/platform', '/login', '/setup'];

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
        await self.skipWaiting();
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
        const windows = await self.clients.matchAll({ type: 'window' });
        for (const client of windows) {
            try {
                const pathname = new URL(client.url).pathname;
                if (ACCESS_PATHS.includes(pathname) && typeof client.navigate === 'function') {
                    // Start the navigation without awaiting it: awaiting it inside
                    // the activate event blocks activation until the page reloads,
                    // and the reload waits for activation (CHIGA-D-137).
                    void client.navigate(client.url).catch(() => {});
                }
            } catch {
                // Navigating an access window is a convenience, never a condition.
            }
        }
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
            try {
                const response = await fetch(request);
                if (response && response.ok) {
                    cache.put('/index.html', response.clone()).catch(() => {});
                }
                return response;
            } catch {
                const shell = await cache.match('/index.html');
                return shell || Response.error();
            }
        })());
        return;
    }

    event.respondWith((async () => {
        const cache = await caches.open(CACHE_NAME);
        try {
            const response = await fetch(request);
            if (response && response.ok && response.type === 'basic' && !isBypass(url.pathname)) {
                cache.put(request, response.clone()).catch(() => {});
            }
            return response;
        } catch {
            const cached = await cache.match(request, { ignoreSearch: true });
            return cached || Response.error();
        }
    })());
});
