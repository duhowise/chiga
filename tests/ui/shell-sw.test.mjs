import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

// The shell service worker is not executed here; these guard the three
// behaviours the browser depends on (CHIGA-D-135, CHIGA-D-137).
const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const source = readFileSync(path.join(ROOT, 'src/Chiga.Worker/public/sw.js'), 'utf8');

test('service worker activates a new shell, refreshes access windows and fetches network-first', () => {
    assert.match(source, /CACHE_NAME = CACHE_PREFIX \+ 'v\d+';/);
    assert.match(source, /await self\.skipWaiting\(\);/);
    // Awaiting client.navigate() inside activate blocks activation until the
    // page reloads, while the reload waits for activation.
    assert.doesNotMatch(source, /await\s+client\.navigate/);
    assert.match(source, /void client\.navigate\(client\.url\)\.catch\(\(\) => \{\}\);/);
    assert.match(source, /const response = await fetch\(request\);/);
});
