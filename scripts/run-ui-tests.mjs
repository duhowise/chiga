#!/usr/bin/env node
// Runs the jsdom screen tests under tests/ui with the built-in node:test runner.
//
// No browser and no server: tests/ui/harness.mjs loads the real
// public/screens.js into a jsdom window with a stubbed fetch, so the tests
// assert what the screens render and what bodies they post against the same
// contract the worker serves.
//
// Setup once: npm --prefix tests/ui install
import { readdirSync } from 'node:fs';
import { spawn } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const UI_DIR = path.join(ROOT, 'tests', 'ui');

const files = readdirSync(UI_DIR)
    .filter((name) => name.endsWith('.test.mjs'))
    .sort()
    .map((name) => path.join('tests', 'ui', name));

if (files.length === 0) {
    console.error('ui tests: no tests/ui/*.test.mjs files found');
    process.exit(1);
}

const child = spawn(process.execPath, ['--test', ...files], { cwd: ROOT, stdio: 'inherit' });
child.on('exit', (code) => process.exit(code ?? 1));
