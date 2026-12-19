import { defineConfig } from '@playwright/test';

export default defineConfig({
    testDir: './specs',
    fullyParallel: false,
    workers: 1,
    retries: 0,
    timeout: 60_000,
    expect: { timeout: 15_000 },
    reporter: [['list']],
    use: {
        baseURL: process.env.E2E_BASE_URL ?? 'http://127.0.0.1:8799',
        channel: process.env.E2E_CHANNEL ?? 'chrome',
        headless: process.env.E2E_HEADED !== '1',
        trace: 'retain-on-failure',
        screenshot: 'only-on-failure',
    },
});
