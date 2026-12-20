/* Minimal offline shell: caches the offline page and static assets. */
const CACHE_NAME = 'bm-shell-v1';
const OFFLINE_URL = '/offline.html';
const STATIC_PREFIXES = ['/css/', '/js/', '/fonts/', '/lib/', '/images/'];

self.addEventListener('install', event => {
    event.waitUntil(
        caches.open(CACHE_NAME).then(cache => cache.addAll([OFFLINE_URL])));
    self.skipWaiting();
});

self.addEventListener('activate', event => {
    event.waitUntil(self.clients.claim());
});

self.addEventListener('fetch', event => {
    const request = event.request;
    if (request.method !== 'GET') return;
    const url = new URL(request.url);
    if (url.origin !== self.location.origin) return;
    // Authenticated pages must always hit the server; only fall back offline for navigations.
    if (request.mode === 'navigate') {
        event.respondWith(fetch(request).catch(() => caches.match(OFFLINE_URL)));
        return;
    }
    if (STATIC_PREFIXES.some(prefix => url.pathname.startsWith(prefix))) {
        event.respondWith(
            caches.match(request).then(cached => cached || fetch(request).then(response => {
                if (response.ok) {
                    const copy = response.clone();
                    caches.open(CACHE_NAME).then(cache => cache.put(request, copy));
                }
                return response;
            })));
    }
});
