#!/usr/bin/env node
// Runs the Playwright PWA suites against local workerd.
//
// Usage:
//   node scripts/run-pwa-tests.mjs
//   node scripts/run-pwa-tests.mjs specs/a11y.spec.mjs
//   E2E_BASE_URL=http://127.0.0.1:8799 node scripts/run-pwa-tests.mjs

import { spawn } from 'node:child_process';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WORKER_DIR = path.join(ROOT, 'src', 'Chiga.Worker');
const E2E_DIR = path.join(ROOT, 'tests', 'e2e');

function freePort() {
    return new Promise((resolve, reject) => {
        const server = net.createServer();
        server.once('error', reject);
        server.listen(0, '127.0.0.1', () => {
            const { port } = server.address();
            server.close(() => resolve(port));
        });
    });
}

async function waitForHealth(base, child, logs, timeoutMs = 240000) {
    const deadline = Date.now() + timeoutMs;
    let lastError = null;
    while (Date.now() < deadline) {
        if (child && child.exitCode !== null) {
            throw new Error(`wrangler dev exited early (${child.exitCode})\n${logs.join('')}`);
        }
        try {
            const response = await fetch(`${base}/health`);
            if (response.ok) {
                return;
            }
            lastError = new Error(`health returned ${response.status}`);
        } catch (error) {
            lastError = error;
        }
        await new Promise((resolve) => setTimeout(resolve, 250));
    }
    throw new Error(`worker did not become ready: ${lastError?.message}\n${logs.join('')}`);
}

let worker = null;
let persistDir = null;
const logs = [];

async function stopWorker() {
    if (worker) {
        const proc = worker;
        worker = null;
        if (proc.exitCode === null) {
            proc.kill('SIGTERM');
            await new Promise((resolve) => {
                const timer = setTimeout(() => {
                    try { proc.kill('SIGKILL'); } catch { /* already gone */ }
                    resolve();
                }, 3000);
                proc.once('exit', () => {
                    clearTimeout(timer);
                    resolve();
                });
            });
        }
    }
    if (persistDir) {
        const dir = persistDir;
        persistDir = null;
        await rm(dir, { recursive: true, force: true }).catch(() => {});
    }
}

const SPECS = process.argv.slice(2);

function runPlaywright() {
    const args = SPECS.length > 0 ? ['test', '--', ...SPECS] : ['test'];
    return new Promise((resolve) => {
        const proc = spawn('npm', args, {
            cwd: E2E_DIR,
            env: { ...process.env, E2E_BASE_URL: baseUrl },
            stdio: 'inherit',
        });
        proc.on('exit', (code) => resolve(code ?? 1));
    });
}

let baseUrl = process.env.E2E_BASE_URL?.replace(/\/$/, '') ?? null;

try {
    if (!baseUrl) {
        const port = await freePort();
        persistDir = await mkdtemp(path.join(tmpdir(), 'chiga-pwa-e2e-'));
        baseUrl = `http://127.0.0.1:${port}`;
        worker = spawn('npx', [
            '--yes', 'wrangler', 'dev',
            '--config', 'wrangler.jsonc',
            '--ip', '127.0.0.1',
            '--port', String(port),
            '--log-level', 'error',
            '--show-interactive-dev-session=false',
            '--var', 'PLATFORM_OPERATOR_LOGIN:platform@nsuosika.local',
            '--var', 'PLATFORM_OPERATOR_PASSWORD:platform-local-2026',
            '--var', 'PLATFORM_OPERATOR_NAME:Platform Operator',
            '--persist-to', persistDir,
        ], {
            cwd: WORKER_DIR,
            env: {
                ...process.env,
                WRANGLER_SEND_METRICS: 'false',
                WRANGLER_HIDE_BANNER: 'true',
            },
            stdio: ['ignore', 'pipe', 'pipe'],
        });
        worker.stdout.on('data', (chunk) => logs.push(chunk.toString()));
        worker.stderr.on('data', (chunk) => logs.push(chunk.toString()));
        await waitForHealth(baseUrl, worker, logs);
        console.log(`workerd ready on ${baseUrl}`);
    } else {
        await waitForHealth(baseUrl, null, logs);
        console.log(`using running workerd on ${baseUrl}`);
    }

    const code = await runPlaywright();
    if (code !== 0) {
        if (logs.length > 0) {
            console.error('--- worker log tail ---');
            console.error(logs.join('').slice(-3000));
        }
        process.exitCode = code;
    }
} catch (error) {
    console.error(`PWA E2E FAIL — ${error?.message ?? error}`);
    if (logs.length > 0) {
        console.error(logs.join('').slice(-3000));
    }
    process.exitCode = 1;
} finally {
    await stopWorker();
}
