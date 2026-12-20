// jsdom harness for the NsuoSika product screens.
//
// Loads the real `public/screens.js` into a jsdom window, stubs `fetch` with a
// route table shaped like the worker contract, and offers small helpers to
// query the rendered DOM, open a collapsible form, fill a field and submit it.
// No browser and no server: the same contract assertions the old browser suite
// made, at DOM level.
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { JSDOM } from 'jsdom';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const SCREENS_JS = readFileSync(path.join(ROOT, 'src/Chiga.Worker/public/screens.js'), 'utf8');
const ACCESS_CATALOG = readFileSync(path.join(ROOT, 'src/Chiga.Core/AccessCatalog.cs'), 'utf8');

/** Every permission string the catalog knows, so `hasGrant` mirrors a real session. */
export function allGrants() {
    const found = new Set();
    for (const match of ACCESS_CATALOG.matchAll(/"([A-Z][A-Za-z]*(?:\.[A-Za-z]+){2,})"/g)) {
        found.add(match[1]);
    }
    return [...found];
}

/**
 * Create a window with `screens.js` loaded and a stub `fetch`.
 *
 * `routes` maps `'METHOD /path'` (tenant prefix stripped, no query string) to
 * either a JSON body, a `{ status, body }` pair, or a function receiving the
 * recorded call and returning either. An unrouted call rejects the fetch.
 */
export function createUi({ routes = {}, grants = allGrants() } = {}) {
    const dom = new JSDOM('<!doctype html><html><body><div id="root"></div></body></html>', {
        url: 'http://127.0.0.1/?role=owner',
        pretendToBeVisual: true,
        runScripts: 'outside-only',
    });
    const { window } = dom;
    const calls = [];
    const table = new Map(Object.entries(routes));

    window.fetch = async (input, init = {}) => {
        const method = String(init.method ?? 'GET').toUpperCase();
        const url = new URL(String(input), 'http://127.0.0.1');
        const urlPath = url.pathname.replace(/^\/api\/v1\/tenants\/[^/]+/, '');
        const body = init.body === undefined ? null : JSON.parse(init.body);
        const call = {
            method,
            path: urlPath,
            query: Object.fromEntries(url.searchParams.entries()),
            body,
            csrf: init.headers?.['x-csrf-token'] ?? null,
        };
        calls.push(call);
        const key = `${method} ${urlPath}`;
        let entry = table.get(key);
        if (entry === undefined) {
            throw new Error(`unrouted fetch ${key}`);
        }
        if (typeof entry === 'function') {
            entry = entry(call);
        }
        const status = typeof entry?.status === 'number' ? entry.status : 200;
        const payload = typeof entry?.status === 'number' ? entry.body : entry;
        const text = payload === undefined || payload === null ? '' : JSON.stringify(payload);
        return {
            status,
            ok: status >= 200 && status < 300,
            text: async () => text,
        };
    };

    window.eval(SCREENS_JS);

    const screens = window.ChigaScreens?.SCREENS ?? {};

    /** Render a screen by rail label with a session-shaped context. */
    async function render(screenName, ctxOverrides = {}) {
        const renderer = screens[screenName];
        if (typeof renderer !== 'function') {
            throw new Error(`no screen renderer registered for ${screenName}`);
        }
        const ctx = {
            tenant: 't1',
            screen: screenName,
            csrf: 'csrf-token',
            businessDate: '2026-12-20',
            session: { permissions: [...grants] },
            refreshes: 0,
            unauthorized: 0,
            refresh() {
                ctx.refreshes += 1;
            },
            onUnauthorized() {
                ctx.unauthorized += 1;
            },
            ...ctxOverrides,
        };
        const node = await renderer(ctx);
        if (!(node instanceof window.HTMLElement)) {
            throw new Error(`${screenName} did not return an element`);
        }
        return { node, ctx };
    }

    return { window, document: window.document, calls, render, screens };
}

// ------------------------------------------------------------------ queries

/** Join the node's text nodes with spaces and collapse runs of whitespace. */
export function text(node) {
    if (!node) {
        return '';
    }
    const doc = node.ownerDocument;
    const view = doc.defaultView;
    const walker = doc.createTreeWalker(node, view.NodeFilter.SHOW_TEXT);
    const parts = [];
    while (walker.nextNode()) {
        const value = walker.currentNode.nodeValue.trim();
        if (value) {
            parts.push(value);
        }
    }
    return parts.join(' ').replace(/\s+/g, ' ').trim();
}

/** The panel whose `.panel-title` matches exactly. */
export function panel(root, title) {
    return [...root.querySelectorAll('.panel')]
        .find((node) => text(node.querySelector('.panel-title')) === title);
}

/** The stat card whose `.stat-label` matches exactly. */
export function stat(root, label) {
    return [...root.querySelectorAll('.stat-card')]
        .find((node) => text(node.querySelector('.stat-label')) === label);
}

/** Summary strings of every collapsible form inside a panel. */
export function summaries(root) {
    return [...root.querySelectorAll('details.inline-details > summary.inline-summary')]
        .map((node) => text(node));
}

/** Open the collapsible form whose summary matches exactly. */
export function openDetails(root, summary) {
    const details = [...root.querySelectorAll('details.inline-details')]
        .find((node) => text(node.querySelector('summary.inline-summary')) === summary);
    if (details === undefined) {
        throw new Error(`no form "${summary}"; found: ${JSON.stringify(summaries(root))}`);
    }
    details.open = true;
    return details;
}

/** Field labels rendered inside a form. */
export function fieldLabels(details) {
    return [...details.querySelectorAll('label.inline-label')].map((node) => text(node));
}

function control(details, label) {
    const found = [...details.querySelectorAll('label.inline-label')]
        .find((node) => text(node) === label);
    if (found === undefined) {
        throw new Error(`no field "${label}"; found: ${JSON.stringify(fieldLabels(details))}`);
    }
    const id = found.getAttribute('for');
    const node = [...details.querySelectorAll('[id]')].find((item) => item.id === id);
    if (node === undefined) {
        throw new Error(`field "${label}" has no control`);
    }
    return node;
}

export function fill(details, label, value) {
    control(details, label).value = String(value);
}

export function select(details, label, value) {
    const node = control(details, label);
    if (![...node.options].some((option) => option.value === value)) {
        throw new Error(`select "${label}" has no option "${value}"; options: ${JSON.stringify([...node.options].map((o) => o.value))}`);
    }
    node.value = value;
}

export async function submit(details) {
    const form = details.querySelector('form.inline-form');
    if (form === null) {
        throw new Error('form not found');
    }
    form.dispatchEvent(new details.ownerDocument.defaultView.Event('submit', {
        bubbles: true,
        cancelable: true,
    }));
    await settle(details.ownerDocument.defaultView);
}

/** Let the async submit handler (fetch stub + ctx.refresh) run to completion. */
export async function settle(window) {
    for (let i = 0; i < 6; i += 1) {
        await new Promise((resolve) => window.setTimeout(resolve, 0));
    }
}
