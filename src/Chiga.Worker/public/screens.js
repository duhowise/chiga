/* Chiga product screens.
 *
 * Renders the rail destinations against the tenant API. Every figure, state
 * word and empty state comes from the worker contract; no ledger balance is
 * stored in the browser. The sign-in screen follows frame 58 Access · sign in;
 * the setup flow follows frames 71–74 New shop.
 */
(() => {
    'use strict';

    const CURRENCY_MARK = 'GH¢';

    function el(tag, className, text) {
        const node = document.createElement(tag);
        if (className) {
            node.className = className;
        }
        if (text !== undefined && text !== null) {
            node.textContent = String(text);
        }
        return node;
    }

    function add(parent, ...children) {
        for (const child of children) {
            if (child === null || child === undefined || child === false) {
                continue;
            }
            parent.append(child instanceof Node ? child : document.createTextNode(String(child)));
        }
        return parent;
    }

    function button(label, className, onClick, attrs = {}) {
        const node = el('button', className, label);
        node.type = 'button';
        for (const [key, value] of Object.entries(attrs)) {
            if (value === true) {
                node.setAttribute(key, '');
            } else if (value !== false && value !== null && value !== undefined) {
                node.setAttribute(key, String(value));
            }
        }
        if (onClick) {
            node.addEventListener('click', onClick);
        }
        return node;
    }

    function linkButton(label, href, className = 'btn', download = false) {
        const node = el('a', className, label);
        node.href = href;
        if (download) {
            node.setAttribute('download', '');
        }
        return node;
    }

    /* The sign-in credential: the browser stretches the password with WebCrypto
     * PBKDF2 (600,000 iterations, SHA-256) and only the 32-byte result leaves
     * the device. The worker stores it behind one salted SHA-256, so prehash
     * rows run no KDF on the server. The salt is versioned: `chiga-prehash:v2`
     * is current; the retired `nsuosika-prehash:v1` derivation is kept only to
     * upgrade a row stored before the rename (CHIGA-D-133). Returns null when
     * crypto.subtle is absent (insecure context), and the caller falls back to
     * the plain password. */
    const PREHASH_SALT = 'chiga-prehash:v2';
    const LEGACY_PREHASH_SALT = 'nsuosika-prehash:v1';
    const PLATFORM_PREHASH_SALT = 'chiga-platform-prehash:v1';

    async function derivePrehash(prefix, login, password) {
        try {
            const subtle = globalThis.crypto && globalThis.crypto.subtle;
            if (!subtle || typeof subtle.deriveBits !== 'function') {
                return null;
            }
            const encoder = new TextEncoder();
            const salt = encoder.encode(`${prefix}:${String(login ?? '').trim().toLowerCase()}`);
            const material = await subtle.importKey('raw', encoder.encode(password), 'PBKDF2', false, ['deriveBits']);
            const bits = await subtle.deriveBits(
                { name: 'PBKDF2', salt, iterations: 600000, hash: 'SHA-256' },
                material,
                256,
            );
            return Array.from(new Uint8Array(bits), (byte) => byte.toString(16).padStart(2, '0')).join('');
        } catch {
            return null;
        }
    }

    async function passwordPrehash(login, password, legacy = false) {
        return derivePrehash(legacy ? LEGACY_PREHASH_SALT : PREHASH_SALT, login, password);
    }

    // Named platform operators (CHIGA-D-138) use their own salt so a shop
    // prehash can never verify a platform operator.
    async function platformPasswordPrehash(login, password) {
        return derivePrehash(PLATFORM_PREHASH_SALT, login, password);
    }

    function money(minor, mark = CURRENCY_MARK) {
        if (minor === null || minor === undefined || Number.isNaN(Number(minor))) {
            return '—';
        }
        const value = Number(minor);
        const sign = value < 0 ? '−' : '';
        return `${sign}${mark}${plainMoney(Math.abs(value))}`;
    }

    function plainMoney(minor) {
        if (minor === null || minor === undefined || Number.isNaN(Number(minor))) {
            return '—';
        }
        const value = Number(minor);
        const sign = value < 0 ? '−' : '';
        const text = (Math.abs(value) / 100).toLocaleString('en-GH', {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2,
        });
        return `${sign}${text}`;
    }

    function signedMoney(minor, mark = CURRENCY_MARK) {
        if (minor === null || minor === undefined) {
            return '—';
        }
        const value = Number(minor);
        if (value === 0) {
            return `${mark}0.00`;
        }
        return `${value < 0 ? '−' : '+'}${mark}${plainMoney(Math.abs(value))}`;
    }

    function qty(value) {
        if (value === null || value === undefined) {
            return '—';
        }
        return Number(value).toLocaleString('en-GH');
    }

    function num(value, digits = 0) {
        if (value === null || value === undefined || Number.isNaN(Number(value))) {
            return '—';
        }
        return Number(value).toLocaleString('en-GH', {
            minimumFractionDigits: digits,
            maximumFractionDigits: digits,
        });
    }

    function percent(value) {
        if (value === null || value === undefined || Number.isNaN(Number(value))) {
            return '—';
        }
        return `${Number(value).toFixed(1)}%`;
    }

    function dateLabel(iso) {
        if (!iso) {
            return '—';
        }
        const date = new Date(`${String(iso).slice(0, 10)}T00:00:00Z`);
        if (Number.isNaN(date.getTime())) {
            return String(iso);
        }
        return date.toLocaleDateString('en-GB', {
            day: 'numeric',
            month: 'short',
            year: 'numeric',
            timeZone: 'UTC',
        });
    }

    function stateChip(label, tone = 'neutral') {
        const chip = el('span', 'state-chip', label);
        chip.dataset.tone = tone;
        return chip;
    }

    function stat(label, value, note, basis, tone = 'neutral') {
        const card = el('article', 'stat-card');
        card.append(el('div', 'stat-label', label));
        const valueLine = el('div', 'stat-value', value);
        card.append(valueLine);
        if (note) {
            card.append(el('div', 'stat-note', note));
        }
        if (basis) {
            card.append(el('div', 'stat-basis', basis));
        }
        if (tone !== 'neutral') {
            card.dataset.tone = tone;
        }
        return card;
    }

    function stats(items) {
        const grid = el('div', 'stat-grid');
        for (const item of items) {
            grid.append(stat(item.label, item.value, item.note, item.basis, item.tone));
        }
        return grid;
    }

    function panel(title, options = {}) {
        const node = el('article', `panel${options.className ? ` ${options.className}` : ''}`);
        const head = el('div', 'panel-head');
        const titles = el('div', 'panel-titles');
        if (title) {
            titles.append(el('h2', 'panel-title', title));
        }
        if (options.subtitle) {
            titles.append(el('p', 'panel-sub', options.subtitle));
        }
        head.append(titles);
        if (options.chip) {
            head.append(options.chip);
        }
        if (options.actions) {
            head.append(options.actions);
        }
        if (title || options.subtitle || options.chip || options.actions) {
            node.append(head);
        }
        if (options.note) {
            node.append(el('p', 'panel-note', options.note));
        }
        return node;
    }

    function kv(rows) {
        const list = el('div', 'kv');
        for (const row of rows) {
            const item = el('div', 'kv-row');
            const left = el('div', 'kv-label-wrap');
            left.append(el('span', 'kv-label', row.label));
            if (row.note) {
                left.append(el('span', 'kv-note', row.note));
            }
            item.append(left);
            const right = el('span', `kv-value${row.tone ? ` kv-${row.tone}` : ''}`, row.value);
            item.append(right);
            list.append(item);
        }
        return list;
    }

    function checks(list, title = 'Checks') {
        if (!list || list.length === 0) {
            return null;
        }
        const node = panel(title, { className: 'checks-panel' });
        const rows = el('div', 'checks');
        for (const check of list) {
            const row = el('div', `check-row${check.holds === false ? ' check-fail' : ''}`);
            const label = el('span', 'check-label', check.label ?? check.section ?? check.check ?? '');
            const value = el('span', 'check-value', check.value ?? check.differenceLabel ?? '');
            const holds = check.holds ?? check.balanced ?? check.ok;
            const state = holds === undefined
                ? null
                : stateChip(holds ? 'Holds' : 'Open', holds ? 'neutral' : 'warning');
            add(row, label, value, state);
            rows.append(row);
        }
        node.append(rows);
        return node;
    }

    function table(columns, rows, options = {}) {
        const wrap = el('div', 'table-wrap');
        wrap.tabIndex = 0;
        const node = el('table', 'data-table');
        const head = el('thead');
        const headRow = el('tr');
        for (const column of columns) {
            const th = el('th', column.align === 'num' ? 'num' : '', column.label);
            th.scope = 'col';
            headRow.append(th);
        }
        head.append(headRow);
        node.append(head);

        const body = el('tbody');
        if (!rows || rows.length === 0) {
            const row = el('tr');
            const cell = el('td', 'empty-cell', options.empty ?? 'No rows');
            cell.colSpan = columns.length;
            row.append(cell);
            body.append(row);
        } else {
            for (const data of rows) {
                const row = el('tr');
                for (const column of columns) {
                    const td = el('td', column.align === 'num' ? 'num' : '');
                    if (column.label) {
                        td.dataset.label = String(column.label);
                    }
                    const content = column.render
                        ? column.render(data)
                        : (data[column.key] ?? '—');
                    if (content instanceof Node) {
                        td.append(content);
                    } else {
                        td.textContent = String(content);
                    }
                    row.append(td);
                }
                body.append(row);
            }
        }
        node.append(body);

        if (options.footer) {
            const foot = el('tfoot');
            const footRow = el('tr');
            for (const column of columns) {
                const td = el('td', column.align === 'num' ? 'num' : '');
                if (column.label) {
                    td.dataset.label = String(column.label);
                }
                const content = options.footer[column.key] ?? options.footer[column.label] ?? '';
                if (content instanceof Node) {
                    td.append(content);
                } else {
                    td.textContent = content === null || content === undefined ? '' : String(content);
                }
                footRow.append(td);
            }
            foot.append(footRow);
            node.append(foot);
        }
        wrap.append(node);
        return wrap;
    }

    function emptyState(text) {
        return el('p', 'empty-state', text);
    }

    function shiftBusinessDate(iso, delta) {
        const date = new Date(`${String(iso).slice(0, 10)}T00:00:00Z`);
        if (Number.isNaN(date.getTime())) {
            return null;
        }
        date.setUTCDate(date.getUTCDate() + delta);
        return date.toISOString().slice(0, 10);
    }

    function toolbar(ctx, options = {}) {
        const bar = el('div', 'toolbar');
        if (options.date !== false) {
            const field = el('label', 'date-field');
            field.append(el('span', 'date-label', 'Business date'));
            const stepper = el('div', 'date-stepper');
            const previous = button('‹', 'date-step', () => {
                const day = shiftBusinessDate(ctx.businessDate, -1);
                if (day) {
                    ctx.setBusinessDate(day);
                }
            });
            previous.setAttribute('aria-label', 'Previous day');
            const input = el('input', 'date-input');
            input.type = 'date';
            input.value = ctx.businessDate || '';
            input.addEventListener('change', () => {
                if (input.value) {
                    ctx.setBusinessDate(input.value);
                }
            });
            const next = button('›', 'date-step', () => {
                const day = shiftBusinessDate(ctx.businessDate, 1);
                if (day) {
                    ctx.setBusinessDate(day);
                }
            });
            next.setAttribute('aria-label', 'Next day');
            stepper.append(previous, input, next);
            field.append(stepper);
            bar.append(field);
        }
        if (options.leading) {
            bar.append(options.leading);
        }
        const spacer = el('div', 'toolbar-spacer');
        bar.append(spacer);
        if (options.actions) {
            bar.append(options.actions);
        }
        bar.append(button('Refresh', 'btn', () => ctx.refresh()));
        return bar;
    }

    function errorMessage(error) {
        return error?.message ? String(error.message) : 'Request · refused';
    }

    function actionRunner(target, feedback, run) {
        return async () => {
            if (target.disabled) {
                return;
            }
            const original = target.textContent;
            target.disabled = true;
            target.textContent = 'Working';
            if (feedback) {
                feedback.replaceChildren();
                feedback.hidden = true;
            }
            try {
                await run();
            } catch (error) {
                target.disabled = false;
                target.textContent = original;
                if (feedback) {
                    feedback.hidden = false;
                    feedback.replaceChildren(el('span', 'message-text', errorMessage(error)));
                }
                return;
            }
            target.disabled = false;
            target.textContent = original;
        };
    }

    function feedbackBox() {
        const box = el('div', 'screen-feedback');
        box.setAttribute('role', 'alert');
        box.hidden = true;
        return box;
    }

    function loadingNote() {
        const node = el('div', 'screen-loading');
        node.append(el('span', 'state-chip', 'Loading'), el('span', 'loading-text', 'Reading ledger'));
        return node;
    }

    class ApiError extends Error {
        constructor(status, message) {
            super(message);
            this.status = status;
        }
    }

    async function api(ctx, path, options = {}) {
        const method = (options.method ?? 'GET').toUpperCase();
        const headers = { accept: 'application/json' };
        if (method !== 'GET' && method !== 'HEAD') {
            headers['content-type'] = 'application/json';
            if (ctx.csrf) {
                headers['x-csrf-token'] = ctx.csrf;
            }
        }
        const response = await fetch(`/api/v1/tenants/${encodeURIComponent(ctx.tenant)}${path}`, {
            method,
            credentials: 'include',
            headers,
            body: options.body === undefined ? undefined : JSON.stringify(options.body),
        });
        let data = null;
        const text = await response.text();
        if (text) {
            try {
                data = JSON.parse(text);
            } catch {
                data = null;
            }
        }
        if (response.status === 401) {
            ctx.onUnauthorized();
            throw new ApiError(401, data?.error ?? 'Session · signed out');
        }
        if (!response.ok) {
            throw new ApiError(response.status, data?.error ?? `Request · ${response.status}`);
        }
        return data;
    }

    async function platformRequest(url, options = {}) {
        const headers = { accept: 'application/json' };
        if (options.csrf) {
            headers['x-csrf-token'] = options.csrf;
        }
        let body;
        if (options.body !== undefined) {
            headers['content-type'] = 'application/json';
            body = typeof options.body === 'string' ? options.body : JSON.stringify(options.body);
        }
        const response = await fetch(url, {
            method: options.method ?? 'GET',
            credentials: 'include',
            headers,
            body,
        });
        let data = null;
        const text = await response.text();
        if (text) {
            try {
                data = JSON.parse(text);
            } catch {
                data = null;
            }
        }
        if (!response.ok) {
            throw new ApiError(response.status, data?.error ?? `Request · ${response.status}`);
        }
        return data;
    }

    async function platformApi(path, options = {}) {
        return platformRequest(`/api/v1/ops${path}`, options);
    }

    async function platformTenantApi(ctx, tenant, path, options = {}) {
        return platformRequest(
            `/api/v1/tenants/${encodeURIComponent(tenant)}${path}`,
            { ...options, csrf: ctx.platformCsrf },
        );
    }

    function pageSubtitle(text) {
        return el('p', 'screen-subtitle', text);
    }

    function dateQuery(ctx) {
        return ctx.businessDate ? `date=${encodeURIComponent(ctx.businessDate)}` : '';
    }

    function withQuery(path, params) {
        const query = new URLSearchParams();
        for (const [key, value] of Object.entries(params)) {
            if (value !== null && value !== undefined && value !== '') {
                query.set(key, String(value));
            }
        }
        const text = query.toString();
        return text ? `${path}?${text}` : path;
    }

    function hasGrant(ctx, permission) {
        return (ctx.session?.permissions ?? []).includes(permission);
    }

    function localDateTimeInput() {
        const now = new Date();
        const pad = (value) => String(value).padStart(2, '0');
        return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`
            + `T${pad(now.getHours())}:${pad(now.getMinutes())}`;
    }

    // ---------------------------------------------------------------- Access

    function renderPlatformLogin(root, options) {
        const shell = el('div', 'access-shell');
        const header = el('header', 'access-head');
        const titles = el('div');
        titles.append(
            el('h1', 'header-title', 'Platform access'),
            el('p', 'header-subtitle', 'Chiga · platform operators'),
        );
        header.append(titles, el('span', 'access-status', 'Session · signed out'));
        shell.append(header);
        const layout = el('main', 'access-layout');
        const shop = el('aside', 'access-shop');
        add(
            shop,
            el('div', 'wordmark', 'Chiga'),
            el('div', 'access-shop-rule'),
            el('div', 'access-caption', 'Platform'),
            el('div', 'access-shop-name', 'Operators'),
            el('div', 'access-shop-detail', 'Tenants · health · alerts · backup'),
            el('div', 'access-shop-detail', 'No shop ledger or customer data'),
        );
        layout.append(shop);
        const card = el('form', 'access-card');
        card.noValidate = true;
        add(
            card,
            el('h2', 'access-title', 'Platform access'),
            el('div', 'access-card-shop', 'Operator sign-in'),
        );
        const loginField = el('label', 'access-field');
        loginField.append(el('span', 'access-label', 'Login'));
        const loginInput = el('input', 'access-input');
        loginInput.type = 'text';
        loginInput.name = 'login';
        loginInput.autocomplete = 'username';
        loginInput.required = true;
        loginField.append(loginInput);
        card.append(loginField);
        const passwordField = el('label', 'access-field');
        passwordField.append(el('span', 'access-label', 'Password'));
        const passwordInput = el('input', 'access-input');
        passwordInput.type = 'password';
        passwordInput.name = 'password';
        passwordInput.autocomplete = 'current-password';
        passwordInput.required = true;
        passwordField.append(passwordInput);
        card.append(passwordField);
        const feedback = feedbackBox();
        feedback.classList.add('access-error');
        const submit = el('button', 'access-submit', 'Sign in');
        submit.type = 'submit';
        add(card, feedback, submit);
        layout.append(card);
        shell.append(layout);
        root.replaceChildren(shell);
        card.addEventListener('submit', async (event) => {
            event.preventDefault();
            const login = loginInput.value.trim();
            const password = passwordInput.value;
            if (!login || !password) {
                feedback.hidden = false;
                feedback.replaceChildren(el('span', 'message-text', 'Platform · login and password required'));
                return;
            }
            submit.disabled = true;
            submit.textContent = 'Signing in';
            feedback.hidden = true;
            try {
                const prehash = await platformPasswordPrehash(login, password);
                const response = await fetch('/api/v1/ops/sessions', {
                    method: 'POST',
                    credentials: 'include',
                    headers: { accept: 'application/json', 'content-type': 'application/json' },
                    body: JSON.stringify({ login, password, ...(prehash ? { prehash } : {}) }),
                });
                let data = null;
                const text = await response.text();
                if (text) {
                    try {
                        data = JSON.parse(text);
                    } catch {
                        data = null;
                    }
                }
                if (!response.ok) {
                    throw new ApiError(response.status, data?.error ?? 'Platform · refused');
                }
                options.onSignedIn(data);
            } catch (error) {
                submit.disabled = false;
                submit.textContent = 'Sign in';
                feedback.hidden = false;
                feedback.replaceChildren(el('span', 'message-text', errorMessage(error)));
            }
        });
    }

    function renderLogin(root, options) {
        const shell = el('div', 'access-shell');
        const header = el('header', 'access-head');
        const titles = el('div');
        titles.append(
            el('h1', 'header-title', 'Access'),
            el('p', 'header-subtitle', `${options.shopName} · factory operations`),
        );
        const status = el('span', 'access-status', 'Session · signed out');
        header.append(titles, status);
        shell.append(header);

        const layout = el('main', 'access-layout');
        const shop = el('aside', 'access-shop');
        add(
            shop,
            el('div', 'wordmark', 'Chiga'),
            el('div', 'access-shop-rule'),
            el('div', 'access-caption', 'Shop'),
            el('div', 'access-shop-name', options.shopName),
            el('div', 'access-shop-detail', `${options.tenantLabel} · sachet water`),
            el('div', 'access-shop-rule'),
            el('div', 'access-shop-detail', 'Runs · Stock · Routes · Cash'),
            el('div', 'access-shop-detail', 'Access is issued by the owner'),
        );
        const setup = button('New shop · Set up', 'btn access-setup', () => options.onNavigate('/setup'));
        shop.append(setup);
        layout.append(shop);
        shell.append(layout);
        root.replaceChildren(shell);

        async function postAccess(suffix, body) {
            return fetch(`/api/v1/tenants/${encodeURIComponent(options.tenant)}${suffix}`, {
                method: 'POST',
                credentials: 'include',
                headers: { accept: 'application/json', 'content-type': 'application/json' },
                body: JSON.stringify(body),
            });
        }

        async function readBody(response) {
            let data = null;
            const text = await response.text();
            if (text) {
                try {
                    data = JSON.parse(text);
                } catch {
                    data = null;
                }
            }
            return data;
        }

        function passwordField(label, autocomplete) {
            const field = el('label', 'access-field');
            field.append(el('span', 'access-label', label));
            const row = el('div', 'access-password-row');
            const input = el('input', 'access-input');
            input.type = 'password';
            input.name = 'password';
            input.autocomplete = autocomplete;
            input.required = true;
            const show = button('Show', 'access-show', () => {
                const showing = input.type === 'text';
                input.type = showing ? 'password' : 'text';
                show.textContent = showing ? 'Show' : 'Hide';
                input.focus();
            });
            show.type = 'button';
            show.setAttribute('aria-label', 'Show password');
            add(row, input, show);
            field.append(row);
            return { field, input };
        }

        function showSignIn(notice = options.notice) {
            const card = el('form', 'access-card');
            card.noValidate = true;
            add(
                card,
                el('h2', 'access-title', 'Access'),
                el('div', 'access-card-shop', options.shopName),
            );
            if (notice) {
                card.append(el('div', 'access-notice', notice));
            }

            const loginField = el('label', 'access-field');
            loginField.append(el('span', 'access-label', 'Phone or email'));
            const loginInput = el('input', 'access-input');
            loginInput.type = 'text';
            loginInput.name = 'login';
            loginInput.autocomplete = 'username';
            loginInput.placeholder = options.ownerLogin || 'owner@chiga.local';
            loginInput.required = true;
            loginField.append(loginInput);
            card.append(loginField);

            const password = passwordField('Password', 'current-password');
            card.append(password.field);

            const line = el('div', 'access-session-line', 'Session · signed out');
            const feedback = feedbackBox();
            feedback.classList.add('access-error');
            const submit = el('button', 'access-submit', 'Sign in');
            submit.type = 'submit';
            add(card, line, feedback, submit);

            const forgot = el('button', 'access-reset', 'Forgot password?');
            forgot.type = 'button';
            forgot.addEventListener('click', () => {
                showForgot(loginInput.value.trim(), 'request', '');
            });
            card.append(forgot);
            card.append(el('div', 'access-version', 'Chiga · v1.4.0'));
            layout.replaceChildren(shop, card);

            card.addEventListener('submit', async (event) => {
                event.preventDefault();
                const login = loginInput.value.trim();
                const secret = password.input.value;
                if (!login || !secret) {
                    feedback.hidden = false;
                    feedback.replaceChildren(el('span', 'message-text', 'Access · login and password required'));
                    return;
                }
                submit.disabled = true;
                submit.textContent = 'Signing in';
                feedback.hidden = true;
                try {
                    const prehash = await passwordPrehash(login, secret);
                    let response;
                    if (prehash) {
                        response = await postAccess('/access/sessions', { login, prehash });
                        if (response.status === 401) {
                            // Older credential row: a server-side PBKDF2 hash or a
                            // prehash derived with the retired salt. Retry once with
                            // the password and both prehashes so the row upgrades.
                            const legacyPrehash = await passwordPrehash(login, secret, true);
                            response = await postAccess('/access/sessions', {
                                login,
                                password: secret,
                                prehash,
                                ...(legacyPrehash ? { legacyPrehash } : {}),
                            });
                        }
                    } else {
                        response = await postAccess('/access/sessions', { login, password: secret });
                    }
                    const data = await readBody(response);
                    if (!response.ok) {
                        throw new ApiError(response.status, data?.error ?? 'Session · refused');
                    }
                    options.onSignedIn(data);
                } catch (error) {
                    submit.disabled = false;
                    submit.textContent = 'Sign in';
                    feedback.hidden = false;
                    feedback.replaceChildren(el('span', 'message-text', errorMessage(error)));
                }
            });
        }

        function showForgot(loginValue, stage, notice) {
            const card = el('form', 'access-card');
            card.noValidate = true;
            add(
                card,
                el('h2', 'access-title', 'Reset password'),
                el('div', 'access-card-shop', options.shopName),
            );
            if (notice) {
                card.append(el('div', 'access-notice', notice));
            }

            let loginInput = null;
            let codeInput = null;
            let password = null;
            if (stage === 'request') {
                const loginField = el('label', 'access-field');
                loginField.append(el('span', 'access-label', 'Phone or email'));
                loginInput = el('input', 'access-input');
                loginInput.type = 'text';
                loginInput.name = 'login';
                loginInput.autocomplete = 'username';
                loginInput.placeholder = options.ownerLogin || 'owner@chiga.local';
                loginInput.value = loginValue || '';
                loginInput.required = true;
                loginField.append(loginInput);
                card.append(loginField);
            } else {
                const codeField = el('label', 'access-field');
                codeField.append(el('span', 'access-label', 'Code'));
                codeInput = el('input', 'access-input');
                codeInput.type = 'text';
                codeInput.name = 'code';
                codeInput.inputMode = 'numeric';
                codeInput.autocomplete = 'one-time-code';
                codeInput.required = true;
                codeField.append(codeInput);
                card.append(codeField);

                password = passwordField('New password', 'new-password');
                card.append(password.field);
            }

            const feedback = feedbackBox();
            feedback.classList.add('access-error');
            card.append(feedback);

            const actions = el('div', 'access-actions');
            const back = button('Back', 'btn', () => showSignIn());
            back.type = 'button';
            const submit = el('button', 'btn access-continue', stage === 'request' ? 'Send code' : 'Reset password');
            submit.type = 'submit';
            add(actions, back, submit);
            card.append(actions);
            layout.replaceChildren(shop, card);

            card.addEventListener('submit', async (event) => {
                event.preventDefault();
                const login = (loginInput ? loginInput.value : loginValue).trim();
                feedback.hidden = true;
                if (!login) {
                    feedback.hidden = false;
                    feedback.replaceChildren(el('span', 'message-text', 'Reset · login required'));
                    return;
                }
                if (stage === 'request') {
                    submit.disabled = true;
                    submit.textContent = 'Sending';
                    try {
                        const response = await postAccess('/access/password/forgot', { login });
                        const data = await readBody(response);
                        if (!response.ok) {
                            throw new ApiError(response.status, data?.error ?? 'Reset · refused');
                        }
                        showForgot(login, 'code', 'If that login has a verified email on file, a code is on its way.');
                    } catch (error) {
                        submit.disabled = false;
                        submit.textContent = 'Send code';
                        feedback.hidden = false;
                        feedback.replaceChildren(el('span', 'message-text', errorMessage(error)));
                    }
                    return;
                }
                const code = codeInput.value.trim();
                const secret = password.input.value;
                if (!code || !secret) {
                    feedback.hidden = false;
                    feedback.replaceChildren(el('span', 'message-text', 'Reset · code and new password required'));
                    return;
                }
                submit.disabled = true;
                submit.textContent = 'Resetting';
                try {
                    const prehash = await passwordPrehash(login, secret);
                    const response = await postAccess('/access/password/reset', {
                        login,
                        code,
                        ...(prehash ? { prehash } : { password: secret }),
                    });
                    const data = await readBody(response);
                    if (!response.ok) {
                        throw new ApiError(response.status, data?.error ?? 'Reset · refused');
                    }
                    showSignIn('Password reset · sign in');
                } catch (error) {
                    submit.disabled = false;
                    submit.textContent = 'Reset password';
                    feedback.hidden = false;
                    feedback.replaceChildren(el('span', 'message-text', errorMessage(error)));
                }
            });
        }

        showSignIn();
    }

    function renderSetup(root, options) {
        const steps = [
            { id: 1, label: 'Shop' },
            { id: 2, label: 'Owner' },
            { id: 3, label: 'Sachet line' },
            { id: 4, label: 'Money' },
        ];
        const values = {
            shopName: '',
            shopCode: '',
            manifestName: '',
            paymentInstruction: '',
            ownerFirstName: '',
            ownerLastName: '',
            ownerLogin: '',
            email: '',
            emailCode: '',
            ownerPassword: '',
            unitsPerBag: '30',
            sachetVolumeMl: '500',
            shelfLifeDays: '30',
            productSku: 'SACHET-500-30',
            productName: 'Sachet water 500 ml × 30',
            bagPrice: '',
            currency: 'GHS',
            cashAccountName: 'Cash box',
            momoWalletName: '',
            momoMsisdn: '',
            momoFloatTarget: '200.00',
            inviteCode: '',
        };
        const policy = { mode: 'open' };
        let step = 1;
        let feedbackMessage = '';

        function field(label, key, options2 = {}) {
            const wrap = el(options2.reveal ? 'div' : 'label', 'access-field');
            wrap.append(el('span', 'access-label', label));
            const input = el('input', 'access-input');
            input.type = options2.type ?? 'text';
            input.value = values[key] ?? '';
            if (options2.placeholder) {
                input.placeholder = options2.placeholder;
            }
            if (options2.min !== undefined) {
                input.min = String(options2.min);
            }
            if (options2.step) {
                input.step = options2.step;
            }
            input.addEventListener('input', () => {
                values[key] = input.value;
            });
            if (options2.reveal) {
                input.setAttribute('aria-label', label);
                const row = el('div', 'access-password-row');
                const show = button('Show', 'access-show', () => {
                    const showing = input.type === 'text';
                    input.type = showing ? 'password' : 'text';
                    show.textContent = showing ? 'Show' : 'Hide';
                    input.focus();
                });
                show.setAttribute('aria-label', 'Show password');
                add(row, input, show);
                wrap.append(row);
            } else {
                wrap.append(input);
            }
            return wrap;
        }

        function codeField() {
            const wrap = el('label', 'access-field');
            wrap.append(el('span', 'access-label', 'Email code'));
            const row = el('div', 'access-code-row');
            const input = el('input', 'access-input');
            input.type = 'text';
            input.inputMode = 'numeric';
            input.autocomplete = 'one-time-code';
            input.placeholder = '6 digits';
            input.value = values.emailCode ?? '';
            input.addEventListener('input', () => {
                values.emailCode = input.value;
            });
            const send = button('Send code', 'access-send-code', () => sendEmailCode(send));
            row.append(input, send);
            wrap.append(row);
            return wrap;
        }

        async function sendEmailCode(send) {
            if (send.disabled) {
                return;
            }
            send.disabled = true;
            send.textContent = 'Sending';
            feedbackMessage = '';
            try {
                const response = await fetch('/api/v1/public/onboarding/email', {
                    method: 'POST',
                    credentials: 'include',
                    headers: { accept: 'application/json', 'content-type': 'application/json' },
                    body: JSON.stringify({
                        email: values.email.trim(),
                        shopName: values.shopName.trim(),
                    }),
                });
                let data = null;
                const text = await response.text();
                if (text) {
                    try {
                        data = JSON.parse(text);
                    } catch {
                        data = null;
                    }
                }
                if (!response.ok) {
                    throw new ApiError(response.status, data?.error ?? 'Email · not sent');
                }
                feedbackMessage = `Code sent · check ${data?.masked ?? values.email.trim()}`;
            } catch (error) {
                feedbackMessage = errorMessage(error);
            }
            renderStep();
        }

        function renderStep() {
            if (policy.mode === 'closed') {
                const closedShell = el('div', 'access-shell setup-shell');
                const closedHeader = el('header', 'access-head');
                const closedTitles = el('div');
                closedTitles.append(
                    el('h1', 'header-title', 'Setup'),
                    el('p', 'header-subtitle', 'New shop · closed'),
                );
                closedHeader.append(closedTitles, el('span', 'access-status', 'Onboarding · closed'));
                closedShell.append(closedHeader);
                const closedLayout = el('main', 'access-layout');
                const closedCard = el('div', 'access-card');
                closedCard.append(el('h2', 'access-title', 'New shop · closed'));
                closedCard.append(el('p', 'access-note', 'Ask the platform operator for an invite'));
                const closedActions = el('div', 'access-actions');
                closedActions.append(button('Access', 'btn', () => options.onNavigate('/login')));
                closedCard.append(closedActions);
                closedLayout.append(closedCard);
                closedShell.append(closedLayout);
                root.replaceChildren(closedShell);
                return;
            }
            const shell = el('div', 'access-shell setup-shell');
            const header = el('header', 'access-head');
            const titles = el('div');
            titles.append(
                el('h1', 'header-title', 'Setup'),
                el('p', 'header-subtitle', `New shop · step ${step} of 4`),
            );
            header.append(titles, el('span', 'access-status', `Step ${step} of 4`));
            shell.append(header);

            const layout = el('main', 'access-layout');
            // The aside on Setup is only the step list: the wordmark, the shop
            // lines and "Access is issued by the owner" belong to the sign-in
            // card, not to the sign-up wizard (CHIGA-D-128).
            const aside = el('aside', 'access-shop');
            const stepList = el('ol', 'setup-steps');
            for (const item of steps) {
                const li = el('li', `setup-step${item.id === step ? ' setup-step-current' : ''}`);
                li.append(el('span', 'setup-step-no', String(item.id)));
                li.append(el('span', 'setup-step-label', item.label));
                if (item.id === step) {
                    li.setAttribute('aria-current', 'step');
                }
                stepList.append(li);
            }
            // Compact screens lift this block above the form (CHIGA-D-127).
            const progress = el('div', 'setup-progress');
            progress.append(el('div', 'access-caption setup-progress-title', 'Steps'), stepList);
            aside.append(progress);
            layout.append(aside);

            const card = el('form', 'access-card');
            card.noValidate = true;
            const stepTitle = steps.find((item) => item.id === step).label;
            card.append(el('h2', 'access-title', stepTitle));
            if (step === 1) {
                card.append(el('p', 'access-card-shop', 'Trading name · manifest name'));
                card.append(field('Trading name', 'shopName', { placeholder: 'Adom Nsuo Pure Water' }));
                card.append(field('Shop code', 'shopCode', { placeholder: 'adom-nsuo' }));
                card.append(field('Manifest name', 'manifestName', { placeholder: 'Adom Nsuo' }));
                card.append(field('Payment instruction', 'paymentInstruction', {
                    placeholder: 'Pay MTN MoMo · 024 400 0001',
                }));
                if (policy.mode === 'invite') {
                    card.append(field('Invite code', 'inviteCode', {
                        placeholder: 'Code from the platform operator',
                    }));
                }
            } else if (step === 2) {
                card.append(el('p', 'access-card-shop', 'Owner account · sign-in · email code'));
                card.append(field('First name', 'ownerFirstName', { placeholder: 'Auntie' }));
                card.append(field('Last name', 'ownerLastName', { placeholder: 'Akos' }));
                card.append(field('Phone or email', 'ownerLogin', { placeholder: 'owner@adomnsuo.gh' }));
                card.append(field('Email', 'email', { placeholder: 'owner@adomnsuo.gh' }));
                card.append(codeField());
                card.append(field('Password', 'ownerPassword', { type: 'password', reveal: true }));
            } else if (step === 3) {
                card.append(el('p', 'access-card-shop', 'Sachet line · units · price'));
                card.append(field('Units per bag', 'unitsPerBag', { type: 'number', min: 1 }));
                card.append(field('ml per sachet', 'sachetVolumeMl', { type: 'number', min: 1 }));
                card.append(field('Shelf life · days', 'shelfLifeDays', { type: 'number', min: 1 }));
                card.append(field('Product name', 'productName', { placeholder: 'Sachet water · bag' }));
                card.append(field('SKU', 'productSku', { placeholder: 'SACHET-BAG' }));
                card.append(field('Bag price · GH¢', 'bagPrice', { type: 'number', min: 0, step: '0.01', placeholder: '12.00' }));
            } else {
                card.append(el('p', 'access-card-shop', 'Cash accounts · currency'));
                card.append(field('Currency', 'currency'));
                card.append(field('Cash box', 'cashAccountName'));
                card.append(field('MoMo wallet · optional', 'momoWalletName', { placeholder: 'MTN MoMo' }));
                card.append(field('Wallet number', 'momoMsisdn', { placeholder: '024 400 0001' }));
                card.append(field('Float target · GH¢', 'momoFloatTarget', { type: 'number', step: '0.01' }));
                card.append(el('p', 'access-note', 'Leave the wallet fields blank if the shop has none'));
            }

            if (feedbackMessage) {
                const feedback = feedbackBox();
                feedback.hidden = false;
                feedback.replaceChildren(el('span', 'message-text', feedbackMessage));
                card.append(feedback);
            }

            const actions = el('div', 'access-actions');
            if (step === 1) {
                actions.append(button('Access', 'btn', () => options.onNavigate('/login')));
            } else {
                actions.append(button('Back', 'btn', () => {
                    step -= 1;
                    feedbackMessage = '';
                    renderStep();
                }));
            }
            const continueButton = el('button', 'access-continue', step === 4 ? 'Open the shop' : 'Continue');
            continueButton.type = 'submit';
            actions.append(continueButton);
            card.append(actions);
            layout.append(card);
            shell.append(layout);
            root.replaceChildren(shell);

            card.addEventListener('submit', async (event) => {
                event.preventDefault();
                feedbackMessage = '';
                if (step < 4) {
                    step += 1;
                    renderStep();
                    return;
                }
                const bagPriceMinor = Math.round(Number(values.bagPrice || 0) * 100);
                const floatMinor = Math.round(Number(values.momoFloatTarget || 0) * 100);
                const ownerPrehash = await passwordPrehash(values.ownerLogin, values.ownerPassword);
                const payload = {
                    shopName: values.shopName,
                    shopCode: values.shopCode,
                    manifestName: values.manifestName,
                    paymentInstruction: values.paymentInstruction,
                    ...(policy.mode === 'invite' ? { inviteCode: values.inviteCode } : {}),
                    ownerFirstName: values.ownerFirstName,
                    ownerLastName: values.ownerLastName,
                    ownerLogin: values.ownerLogin,
                    ownerEmail: values.email.trim(),
                    emailCode: values.emailCode.trim(),
                    ...(ownerPrehash ? { ownerPrehash } : { ownerPassword: values.ownerPassword }),
                    unitsPerBag: Number(values.unitsPerBag),
                    sachetVolumeMl: Number(values.sachetVolumeMl),
                    shelfLifeDays: Number(values.shelfLifeDays),
                    productSku: values.productSku,
                    productName: values.productName,
                    bagPriceMinor,
                    currency: values.currency,
                    cashAccountName: values.cashAccountName,
                    momoWalletName: values.momoWalletName || null,
                    momoMsisdn: values.momoMsisdn || null,
                    momoFloatTargetMinor: floatMinor,
                };
                continueButton.disabled = true;
                continueButton.textContent = 'Opening the shop';
                try {
                    const response = await fetch('/api/v1/public/onboarding', {
                        method: 'POST',
                        credentials: 'include',
                        headers: { accept: 'application/json', 'content-type': 'application/json' },
                        body: JSON.stringify(payload),
                    });
                    let data = null;
                    const text = await response.text();
                    if (text) {
                        try {
                            data = JSON.parse(text);
                        } catch {
                            data = null;
                        }
                    }
                    if (!response.ok) {
                        throw new ApiError(response.status, data?.error ?? 'Setup · refused');
                    }
                    options.onCreated(data);
                } catch (error) {
                    continueButton.disabled = false;
                    continueButton.textContent = 'Open the shop';
                    feedbackMessage = errorMessage(error);
                    if (feedbackMessage.startsWith('Email code') || feedbackMessage.startsWith('Setup · email')) {
                        step = 2;
                    }
                    renderStep();
                }
            });
        }

        renderStep();
        fetch('/api/v1/public/onboarding-policy', { headers: { accept: 'application/json' } })
            .then(async (response) => {
                if (!response.ok) {
                    return null;
                }
                const text = await response.text();
                return text ? JSON.parse(text) : null;
            })
            .then((data) => {
                const mode = data && typeof data.mode === 'string' ? data.mode : '';
                if (mode && mode !== policy.mode) {
                    policy.mode = mode;
                    renderStep();
                }
            })
            .catch(() => {
                // The wizard keeps its open default when the policy cannot be read.
            });
    }

    // ---------------------------------------------------------------- screens

    async function renderOverview(ctx) {
        let data;
        try {
            data = await api(ctx, `/overview?${dateQuery(ctx)}`);
        } catch (error) {
            if (error.status === 404 && /day not found/i.test(error.message)) {
                data = emptyOverview(ctx);
            } else {
                throw error;
            }
        }
        const screen = el('div', 'screen');
        screen.append(toolbar(ctx));
        const production = data.production ?? {};
        const moneyIn = data.moneyIn ?? {};
        const positionList = Array.isArray(data.positions)
            ? data.positions
            : [
                {
                    label: 'In stock',
                    valueMinor: data.positions?.inStockMinor,
                    basis: 'Valued at each batch\'s own cost, never a blended average',
                },
                {
                    label: 'In cash',
                    valueMinor: data.positions?.inCashMinor,
                    basis: 'Cash + MoMo + bank account balances',
                },
                {
                    label: 'In debt',
                    valueMinor: data.positions?.inDebtMinor,
                    basis: 'Equals the debtors list total',
                },
            ];

        if (data.bannerTitle || data.statusChip) {
            const statusLine = el('div', 'status-line');
            if (data.bannerTitle) {
                statusLine.append(stateChip(
                    data.identitiesBalance ? 'Balanced' : 'Open',
                    data.identitiesBalance ? 'neutral' : 'warning',
                ));
            }
            if (data.bannerTitle) {
                statusLine.append(el('span', 'status-line-text', data.bannerTitle));
            }
            if (data.bannerDetail) {
                statusLine.append(el('span', 'status-line-text', data.bannerDetail));
            }
            if (data.statusChip) {
                statusLine.append(el('span', 'status-line-text', data.statusChip));
            }
            if (data.bannerTitle || data.statusChip) {
                screen.append(statusLine);
            }
        }

        screen.append(stats(positionList.map((position) => ({
            label: position.label ?? '—',
            value: position.valueLabel ?? money(position.valueMinor),
            note: position.detail ?? position.note ?? '',
            basis: position.basis ?? '',
        }))));

        const navActions = el('div', 'action-row');
        navActions.append(
            button('Stock position', 'btn', () => ctx.navigate('Stock')),
            button('Cash book', 'btn', () => ctx.navigate('Cash book')),
            button('Debtors', 'btn', () => ctx.navigate('Debtors')),
        );
        screen.append(navActions);

        const columns = el('div', 'two-col');
        const productionPanel = panel('Production', {
            subtitle: 'Runs · good bags · cost per good bag',
        });
        productionPanel.append(stats([
            { label: 'Produced', value: qty(production.produced) },
            { label: 'Rejected', value: qty(production.rejected) },
            { label: 'Good bags', value: qty(production.goodBags) },
        ]));
        productionPanel.append(table(
            [
                { label: 'Run', key: 'runNo' },
                { label: 'Batch', key: 'batch' },
                { label: 'Good bags', key: 'goodBags', align: 'num', render: (row) => qty(row.goodBags) },
                {
                    label: 'Cost per good bag · GH¢',
                    align: 'num',
                    render: (row) => row.costLabel ?? plainMoney(row.costPerGoodBagMinor),
                },
            ],
            production.runs ?? [],
            { empty: 'No production runs' },
        ));
        if (production.blendedLabel) {
            productionPanel.append(el('p', 'panel-note', production.blendedLabel));
        } else if (production.blendedCostPerGoodBagMinor !== undefined && !production.blendedWithheld) {
            productionPanel.append(el(
                'p',
                'panel-note',
                `Cost per good bag · blended ${plainMoney(production.blendedCostPerGoodBagMinor)} reporting only`,
            ));
        }
        columns.append(productionPanel);

        const moneyPanel = panel('Money in today', { subtitle: `Value loaded out · ${plainMoney(moneyIn.valueLoadedMinor)}` });
        moneyPanel.append(kv([
            { label: 'Value loaded out', value: plainMoney(moneyIn.valueLoadedMinor) },
            { label: 'Cash collected', value: plainMoney(moneyIn.cashMinor) },
            { label: 'MoMo confirmed', value: plainMoney(moneyIn.momoConfirmedMinor) },
            { label: 'Credit invoiced', value: plainMoney(moneyIn.creditInvoicedMinor) },
            { label: 'Unsold returned', value: plainMoney(moneyIn.unsoldValueMinor) },
            { label: 'Variance', value: plainMoney(moneyIn.varianceMinor) },
            {
                label: 'Gross profit',
                value: plainMoney(moneyIn.grossMinor),
                note: `${plainMoney(moneyIn.revenueMinor)} sold − ${plainMoney(moneyIn.cogsMinor)} cost of bags sold`,
            },
            { label: 'Gross margin', value: percent(moneyIn.grossMarginPercent) },
            { label: 'Net profit', value: plainMoney(moneyIn.netMinor) },
        ]));
        columns.append(moneyPanel);
        screen.append(columns);

        const blockersPanel = panel('Blockers', {
            subtitle: data.readyToClose === true ? 'Ready to close' : 'Day close readiness',
        });
        const blockerList = Array.isArray(data.blockers)
            ? data.blockers
            : [
                { label: 'Trips settled', value: `${data.blockers?.tripsSettled ?? 0} of ${data.blockers?.tripsTotal ?? 0}`, clear: data.blockers?.tripsSettled === data.blockers?.tripsTotal },
                { label: 'MoMo wallets reconciled', value: `${data.blockers?.momoWalletsReconciled ?? 0} of ${data.blockers?.momoWalletsTotal ?? 0}`, clear: data.blockers?.momoWalletsReconciled === data.blockers?.momoWalletsTotal },
                { label: 'Variances approved', value: `${data.blockers?.variancesApproved ?? 0} of ${data.blockers?.variancesTotal ?? 0}`, clear: data.blockers?.variancesApproved === data.blockers?.variancesTotal },
                { label: 'Cash box counted', value: `${data.blockers?.cashBoxesCounted ?? 0} of ${data.blockers?.cashBoxesTotal ?? 0}`, clear: data.blockers?.cashBoxesCounted === data.blockers?.cashBoxesTotal },
            ];
        if (blockerList.length > 0) {
            blockersPanel.append(table(
                [
                    { label: 'Check', key: 'label' },
                    { label: 'Value', key: 'value' },
                    {
                        label: 'State',
                        render: (row) => stateChip(row.clear ? 'Clear' : 'Open', row.clear ? 'neutral' : 'warning'),
                    },
                ],
                blockerList,
                { empty: 'No blockers' },
            ));
        } else {
            blockersPanel.append(emptyState('No blockers'));
        }
        screen.append(blockersPanel);
        return screen;
    }

    function emptyOverview(ctx) {
        return {
            businessDate: ctx.businessDate,
            currencyMark: CURRENCY_MARK,
            statusChip: `${dateLabel(ctx.businessDate)} · no posted events`,
            positions: [
                {
                    label: 'In stock',
                    valueMinor: 0,
                    detail: 'No stock on hand',
                    basis: 'Valued at each batch\'s own cost, never a blended average',
                },
                {
                    label: 'In cash',
                    valueMinor: 0,
                    detail: 'No cash accounts',
                    basis: 'Cash + MoMo + bank account balances',
                },
                {
                    label: 'In debt',
                    valueMinor: 0,
                    detail: 'No customers owe',
                    basis: 'Equals the debtors list total',
                },
            ],
            production: {
                produced: 0,
                rejected: 0,
                goodBags: 0,
                runs: [],
                blendedWithheld: true,
            },
            moneyIn: {
                valueLoadedMinor: 0,
                cashMinor: 0,
                momoConfirmedMinor: 0,
                creditInvoicedMinor: 0,
                unsoldValueMinor: 0,
                varianceMinor: 0,
                revenueMinor: 0,
                cogsMinor: 0,
                grossMinor: 0,
                netMinor: 0,
                grossMarginPercent: 0,
            },
            blockers: [],
            readyToClose: false,
        };
    }

    async function fetchSettlementTrips(ctx) {
        try {
            return await api(ctx, `/settlement/trips?${dateQuery(ctx)}`);
        } catch (error) {
            if (error.status === 404) {
                return { businessDate: ctx.businessDate, trips: [] };
            }
            throw error;
        }
    }

    async function renderApprovals(ctx) {
        const data = await api(ctx, '/approvals');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(`Owner approvals · ${dateLabel(data.businessDate)}`));
        screen.append(toolbar(ctx, { date: false }));

        screen.append(stats([
            { label: 'Waiting', value: qty(data.pending) },
            { label: 'Held', value: qty(data.held) },
            { label: 'Approved today', value: qty(data.decidedToday) },
        ]));

        const feedback = feedbackBox();
        screen.append(feedback);

        const queue = panel('Requests', { subtitle: 'Credit override · variance', className: 'approvals-panel' });
        const columns = [
            { label: 'Request', render: (row) => row.title },
            { label: 'Detail', render: (row) => row.detail },
            { label: 'Asked by', key: 'askedBy' },
            { label: 'State', render: (row) => stateChip(row.state, row.state === 'pending' ? 'warning' : 'neutral') },
            { label: 'Amount', align: 'num', render: (row) => plainMoney(row.amountMinor) },
            { label: 'Decision', render: (row) => approvalActions(ctx, row, feedback) },
        ];
        queue.append(table(columns, data.items ?? [], { empty: 'No requests' }));
        screen.append(queue);

        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    function approvalActions(ctx, row, feedback) {
        if (row.state !== 'pending') {
            return el('span', 'muted-text', row.decidedBy ? `${row.decidedBy} · ${row.reason ?? row.state}` : row.state);
        }
        const wrap = el('div', 'action-stack');
        if (row.kind === 'credit_override') {
            const approve = button('Approve', 'btn btn-primary', () => {});
            approve.addEventListener('click', actionRunner(approve, feedback, async () => {
                await api(ctx, `/approvals/credit/${encodeURIComponent(row.reference)}/decision`, {
                    method: 'POST',
                    body: { outcome: 'approve' },
                });
                ctx.refresh();
            }));
            const reason = el('select', 'inline-select');
            for (const text of ['Over the limit', 'Unpaid invoice', 'Credit hold', 'Route closed']) {
                const option = el('option', '', text);
                option.value = text;
                reason.append(option);
            }
            const decline = button('Decline', 'btn', () => {});
            decline.addEventListener('click', actionRunner(decline, feedback, async () => {
                await api(ctx, `/approvals/credit/${encodeURIComponent(row.reference)}/decision`, {
                    method: 'POST',
                    body: { outcome: 'decline', reason: reason.value },
                });
                ctx.refresh();
            }));
            add(wrap, approve, reason, decline);
        } else if (row.kind === 'variance') {
            const resolution = el('select', 'inline-select');
            for (const [value, label] of [['charged', 'Charged to rider'], ['written_off', 'Written off'], ['resolved', 'Resolved']]) {
                const option = el('option', '', label);
                option.value = value;
                resolution.append(option);
            }
            const reason = el('input', 'inline-input');
            reason.type = 'text';
            reason.value = 'Cash short';
            reason.setAttribute('aria-label', 'Reason');
            const submit = button('Resolve', 'btn btn-primary', () => {});
            submit.addEventListener('click', actionRunner(submit, feedback, async () => {
                await api(ctx, `/approvals/variance/${encodeURIComponent(row.reference)}/resolve`, {
                    method: 'POST',
                    body: { resolution: resolution.value, reason: reason.value.trim() },
                });
                ctx.refresh();
            }));
            add(wrap, resolution, reason, submit);
        }
        return wrap;
    }

    async function renderDebtors(ctx) {
        const filter = ctx.query.filter || 'all';
        const search = ctx.query.search || '';
        const [data, invoicesData, writeOffsData] = await Promise.all([
            api(ctx, withQuery('/receivables/debtors', {
                date: ctx.businessDate,
                filter,
                search,
            })),
            api(ctx, '/sales/documents?docType=invoice').catch(() => ({ items: [] })),
            api(ctx, '/receivables/write-offs').catch(() => ({ items: [] })),
        ]);
        const invoices = invoicesData.items ?? [];
        const writeOffs = writeOffsData.items ?? [];
        const invoiceOptions = invoices.length > 0
            ? invoices.map((item) => [
                item.docNo,
                `${item.docNo} · ${item.customerName} · ${qty(item.bags)} bags · ${plainMoney(item.totalMinor)}`,
            ])
            : [['', '—']];
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Receivables · aging by due date'));

        const searchForm = el('form', 'toolbar-search');
        const searchInput = el('input', 'search-input');
        searchInput.type = 'search';
        searchInput.placeholder = 'Search customer or phone';
        searchInput.value = search;
        searchInput.setAttribute('aria-label', 'Search customer or phone');
        const searchButton = el('button', 'btn', 'Search');
        searchButton.type = 'submit';
        searchForm.append(searchInput, searchButton);
        searchForm.addEventListener('submit', (event) => {
            event.preventDefault();
            ctx.updateQuery({ search: searchInput.value.trim(), filter });
        });
        screen.append(toolbar(ctx, { leading: searchForm }));

        const chips = el('div', 'filter-chips');
        for (const [key, label, count] of [
            ['all', 'All', data.allCount],
            ['overdue', 'Overdue', data.overdueCount],
            ['over_limit', 'Over limit', data.overLimitCount],
        ]) {
            const chip = button(`${label} ${count ?? 0}`, `filter-chip${filter === key ? ' filter-chip-active' : ''}`, () => {
                ctx.updateQuery({ search, filter: key });
            });
            chip.setAttribute('aria-pressed', filter === key ? 'true' : 'false');
            chips.append(chip);
        }
        screen.append(chips);

        screen.append(stats([
            {
                label: 'Total owed',
                value: data.totalLabel ?? money(data.balanceMinor),
                note: data.matchesOwnerView
                    ? 'Matches the owner view in-debt position'
                    : 'Debtors register total',
                basis: data.creditsLabel ?? `Customer credits · ${plainMoney(data.totalCreditMinor)} · never netted into the debt`,
            },
        ]));

        const feedback = feedbackBox();
        screen.append(feedback);

        const statementHost = el('div', 'statement-host');
        const columns = [
            { label: 'Customer', render: (row) => row.customerName },
            { label: 'Balance', align: 'num', render: (row) => plainMoney(row.balanceMinor) },
            { label: 'Credit', align: 'num', render: (row) => plainMoney(row.creditMinor) },
            { label: 'Current', align: 'num', render: (row) => plainMoney(row.currentMinor) },
            { label: '1–30', align: 'num', render: (row) => plainMoney(row.days1To30Minor) },
            { label: '31–60', align: 'num', render: (row) => plainMoney(row.days31To60Minor) },
            { label: '61–90', align: 'num', render: (row) => plainMoney(row.days61To90Minor) },
            { label: '90+', align: 'num', render: (row) => plainMoney(row.over90Minor) },
            { label: 'Oldest due', render: (row) => row.oldestDueLabel ?? '—' },
            { label: 'Limit', align: 'num', render: (row) => plainMoney(row.limitMinor) },
            { label: 'Available', align: 'num', render: (row) => plainMoney(row.availableMinor) },
            { label: 'Route', render: (row) => row.routeName || row.route || '—' },
            { label: 'Last payment', render: (row) => row.lastPaymentLabel ?? '—' },
            {
                label: 'Actions',
                render: (row) => {
                    const wrap = el('div', 'action-row');
                    const statement = button('Statement', 'btn', () => {});
                    statement.addEventListener('click', () => openStatement(ctx, row.customerCode, statementHost));
                    wrap.append(statement);
                    return wrap;
                },
            },
        ];
        const debtorsTable = table(columns, data.rows ?? [], {
            empty: 'No customers match the filter',
            footer: {
                Customer: 'Total',
                Balance: plainMoney(data.balanceMinor),
                Credit: plainMoney(data.totalCreditMinor),
                Current: plainMoney(data.currentMinor),
                '1–30': plainMoney(data.days1To30Minor),
                '31–60': plainMoney(data.days31To60Minor),
                '61–90': plainMoney(data.days61To90Minor),
                '90+': plainMoney(data.over90Minor),
            },
        });
        const debtorsPanel = panel('Debtors', { subtitle: data.asOfLabel ?? `As of ${dateLabel(data.asOf)}` });
        debtorsPanel.append(debtorsTable);
        debtorsPanel.append(el('p', 'panel-note', 'Pays the oldest bill first · Aging · from due date · Excludes · consignment, deposits'));
        debtorsPanel.append(paymentForm(ctx, data.rows ?? [], feedback));
        if (hasGrant(ctx, 'Receivables.CreditNotes.Write')) {
            const creditNote = detailsForm('Record a credit note', 'Post the credit note', feedback, async (controls) => {
                await api(ctx, '/credit-notes', {
                    method: 'POST',
                    body: {
                        invoiceDocNo: controls.invoiceDocNo.value,
                        bags: Number(controls.bags.value || 0),
                        businessDate: controls.businessDate.value,
                        reason: controls.reason.value.trim() || null,
                        note: controls.note.value.trim() || null,
                    },
                });
                ctx.refresh();
            });
            creditNote.field({ key: 'invoiceDocNo', label: 'Invoice', type: 'select', options: invoiceOptions });
            creditNote.field({ key: 'bags', label: 'Bags', type: 'number', min: 1, required: true });
            creditNote.field({ key: 'businessDate', label: 'Date', type: 'date', required: true, value: ctx.businessDate });
            creditNote.field({ key: 'reason', label: 'Reason', placeholder: 'Torn bags' });
            creditNote.field({ key: 'note', label: 'Note' });
            debtorsPanel.append(creditNote.details);
        }
        if (hasGrant(ctx, 'Close.DayClose.Write')) {
            const writeOff = detailsForm('Record a write-off', 'Post the write-off', feedback, async (controls) => {
                await api(ctx, '/receivables/write-offs', {
                    method: 'POST',
                    body: {
                        invoiceDocNo: controls.invoiceDocNo.value,
                        amountMinor: moneyInput(controls, 'amount'),
                        businessDate: controls.businessDate.value,
                        reason: controls.reason.value.trim(),
                        note: controls.note.value.trim() || null,
                    },
                });
                ctx.refresh();
            });
            writeOff.field({ key: 'invoiceDocNo', label: 'Invoice', type: 'select', options: invoiceOptions });
            writeOff.field({ key: 'amount', label: 'Amount · GH¢', type: 'number', min: 0.01, step: '0.01', required: true });
            writeOff.field({ key: 'businessDate', label: 'Date', type: 'date', required: true, value: ctx.businessDate });
            writeOff.field({ key: 'reason', label: 'Reason', required: true, placeholder: 'Uncollectible balance' });
            writeOff.field({ key: 'note', label: 'Note' });
            debtorsPanel.append(writeOff.details);
        }
        screen.append(debtorsPanel);
        if (writeOffs.length > 0) {
            const writeOffsPanel = panel('Write-offs', { subtitle: `${writeOffs.length} recorded` });
            writeOffsPanel.append(table(
                [
                    { label: 'Document', key: 'docNo' },
                    { label: 'Invoice', key: 'invoiceDocNo' },
                    { label: 'Customer', key: 'customerName' },
                    { label: 'Amount', align: 'num', render: (row) => plainMoney(row.amountMinor) },
                    { label: 'Date', render: (row) => row.businessDateLabel ?? (row.businessDate ? dateLabel(row.businessDate) : '—') },
                    { label: 'Reason', key: 'reason' },
                    { label: 'Written off by', key: 'writtenOffBy' },
                ],
                writeOffs,
                { empty: 'No write-offs' },
            ));
            screen.append(writeOffsPanel);
        }
        screen.append(statementHost);

        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    function paymentForm(ctx, rows, feedback) {
        const details = el('details', 'inline-details');
        const summary = el('summary', 'inline-summary', 'Record payment');
        details.append(summary);
        const form = el('form', 'inline-form');
        const customer = el('select', 'inline-select');
        for (const row of rows) {
            const option = el('option', '', `${row.customerName} · ${plainMoney(row.balanceMinor)}`);
            option.value = row.customerCode;
            customer.append(option);
        }
        const amount = el('input', 'inline-input');
        amount.type = 'number';
        amount.min = '0.01';
        amount.step = '0.01';
        amount.placeholder = 'Amount · GH¢';
        amount.setAttribute('aria-label', 'Amount · GH¢');
        const method = el('select', 'inline-select');
        for (const value of ['cash', 'momo']) {
            const option = el('option', '', value === 'cash' ? 'Cash' : 'MoMo');
            option.value = value;
            method.append(option);
        }
        const reference = el('input', 'inline-input');
        reference.type = 'text';
        reference.placeholder = 'Reference';
        reference.setAttribute('aria-label', 'Reference');
        const submit = el('button', 'btn btn-primary', 'Post payment');
        submit.type = 'submit';
        form.append(customer, amount, method, reference, submit);
        form.addEventListener('submit', async (event) => {
            event.preventDefault();
            const minor = Math.round(Number(amount.value || 0) * 100);
            if (minor <= 0) {
                feedback.hidden = false;
                feedback.replaceChildren(el('span', 'message-text', 'Payment · amount required'));
                return;
            }
            submit.disabled = true;
            try {
                await api(ctx, '/payments', {
                    method: 'POST',
                    body: {
                        customerCode: customer.value,
                        amountMinor: minor,
                        method: method.value,
                        accountCode: method.value === 'momo' ? 'momo' : 'cash',
                        reference: reference.value.trim() || null,
                        businessDate: ctx.businessDate,
                    },
                });
                ctx.refresh();
            } catch (error) {
                submit.disabled = false;
                feedback.hidden = false;
                feedback.replaceChildren(el('span', 'message-text', errorMessage(error)));
            }
        });
        details.append(form);
        return details;
    }

    async function openStatement(ctx, customerCode, host) {
        host.replaceChildren(loadingNote());
        try {
            const data = await api(ctx, withQuery(
                `/receivables/customers/${encodeURIComponent(customerCode)}/statement`,
                { from: ctx.businessDate, to: ctx.businessDate },
            ));
            const node = panel(`Statement · ${data.customerName}`, {
                subtitle: data.periodLabel ?? `${dateLabel(data.periodStart)} – ${dateLabel(data.periodEnd)}`,
                actions: button('Close', 'btn', () => host.replaceChildren()),
            });
            node.append(stats([
                { label: 'Closing', value: money(data.closingMinor) },
                { label: 'Opening', value: money(data.openingMinor) },
                { label: 'Limit', value: money(data.limitMinor), note: `Available ${plainMoney(data.availableMinor)}` },
            ]));
            node.append(table(
                [
                    { label: 'Invoice', key: 'invoice' },
                    { label: 'Date', render: (row) => row.dateLabel },
                    { label: 'Due', render: (row) => row.dueLabel },
                    { label: 'Invoiced', align: 'num', render: (row) => plainMoney(row.invoicedMinor) },
                    { label: 'Paid', align: 'num', render: (row) => plainMoney(row.paidMinor) },
                    { label: 'Credited', align: 'num', render: (row) => plainMoney(row.creditedMinor) },
                    { label: 'Outstanding', align: 'num', render: (row) => plainMoney(row.outstandingMinor) },
                ],
                data.invoices ?? [],
                { empty: 'No invoices' },
            ));
            const checkNode = checks(data.checks);
            if (checkNode) {
                node.append(checkNode);
            }
            host.replaceChildren(node);
        } catch (error) {
            host.replaceChildren(el('p', 'empty-state', errorMessage(error)));
        }
    }

    function moneyInput(controls, key) {
        const raw = controls[key]?.value;
        if (raw === null || raw === undefined || String(raw).trim() === '') {
            return null;
        }
        return Math.round(Number(raw) * 100);
    }

    async function renderCashBook(ctx) {
        const [data, accountsData, transfersData, recsData] = await Promise.all([
            api(ctx, `/cashbook?${dateQuery(ctx)}`),
            api(ctx, '/money/accounts').catch(() => ({ accounts: [] })),
            api(ctx, '/money/transfers').catch(() => ({ transfers: [] })),
            api(ctx, '/money/reconciliations').catch(() => ({ reconciliations: [] })),
        ]);
        const accounts = accountsData.accounts ?? [];
        const transfers = transfersData.transfers ?? [];
        const reconciliations = recsData.reconciliations ?? [];
        const writable = hasGrant(ctx, 'Cash.CashBook.Write');
        const accountOptions = accounts.map((item) => [item.code, item.label ?? item.name ?? item.code]);
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.statusLine ?? 'Cash book · cash · MoMo wallets · bank'));
        screen.append(toolbar(ctx));
        const feedback = feedbackBox();
        screen.append(feedback);

        const totals = data.totals ?? {};
        screen.append(stats([
            { label: 'Closing', value: money(totals.closingMinor), note: `${data.accountCount ?? 0} accounts` },
            { label: 'In today', value: money(totals.inMinor), note: data.dateLabel },
            { label: 'Out today', value: money(totals.outMinor) },
        ]));

        const accountsPanel = panel(data.title ?? 'Accounts', { subtitle: data.subtitle });
        accountsPanel.append(table(
            [
                { label: 'Account', render: (row) => row.accountLabel || row.accountName },
                { label: 'Opening', align: 'num', render: (row) => plainMoney(row.openingMinor) },
                { label: 'In', align: 'num', render: (row) => plainMoney(row.inMinor) },
                { label: 'Out', align: 'num', render: (row) => plainMoney(row.outMinor) },
                { label: 'Closing', align: 'num', render: (row) => plainMoney(row.closingMinor) },
                { label: 'Counted', align: 'num', render: (row) => row.confirmedMinor === null || row.confirmedMinor === undefined ? '—' : plainMoney(row.confirmedMinor) },
                { label: 'Variance', align: 'num', render: (row) => row.varianceMinor === null || row.varianceMinor === undefined ? '—' : plainMoney(row.varianceMinor) },
                { label: 'Status', render: (row) => stateChip(row.statusLabel ?? row.status, row.status === 'reconciled' ? 'neutral' : 'warning') },
                { label: 'Note', render: (row) => row.note || row.reconciledBy || '—' },
            ],
            data.accounts ?? [],
            {
                empty: 'No accounts',
                footer: {
                    Account: 'Total',
                    Opening: plainMoney(totals.openingMinor),
                    In: plainMoney(totals.inMinor),
                    Out: plainMoney(totals.outMinor),
                    Closing: plainMoney(totals.closingMinor),
                },
            },
        ));
        if (writable) {
            const open = detailsForm('Open a money account', 'Open the account', feedback, async (controls) => {
                await api(ctx, '/money/accounts', {
                    method: 'POST',
                    body: {
                        code: controls.code.value.trim(),
                        name: controls.name.value.trim(),
                        kind: controls.kind.value,
                        msisdn: controls.msisdn.value.trim() || null,
                        floatTargetMinor: moneyInput(controls, 'floatTarget') ?? 0,
                        currency: controls.currency.value.trim() || 'GHS',
                    },
                });
                ctx.refresh();
            });
            open.field({ key: 'code', label: 'Code', required: true, placeholder: 'BANK-01' });
            open.field({ key: 'name', label: 'Name', required: true, placeholder: 'GCB 0041' });
            open.field({
                key: 'kind',
                label: 'Kind',
                type: 'select',
                options: [['cash', 'Cash'], ['momo', 'MoMo'], ['bank', 'Bank']],
            });
            open.field({ key: 'msisdn', label: 'MoMo number', placeholder: '024 400 0001' });
            open.field({ key: 'floatTarget', label: 'Float target · GH¢', type: 'number', min: 0, step: '0.01' });
            open.field({ key: 'currency', label: 'Currency', value: 'GHS' });
            accountsPanel.append(open.details);
        }
        screen.append(accountsPanel);

        if (data.float) {
            const floatPanel = panel('Float', { subtitle: data.float.accountLabel });
            floatPanel.append(kv([
                { label: 'Target', value: plainMoney(data.float.floatTargetMinor) },
                { label: 'Closing float', value: plainMoney(data.float.closingFloatMinor) },
                { label: 'Difference', value: plainMoney(data.float.differenceMinor) },
                { label: 'State', value: data.float.stateLabel },
            ]));
            screen.append(floatPanel);
        }

        const movementsPanel = panel('Movements', { subtitle: `${data.movementCount ?? (data.movements ?? []).length} movements` });
        movementsPanel.append(table(
            [
                { label: 'Movement', render: (row) => row.label || row.movementNo },
                { label: 'Account', render: (row) => row.accountLabel || row.accountCode },
                { label: 'Reference', render: (row) => row.reference || '—' },
                { label: 'Posted', render: (row) => row.postedAt ? row.postedAt.slice(0, 16).replace('T', ' ') : '—' },
                { label: 'Posted by', render: (row) => row.postedBy || '—' },
                { label: 'Amount', align: 'num', render: (row) => `${row.direction === 'out' ? '−' : ''}${plainMoney(row.amountMinor)}` },
            ],
            data.movements ?? [],
            { empty: 'No movements' },
        ));
        if (writable) {
            const movement = detailsForm('Post a money movement', 'Post the movement', feedback, async (controls) => {
                await api(ctx, '/money/movements', {
                    method: 'POST',
                    body: {
                        accountCode: controls.accountCode.value,
                        reason: controls.reason.value.trim(),
                        direction: controls.direction.value,
                        businessDate: controls.businessDate.value,
                        amountMinor: moneyInput(controls, 'amount') ?? 0,
                        note: controls.note.value.trim() || null,
                    },
                });
                ctx.refresh();
            });
            movement.field({
                key: 'accountCode',
                label: 'Account',
                type: 'select',
                options: accountOptions.length > 0 ? accountOptions : [['cash', 'Cash box']],
            });
            movement.field({ key: 'reason', label: 'Reason', required: true, placeholder: 'Float top-up' });
            movement.field({
                key: 'direction',
                label: 'Direction',
                type: 'select',
                options: [['in', 'In'], ['out', 'Out']],
            });
            movement.field({ key: 'businessDate', label: 'Date', type: 'date', required: true, value: ctx.businessDate });
            movement.field({ key: 'amount', label: 'Amount · GH¢', type: 'number', min: 0, step: '0.01', required: true });
            movement.field({ key: 'note', label: 'Note' });
            movementsPanel.append(movement.details);
        }
        screen.append(movementsPanel);

        const transfersPanel = panel('Transfers', { subtitle: `${transfers.length} ${transfers.length === 1 ? 'transfer' : 'transfers'}` });
        transfersPanel.append(table(
            [
                { label: 'Transfer', key: 'transferNo' },
                { label: 'From', render: (row) => row.fromAccountLabel ?? row.fromAccountCode },
                { label: 'To', render: (row) => row.toAccountLabel ?? row.toAccountCode },
                { label: 'Amount', align: 'num', render: (row) => plainMoney(row.amountMinor) },
                { label: 'Date', render: (row) => row.businessDate ? dateLabel(row.businessDate) : '—' },
                { label: 'Reason', key: 'reason' },
                { label: 'Posted by', render: (row) => row.postedBy || '—' },
            ],
            transfers,
            { empty: 'No transfers' },
        ));
        if (writable) {
            const transfer = detailsForm('Post a transfer', 'Post the transfer', feedback, async (controls) => {
                await api(ctx, '/money/transfers', {
                    method: 'POST',
                    body: {
                        fromAccountCode: controls.fromAccountCode.value,
                        toAccountCode: controls.toAccountCode.value,
                        amountMinor: moneyInput(controls, 'amount') ?? 0,
                        reason: controls.reason.value.trim(),
                        businessDate: controls.businessDate.value,
                        note: controls.note.value.trim() || null,
                    },
                });
                ctx.refresh();
            });
            transfer.field({
                key: 'fromAccountCode',
                label: 'From',
                type: 'select',
                options: accountOptions.length > 0 ? accountOptions : [['cash', 'Cash box']],
            });
            transfer.field({
                key: 'toAccountCode',
                label: 'To',
                type: 'select',
                options: accountOptions.length > 0 ? accountOptions : [['bank', 'Bank']],
            });
            transfer.field({ key: 'amount', label: 'Amount · GH¢', type: 'number', min: 0, step: '0.01', required: true });
            transfer.field({ key: 'reason', label: 'Reason', required: true, placeholder: 'Banking' });
            transfer.field({ key: 'businessDate', label: 'Date', type: 'date', required: true, value: ctx.businessDate });
            transfer.field({ key: 'note', label: 'Note' });
            transfersPanel.append(transfer.details);
        }
        const transferChecks = checks(transfersData.checks);
        if (transferChecks) {
            transfersPanel.append(transferChecks);
        }
        screen.append(transfersPanel);

        const recPanel = panel('Reconciliations', { subtitle: `${reconciliations.length} ${reconciliations.length === 1 ? 'reconciliation' : 'reconciliations'}` });
        recPanel.append(table(
            [
                { label: 'Reconciliation', render: (row) => row.reconciliationNo || '—' },
                { label: 'Account', key: 'accountLabel' },
                { label: 'Period', key: 'periodLabel' },
                { label: 'Closing', align: 'num', render: (row) => plainMoney(row.closingMinor) },
                { label: 'Observed', align: 'num', render: (row) => row.observedClosingMinor === null || row.observedClosingMinor === undefined ? '—' : plainMoney(row.observedClosingMinor) },
                { label: 'Difference', align: 'num', render: (row) => row.differenceMinor === null || row.differenceMinor === undefined ? '—' : signedMoney(row.differenceMinor) },
                { label: 'Status', render: (row) => stateChip(row.statusLabel ?? row.status, row.status === 'reconciled' || row.status === 'accepted' ? 'neutral' : 'warning') },
                { label: 'Locked by', render: (row) => row.lockedBy || '—' },
                { label: 'Accepted by', render: (row) => row.acceptedBy || '—' },
                {
                    label: 'Action',
                    render: (row) => {
                        if (!writable || row.lockedBy) {
                            return el('span', 'muted-text', '—');
                        }
                        const lock = button('Lock', 'btn', () => {});
                        lock.addEventListener('click', actionRunner(lock, feedback, async () => {
                            await api(ctx, `/money/reconciliations/${encodeURIComponent(row.reconciliationNo)}/lock`, { method: 'POST' });
                            ctx.refresh();
                        }));
                        return lock;
                    },
                },
            ],
            reconciliations,
            { empty: 'No reconciliations' },
        ));
        if (writable) {
            const reconcile = detailsForm('Reconcile a wallet', 'Post the reconciliation', feedback, async (controls) => {
                const body = {
                    accountCode: controls.accountCode.value,
                    periodStart: controls.periodStart.value,
                    periodEnd: controls.periodEnd.value,
                    statementRef: controls.statementRef.value.trim() || null,
                    note: controls.note.value.trim() || null,
                };
                const counted = moneyInput(controls, 'counted');
                const statement = moneyInput(controls, 'statement');
                const device = moneyInput(controls, 'device');
                if (counted !== null) {
                    body.countedMinor = counted;
                }
                if (statement !== null) {
                    body.statementClosingMinor = statement;
                }
                if (device !== null) {
                    body.deviceClosingMinor = device;
                }
                await api(ctx, '/money/reconciliations', { method: 'POST', body });
                ctx.refresh();
            });
            reconcile.field({
                key: 'accountCode',
                label: 'Account',
                type: 'select',
                options: accountOptions.length > 0 ? accountOptions : [['cash', 'Cash box']],
            });
            reconcile.field({ key: 'periodStart', label: 'Period start', type: 'date', required: true, value: ctx.businessDate });
            reconcile.field({ key: 'periodEnd', label: 'Period end', type: 'date', required: true, value: ctx.businessDate });
            reconcile.field({ key: 'counted', label: 'Counted · GH¢', type: 'number', min: 0, step: '0.01' });
            reconcile.field({ key: 'statement', label: 'Statement closing · GH¢', type: 'number', min: 0, step: '0.01' });
            reconcile.field({ key: 'device', label: 'Device closing · GH¢', type: 'number', min: 0, step: '0.01' });
            reconcile.field({ key: 'statementRef', label: 'Statement ref' });
            reconcile.field({ key: 'note', label: 'Note' });
            recPanel.append(reconcile.details);

            const acceptable = reconciliations.filter((row) =>
                row.lockedBy && !row.acceptedBy && Number(row.differenceMinor ?? 0) !== 0);
            if (acceptable.length > 0 && hasGrant(ctx, 'Cash.Reconciliation.Accept')) {
                const accept = detailsForm('Accept a difference', 'Accept the difference', feedback, async (controls) => {
                    await api(ctx, `/money/reconciliations/${encodeURIComponent(controls.reconciliation.value)}/accept`, {
                        method: 'POST',
                        body: { reason: controls.reason.value.trim() },
                    });
                    ctx.refresh();
                });
                accept.field({
                    key: 'reconciliation',
                    label: 'Reconciliation',
                    type: 'select',
                    options: acceptable.map((row) => [
                        row.reconciliationNo,
                        `${row.reconciliationNo} · ${row.accountLabel} · ${signedMoney(row.differenceMinor)}`,
                    ]),
                });
                accept.field({ key: 'reason', label: 'Reason', required: true, placeholder: 'Cash count short' });
                recPanel.append(accept.details);
            }
        }
        const recChecks = checks(recsData.checks);
        if (recChecks) {
            recPanel.append(recChecks);
        }
        screen.append(recPanel);

        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    function identityPanel(title, identity, moneyMode, totalLabel = 'Total') {
        const node = panel(title, {
            chip: stateChip(identity.state ?? (identity.balanced ? 'Balanced' : 'Open'), identity.balanced ? 'neutral' : 'warning'),
        });
        const rows = el('div', 'identity-rows');
        const terms = identity.terms ?? [];
        for (const term of terms) {
            const row = el('div', 'identity-row');
            const value = moneyMode ? plainMoney(term.value) : qty(term.value);
            add(
                row,
                el('span', 'identity-term', term.name),
                el('span', 'identity-operator', term.operator ?? '+'),
                el('span', 'identity-value', value),
            );
            rows.append(row);
        }
        node.append(rows);
        const footer = el('div', 'identity-total identity-equation');
        const leftValue = moneyMode ? plainMoney(identity.leftMinorOrQty) : qty(identity.leftMinorOrQty);
        const rightValue = moneyMode ? plainMoney(identity.rightMinorOrQty) : qty(identity.rightMinorOrQty);
        add(
            footer,
            el('span', 'identity-total-label', totalLabel),
            el('span', 'identity-total-left', leftValue),
            el('span', 'identity-total-eq', '='),
            el('span', 'identity-total-right', rightValue),
        );
        node.append(footer);
        if (identity.differenceLabel !== undefined) {
            node.append(el('p', 'panel-note', `Difference ${identity.differenceLabel}`));
        }
        return node;
    }

    async function renderDayClose(ctx) {
        const [data, signatures] = await Promise.all([
            api(ctx, `/close/day-close/${encodeURIComponent(ctx.businessDate)}`),
            api(ctx, `/close/day-close/${encodeURIComponent(ctx.businessDate)}/signatures`)
                .catch(() => null),
        ]);
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.subtitle ?? 'Production · stock · cash · debt'));
        screen.append(toolbar(ctx));

        const feedback = feedbackBox();
        const actions = el('div', 'action-row');
        const closed = String(data.status ?? '').toLowerCase() === 'closed';
        const packHref = `/api/v1/tenants/${encodeURIComponent(ctx.tenant)}/reports/day-close-pack/${encodeURIComponent(ctx.businessDate)}?format=pdf`;
        actions.append(linkButton('Export the pack', packHref, 'btn', true));
        if (!closed) {
            const closeButton = button('Close day', 'btn btn-primary', () => {});
            if (!data.canClose) {
                closeButton.disabled = true;
                closeButton.title = data.statusLabel ?? 'Close day';
            }
            closeButton.addEventListener('click', actionRunner(closeButton, feedback, async () => {
                await api(ctx, `/close/day-close/${encodeURIComponent(ctx.businessDate)}/close`, { method: 'POST' });
                ctx.refresh();
            }));
            actions.append(closeButton);
            if (!data.canClose) {
                actions.append(button('Cash book', 'btn', () => ctx.navigate('Cash book')));
            }
        } else {
            const reason = el('input', 'inline-input');
            reason.type = 'text';
            reason.placeholder = 'Reopen reason';
            reason.setAttribute('aria-label', 'Reopen reason');
            const reopen = button('Reopen day', 'btn', () => {});
            reopen.addEventListener('click', actionRunner(reopen, feedback, async () => {
                await api(ctx, `/close/day-close/${encodeURIComponent(ctx.businessDate)}/reopen`, {
                    method: 'POST',
                    body: { reason: reason.value.trim() },
                });
                ctx.refresh();
            }));
            add(actions, reason, reopen);
        }
        screen.append(actions);
        screen.append(feedback);

        const statusLine = el('div', 'status-line');
        add(
            statusLine,
            stateChip(data.statusBarLabel ?? data.statusLabel ?? 'Open', data.isBalanced ? 'neutral' : 'warning'),
            el('span', 'status-line-text', data.statusLabel ?? ''),
            el('span', 'status-line-text', `Period ${data.periodLabel ?? dateLabel(data.businessDate)}`),
            el('span', 'status-line-text', `Basis ${data.basis ?? '—'}`),
        );
        screen.append(statusLine);

        const identities = el('div', 'two-col');
        identities.append(identityPanel(data.bags?.label ?? 'Bags · this day', data.bags ?? {}, false, 'Produced'));
        identities.append(identityPanel(data.money?.label ?? 'Money · GH¢', data.money ?? {}, true, 'Value loaded out'));
        screen.append(identities);

        const strip = el('div', 'strip-grid');
        for (const item of [
            ['Closing depot stock', qty(data.closingDepotBags)],
            ['Recalled back', qty(data.recalledBackBags ?? 0)],
            ['Cost per good bag', data.costPerGoodBagLabel ?? '—'],
            ['Gross profit → Net profit', `${plainMoney(data.grossProfitMinor)} → ${plainMoney(data.netProfitMinor)}`],
            ['Trips · vehicles', `${data.tripsSettled ?? 0} of ${data.tripsTotal ?? 0} settled`],
            ['Cash box counted', `${data.cashAccountsCounted ?? 0} of ${data.cashAccountsTotal ?? 0}`],
        ]) {
            const cell = el('div', 'strip-cell');
            cell.append(el('div', 'strip-label', item[0]), el('div', 'strip-value', item[1]));
            strip.append(cell);
        }
        screen.append(strip);

        const positions = data.positions ?? {};
        screen.append(stats([
            { label: 'In stock', value: money(positions.inStockMinor) },
            { label: 'In cash', value: money(positions.inCashMinor) },
            { label: 'In debt', value: money(positions.inDebtMinor) },
        ]));

        const runsPanel = panel('Runs · cost per good bag');
        runsPanel.append(table(
            [
                { label: 'Run', key: 'runNo' },
                { label: 'Batch', key: 'batch' },
                { label: 'Good bags', align: 'num', render: (row) => qty(row.goodBags) },
                { label: 'Total run cost', align: 'num', render: (row) => plainMoney(row.totalRunCostMinor) },
                { label: 'Cost per good bag', align: 'num', render: (row) => row.costPerGoodBagLabel ?? plainMoney(row.costPerGoodBagMinor) },
            ],
            data.runs ?? [],
            { empty: 'No runs' },
        ));
        if (data.costBasisLabel) {
            runsPanel.append(el('p', 'panel-note', data.costBasisLabel));
        }
        screen.append(runsPanel);

        const blockersPanel = panel('Blockers', {
            subtitle: data.debtorsTieLabel ? `Debtors list vs in debt · ${data.debtorsTieLabel}` : undefined,
        });
        blockersPanel.append(table(
            [
                { label: 'Check', key: 'label' },
                { label: 'Value', key: 'value' },
                { label: 'State', render: (row) => stateChip(row.clear ? 'Clear' : 'Blocked', row.clear ? 'neutral' : 'warning') },
            ],
            data.rows ?? [],
            { empty: 'No blockers' },
        ));
        if ((data.acceptedDifferences ?? []).length > 0) {
            blockersPanel.append(table(
                [
                    { label: 'Account', key: 'accountLabel' },
                    { label: 'Counted', align: 'num', render: (row) => plainMoney(row.countedMinor) },
                    { label: 'Ledger', align: 'num', render: (row) => plainMoney(row.ledgerMinor) },
                    { label: 'Difference', align: 'num', render: (row) => plainMoney(row.differenceMinor) },
                    { label: 'Reason', key: 'reason' },
                    { label: 'Accepted by', key: 'acceptedBy' },
                ],
                data.acceptedDifferences,
                { empty: 'No accepted differences' },
            ));
        }
        screen.append(blockersPanel);

        const debtorsPanel = panel('Debtors', { subtitle: `Total ${plainMoney(data.debtorsRowsTotalMinor)}` });
        debtorsPanel.append(table(
            [
                { label: 'Customer', key: 'customer' },
                { label: 'Total', align: 'num', render: (row) => plainMoney(row.total) },
                { label: 'Current', align: 'num', render: (row) => plainMoney(row.current) },
                { label: '1–30', align: 'num', render: (row) => plainMoney(row.days1To30) },
                { label: 'Oldest due', render: (row) => row.oldestDueDate ? dateLabel(row.oldestDueDate) : '—' },
                { label: 'Invoice', render: (row) => row.invoice ?? '—' },
            ],
            data.debtors ?? [],
            { empty: 'No debtors' },
        ));
        screen.append(debtorsPanel);

        if (signatures) {
            const signaturePanel = panel('Sign-off', { subtitle: signatures.statusLabel ?? '' });
            const signatureFeedback = feedbackBox();
            signaturePanel.append(signatureFeedback);
            signaturePanel.append(kv([
                {
                    label: 'Prepared',
                    value: signatures.prepared
                        ? `${signatures.prepared.actor} · ${signatures.prepared.signedAtLabel ?? ''}`
                        : '—',
                },
                {
                    label: 'Approved',
                    value: signatures.approved
                        ? `${signatures.approved.actor} · ${signatures.approved.signedAtLabel ?? ''}`
                        : '—',
                },
            ]));
            if ((signatures.history ?? []).length > 0) {
                signaturePanel.append(table(
                    [
                        { label: 'Signature', key: 'signatureNo' },
                        { label: 'Role', key: 'role' },
                        { label: 'Actor', key: 'actor' },
                        { label: 'Signed at', key: 'signedAtLabel' },
                    ],
                    signatures.history,
                ));
            }
            if (closed) {
                const canPrepare = (hasGrant(ctx, 'Reporting.ReportSignatures.Prepare')
                    || hasGrant(ctx, 'Reporting.TrialBalance.Read')) && !signatures.prepared;
                const canApprove = hasGrant(ctx, 'Reporting.ReportSignatures.Approve')
                    && signatures.prepared && !signatures.approved;
                const actions = el('div', 'action-row');
                if (canPrepare) {
                    const prepare = button('Prepare sign-off', 'btn', () => {});
                    prepare.addEventListener('click', actionRunner(prepare, signatureFeedback, async () => {
                        await api(ctx, `/close/day-close/${encodeURIComponent(ctx.businessDate)}/signatures/prepare`, {
                            method: 'POST',
                        });
                        ctx.refresh();
                    }));
                    actions.append(prepare);
                }
                if (canApprove) {
                    const approve = button('Approve sign-off', 'btn btn-primary', () => {});
                    approve.addEventListener('click', actionRunner(approve, signatureFeedback, async () => {
                        await api(ctx, `/close/day-close/${encodeURIComponent(ctx.businessDate)}/signatures/approve`, {
                            method: 'POST',
                        });
                        ctx.refresh();
                    }));
                    actions.append(approve);
                }
                if (actions.childElementCount > 0) {
                    signaturePanel.append(actions);
                }
            }
            screen.append(signaturePanel);
        }
        return screen;
    }

    function compactRangeLabel(from, to) {
        const start = dateLabel(from);
        const end = dateLabel(to);
        const [day1, month1, year1] = start.split(' ');
        const [day2, month2, year2] = end.split(' ');
        if (year1 && year1 === year2 && month1 === month2) {
            return `${day1}–${day2} ${month1} ${year1}`;
        }
        return `${start} – ${end}`;
    }

    async function renderManagementReports(ctx) {
        const asOf = ctx.businessDate || new Date().toISOString().slice(0, 10);
        const from = `${asOf.slice(0, 7)}-01`;
        const [trend, margin, variances] = await Promise.all([
            api(ctx, withQuery('/reports/cost-trend', { from, to: asOf })),
            api(ctx, withQuery('/reports/route-margin', { from, to: asOf })),
            api(ctx, withQuery('/reports/open-variances', { asOf })),
        ]);
        const runs = trend.rows ?? [];
        const routes = margin.rows ?? [];
        const varianceRows = variances.rows ?? [];
        const runCount = trend.runCount ?? runs.length;
        const varianceCount = variances.varianceCount ?? varianceRows.length;
        const trendRange = compactRangeLabel(trend.fromDate ?? from, trend.toDate ?? asOf);
        const marginRange = compactRangeLabel(margin.fromDate ?? from, margin.toDate ?? asOf);
        const asOfDate = dateLabel(variances.asOfDate ?? asOf);

        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Management reports · cost trend · route margin · open variances'));
        screen.append(toolbar(ctx));
        screen.append(stats([
            {
                label: 'Cost per good bag',
                value: plainMoney(trend.blendedCostPerGoodBagMinor),
                note: `${qty(runCount)} ${runCount === 1 ? 'run' : 'runs'} · ${qty(trend.goodBags ?? 0)} good bags`,
            },
            {
                label: 'Route gross margin',
                value: plainMoney(margin.grossMarginMinor),
                note: `${qty(routes.length)} ${routes.length === 1 ? 'route' : 'routes'} · revenue ${plainMoney(margin.revenueMinor ?? 0)}`,
            },
            {
                label: 'Open variance',
                value: plainMoney(variances.openMinor ?? 0),
                note: `${qty(variances.openCount ?? 0)} open · ${qty(variances.resolvedCount ?? 0)} resolved`,
            },
        ]));

        const trendPanel = panel('Cost trend', { subtitle: `Cost trend · ${trendRange}` });
        trendPanel.append(table([
            { label: 'Run', key: 'runNo' },
            { label: 'Batch', key: 'batchCode' },
            { label: 'Date', render: (row) => dateLabel(row.businessDate) },
            { label: 'Product', key: 'productSku' },
            { label: 'Produced', align: 'num', render: (row) => qty(row.producedBags) },
            { label: 'Rejected', align: 'num', render: (row) => qty(row.rejectedBags) },
            { label: 'Good', align: 'num', render: (row) => qty(row.goodBags) },
            { label: 'Cost', align: 'num', render: (row) => plainMoney(row.totalCostMinor) },
            { label: 'Per good bag', align: 'num', render: (row) => plainMoney(row.costPerGoodBagMinor) },
        ], runs, {
            empty: 'No production runs',
            footer: {
                Run: `${qty(runCount)} ${runCount === 1 ? 'run' : 'runs'}`,
                Produced: qty(runs.reduce((sum, row) => sum + (row.producedBags ?? 0), 0)),
                Rejected: qty(runs.reduce((sum, row) => sum + (row.rejectedBags ?? 0), 0)),
                Good: qty(trend.goodBags ?? 0),
                Cost: plainMoney(trend.totalCostMinor ?? 0),
                'Per good bag': plainMoney(trend.blendedCostPerGoodBagMinor ?? 0),
            },
        }));
        screen.append(trendPanel);

        const marginPanel = panel('Route margin', { subtitle: `Route margin · ${marginRange}` });
        marginPanel.append(table([
            { label: 'Route', key: 'routeName' },
            { label: 'Trips', align: 'num', render: (row) => qty(row.trips) },
            { label: 'Sold', align: 'num', render: (row) => qty(row.soldBags) },
            { label: 'Returned', align: 'num', render: (row) => qty(row.returnedBags) },
            { label: 'Revenue', align: 'num', render: (row) => plainMoney(row.revenueMinor) },
            { label: 'COGS', align: 'num', render: (row) => plainMoney(row.cogsMinor) },
            { label: 'Margin', align: 'num', render: (row) => plainMoney(row.grossMarginMinor) },
            { label: 'Margin %', align: 'num', render: (row) => `${Number(row.grossMarginPercent ?? 0).toFixed(2)}%` },
        ], routes, {
            empty: 'No routes with settlements',
            footer: {
                Route: `${qty(routes.length)} ${routes.length === 1 ? 'route' : 'routes'}`,
                Trips: qty(margin.trips ?? 0),
                Sold: qty(margin.soldBags ?? 0),
                Returned: qty(routes.reduce((sum, row) => sum + (row.returnedBags ?? 0), 0)),
                Revenue: plainMoney(margin.revenueMinor ?? 0),
                COGS: plainMoney(margin.cogsMinor ?? 0),
                Margin: plainMoney(margin.grossMarginMinor ?? 0),
                'Margin %': '',
            },
        }));
        screen.append(marginPanel);

        const variancePanel = panel('Open variances', { subtitle: `Open variances · as of ${asOfDate}` });
        variancePanel.append(table([
            { label: 'Trip', key: 'tripNo' },
            { label: 'Date', render: (row) => dateLabel(row.businessDate) },
            { label: 'Route', key: 'routeName' },
            { label: 'Rider', key: 'riderName' },
            { label: 'Variance', align: 'num', render: (row) => plainMoney(row.varianceMinor) },
            { label: 'Reason', render: (row) => row.reasonLabel ?? row.reason ?? '—' },
            { label: 'State', render: (row) => row.state ?? '—' },
            { label: 'Decision', render: (row) => row.decisionNo ?? '—' },
            { label: 'Decided by', render: (row) => row.decidedBy ?? '—' },
        ], varianceRows, {
            empty: 'No variances',
            footer: {
                Trip: `${qty(varianceCount)} ${varianceCount === 1 ? 'variance' : 'variances'}`,
                State: `${qty(variances.openCount ?? 0)} open`,
            },
        }));
        screen.append(variancePanel);

        screen.append(panel('Cost trend rule', {
            note: 'Cost trend reads production runs and their cost lines; route margin reads posted sale documents and their batch costs',
        }));
        screen.append(panel('Variance rule', {
            note: 'An open variance has no approval decision; a resolved variance names the decision that closed it',
        }));
        return screen;
    }

    async function renderReports(ctx) {
        const month = (ctx.businessDate || '').slice(0, 7);
        const [data, signatures] = await Promise.all([
            api(ctx, `/reports?${dateQuery(ctx)}`),
            api(ctx, `/close/signatures?kind=trial_balance&month=${encodeURIComponent(month)}`)
                .catch(() => null),
        ]);
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.subtitle ?? 'Report documents · period · context'));
        screen.append(toolbar(ctx));

        screen.append(stats([
            { label: 'Report documents', value: qty(data.count ?? (data.reports ?? []).length), note: data.formatsLabel ?? 'PDF · CSV' },
            { label: 'Business date', value: data.dateLabel ?? dateLabel(data.businessDate) },
        ]));

        const reportMonth = (data.businessDate ?? ctx.businessDate ?? '').slice(0, 7);
        for (const item of data.reports ?? []) {
            const card = panel(item.report, {
                subtitle: `${item.content} · Period ${item.period} · Context ${item.context}`,
                chip: stateChip(item.output ?? 'PDF · CSV'),
            });
            const actions = el('div', 'action-row');
            let customer = item.defaultCustomer || (data.customers ?? [])[0] || '';
            if (item.kind === 'customer_statement') {
                const select = el('select', 'inline-select');
                select.setAttribute('aria-label', 'Customer');
                for (const name of data.customers ?? []) {
                    const option = el('option', '', name);
                    option.value = name;
                    if (name === customer) {
                        option.selected = true;
                    }
                    select.append(option);
                }
                const pdf = linkButton('PDF', '', 'btn', true);
                const csv = linkButton('CSV', '', 'btn', true);
                const updateHrefs = () => {
                    const basePath = `/api/v1/tenants/${encodeURIComponent(ctx.tenant)}/reports/customer-statement`;
                    const query = new URLSearchParams({
                        customer,
                        from: data.businessDate ?? ctx.businessDate ?? '',
                        to: data.businessDate ?? ctx.businessDate ?? '',
                    });
                    pdf.href = `${basePath}?${query.toString()}&format=pdf`;
                    csv.href = `${basePath}?${query.toString()}&format=csv`;
                };
                select.addEventListener('change', () => {
                    customer = select.value;
                    updateHrefs();
                });
                updateHrefs();
                add(actions, select, pdf, csv);
            } else {
                const basePath = item.kind === 'day_close_pack'
                    ? `/api/v1/tenants/${encodeURIComponent(ctx.tenant)}/reports/day-close-pack/${encodeURIComponent(data.businessDate ?? ctx.businessDate)}`
                    : item.kind === 'trial_balance'
                        ? `/api/v1/tenants/${encodeURIComponent(ctx.tenant)}/reports/trial-balance?month=${encodeURIComponent(reportMonth)}`
                        : `/api/v1/tenants/${encodeURIComponent(ctx.tenant)}/reports/documents/${encodeURIComponent(item.kind)}?date=${encodeURIComponent(data.businessDate ?? ctx.businessDate)}`;
                const joiner = basePath.includes('?') ? '&' : '?';
                actions.append(
                    linkButton('PDF', `${basePath}${joiner}format=pdf`, 'btn', true),
                    linkButton('CSV', `${basePath}${joiner}format=csv`, 'btn', true),
                );
            }
            card.append(actions);
            card.append(el('p', 'panel-note', `${item.defaultPeriod ?? ''} · ${item.defaultFormat?.toUpperCase() ?? 'PDF'}`));
            screen.append(card);
        }
        if ((data.reports ?? []).length === 0) {
            screen.append(emptyState('No report documents'));
        }
        if (signatures) {
            screen.append(signOffPanel(ctx, 'Trial balance sign-off', signatures, month));
        }
        return screen;
    }

    const costKindOptions = [
        ['electricity', 'Electricity'],
        ['diesel', 'Generator diesel'],
        ['labour', 'Labour'],
        ['raw_water', 'Borehole pumping'],
        ['transport', 'Transport'],
        ['spares', 'Spares'],
        ['periodic_fee', 'Periodic fees'],
        ['other', 'Other'],
    ];
    const rateCardKinds = new Set(['electricity', 'diesel', 'labour', 'raw_water', 'transport', 'spares']);
    const runStageNext = {
        planned: ['treated', 'Mark treated', 'Production.Runs.Write'],
        treated: ['filled', 'Mark filled', 'Production.Runs.Write'],
        filled: ['sealed', 'Mark sealed', 'Production.Runs.Write'],
        sealed: ['packed', 'Mark packed', 'Production.Runs.Write'],
        packed: ['submit', 'Submit for QA', 'Production.Runs.Submit'],
    };
    const lockedRunStages = new Set(['qa_hold', 'released', 'held', 'rejected']);
    const runStageLabels = {
        planned: 'Planned',
        treated: 'Treated',
        filled: 'Filled',
        sealed: 'Sealed',
        packed: 'Packed',
        qa_hold: 'QA hold',
        held: 'Held',
        released: 'Released',
        rejected: 'Rejected',
    };

    function runStageLabel(status) {
        return runStageLabels[String(status ?? '')] ?? (status ? String(status) : '—');
    }

    async function renderProduction(ctx) {
        const data = await api(ctx, `/production/runs?${dateQuery(ctx)}`);
        const runs = data.items ?? [];
        let products = [];
        try {
            products = (await api(ctx, '/configuration/products')).items ?? [];
        } catch {
            products = [];
        }
        let reasons = [];
        try {
            reasons = (await api(ctx, '/production/reject-reasons')).items ?? [];
        } catch {
            reasons = [];
        }
        let rateCards = [];
        if (hasGrant(ctx, 'Configuration.RateCards.Read')) {
            try {
                rateCards = (await api(ctx, '/configuration/rate-cards')).items ?? [];
            } catch {
                rateCards = [];
            }
        }
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Runs · batches · film · cost per good bag'));
        screen.append(toolbar(ctx));

        let produced = 0;
        let rejected = 0;
        let good = 0;
        for (const run of runs) {
            produced += Number(run.produced ?? run.bagsProduced ?? 0);
            rejected += Number(run.rejected ?? run.bagsRejected ?? 0);
            good += Number(run.goodBags ?? 0);
        }
        screen.append(stats([
            { label: 'Produced', value: qty(produced) },
            { label: 'Rejected', value: qty(rejected) },
            { label: 'Good bags', value: qty(good) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const detailHost = el('div', 'statement-host');

        const productionPanel = panel('Production runs', { subtitle: 'Planned vs actual · film · cost per good bag' });
        productionPanel.append(table(
            [
                { label: 'Run', render: (row) => row.runNo ?? row.run ?? '—' },
                { label: 'Batch', render: (row) => row.batch ?? row.batchCode ?? '—' },
                { label: 'Machine · shift', render: (row) => `${row.machine ?? '—'} · ${row.shift ?? '—'}` },
                { label: 'Produced', align: 'num', render: (row) => qty(row.produced ?? row.bagsProduced) },
                { label: 'Rejected', align: 'num', render: (row) => qty(row.rejected ?? row.bagsRejected) },
                { label: 'Good bags', align: 'num', render: (row) => qty(row.goodBags) },
                { label: 'Film · g/bag', align: 'num', render: (row) => row.filmGramsPerBag !== undefined ? num(row.filmGramsPerBag, 1) : '—' },
                {
                    label: 'Cost per good bag · GH¢',
                    align: 'num',
                    render: (row) => row.costPerGoodBagMinor !== undefined ? plainMoney(row.costPerGoodBagMinor) : '—',
                },
                { label: 'Expiry', render: (row) => row.expiryDate ? dateLabel(row.expiryDate) : '—' },
                {
                    label: 'Status',
                    render: (row) => row.status ? stateChip(runStageLabel(row.status), row.status === 'released' ? 'neutral' : 'warning') : '—',
                },
                {
                    label: 'Detail',
                    render: (row) => row.status
                        ? button('Open', 'btn', () => { void openProductionRun(ctx, row.runNo ?? row.run, detailHost, products, reasons); })
                        : el('span', 'muted-text', '—'),
                },
            ],
            runs,
            { empty: 'No production runs' },
        ));

        if (hasGrant(ctx, 'Production.Runs.Write')) {
            const productField = products.length > 0
                ? {
                    key: 'productSku',
                    label: 'Product',
                    type: 'select',
                    options: products.map((item) => [item.sku, item.name ? `${item.sku} · ${item.name}` : item.sku]),
                }
                : { key: 'productSku', label: 'Product', required: true, value: 'SACHET-BAG' };
            const reasonOptions = reasons.length > 0
                ? reasons.map((item) => [item.code, item.label])
                : [['seal_leak', 'Seal leak'], ['underfill', 'Underfill'], ['puncture', 'Puncture'], ['other', 'Other']];
            productionPanel.append(collapsibleForm(
                'Record a production run',
                [
                    { key: 'runNo', label: 'Run number', required: true, placeholder: 'R-0413' },
                    { key: 'batchCode', label: 'Batch code', required: true, placeholder: 'B-0413' },
                    { key: 'machine', label: 'Machine', required: true, value: 'M-01' },
                    { key: 'shift', label: 'Shift', value: 'A', required: true },
                    { key: 'operator', label: 'Operator', required: true, value: ctx.session?.user?.name ?? '' },
                    productField,
                    { key: 'waterSource', label: 'Water source', value: 'borehole' },
                    { key: 'bagsProduced', label: 'Bags produced', type: 'number', min: 0, required: true },
                    { key: 'bagsRejected', label: 'Rejected', type: 'number', min: 0, value: '0' },
                    { key: 'rejectReason', label: 'Reject reason', type: 'select', options: reasonOptions },
                    { key: 'waterDrawnLitres', label: 'Water drawn · litres', type: 'number', min: 0 },
                ],
                'Create the run',
                async (controls) => {
                    const bagsRejected = Number(controls.bagsRejected.value || 0);
                    const rejects = bagsRejected > 0
                        ? [{ code: controls.rejectReason.value, bags: bagsRejected }]
                        : [];
                    await api(ctx, '/production/runs', {
                        method: 'POST',
                        body: {
                            runNo: controls.runNo.value.trim(),
                            batchCode: controls.batchCode.value.trim(),
                            businessDate: ctx.businessDate,
                            machine: controls.machine.value.trim(),
                            shift: controls.shift.value.trim() || 'A',
                            operator: controls.operator.value.trim(),
                            productSku: controls.productSku.value.trim(),
                            waterSource: controls.waterSource.value.trim() || null,
                            waterDrawnLitres: controls.waterDrawnLitres.value
                                ? Number(controls.waterDrawnLitres.value)
                                : null,
                            bagsProduced: Number(controls.bagsProduced.value || 0),
                            bagsRejected,
                            rejects,
                        },
                    });
                    ctx.refresh();
                },
                feedback,
            ));
        }
        screen.append(productionPanel);

        if (reasons.length > 0 || hasGrant(ctx, 'Production.Runs.Read')) {
            const reasonsPanel = panel('Reject reasons', { subtitle: `${reasons.length} codes` });
            const canRelabel = hasGrant(ctx, 'Production.Runs.Write');
            const reasonRows = reasons.map((reason) => {
                const labelInput = el('input', 'inline-input');
                labelInput.type = 'text';
                labelInput.value = reason.label ?? '';
                labelInput.setAttribute('aria-label', `Label for ${reason.code}`);
                const lossInput = el('input');
                lossInput.type = 'checkbox';
                lossInput.checked = Boolean(reason.countsAsLoss);
                lossInput.setAttribute('aria-label', `Counts as loss for ${reason.code}`);
                const save = button('Save', 'btn', () => {});
                save.disabled = !canRelabel;
                if (canRelabel) {
                    save.addEventListener('click', actionRunner(save, feedback, async () => {
                        await api(ctx, `/production/reject-reasons/${encodeURIComponent(reason.code)}`, {
                            method: 'PUT',
                            body: {
                                label: labelInput.value.trim(),
                                countsAsLoss: lossInput.checked,
                            },
                        });
                        ctx.refresh();
                    }));
                }
                return { reason, labelInput, lossInput, save };
            });
            const reasonsTable = el('table', 'data-table');
            const head = el('thead');
            const headRow = el('tr');
            for (const heading of ['Code', 'Label', 'Counts as loss', 'Action']) {
                headRow.append(el('th', '', heading));
            }
            head.append(headRow);
            const body = el('tbody');
            for (const row of reasonRows) {
                const tr = el('tr');
                const codeCell = el('td');
                codeCell.textContent = row.reason.code;
                const labelCell = el('td');
                labelCell.append(row.labelInput);
                const lossCell = el('td');
                lossCell.append(row.lossInput);
                const actionCell = el('td');
                actionCell.append(row.save);
                tr.append(codeCell, labelCell, lossCell, actionCell);
                body.append(tr);
            }
            reasonsTable.append(head, body);
            const tableWrap = el('div', 'table-wrap');
            tableWrap.tabIndex = 0;
            tableWrap.append(reasonsTable);
            reasonsPanel.append(tableWrap);
            screen.append(reasonsPanel);
        }

        if (hasGrant(ctx, 'Configuration.RateCards.Read')) {
            const rateCardsPanel = panel('Rate cards', { subtitle: `${rateCards.length} ${rateCards.length === 1 ? 'card' : 'cards'}` });
            rateCardsPanel.append(table(
                [
                    { label: 'Code', key: 'code' },
                    { label: 'Unit', key: 'unit' },
                    { label: 'Rate', align: 'num', render: (row) => plainMoney(row.rateMinor) },
                    { label: 'Currency', key: 'currency' },
                    { label: 'Effective from', render: (row) => row.effectiveFrom ? dateLabel(row.effectiveFrom) : '—' },
                    { label: 'Effective to', render: (row) => row.effectiveTo ? dateLabel(row.effectiveTo) : '—' },
                ],
                rateCards,
                { empty: 'No rate cards' },
            ));
            if (hasGrant(ctx, 'Configuration.RateCards.Write')) {
                const rateCardForm = detailsForm('Record a rate card', 'Record the rate card', feedback, async (controls) => {
                    await api(ctx, '/configuration/rate-cards', {
                        method: 'POST',
                        body: {
                            code: controls.code.value.trim(),
                            unit: controls.unit.value.trim(),
                            rateMinor: moneyInput(controls, 'rate'),
                            currency: controls.currency.value.trim() || 'GHS',
                            effectiveFrom: controls.effectiveFrom.value,
                            effectiveTo: controls.effectiveTo.value || null,
                        },
                    });
                    ctx.refresh();
                });
                rateCardForm.field({ key: 'code', label: 'Code', required: true, placeholder: 'ECG-KWH' });
                rateCardForm.field({ key: 'unit', label: 'Unit', required: true, placeholder: 'kWh' });
                rateCardForm.field({ key: 'rate', label: 'Rate · GH¢', type: 'number', min: 0, step: '0.01', required: true });
                rateCardForm.field({ key: 'currency', label: 'Currency', value: 'GHS', required: true });
                rateCardForm.field({ key: 'effectiveFrom', label: 'Effective from', type: 'date', required: true, value: ctx.businessDate });
                rateCardForm.field({ key: 'effectiveTo', label: 'Effective to', type: 'date' });
                rateCardsPanel.append(rateCardForm.details);
            }
            screen.append(rateCardsPanel);
        }

        screen.append(detailHost);
        return screen;
    }

    async function openProductionRun(ctx, runNo, host, products, reasons) {
        host.replaceChildren(loadingNote());
        let data;
        try {
            data = await api(ctx, `/production/runs/${encodeURIComponent(runNo)}`);
        } catch (error) {
            host.replaceChildren(el('p', 'empty-state', errorMessage(error)));
            return;
        }
        const locked = lockedRunStages.has(String(data.status ?? ''));
        const writable = hasGrant(ctx, 'Production.Runs.Write');
        const feedback = feedbackBox();
        const actions = el('div', 'action-row');
        const next = runStageNext[String(data.status ?? '')];
        if (next && hasGrant(ctx, next[2])) {
            const advance = button(next[1], 'btn btn-primary', () => {});
            advance.addEventListener('click', actionRunner(advance, feedback, async () => {
                await api(ctx, `/production/runs/${encodeURIComponent(data.runNo)}/${next[0]}`, { method: 'POST' });
                await openProductionRun(ctx, runNo, host, products, reasons);
            }));
            actions.append(advance);
        }
        if (!locked && writable) {
            const derive = button('Cost from issues', 'btn', () => {});
            derive.addEventListener('click', actionRunner(derive, feedback, async () => {
                await api(ctx, `/production/runs/${encodeURIComponent(data.runNo)}/cost-lines/from-issues`, { method: 'POST' });
                await openProductionRun(ctx, runNo, host, products, reasons);
            }));
            actions.append(derive);
        }

        const node = panel(`Production run · ${data.runNo}`, {
            subtitle: `${data.productName ?? data.productSku} · ${data.machine} · shift ${data.shift}`,
            actions: button('Close', 'btn', () => host.replaceChildren()),
        });
        node.append(stats([
            { label: 'Produced', value: qty(data.bagsProduced) },
            { label: 'Rejected', value: qty(data.bagsRejected) },
            { label: 'Good bags', value: qty(data.goodBags) },
            { label: 'Film · g/bag', value: num(data.filmGramsPerBag, 1), note: data.filmNormGramsPerBag !== null && data.filmNormGramsPerBag !== undefined ? `norm ${num(data.filmNormGramsPerBag, 1)}` : '' },
            { label: 'Cost per good bag · GH¢', value: data.costPerGoodBagMinor !== null && data.costPerGoodBagMinor !== undefined ? plainMoney(data.costPerGoodBagMinor) : '—', note: `cost ${money(data.totalCostMinor)}` },
            { label: 'Status', value: runStageLabel(data.status) },
        ]));
        node.append(kv([
            { label: 'Batch', value: data.batchCode },
            { label: 'Expiry', value: data.expiryDate ? dateLabel(data.expiryDate) : '—' },
            { label: 'Operator', value: data.operator },
            { label: 'Water source', value: data.waterSource || '—' },
            { label: 'Film', value: `${num(data.filmConsumedKg, 1)} kg · ${data.filmFlagged ? 'Flagged' : 'In norm'}` },
        ]));
        if (actions.childNodes.length > 0) {
            node.append(actions);
        }
        node.append(feedback);

        if (!locked && writable) {
            node.append(collapsibleForm(
                'Issue material',
                [
                    { key: 'docNo', label: 'Document', required: true, placeholder: 'MI-1201-3' },
                    { key: 'material', label: 'Material', required: true, value: 'Film' },
                    { key: 'lot', label: 'Lot', required: true, placeholder: 'FL-2026-119' },
                    { key: 'issuedQuantity', label: 'Issued', type: 'number', min: 0, step: '0.01', required: true },
                    { key: 'consumedQuantity', label: 'Consumed', type: 'number', min: 0, step: '0.01', required: true },
                    { key: 'returnedQuantity', label: 'Returned', type: 'number', min: 0, step: '0.01', value: '0' },
                    { key: 'unit', label: 'Unit', required: true, value: 'kg' },
                    { key: 'unitCost', label: 'Unit cost · GH¢', type: 'number', min: 0, step: '0.01', required: true },
                    { key: 'fromLocation', label: 'From', required: true, value: 'depot' },
                    { key: 'toLocation', label: 'To', required: true, value: `production:${data.machine}` },
                ],
                'Issue material',
                async (controls) => {
                    await api(ctx, `/production/runs/${encodeURIComponent(data.runNo)}/issues`, {
                        method: 'POST',
                        body: {
                            docNo: controls.docNo.value.trim(),
                            fromLocation: controls.fromLocation.value.trim(),
                            toLocation: controls.toLocation.value.trim(),
                            businessDate: data.businessDate ?? ctx.businessDate,
                            issuedBy: ctx.session?.user?.name ?? data.operator,
                            lines: [{
                                material: controls.material.value.trim(),
                                lot: controls.lot.value.trim(),
                                unit: controls.unit.value.trim(),
                                issuedQuantity: Number(controls.issuedQuantity.value || 0),
                                consumedQuantity: Number(controls.consumedQuantity.value || 0),
                                returnedQuantity: Number(controls.returnedQuantity.value || 0),
                                unitCostMinor: Math.round(Number(controls.unitCost.value || 0) * 100),
                            }],
                        },
                    });
                    await openProductionRun(ctx, runNo, host, products, reasons);
                },
                feedback,
            ));
            node.append(collapsibleForm(
                'Add run cost line',
                [
                    { key: 'kind', label: 'Cost kind', type: 'select', options: costKindOptions },
                    { key: 'rateCardCode', label: 'Rate card', placeholder: 'ECG-KWH' },
                    { key: 'quantity', label: 'Quantity', type: 'number', min: 0, step: '0.01', required: true },
                    { key: 'unit', label: 'Unit', placeholder: 'kWh' },
                    { key: 'rate', label: 'Rate · GH¢', type: 'number', min: 0, step: '0.01' },
                    { key: 'currency', label: 'Currency', value: 'GHS' },
                ],
                'Add the cost line',
                async (controls) => {
                    const kind = controls.kind.value;
                    const quantity = Number(controls.quantity.value || 0);
                    const body = { kind, quantity };
                    if (rateCardKinds.has(kind)) {
                        body.rateCardCode = controls.rateCardCode.value.trim();
                    } else {
                        body.unit = controls.unit.value.trim();
                        body.rateMinor = Math.round(Number(controls.rate.value || 0) * 100);
                        body.currency = controls.currency.value.trim() || 'GHS';
                    }
                    await api(ctx, `/production/runs/${encodeURIComponent(data.runNo)}/cost-lines`, {
                        method: 'POST',
                        body,
                    });
                    await openProductionRun(ctx, runNo, host, products, reasons);
                },
                feedback,
            ));
        }

        const issueLines = [];
        for (const issue of data.materialIssues ?? []) {
            for (const line of issue.lines ?? []) {
                issueLines.push({ ...line, docNo: issue.docNo });
            }
        }
        if (issueLines.length > 0) {
            const issueCount = (data.materialIssues ?? []).length;
            const issuesPanel = panel('Material issues', { subtitle: `${issueCount} ${issueCount === 1 ? 'document' : 'documents'}` });
            issuesPanel.append(table(
                [
                    { label: 'Document', key: 'docNo' },
                    { label: 'Material', key: 'material' },
                    { label: 'Lot', key: 'lot' },
                    { label: 'Issued', align: 'num', render: (row) => num(row.issuedQuantity, 1) },
                    { label: 'Consumed', align: 'num', render: (row) => num(row.consumedQuantity, 1) },
                    { label: 'Returned', align: 'num', render: (row) => num(row.returnedQuantity, 1) },
                    { label: 'WIP', align: 'num', render: (row) => num(row.wipQuantity, 1) },
                    { label: 'Value', align: 'num', render: (row) => plainMoney(row.valueMinor) },
                ],
                issueLines,
            ));
            node.append(issuesPanel);
        }

        if ((data.costLines ?? []).length > 0) {
            const costPanel = panel('Run cost lines', { subtitle: `${data.costLines.length} ${data.costLines.length === 1 ? 'line' : 'lines'}` });
            costPanel.append(table(
                [
                    { label: 'Seq', align: 'num', key: 'sequence' },
                    { label: 'Kind', render: (row) => row.label ?? row.kind },
                    { label: 'Quantity', align: 'num', render: (row) => num(row.quantity, 2) },
                    { label: 'Unit', key: 'unit' },
                    { label: 'Rate', align: 'num', render: (row) => plainMoney(row.rateMinor) },
                    { label: 'Amount', align: 'num', render: (row) => plainMoney(row.amountMinor) },
                    { label: 'Source', key: 'source' },
                ],
                data.costLines,
            ));
            node.append(costPanel);
        }

        if ((data.rejects ?? []).length > 0) {
            const rejectPanel = panel('Reject reasons · bags');
            rejectPanel.append(table(
                [
                    { label: 'Code', key: 'code' },
                    { label: 'Label', key: 'label' },
                    { label: 'Bags', align: 'num', render: (row) => qty(row.bags) },
                    { label: 'Note', render: (row) => row.note || '—' },
                ],
                data.rejects,
            ));
            node.append(rejectPanel);
        }

        if ((data.transitions ?? []).length > 0) {
            const stagePanel = panel('Stages', { subtitle: `${data.transitions.length} transitions` });
            stagePanel.append(table(
                [
                    { label: 'Seq', align: 'num', key: 'sequence' },
                    { label: 'From', render: (row) => row.fromStatus || '—' },
                    { label: 'To', key: 'toStatus' },
                    { label: 'Moved by', key: 'movedBy' },
                    { label: 'Moved at', render: (row) => row.movedAt ? row.movedAt.slice(0, 16).replace('T', ' ') : '—' },
                ],
                data.transitions,
            ));
            node.append(stagePanel);
        }
        host.replaceChildren(node);
    }

    async function renderReleaseQueue(ctx) {
        const [data, specsData, reasonsData] = await Promise.all([
            api(ctx, `/production/runs?${dateQuery(ctx)}`),
            api(ctx, '/production/qc-specs').catch(() => ({ items: [] })),
            api(ctx, '/production/qa-reasons').catch(() => ({ items: [] })),
        ]);
        const runs = data.items ?? [];
        const specs = specsData.items ?? [];
        const reasons = reasonsData.items ?? [];
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('QA release · batch · expiry'));
        screen.append(toolbar(ctx));
        const feedback = feedbackBox();
        screen.append(feedback);
        const detailHost = el('div', 'statement-host');
        const releasePanel = panel('Release queue', { subtitle: `${runs.length} runs on the day` });
        releasePanel.append(table(
            [
                { label: 'Run', render: (row) => row.runNo ?? '—' },
                { label: 'Batch', render: (row) => row.batch ?? row.batchCode ?? '—' },
                { label: 'Machine', render: (row) => row.machine ?? '—' },
                { label: 'Good bags', align: 'num', render: (row) => qty(row.goodBags) },
                { label: 'Expiry', render: (row) => row.expiryDate ? dateLabel(row.expiryDate) : '—' },
                { label: 'Status', render: (row) => stateChip(runStageLabel(row.status ?? 'qa_hold'), 'warning') },
                {
                    label: 'Detail',
                    render: (row) => row.status
                        ? button('Open', 'btn', () => { void openQaRun(ctx, row.runNo, detailHost, reasons); })
                        : el('span', 'muted-text', '—'),
                },
            ],
            runs,
            { empty: 'No runs awaiting release' },
        ));
        screen.append(releasePanel);
        screen.append(detailHost);

        const specPanel = panel('QC specs', { subtitle: `${specs.length} ${specs.length === 1 ? 'spec' : 'specs'}` });
        specPanel.append(table(
            [
                { label: 'Code', key: 'code' },
                { label: 'Product', key: 'productSku' },
                { label: 'Name', key: 'name' },
                { label: 'Tests', align: 'num', render: (row) => qty((row.tests ?? []).length) },
                { label: 'Corrected', render: (row) => row.correctedAt ? String(row.correctedAt).slice(0, 10) : '—' },
            ],
            specs,
            { empty: 'No QC specs' },
        ));
        if (hasGrant(ctx, 'Production.Releases.Manage')) {
            const testColumns = [
                { key: 'code', label: 'Code', required: true, placeholder: 'fill_volume' },
                { key: 'name', label: 'Test', required: true, placeholder: 'Fill volume' },
                { key: 'method', label: 'Method', placeholder: 'gravimetric' },
                { key: 'limit', label: 'Limit', placeholder: '500 ± 10 ml' },
                { key: 'block', label: 'Block', type: 'select', options: [['gate', 'gate'], ['micro', 'micro']], value: 'gate' },
                { key: 'incubationHours', label: 'Hours', type: 'number', min: 0 },
            ];
            const readTests = (editor) => editor.rows().map((row) => {
                const test = {
                    code: row.code.value.trim(),
                    name: row.name.value.trim(),
                    method: row.method.value.trim(),
                    limit: row.limit.value.trim(),
                    block: row.block.value,
                };
                if (row.incubationHours.value) {
                    test.incubationHours = Number(row.incubationHours.value);
                }
                return test;
            });
            const create = detailsForm('Record a QC spec', 'Record the spec', feedback, async (controls) => {
                await api(ctx, '/production/qc-specs', {
                    method: 'POST',
                    body: {
                        productSku: controls.productSku.value.trim(),
                        code: controls.code.value.trim(),
                        name: controls.name.value.trim(),
                        tests: readTests(createTests),
                    },
                });
                ctx.refresh();
            });
            create.field({ key: 'productSku', label: 'Product', required: true, placeholder: 'SACHET-BAG' });
            create.field({ key: 'code', label: 'Spec code', required: true, placeholder: 'SACHET-01' });
            create.field({ key: 'name', label: 'Spec name', required: true, placeholder: 'Sachet 500 ml QC spec' });
            const createTests = rowEditor(testColumns, 'Add test', [{ block: 'gate' }]);
            create.add(createTests.node);
            specPanel.append(create.details);

            if (specs.length > 0) {
                const correct = detailsForm('Correct a QC spec', 'Correct the spec', feedback, async (controls) => {
                    const chosen = specs.find((item) => String(item.id) === String(controls.spec.value));
                    await api(ctx, `/production/qc-specs/${encodeURIComponent(chosen.id)}/corrections`, {
                        method: 'POST',
                        body: {
                            tests: readTests(correctTests),
                            note: controls.note.value.trim(),
                        },
                    });
                    ctx.refresh();
                });
                const specSelect = correct.field({
                    key: 'spec',
                    label: 'Spec',
                    type: 'select',
                    options: specs.map((item) => [item.id, `${item.code} · ${item.productSku}`]),
                });
                correct.field({ key: 'note', label: 'Correction note', required: true });
                const rowsFor = (item) => (item?.tests ?? []).map((test) => ({
                    ...test,
                    incubationHours: test.incubationHours ?? '',
                }));
                const correctTests = rowEditor(testColumns, 'Add test', rowsFor(specs[0]));
                correct.add(correctTests.node);
                specSelect.addEventListener('change', () => {
                    const chosen = specs.find((item) => String(item.id) === String(specSelect.value));
                    correctTests.setRows(rowsFor(chosen));
                });
                specPanel.append(correct.details);
            }
        }
        screen.append(specPanel);

        if (reasons.length > 0) {
            const reasonPanel = panel('QA reasons', { subtitle: `${reasons.length} reasons` });
            reasonPanel.append(table(
                [
                    { label: 'Code', key: 'code' },
                    { label: 'Label', key: 'label' },
                ],
                reasons,
                { empty: 'No QA reasons' },
            ));
            screen.append(reasonPanel);
        }
        return screen;
    }

    function qaTestFields(spec) {
        const fields = [];
        for (const test of spec.tests ?? []) {
            const outcomes = test.block === 'micro'
                ? [['pending', 'pending'], ['pass', 'pass'], ['fail', 'fail']]
                : [['pass', 'pass'], ['fail', 'fail']];
            fields.push({
                key: `outcome_${test.code}`,
                label: `${test.name} · ${test.block}`,
                type: 'select',
                options: outcomes,
            });
            fields.push({
                key: `result_${test.code}`,
                label: `${test.code} · result`,
                placeholder: test.limit ?? '',
            });
        }
        return fields;
    }

    function qaChecks(spec, controls) {
        return (spec.tests ?? []).map((test) => {
            const check = {
                code: test.code,
                block: test.block,
                outcome: controls[`outcome_${test.code}`].value,
            };
            const result = controls[`result_${test.code}`].value.trim();
            if (result) {
                check.result = result;
            }
            return check;
        });
    }

    async function openQaRun(ctx, runNo, host, reasons) {
        host.replaceChildren(loadingNote());
        let data;
        try {
            data = await api(ctx, `/production/runs/${encodeURIComponent(runNo)}`);
        } catch (error) {
            host.replaceChildren(el('p', 'empty-state', errorMessage(error)));
            return;
        }
        const specs = (await api(ctx, '/production/qc-specs').catch(() => ({ items: [] }))).items ?? [];
        const spec = specs.find((item) =>
            String(item.productSku ?? '').toLowerCase() === String(data.productSku ?? '').toLowerCase())
            ?? specs[0]
            ?? null;
        const feedback = feedbackBox();
        const node = panel(`Release checklist · ${data.batchCode ?? runNo}`, {
            subtitle: `Run ${data.runNo} · ${data.machine} · shift ${data.shift} · operator ${data.operator}`,
            actions: button('Close', 'btn', () => host.replaceChildren()),
        });
        node.append(stats([
            { label: 'Good bags', value: qty(data.goodBags), note: `${qty(data.bagsProduced)} produced · ${qty(data.bagsRejected)} rejected` },
            { label: 'Cost per good bag · GH¢', value: data.costPerGoodBagMinor !== null && data.costPerGoodBagMinor !== undefined ? plainMoney(data.costPerGoodBagMinor) : '—', note: `cost ${money(data.totalCostMinor)}` },
            { label: 'Expiry', value: data.expiryDate ? dateLabel(data.expiryDate) : '—' },
            { label: 'Status', value: runStageLabel(data.status) },
        ]));
        node.append(kv([
            { label: 'Batch', value: data.batchCode },
            { label: 'Product', value: data.productName ?? data.productSku },
            { label: 'QC spec', value: spec ? `${spec.code} · ${spec.name}` : '—' },
            { label: 'Operator', value: data.operator },
        ]));
        node.append(feedback);

        const decided = data.qaDecision;
        if (decided) {
            const lines = [
                { label: 'Decision', value: runStageLabel(decided.result) },
                { label: 'Sample', value: decided.sampleRef },
                { label: 'Decided by', value: decided.decidedBy },
                { label: 'Decided at', value: decided.decidedAt ? String(decided.decidedAt).slice(0, 16).replace('T', ' ') : '—' },
            ];
            if (decided.reasonLabel) {
                lines.push({ label: 'Reason', value: decided.reasonLabel });
            }
            if (decided.note) {
                lines.push({ label: 'Note', value: decided.note });
            }
            node.append(kv(lines));
            if ((decided.checks ?? []).length > 0) {
                const checkPanel = panel('Checklist', { subtitle: `${decided.checks.length} ${decided.checks.length === 1 ? 'test' : 'tests'}` });
                checkPanel.append(table(
                    [
                        { label: 'Test', key: 'name' },
                        { label: 'Block', key: 'block' },
                        { label: 'Result', render: (row) => row.result ?? '—' },
                        { label: 'Outcome', render: (row) => stateChip(row.outcome, row.outcome === 'fail' ? 'warning' : 'neutral') },
                    ],
                    decided.checks,
                ));
                node.append(checkPanel);
            }
        }

        const canDecide = ['qa_hold', 'held'].includes(String(data.status)) && hasGrant(ctx, 'Production.Releases.Manage');
        if (canDecide && !spec) {
            node.append(el('p', 'panel-note', 'QC spec · none'));
        } else if (canDecide && spec) {
            const baseFields = [
                { key: 'sampleRef', label: 'Sample', required: true, placeholder: 'LAB-2026-1201-01' },
                { key: 'sampleTakenAt', label: 'Sample taken', type: 'datetime-local', required: true, value: localDateTimeInput() },
                ...qaTestFields(spec),
            ];
            const reasonOptions = reasons.length > 0
                ? reasons.map((item) => [item.code, item.label])
                : [['seal_leak', 'Seal leak'], ['underfill', 'Underfill']];
            const decisionBody = (controls, extra) => ({
                sampleRef: controls.sampleRef.value.trim(),
                sampleTakenAt: new Date(controls.sampleTakenAt.value).toISOString(),
                qcSpecCode: spec.code,
                checks: qaChecks(spec, controls),
                ...extra,
            });
            node.append(collapsibleForm(
                `Release ${qty(data.goodBags)} bags`,
                baseFields,
                `Release ${qty(data.goodBags)} bags`,
                async (controls) => {
                    await api(ctx, `/production/runs/${encodeURIComponent(data.runNo)}/release`, {
                        method: 'POST',
                        body: decisionBody(controls, {}),
                    });
                    await openQaRun(ctx, runNo, host, reasons);
                },
                feedback,
            ));
            const reasonFields = [
                ...baseFields,
                { key: 'reasonCode', label: 'Hold reason', type: 'select', options: reasonOptions },
                { key: 'note', label: 'Note' },
            ];
            node.append(collapsibleForm(
                'Hold · choose a reason',
                reasonFields,
                'Hold and quarantine',
                async (controls) => {
                    await api(ctx, `/production/runs/${encodeURIComponent(data.runNo)}/hold`, {
                        method: 'POST',
                        body: decisionBody(controls, {
                            reasonCode: controls.reasonCode.value,
                            note: controls.note.value.trim() || null,
                        }),
                    });
                    await openQaRun(ctx, runNo, host, reasons);
                },
                feedback,
            ));
            node.append(collapsibleForm(
                'Reject the run',
                reasonFields,
                'Reject the run',
                async (controls) => {
                    await api(ctx, `/production/runs/${encodeURIComponent(data.runNo)}/reject`, {
                        method: 'POST',
                        body: decisionBody(controls, {
                            reasonCode: controls.reasonCode.value,
                            note: controls.note.value.trim() || null,
                        }),
                    });
                    await openQaRun(ctx, runNo, host, reasons);
                },
                feedback,
            ));
        }
        host.replaceChildren(node);
    }

    const recallStatusLabels = { open: 'Open', closed: 'Closed' };
    const noticeStateLabels = {
        told: 'Told',
        unreachable: 'Unreachable',
        returned: 'Returned',
        'not yet': 'Not yet',
        'no phone': 'No phone',
    };

    function recallStatusLabel(status) {
        return recallStatusLabels[String(status ?? '')] ?? (status ? String(status) : '—');
    }

    function noticeStateLabel(state) {
        return noticeStateLabels[String(state ?? '')] ?? (state ? String(state) : '—');
    }

    async function renderBatches(ctx) {
        const data = await api(ctx, '/production/batches');
        const batches = data.items ?? [];
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Batch lineage · expiry · recall'));
        screen.append(toolbar(ctx, { date: false }));
        const feedback = feedbackBox();
        screen.append(feedback);
        const detailHost = el('div', 'statement-host');
        const batchesPanel = panel('Batches', { subtitle: `${data.total ?? batches.length} released batches` });
        batchesPanel.append(table(
            [
                { label: 'Batch', render: (row) => row.code ?? '—' },
                { label: 'Run', render: (row) => row.runNo ?? '—' },
                { label: 'Product', render: (row) => `${row.productName ?? row.productSku ?? '—'}` },
                { label: 'Good bags', align: 'num', render: (row) => qty(row.goodBags) },
                { label: 'Cost per good bag · GH¢', align: 'num', render: (row) => plainMoney(row.costPerGoodBagMinor) },
                { label: 'Expiry', render: (row) => row.expiryDate ? dateLabel(row.expiryDate) : '—' },
                { label: 'Released', render: (row) => row.releasedAt ? row.releasedAt.slice(0, 16).replace('T', ' ') : '—' },
                { label: 'Recall', render: (row) => row.recalled ? stateChip(row.recallNo ?? 'Recalled', 'warning') : '—' },
                {
                    label: 'Detail',
                    render: (row) => row.recallNo
                        ? button('Open recall', 'btn', () => { void openRecall(ctx, row.recallNo, detailHost, feedback); })
                        : el('span', 'muted-text', '—'),
                },
            ],
            batches,
            { empty: 'No batches' },
        ));
        const openBatches = batches.filter((row) => !row.recalled && !row.recallNo);
        if (hasGrant(ctx, 'Production.Releases.Manage') && openBatches.length > 0) {
            batchesPanel.append(collapsibleForm(
                'Start recall',
                [
                    {
                        key: 'batch',
                        label: 'Batch',
                        type: 'select',
                        options: openBatches.map((row) => [row.code, `${row.code} · ${row.productName ?? row.productSku ?? ''}`]),
                    },
                    { key: 'reason', label: 'Reason', required: true, placeholder: 'Seal integrity check' },
                ],
                'Start recall',
                async (controls) => {
                    await api(ctx, `/production/batches/${encodeURIComponent(controls.batch.value)}/recalls`, {
                        method: 'POST',
                        body: { reason: controls.reason.value.trim() },
                    });
                    ctx.refresh();
                },
                feedback,
            ));
        }
        if (hasGrant(ctx, 'Production.Runs.Write') && batches.length > 0) {
            const allocation = detailsForm('Record an allocation', 'Record the allocation', feedback, async (controls) => {
                await api(ctx, `/production/batches/${encodeURIComponent(controls.batch.value)}/allocations`, {
                    method: 'POST',
                    body: {
                        kind: controls.kind.value,
                        bags: Number(controls.bags.value || 0),
                        tripNo: controls.tripNo.value.trim() || null,
                        stopSeq: controls.stopSeq.value ? Number(controls.stopSeq.value) : null,
                        customerCode: controls.customerCode.value.trim() || null,
                        documents: controls.documents.value.trim() || null,
                        valueMinor: moneyInput(controls, 'value'),
                        occurredOn: controls.occurredOn.value || null,
                    },
                });
                ctx.refresh();
            });
            allocation.field({
                key: 'batch',
                label: 'Batch',
                type: 'select',
                options: batches.map((item) => [item.code, `${item.code} · ${item.productName ?? item.productSku ?? ''}`]),
            });
            allocation.field({
                key: 'kind',
                label: 'Kind',
                type: 'select',
                options: [
                    ['delivered', 'delivered'],
                    ['unsold_return', 'unsold_return'],
                    ['on_vehicle', 'on_vehicle'],
                    ['wasted', 'wasted'],
                ],
            });
            allocation.field({ key: 'bags', label: 'Bags', type: 'number', min: 1, required: true });
            allocation.field({ key: 'tripNo', label: 'Trip', placeholder: 'T-1201-A' });
            allocation.field({ key: 'stopSeq', label: 'Stop', type: 'number', min: 1 });
            allocation.field({ key: 'customerCode', label: 'Customer', placeholder: 'C-001' });
            allocation.field({ key: 'documents', label: 'Documents', placeholder: 'SR-1201-A01' });
            allocation.field({ key: 'value', label: 'Value · GH¢', type: 'number', min: 0, step: '0.01' });
            allocation.field({ key: 'occurredOn', label: 'Occurred on', type: 'date', value: ctx.businessDate });
            batchesPanel.append(allocation.details);
        }
        screen.append(batchesPanel);
        screen.append(detailHost);
        return screen;
    }

    async function openRecall(ctx, recallNo, host, feedback) {
        host.replaceChildren(loadingNote());
        let data;
        let notices;
        try {
            [data, notices] = await Promise.all([
                api(ctx, `/production/recalls/${encodeURIComponent(recallNo)}`),
                api(ctx, `/production/recalls/${encodeURIComponent(recallNo)}/notices`),
            ]);
        } catch (error) {
            host.replaceChildren(el('p', 'empty-state', errorMessage(error)));
            return;
        }
        const closed = String(data.status) === 'closed';
        const actions = el('div', 'action-row');
        if (!closed && hasGrant(ctx, 'Production.Releases.Manage')) {
            const close = button('Close recall', 'btn btn-primary', () => {});
            close.addEventListener('click', actionRunner(close, feedback, async () => {
                await api(ctx, `/production/recalls/${encodeURIComponent(data.recallNo)}/close`, { method: 'POST' });
                await openRecall(ctx, recallNo, host, feedback);
            }));
            actions.append(close);
        }
        if (closed && hasGrant(ctx, 'Receivables.CreditNotes.Write')) {
            const credit = button('Credit the recall', 'btn', () => {});
            credit.addEventListener('click', actionRunner(credit, feedback, async () => {
                await api(ctx, `/production/recalls/${encodeURIComponent(data.recallNo)}/credit`, { method: 'POST' });
                await openRecall(ctx, recallNo, host, feedback);
            }));
            actions.append(credit);
        }

        const node = panel(`Recall · ${data.recallNo}`, {
            subtitle: `${data.batchCode} · ${data.reason || '—'} · ${recallStatusLabel(data.status)}`,
            actions: button('Close', 'btn', () => host.replaceChildren()),
        });
        node.append(stats([
            { label: 'Good bags', value: qty(data.goodBags) },
            { label: 'Delivered', value: qty(data.deliveredBags) },
            { label: 'Depot', value: qty(data.depotBags) },
            { label: 'Vehicle', value: qty(data.vehicleBags) },
            { label: 'Quarantine', value: qty(data.quarantinedBags) },
            { label: 'Status', value: recallStatusLabel(data.status) },
        ]));
        node.append(kv([
            { label: 'Batch', value: data.batchCode },
            { label: 'Raised by', value: `${data.raisedBy} · ${String(data.raisedAt ?? '').slice(0, 16).replace('T', ' ')}` },
            { label: 'Cost per good bag · GH¢', value: plainMoney(data.costPerGoodBagMinor) },
            { label: 'Value · GH¢', value: plainMoney(data.valueMinor) },
            { label: 'Notices', value: `${notices.told ?? 0} told · ${notices.unreachable ?? 0} unreachable · ${notices.pending ?? 0} pending` },
        ]));
        if (actions.childNodes.length > 0) {
            node.append(actions);
        }
        const recallChecks = checks(data.checks);
        if (recallChecks) {
            node.append(recallChecks);
        }

        const noticePanel = panel('Notices', { subtitle: `${notices.stops ?? 0} stops · ${notices.bags ?? 0} bags` });
        noticePanel.append(table(
            [
                { label: 'Stop', align: 'num', render: (row) => qty(row.stopSeq) },
                { label: 'Customer', key: 'customerName' },
                { label: 'Bags', align: 'num', render: (row) => qty(row.bags) },
                { label: 'Told', render: (row) => stateChip(noticeStateLabel(row.state), row.state === 'unreachable' ? 'warning' : 'neutral') },
                { label: 'Returned', align: 'num', render: (row) => qty(row.returnedBags) },
                { label: 'Written off', align: 'num', render: (row) => qty(row.writtenOffBags) },
                { label: 'Action', render: (row) => row.action || '—' },
                { label: 'Note', render: (row) => row.note || '—' },
            ],
            notices.rows ?? [],
            { empty: 'No stops on this recall' },
        ));
        if (!closed && hasGrant(ctx, 'Production.Releases.Manage') && (notices.rows ?? []).length > 0) {
            noticePanel.append(collapsibleForm(
                'Record a notice',
                [
                    {
                        key: 'stopId',
                        label: 'Stop',
                        type: 'select',
                        options: notices.rows.map((row) => [
                            row.stopId,
                            `${row.stopSeq} · ${row.customerName} · ${row.bags} bags`,
                        ]),
                    },
                    {
                        key: 'outcome',
                        label: 'Outcome',
                        type: 'select',
                        options: [
                            ['told', 'Told'],
                            ['unreachable', 'Unreachable'],
                            ['returned', 'Returned'],
                            ['written_off', 'Written off'],
                        ],
                    },
                    { key: 'bags', label: 'Bags', type: 'number', min: 0 },
                    { key: 'note', label: 'Note' },
                ],
                'Record notice',
                async (controls) => {
                    await api(ctx, `/production/recalls/${encodeURIComponent(data.recallNo)}/notices`, {
                        method: 'POST',
                        body: {
                            stopId: Number(controls.stopId.value),
                            outcome: controls.outcome.value,
                            bags: controls.bags.value ? Number(controls.bags.value) : null,
                            note: controls.note.value.trim() || null,
                        },
                    });
                    await openRecall(ctx, recallNo, host, feedback);
                },
                feedback,
            ));
        }
        const noticeChecks = checks(notices.checks);
        if (noticeChecks) {
            noticePanel.append(noticeChecks);
        }
        node.append(noticePanel);

        if ((data.custody ?? []).length > 0) {
            const custodyPanel = panel('Custody', { subtitle: `${data.custody.length} lanes` });
            custodyPanel.append(table(
                [
                    { label: 'Custody', key: 'custody' },
                    { label: 'Bags', align: 'num', render: (row) => qty(row.bags) },
                    { label: 'Value', align: 'num', render: (row) => plainMoney(row.valueMinor) },
                    { label: 'Action', key: 'action' },
                    { label: 'Stock', key: 'stockMovement' },
                ],
                data.custody,
            ));
            node.append(custodyPanel);
        }

        if (data.money) {
            const moneyPanel = panel('Recall money · GH¢', { subtitle: `${data.money.documents} documents` });
            moneyPanel.append(stats([
                { label: 'Gross', value: money(data.money.grossMinor) },
                { label: 'Tax', value: money(data.money.taxMinor) },
                { label: 'Refund', value: money(data.money.refundMinor) },
                { label: 'Loss at cost', value: money(data.money.lossAtCostMinor) },
            ]));
            const moneyChecks = checks(data.money.checks);
            if (moneyChecks) {
                moneyPanel.append(moneyChecks);
            }
            node.append(moneyPanel);
        }
        host.replaceChildren(node);
    }

    async function renderGoodsReceived(ctx) {
        const [data, suppliersData] = await Promise.all([
            api(ctx, '/stock/goods-received'),
            api(ctx, '/payables/suppliers').catch(() => ({ items: [] })),
        ]);
        const suppliers = suppliersData.items ?? [];
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Goods received · raw materials · lots'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Documents', value: qty(data.total ?? (data.items ?? []).length) },
            { label: 'Quantity', value: num(data.totalQuantity, 1) },
            { label: 'Value', value: money(data.totalValueMinor) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const panelNode = panel('Goods received');
        panelNode.append(table(
            [
                { label: 'Document', render: (row) => row.docNo ?? '—' },
                { label: 'Date', render: (row) => row.businessDate ? dateLabel(row.businessDate) : '—' },
                { label: 'Supplier', render: (row) => row.supplierName ?? row.supplierCode ?? '—' },
                { label: 'Delivery note', render: (row) => row.deliveryNote ?? '—' },
                { label: 'Lines', align: 'num', render: (row) => qty(row.linesCount) },
                { label: 'Quantity', align: 'num', render: (row) => num(row.totalQuantity, 1) },
                { label: 'Value', align: 'num', render: (row) => plainMoney(row.totalValueMinor) },
                { label: 'Status', render: (row) => stateChip(row.status ?? 'Received') },
            ],
            data.items ?? [],
            { empty: 'No goods received' },
        ));

        if (hasGrant(ctx, 'Stock.GoodsReceived.Write')) {
            const grn = detailsForm('Record goods received', 'Record the goods', feedback, async (controls) => {
                const lines = grnLines.rows().map((row) => ({
                    materialCode: row.materialCode.value.trim(),
                    description: row.description.value.trim(),
                    lot: row.lot.value.trim(),
                    quantity: Number(row.quantity.value || 0),
                    unit: row.unit.value.trim(),
                    unitCostMinor: Math.round(Number(row.unitCost.value || 0) * 100),
                }));
                await api(ctx, '/stock/goods-received', {
                    method: 'POST',
                    body: {
                        docNo: controls.docNo.value.trim(),
                        businessDate: controls.businessDate.value,
                        supplierCode: controls.supplierCode.value || null,
                        deliveryNote: controls.deliveryNote.value.trim(),
                        receivedBy: controls.receivedBy.value.trim(),
                        location: controls.location.value,
                        currency: 'GHS',
                        lines,
                    },
                });
                ctx.refresh();
            });
            grn.field({ key: 'docNo', label: 'Document', required: true, placeholder: 'GR-0001' });
            grn.field({ key: 'businessDate', label: 'Date', type: 'date', required: true, value: ctx.businessDate });
            grn.field({
                key: 'supplierCode',
                label: 'Supplier',
                type: 'select',
                options: [['', '—'], ...suppliers.map((item) => [item.code, `${item.code} · ${item.name}`])],
            });
            grn.field({ key: 'deliveryNote', label: 'Delivery note', required: true, placeholder: 'DN-2026-118' });
            grn.field({ key: 'receivedBy', label: 'Received by', required: true, value: ctx.session?.user?.name ?? '' });
            grn.field({
                key: 'location',
                label: 'Location',
                type: 'select',
                options: [['depot', 'Depot'], ['quarantine', 'Quarantine']],
            });
            const grnLines = rowEditor(
                [
                    { key: 'materialCode', label: 'Material', required: true, placeholder: 'Film' },
                    { key: 'description', label: 'Description', required: true, placeholder: 'BOPP film 30 kg' },
                    { key: 'lot', label: 'Lot', required: true, placeholder: 'FL-2026-119' },
                    { key: 'quantity', label: 'Quantity', type: 'number', min: 0, step: '0.01', required: true },
                    { key: 'unit', label: 'Unit', required: true, value: 'kg' },
                    { key: 'unitCost', label: 'Unit cost · GH¢', type: 'number', min: 0, step: '0.01', required: true },
                ],
                'Add line',
                [{ unit: 'kg' }],
            );
            grn.add(grnLines.node);
            panelNode.append(grn.details);
        }
        screen.append(panelNode);
        return screen;
    }

    const loadOutStatusLabels = {
        ready: 'Ready',
        loaded: 'Loaded',
        pending_approval: 'Pending approval',
    };
    const gateStatusLabels = {
        cash_at_stop: 'Cash at stop',
        approved: 'Approved',
        pending_approval: 'Pending approval',
    };

    function loadOutStatusLabel(status) {
        return loadOutStatusLabels[String(status ?? '')] ?? (status ? String(status) : '—');
    }

    function gateStatusLabel(status) {
        return gateStatusLabels[String(status ?? '')] ?? (status ? String(status) : '—');
    }

    async function renderLoadOut(ctx) {
        const [data, routesData] = await Promise.all([
            api(ctx, '/dispatch/load-outs'),
            api(ctx, '/dispatch/routes').catch(() => ({ items: [] })),
        ]);
        const routes = routesData.items ?? [];
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Load-out · custody · credit gate'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Load-outs', value: qty(data.total ?? (data.items ?? []).length) },
            { label: 'Planned bags', value: qty(data.plannedBags) },
            { label: 'Credit', value: money(data.creditMinor) },
            { label: 'Pending approval', value: qty(data.pendingApproval) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const detailHost = el('div', 'statement-host');
        const panelNode = panel('Load-outs');
        panelNode.append(table(
            [
                { label: 'Trip', render: (row) => row.tripNo ?? '—' },
                { label: 'Route', render: (row) => `${row.routeName ?? '—'} · v${row.routeVersion ?? '—'}` },
                { label: 'Rider', render: (row) => row.riderName ?? row.riderCode ?? '—' },
                { label: 'Vehicle', render: (row) => row.vehiclePlate ?? '—' },
                { label: 'Planned bags', align: 'num', render: (row) => qty(row.plannedBags) },
                { label: 'Credit', align: 'num', render: (row) => plainMoney(row.creditMinor) },
                { label: 'Cash', align: 'num', render: (row) => plainMoney(row.cashMinor) },
                { label: 'Blocked', align: 'num', render: (row) => qty(row.blockedBags) },
                { label: 'Value', align: 'num', render: (row) => plainMoney(row.totalValueMinor) },
                { label: 'Status', render: (row) => stateChip(loadOutStatusLabel(row.status), row.confirmable ? 'warning' : 'neutral') },
                {
                    label: 'Action',
                    render: (row) => {
                        if (!row.confirmable) {
                            return el('span', 'muted-text', '—');
                        }
                        const confirm = button('Confirm load-out', 'btn', () => {});
                        confirm.addEventListener('click', actionRunner(confirm, feedback, async () => {
                            await api(ctx, `/dispatch/load-outs/${encodeURIComponent(row.tripNo)}/confirm`, { method: 'POST' });
                            ctx.refresh();
                        }));
                        return confirm;
                    },
                },
                {
                    label: 'Detail',
                    render: (row) => button('Open', 'btn', () => { void openLoadOut(ctx, row.tripNo, detailHost); }),
                },
            ],
            data.items ?? [],
            { empty: 'No load-outs' },
        ));

        if (hasGrant(ctx, 'Dispatch.LoadOut.Write') && routes.length > 0) {
            const form = detailsForm('Record a load-out', 'Record the load-out', feedback, async (controls) => {
                await api(ctx, '/dispatch/load-outs', {
                    method: 'POST',
                    body: {
                        tripNo: controls.tripNo.value.trim(),
                        businessDate: ctx.businessDate,
                        routeName: controls.routeName.value,
                        productSku: controls.productSku.value.trim(),
                        stops: stopControls.map((entry) => ({
                            seq: entry.stop.sequence,
                            customerCode: entry.stop.customerCode,
                            plannedBags: Number(entry.planned.value || 0),
                            creditBags: Number(entry.credit.value || 0),
                            creditRequestBags: Number(entry.request.value || 0),
                        })),
                    },
                });
                ctx.refresh();
            });
            form.field({ key: 'tripNo', label: 'Trip', required: true, placeholder: 'T-1201-C' });
            form.field({
                key: 'routeName',
                label: 'Route',
                type: 'select',
                options: routes.map((route) => [
                    route.name,
                    `${route.name} · ${route.weekday ? route.weekday.charAt(0).toUpperCase() + route.weekday.slice(1) : ''}`,
                ]),
            });
            form.field({ key: 'productSku', label: 'Product', required: true, value: 'SACHET-BAG' });
            const stopBox = el('div', 'inline-rows');
            const stopControls = [];
            form.add(stopBox);
            const renderStops = () => {
                stopBox.replaceChildren();
                stopControls.length = 0;
                const route = routes.find((item) => item.name === form.controls.routeName.value);
                const version = (route?.versions ?? [])[0];
                if (!version) {
                    stopBox.append(el('p', 'panel-note', 'Route · no stops'));
                    return;
                }
                for (const stop of version.stops ?? []) {
                    const row = el('div', 'inline-row');
                    const planned = fieldControl({
                        label: `${stop.customerName} · planned`,
                        type: 'number',
                        min: 0,
                        value: stop.defaultBags,
                    });
                    const credit = fieldControl({
                        label: `${stop.customerName} · credit`,
                        type: 'number',
                        min: 0,
                        value: 0,
                    });
                    const request = fieldControl({
                        label: `${stop.customerName} · credit request`,
                        type: 'number',
                        min: 0,
                        value: 0,
                    });
                    row.append(planned.wrap, credit.wrap, request.wrap);
                    stopControls.push({ stop, planned: planned.control, credit: credit.control, request: request.control });
                    stopBox.append(row);
                }
            };
            form.controls.routeName.addEventListener('change', renderStops);
            renderStops();
            panelNode.append(form.details);
        }
        screen.append(panelNode);
        screen.append(detailHost);
        return screen;
    }

    async function openLoadOut(ctx, tripNo, host) {
        host.replaceChildren(loadingNote());
        let data;
        try {
            data = await api(ctx, `/dispatch/load-outs/${encodeURIComponent(tripNo)}`);
        } catch (error) {
            host.replaceChildren(el('p', 'empty-state', errorMessage(error)));
            return;
        }
        const node = panel(`Load-out · ${data.tripNo}`, {
            subtitle: `${data.riderName} · ${data.vehiclePlate} · ${data.routeName} · ${dateLabel(data.businessDate)}`,
            actions: button('Close', 'btn', () => host.replaceChildren()),
        });
        node.append(stats([
            { label: 'Planned bags', value: qty(data.plannedBags) },
            { label: 'Credit', value: money(data.creditMinor), note: `${qty(data.creditBags)} bags` },
            { label: 'Cash', value: money(data.cashMinor), note: `${qty(data.cashBags)} bags` },
            { label: 'Blocked', value: qty(data.blockedBags), note: money(data.blockedMinor) },
            { label: 'Value', value: money(data.totalValueMinor), note: loadOutStatusLabel(data.status) },
        ]));
        node.append(kv([
            { label: 'Route', value: `${data.routeName} · v${data.routeVersion}` },
            { label: 'Vehicle', value: `${data.vehiclePlate} · ${data.vehicleType}` },
            { label: 'Rider', value: data.riderName },
            { label: 'Status', value: loadOutStatusLabel(data.status) },
        ]));
        if ((data.stops ?? []).length > 0) {
            const stopsPanel = panel('Stops', { subtitle: `${data.stops.length} stops` });
            stopsPanel.append(table(
                [
                    { label: 'Stop', align: 'num', render: (row) => qty(row.sequence) },
                    { label: 'Customer', key: 'customerName' },
                    { label: 'Planned', align: 'num', render: (row) => qty(row.plannedBags) },
                    { label: 'Credit', align: 'num', render: (row) => qty(row.creditBags) },
                    { label: 'Cash', align: 'num', render: (row) => qty(row.cashBags) },
                    { label: 'Blocked', align: 'num', render: (row) => qty(row.blockedBags) },
                    { label: 'Gate', render: (row) => stateChip(gateStatusLabel(row.gateStatus), row.blockedBags > 0 ? 'warning' : 'neutral') },
                ],
                data.stops,
            ));
            node.append(stopsPanel);
        }
        if ((data.batches ?? []).length > 0) {
            const batchCount = data.batches.length;
            const batchPanel = panel('Batches', { subtitle: `${batchCount} ${batchCount === 1 ? 'batch' : 'batches'}` });
            batchPanel.append(table(
                [
                    { label: 'Batch', key: 'batchCode' },
                    { label: 'Expiry', render: (row) => dateLabel(row.expiryDate) },
                    { label: 'Bags', align: 'num', render: (row) => qty(row.bags) },
                    { label: 'Unit cost', align: 'num', render: (row) => plainMoney(row.unitCostMinor) },
                ],
                data.batches,
            ));
            node.append(batchPanel);
        }
        const checkNode = checks(data.checks);
        if (checkNode) {
            node.append(checkNode);
        }
        host.replaceChildren(node);
    }

    const varianceReasons = {
        cash_short: 'Cash short',
        cash_over: 'Cash over',
        short_delivery: 'Short delivery',
        unsold: 'Unsold',
    };

    function varianceReasonLabel(code) {
        if (!code) {
            return '—';
        }
        return varianceReasons[code] ?? code;
    }

    function actorLabel(value) {
        if (!value) {
            return '—';
        }
        const names = {
            'u-owner': 'Auntie Akos',
            'u-qa': 'Auntie Akos',
            'u-sup': 'Yaw Mensah',
            'u-acct': 'Comfort Boateng',
        };
        return names[value] ?? value;
    }

    function tripStatusLabel(row) {
        if (Number(row.varianceMinor ?? 0) !== 0 && row.ownerApprovedBy) {
            return 'variance approved';
        }
        return row.status ?? '—';
    }

    async function fetchDispatchData(ctx) {
        const live = await api(ctx, `/dispatch/daily?${dateQuery(ctx)}`);
        if ((live.rows ?? []).length > 0) {
            return { data: live, live: true };
        }
        try {
            const legacy = await api(ctx, `/dispatch/summary?${dateQuery(ctx)}`);
            if ((legacy.rows ?? []).length > 0) {
                const rows = legacy.rows.map((row) => ({
                    ...row,
                    status: row.varianceMinor !== 0 ? 'variance' : 'settled',
                }));
                const cashMinor = rows.reduce((sum, row) => sum + Number(row.cashMinor ?? 0), 0);
                const momoMinor = rows.reduce((sum, row) => sum + Number(row.momoMinor ?? 0), 0);
                const creditMinor = rows.reduce((sum, row) => sum + Number(row.creditMinor ?? 0), 0);
                const varianceMinor = rows.reduce((sum, row) => sum + Number(row.varianceMinor ?? 0), 0);
                return {
                    data: { ...legacy, rows, cashMinor, momoMinor, creditMinor, varianceMinor, checks: [] },
                    live: false,
                };
            }
        } catch {
            // The live view is the primary contract; the fixture summary is additive.
        }
        return { data: live, live: true };
    }

    async function renderDispatch(ctx) {
        const { data, live } = await fetchDispatchData(ctx);
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(`${dateLabel(data.businessDate)} · ${data.trips ?? 0} trips`));
        screen.append(toolbar(ctx));

        const cashTotal = data.cashMinor ?? 0;
        const momoTotal = data.momoMinor ?? 0;
        const collected = cashTotal + momoTotal;
        const varianceRows = (data.rows ?? []).filter((row) => Number(row.varianceMinor ?? 0) !== 0);
        const shortRows = varianceRows.filter((row) => Number(row.varianceMinor ?? 0) < 0);
        const varianceNote = varianceRows.length === 0
            ? '—'
            : shortRows.length === varianceRows.length
                ? `Cash short · ${varianceRows.length} ${varianceRows.length === 1 ? 'trip' : 'trips'}`
                : `Variance · ${varianceRows.length} ${varianceRows.length === 1 ? 'trip' : 'trips'}`;
        screen.append(stats([
            { label: 'Trips', value: qty(data.trips), note: `${data.vehiclesActive ?? 0} vehicles` },
            {
                label: 'Stops served',
                value: `${data.stopsServed ?? 0} of ${data.stopsPlanned ?? 0}`,
                note: `${data.stopsSkipped ?? 0} skipped`,
            },
            { label: 'Bags delivered', value: qty(data.bagsDelivered), note: `of ${qty(data.bagsLoaded)} loaded` },
            { label: 'Returned', value: qty(data.bagsReturned), note: 'unsold' },
            { label: 'Collected', value: money(collected), note: 'cash + confirmed MoMo' },
            {
                label: 'Variance',
                value: signedMoney(data.varianceMinor ?? 0),
                note: varianceNote,
                tone: data.varianceMinor ? 'warning' : 'neutral',
            },
        ]));

        const dispatchPanel = panel('Trips', {
            subtitle: live ? 'Daily dispatch' : 'Fixture day · dispatch summary',
        });
        dispatchPanel.append(table(
            [
                { label: 'Vehicle', render: (row) => row.vehicle ?? '—' },
                { label: 'Rider', render: (row) => row.rider ?? '—' },
                { label: 'Route', render: (row) => row.routeName ?? '—' },
                { label: 'Stops', render: (row) => `${row.stopsServed ?? 0} of ${row.stopsPlanned ?? 0}` },
                { label: 'Bags', render: (row) => `${row.delivered ?? row.bagsDelivered ?? 0} of ${row.loaded ?? row.bagsLoaded ?? 0}` },
                { label: 'Cash', align: 'num', render: (row) => plainMoney(row.cashMinor) },
                { label: 'MoMo', align: 'num', render: (row) => plainMoney(row.momoMinor) },
                { label: 'Credit', align: 'num', render: (row) => plainMoney(row.creditMinor) },
                { label: 'Variance', align: 'num', render: (row) => plainMoney(row.varianceMinor) },
                { label: 'Status', render: (row) => stateChip(row.status ?? '—', row.varianceMinor ? 'warning' : 'neutral') },
            ],
            data.rows ?? [],
            {
                empty: 'No trips dispatched',
                footer: {
                    Vehicle: 'Total',
                    Rider: `${data.trips ?? 0} trips`,
                    Route: `${data.rows?.length ?? 0} routes`,
                    Stops: `${data.stopsServed ?? 0} of ${data.stopsPlanned ?? 0}`,
                    Bags: `${data.bagsDelivered ?? 0} of ${data.bagsLoaded ?? 0}`,
                    Cash: plainMoney(cashTotal),
                    MoMo: plainMoney(momoTotal),
                    Credit: plainMoney(data.creditMinor ?? 0),
                    Variance: plainMoney(data.varianceMinor ?? 0),
                },
            },
        ));
        dispatchPanel.append(el('p', 'panel-note', `Skipped stops · ${data.stopsSkipped ?? 0} · not deliveries`));
        screen.append(dispatchPanel);
        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    function liveSettlementRow(loadOut, posted) {
        const stops = loadOut.stops ?? [];
        return {
            tripNo: loadOut.tripNo,
            rider: loadOut.riderName ?? loadOut.riderCode ?? '—',
            vehicle: loadOut.vehiclePlate ?? '—',
            vehicleType: loadOut.vehicleType ?? '—',
            routeName: loadOut.routeName,
            routeVersion: loadOut.routeVersion,
            stopsServed: posted ? (posted.stops ?? []).filter((stop) => stop.outcome !== 'skipped').length : 0,
            stopsPlanned: stops.length,
            sold: posted ? posted.soldBags : 0,
            loaded: loadOut.plannedBags,
            valueLoadedMinor: loadOut.totalValueMinor,
            cashMinor: posted ? posted.cashMinor : 0,
            momoMinor: posted ? posted.momoMinor : 0,
            creditMinor: posted ? posted.creditMinor : 0,
            unsoldValueMinor: posted ? posted.unsoldMinor : 0,
            accountedMinor: posted ? posted.accountedMinor : 0,
            varianceMinor: posted ? posted.varianceMinor : 0,
            varianceReason: posted ? posted.varianceReason : null,
            status: posted ? (Number(posted.varianceMinor ?? 0) !== 0 ? 'variance pending' : 'settled') : 'loaded',
            live: true,
            posted: Boolean(posted),
        };
    }

    async function renderSettlement(ctx) {
        const [data, loadOutsData] = await Promise.all([
            fetchSettlementTrips(ctx),
            api(ctx, '/dispatch/load-outs').catch(() => ({ items: [] })),
        ]);
        const fixtureTrips = (data.trips ?? []).map((row) => ({ ...row, live: false, posted: true }));
        const loaded = (loadOutsData.items ?? []).filter((row) => row.status === 'loaded');
        const postedDocs = await Promise.all(loaded.map(async (row) => {
            try {
                return await api(ctx, `/settlement/trips/${encodeURIComponent(row.tripNo)}`);
            } catch {
                return null;
            }
        }));
        const known = new Set(fixtureTrips.map((row) => String(row.tripNo).toUpperCase()));
        const liveTrips = loaded
            .map((row, index) => liveSettlementRow(row, postedDocs[index]))
            .filter((row) => !known.has(String(row.tripNo).toUpperCase()));
        const trips = [...fixtureTrips, ...liveTrips];
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(`${dateLabel(data.businessDate)} · route settlement`));
        screen.append(toolbar(ctx));

        const detailHost = el('div', 'statement-host');
        const settlementPanel = panel('Trips', { subtitle: `${trips.length} trips` });
        settlementPanel.append(table(
            [
                { label: 'Trip', key: 'tripNo' },
                { label: 'Rider', key: 'rider' },
                { label: 'Vehicle', render: (row) => `${row.vehicle ?? '—'} · ${row.vehicleType ?? '—'}` },
                { label: 'Route', render: (row) => `${row.routeName ?? '—'} · v${row.routeVersion ?? '—'}` },
                { label: 'Stops', render: (row) => `${row.stopsServed ?? 0} of ${row.stopsPlanned ?? 0}` },
                { label: 'Bags', render: (row) => `${row.sold ?? 0} of ${row.loaded ?? 0}` },
                { label: 'Value loaded', align: 'num', render: (row) => plainMoney(row.valueLoadedMinor) },
                { label: 'Cash', align: 'num', render: (row) => plainMoney(row.cashMinor) },
                { label: 'MoMo', align: 'num', render: (row) => plainMoney(row.momoMinor) },
                { label: 'Credit', align: 'num', render: (row) => plainMoney(row.creditMinor) },
                { label: 'Unsold', align: 'num', render: (row) => plainMoney(row.unsoldValueMinor) },
                { label: 'Accounted', align: 'num', render: (row) => plainMoney(row.accountedMinor) },
                { label: 'Variance', align: 'num', render: (row) => signedMoney(row.varianceMinor) },
                { label: 'Reason', render: (row) => varianceReasonLabel(row.varianceReason) },
                { label: 'Status', render: (row) => stateChip(tripStatusLabel(row), row.varianceMinor ? 'warning' : 'neutral') },
                {
                    label: 'Detail',
                    render: (row) => button('Open', 'btn', () => {
                        if (row.live) {
                            void openLiveSettlement(ctx, row.tripNo, detailHost);
                        } else {
                            void openTripDetail(ctx, row.tripNo, detailHost);
                        }
                    }),
                },
            ],
            trips,
            {
                empty: 'No trips',
                footer: {
                    Trip: 'Total',
                    Rider: `${trips.length} trips`,
                    'Value loaded': plainMoney(trips.reduce((sum, row) => sum + Number(row.valueLoadedMinor ?? 0), 0)),
                    Cash: plainMoney(trips.reduce((sum, row) => sum + Number(row.cashMinor ?? 0), 0)),
                    MoMo: plainMoney(trips.reduce((sum, row) => sum + Number(row.momoMinor ?? 0), 0)),
                    Credit: plainMoney(trips.reduce((sum, row) => sum + Number(row.creditMinor ?? 0), 0)),
                    Accounted: plainMoney(trips.reduce((sum, row) => sum + Number(row.accountedMinor ?? 0), 0)),
                    Variance: signedMoney(trips.reduce((sum, row) => sum + Number(row.varianceMinor ?? 0), 0)),
                },
            },
        ));
        screen.append(settlementPanel);
        screen.append(detailHost);
        return screen;
    }

    function settlementDetailPanel(ctx, data, host) {
        const node = panel(`Settlement · ${data.tripNo}`, {
            subtitle: `${data.riderName ?? data.rider ?? ''} · ${data.vehiclePlate ?? ''} · ${data.routeName ?? ''}`.trim(),
            actions: button('Close', 'btn', () => host.replaceChildren()),
        });
        node.append(stats([
            { label: 'Loaded', value: qty(data.loadedBags) },
            { label: 'Sold', value: qty(data.soldBags) },
            { label: 'Returned', value: qty(data.returnedBags) },
            { label: 'Value loaded', value: money(data.valueLoadedMinor) },
            { label: 'Accounted', value: money(data.accountedMinor) },
            { label: 'Variance', value: signedMoney(data.varianceMinor), tone: data.varianceMinor ? 'warning' : 'neutral' },
        ]));
        node.append(kv([
            { label: 'Status', value: tripStatusLabel(data) },
            { label: 'Route', value: `${data.routeName ?? '—'} · v${data.routeVersion ?? '—'}` },
            { label: 'Rider', value: data.riderName ?? '—' },
            { label: 'Vehicle', value: `${data.vehiclePlate ?? '—'} · ${data.vehicleType ?? '—'}` },
            { label: 'Variance reason', value: varianceReasonLabel(data.varianceReason) },
        ]));
        if (data.varianceNote) {
            node.append(el('p', 'panel-note', data.varianceNote));
        }
        if ((data.stops ?? []).length > 0) {
            const stopsPanel = panel('Stops', { subtitle: `${data.stops.length} stops` });
            stopsPanel.append(table(
                [
                    { label: 'Stop', align: 'num', render: (row) => qty(row.sequence) },
                    { label: 'Customer', key: 'customerName' },
                    { label: 'Outcome', render: (row) => stateChip(row.outcome, row.outcome === 'skipped' ? 'warning' : 'neutral') },
                    { label: 'Delivered', align: 'num', render: (row) => qty(row.deliveredBags) },
                    { label: 'Returned', align: 'num', render: (row) => qty(row.returnedBags) },
                    { label: 'Cash', align: 'num', render: (row) => plainMoney(row.cashMinor) },
                    { label: 'MoMo', align: 'num', render: (row) => plainMoney(row.momoMinor) },
                    { label: 'Credit', align: 'num', render: (row) => plainMoney(row.creditMinor) },
                    { label: 'Unsold', align: 'num', render: (row) => plainMoney(row.unsoldMinor) },
                    { label: 'Shortfall', align: 'num', render: (row) => signedMoney(row.shortfallMinor) },
                ],
                data.stops,
            ));
            node.append(stopsPanel);
        }
        const checksNode = checks(data.checks);
        if (checksNode) {
            node.append(checksNode);
        }
        return node;
    }

    async function openTripDetail(ctx, tripNo, host) {
        host.replaceChildren(loadingNote());
        try {
            const data = await api(ctx, `/settlement/trips/${encodeURIComponent(tripNo)}`);
            host.replaceChildren(settlementDetailPanel(ctx, data, host));
        } catch (error) {
            host.replaceChildren(el('p', 'empty-state', errorMessage(error)));
        }
    }

    async function openLiveSettlement(ctx, tripNo, host) {
        host.replaceChildren(loadingNote());
        let loadOut;
        let posted = null;
        try {
            loadOut = await api(ctx, `/dispatch/load-outs/${encodeURIComponent(tripNo)}`);
            try {
                posted = await api(ctx, `/settlement/trips/${encodeURIComponent(tripNo)}`);
            } catch (error) {
                if (error.status !== 404) {
                    throw error;
                }
            }
        } catch (error) {
            host.replaceChildren(el('p', 'empty-state', errorMessage(error)));
            return;
        }
        if (posted) {
            host.replaceChildren(settlementDetailPanel(ctx, posted, host));
            return;
        }
        const feedback = feedbackBox();
        const node = panel(`Settlement · ${loadOut.tripNo}`, {
            subtitle: `${loadOut.riderName} · ${loadOut.vehiclePlate} · ${loadOut.routeName} · ${dateLabel(loadOut.businessDate)}`,
            actions: button('Close', 'btn', () => host.replaceChildren()),
        });
        node.append(stats([
            { label: 'Loaded bags', value: qty(loadOut.plannedBags) },
            { label: 'Value loaded', value: money(loadOut.totalValueMinor) },
            { label: 'Stops', value: qty((loadOut.stops ?? []).length) },
            { label: 'Status', value: loadOutStatusLabel(loadOut.status) },
        ]));
        node.append(feedback);

        const canPost = hasGrant(ctx, 'Settlement.Trips.Write') || hasGrant(ctx, 'Dispatch.LoadOut.Write');
        if (!canPost) {
            node.append(el('p', 'panel-note', 'Settlement · read only'));
            host.replaceChildren(node);
            return;
        }
        const form = detailsForm('Post settlement', 'Post the settlement', feedback, async (controls) => {
            const stops = stopControls.map((entry) => ({
                seq: entry.stop.sequence,
                outcome: entry.outcome.value,
                deliveredBags: Number(entry.delivered.value || 0),
                returnedBags: Number(entry.returned.value || 0),
                cashMinor: Math.round(Number(entry.cash.value || 0) * 100),
                momoMinor: Math.round(Number(entry.momo.value || 0) * 100),
                creditMinor: Number(entry.stop.creditMinor ?? 0),
            }));
            const body = { stops };
            if (controls.varianceReason.value) {
                body.varianceReason = controls.varianceReason.value;
            }
            if (controls.varianceNote.value.trim()) {
                body.varianceNote = controls.varianceNote.value.trim();
            }
            await api(ctx, `/settlement/trips/${encodeURIComponent(loadOut.tripNo)}/post`, {
                method: 'POST',
                body,
            });
            await openLiveSettlement(ctx, loadOut.tripNo, host);
        });
        form.field({
            key: 'varianceReason',
            label: 'Variance reason',
            type: 'select',
            options: [
                ['', '—'],
                ['cash_short', 'Cash short'],
                ['cash_over', 'Cash over'],
                ['short_delivery', 'Short delivery'],
                ['unsold', 'Unsold'],
            ],
        });
        form.field({ key: 'varianceNote', label: 'Variance note' });
        const stopBox = el('div', 'inline-rows');
        const stopControls = [];
        form.add(stopBox);
        for (const stop of loadOut.stops ?? []) {
            const row = el('div', 'inline-row');
            const outcome = fieldControl({
                label: `${stop.customerName} · outcome`,
                type: 'select',
                options: [['served', 'served'], ['partial', 'partial'], ['skipped', 'skipped']],
            });
            const delivered = fieldControl({
                label: `${stop.customerName} · delivered`,
                type: 'number',
                min: 0,
                value: stop.plannedBags,
            });
            const returned = fieldControl({
                label: `${stop.customerName} · returned`,
                type: 'number',
                min: 0,
                value: 0,
            });
            const defaultCash = Math.max(0, ((stop.plannedBags * (stop.unitPriceMinor ?? 0)) - (stop.creditMinor ?? 0)) / 100);
            const cash = fieldControl({
                label: `${stop.customerName} · cash · GH¢`,
                type: 'number',
                min: 0,
                step: '0.01',
                value: defaultCash.toFixed(2),
            });
            const momo = fieldControl({
                label: `${stop.customerName} · MoMo · GH¢`,
                type: 'number',
                min: 0,
                step: '0.01',
                value: '0',
            });
            row.append(outcome.wrap, delivered.wrap, returned.wrap, cash.wrap, momo.wrap);
            stopControls.push({
                stop,
                outcome: outcome.control,
                delivered: delivered.control,
                returned: returned.control,
                cash: cash.control,
                momo: momo.control,
            });
            stopBox.append(row);
        }
        node.append(form.details);
        host.replaceChildren(node);
    }

    async function renderRiderVariance(ctx) {
        const settlement = await fetchSettlementTrips(ctx);
        let overview;
        try {
            overview = await api(ctx, `/overview?${dateQuery(ctx)}`);
        } catch (error) {
            if (error.status === 404) {
                overview = emptyOverview(ctx);
            } else {
                throw error;
            }
        }
        const trips = settlement.trips ?? [];
        const screen = el('div', 'screen');
        const nonzero = trips.filter((trip) => Number(trip.varianceMinor ?? 0) !== 0);
        const totalVariance = trips.reduce((sum, trip) => sum + Number(trip.varianceMinor ?? 0), 0);
        screen.append(pageSubtitle(`${dateLabel(settlement.businessDate)} · ${nonzero.length} of ${trips.length} trips`));
        screen.append(toolbar(ctx));
        const varianceStatus = el('div', 'status-line');
        add(
            varianceStatus,
            stateChip(
                `${signedMoney(totalVariance)} · ${nonzero.length} of ${trips.length} trips`,
                totalVariance !== 0 ? 'warning' : 'neutral',
            ),
            el('span', 'status-line-text', `${trips.length} trips`),
        );
        screen.append(varianceStatus);

        const tripPanel = panel('Rider variance', { subtitle: `${trips.length} trips` });
        tripPanel.append(table(
            [
                { label: 'Trip', key: 'tripNo' },
                { label: 'Rider', key: 'rider' },
                { label: 'Vehicle', key: 'vehicle' },
                { label: 'Loaded', align: 'num', render: (row) => plainMoney(row.valueLoadedMinor) },
                { label: 'Accounted', align: 'num', render: (row) => plainMoney(row.accountedMinor) },
                { label: 'Variance', align: 'num', render: (row) => signedMoney(row.varianceMinor) },
                { label: 'Reason', render: (row) => varianceReasonLabel(row.varianceReason) },
                { label: 'Approved', render: (row) => actorLabel(row.ownerApprovedBy) },
            ],
            trips,
            {
                empty: 'No trips',
                footer: {
                    Trip: `${trips.length} trips`,
                    Rider: `${new Set(trips.map((t) => t.rider)).size} riders`,
                    Vehicle: `${new Set(trips.map((t) => t.vehicle)).size} vehicles`,
                    Loaded: plainMoney(trips.reduce((s, row) => s + Number(row.valueLoadedMinor ?? 0), 0)),
                    Accounted: plainMoney(trips.reduce((s, row) => s + Number(row.accountedMinor ?? 0), 0)),
                    Variance: signedMoney(totalVariance),
                    Reason: `${nonzero.length} reason`,
                },
            },
        ));
        screen.append(tripPanel);

        const reasonTotals = new Map();
        for (const trip of trips) {
            const key = varianceReasonLabel(trip.varianceReason);
            const current = reasonTotals.get(key) ?? { count: 0, value: 0 };
            current.count += 1;
            current.value += Number(trip.varianceMinor ?? 0);
            reasonTotals.set(key, current);
        }
        const columns = el('div', 'two-col');
        const reasonPanel = panel('By reason · GH¢');
        const cashShort = reasonTotals.get('Cash short') ?? { count: 0, value: 0 };
        const cashOver = reasonTotals.get('Cash over') ?? { count: 0, value: 0 };
        const unapproved = trips
            .filter((trip) => Number(trip.varianceMinor ?? 0) !== 0 && !trip.ownerApprovedBy)
            .reduce((sum, trip) => sum + Number(trip.varianceMinor ?? 0), 0);
        reasonPanel.append(kv([
            { label: `Cash short · ${cashShort.count} trip`, value: plainMoney(cashShort.value) },
            { label: `Cash over · ${cashOver.count} trip`, value: plainMoney(cashOver.value) },
            { label: 'Unapproved', value: plainMoney(unapproved) },
        ]));
        reasonPanel.append(el('p', 'panel-note', 'Approval · finance · case by case'));
        columns.append(reasonPanel);

        const moneyIn = overview.moneyIn ?? {};
        const moneyPanel = panel('Money · GH¢');
        moneyPanel.append(kv([
            { label: 'Gross profit', value: plainMoney(moneyIn.grossMinor) },
            { label: 'Rider variance', value: `(${plainMoney(Math.abs(moneyIn.varianceMinor ?? 0))})` },
            { label: 'Net profit', value: plainMoney(moneyIn.netMinor) },
        ]));
        moneyPanel.append(el('p', 'panel-note', 'Sign · negative rider owes factory'));
        columns.append(moneyPanel);
        screen.append(columns);
        return screen;
    }

    async function renderStatements(ctx) {
        const data = await api(ctx, `/statements?${dateQuery(ctx)}`);
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.subtitle ?? 'Profit and loss · balance sheet · cash flow'));
        screen.append(toolbar(ctx));

        const sections = el('div', 'statement-sections');
        const pnl = panel(data.profitAndLossTitle ?? 'Profit and loss', {
            chip: stateChip(data.profitAndLossStateLabel ?? 'Open', data.profitAndLossBalanced ? 'neutral' : 'warning'),
        });
        pnl.append(kv((data.profitAndLossLines ?? []).map((line) => ({
            label: line.label,
            value: line.amountLabel ?? plainMoney(line.amountMinor),
            tone: line.tone,
        }))));
        if (data.costOfBagsSoldCheck) {
            pnl.append(el('p', 'panel-note', data.costOfBagsSoldCheck));
        }
        sections.append(pnl);

        const balance = panel(data.balanceSheetTitle ?? 'Balance sheet', {
            chip: stateChip(data.balanceSheetStateLabel ?? 'Open', data.balanceSheetBalanced ? 'neutral' : 'warning'),
        });
        const balanceCols = el('div', 'two-col');
        const assetsCol = el('div');
        assetsCol.append(el('h3', 'subhead', 'Assets'));
        assetsCol.append(kv((data.assets ?? []).map((row) => ({
            label: row.label,
            value: row.amountLabel ?? plainMoney(row.amountMinor),
        }))));
        assetsCol.append(el('div', 'identity-total', `Total assets · ${plainMoney(data.totalAssetsMinor)}`));
        const liabCol = el('div');
        liabCol.append(el('h3', 'subhead', 'Liabilities · equity'));
        liabCol.append(kv((data.liabilitiesAndEquity ?? []).map((row) => ({
            label: row.label,
            value: row.amountLabel ?? plainMoney(row.amountMinor),
        }))));
        liabCol.append(el('div', 'identity-total', `Total liabilities · equity · ${plainMoney(data.totalLiabilitiesEquityMinor)}`));
        balanceCols.append(assetsCol, liabCol);
        balance.append(balanceCols);
        balance.append(el('p', 'panel-note', `Difference ${plainMoney(data.balanceSheetDifferenceMinor)}`));
        sections.append(balance);

        const cash = panel(data.cashFlowTitle ?? 'Cash flow', {
            chip: stateChip(data.cashFlowStateLabel ?? 'Open', data.cashFlowBalanced ? 'neutral' : 'warning'),
        });
        cash.append(kv([
            ...(data.cashFlowLines ?? []).map((line) => ({
                label: line.label,
                value: line.amountLabel ?? plainMoney(line.amountMinor),
            })),
            { label: 'Closing cash', value: plainMoney(data.cashClosingMinor) },
        ]));
        if (data.cashFlowNote) {
            cash.append(el('p', 'panel-note', data.cashFlowNote));
        }
        sections.append(cash);
        screen.append(sections);

        if ((data.checks ?? []).length > 0) {
            const checkPanel = panel('Checks');
            checkPanel.append(table(
                [
                    { label: 'Section', key: 'section' },
                    { label: 'Difference', align: 'num', render: (row) => row.differenceLabel ?? plainMoney(row.differenceMinor) },
                    { label: 'State', render: (row) => stateChip(row.stateLabel ?? (row.balanced ? 'Balanced' : 'Open'), row.balanced ? 'neutral' : 'warning') },
                ],
                data.checks,
            ));
            screen.append(checkPanel);
        }
        return screen;
    }

    const stockWriteGrants = ['Stock.Counts.Write', 'Stock.GoodsReceived.Write', 'Stock.MaterialIssues.Write'];

    async function renderStock(ctx) {
        const [data, countsData, transfersData] = await Promise.all([
            api(ctx, `/stock/position?${dateQuery(ctx)}`),
            api(ctx, '/stock/counts').catch(() => ({ items: [] })),
            api(ctx, '/stock/transfers').catch(() => ({ items: [] })),
        ]);
        const counts = countsData.items ?? [];
        const transfers = transfersData.items ?? [];
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Raw materials · work in progress · finished goods · returnables'));
        screen.append(toolbar(ctx));
        const feedback = feedbackBox();
        screen.append(feedback);

        const lanes = el('div', 'stat-grid');
        for (const lane of data.lanes ?? []) {
            lanes.append(stat(
                lane.label,
                money(lane.valueMinor),
                lane.basis,
                lane.live ? 'Live' : 'No movement',
                lane.live ? 'neutral' : 'warning',
            ));
        }
        screen.append(lanes);

        const totals = data.totals ?? {};
        screen.append(stats([
            { label: 'Lines', value: qty(totals.lines) },
            { label: 'Batches', value: qty(totals.batches) },
            { label: 'Lots', value: qty(totals.lots) },
            { label: 'Value', value: money(totals.valueMinor), note: totals.onHand ?? '' },
        ]));

        const positionPanel = panel('Stock position', { subtitle: totals.custody ?? 'depot + store' });
        positionPanel.append(table(
            [
                { label: 'Item', key: 'item' },
                { label: 'Batch · lot', key: 'batchLot' },
                { label: 'Best before', render: (row) => row.bestBefore ? dateLabel(row.bestBefore) : '—' },
                { label: 'Custody', key: 'custody' },
                { label: 'Quantity', align: 'num', render: (row) => num(row.quantity, 1) },
                { label: 'Unit', key: 'unit' },
                { label: 'Unit cost', align: 'num', render: (row) => plainMoney(row.unitCostMinor) },
                { label: 'Value', align: 'num', render: (row) => plainMoney(row.valueMinor) },
            ],
            data.rows ?? [],
            {
                empty: 'No stock on hand',
                footer: { Item: 'Total', Value: plainMoney(totals.valueMinor) },
            },
        ));
        screen.append(positionPanel);

        const custody = data.custody ?? {};
        const custodyPanel = panel('Custody');
        custodyPanel.append(kv([
            { label: 'Depot', value: qty(custody.depotBags) },
            { label: 'On vehicles', value: qty(custody.onVehicleBags) },
            { label: 'Quarantine', value: qty(custody.quarantineBags) },
        ]));
        screen.append(custodyPanel);

        const countsPanel = panel('Stock counts', { subtitle: `${counts.length} ${counts.length === 1 ? 'document' : 'documents'}` });
        countsPanel.append(table(
            [
                { label: 'Document', key: 'docNo' },
                { label: 'Date', render: (row) => row.businessDate ? dateLabel(row.businessDate) : '—' },
                { label: 'Counted by', render: (row) => row.countedBy || '—' },
                { label: 'Location', key: 'location' },
                { label: 'Lines', align: 'num', render: (row) => qty((row.lines ?? []).length) },
                { label: 'Variance', align: 'num', render: (row) => plainMoney(row.totals?.varianceValueMinor) },
                { label: 'Status', key: 'status' },
            ],
            counts,
            { empty: 'No stock counts' },
        ));

        const transfersPanel = panel('Stock transfers', { subtitle: `${transfers.length} ${transfers.length === 1 ? 'document' : 'documents'}` });
        transfersPanel.append(table(
            [
                { label: 'Document', key: 'docNo' },
                { label: 'Date', render: (row) => row.businessDate ? dateLabel(row.businessDate) : '—' },
                { label: 'Item', key: 'item' },
                { label: 'Batch · lot', key: 'lot' },
                { label: 'From', key: 'fromLocation' },
                { label: 'To', key: 'toLocation' },
                { label: 'Quantity', align: 'num', render: (row) => num(row.quantity, 1) },
                { label: 'Unit', key: 'unit' },
                { label: 'Reason', render: (row) => row.reason || '—' },
            ],
            transfers,
            { empty: 'No stock transfers' },
        ));

        if (stockWriteGrants.some((grant) => hasGrant(ctx, grant))) {
            const count = detailsForm('Count the store', 'Record the count', feedback, async (controls) => {
                const lines = countLines.rows().map((row) => {
                    const line = {
                        itemKind: row.itemKind.value,
                        item: row.item.value.trim(),
                        lot: row.lot.value.trim(),
                        countedQuantity: Number(row.countedQuantity.value || 0),
                    };
                    if (row.unit.value.trim()) {
                        line.unit = row.unit.value.trim();
                    }
                    if (row.unitCost.value) {
                        line.unitCostMinor = Math.round(Number(row.unitCost.value) * 100);
                    }
                    return line;
                });
                await api(ctx, '/stock/counts', {
                    method: 'POST',
                    body: {
                        docNo: controls.docNo.value.trim(),
                        businessDate: controls.businessDate.value,
                        countedBy: controls.countedBy.value.trim(),
                        location: controls.location.value,
                        lines,
                    },
                });
                ctx.refresh();
            });
            count.field({ key: 'docNo', label: 'Document', required: true, placeholder: 'SC-0001' });
            count.field({ key: 'businessDate', label: 'Date', type: 'date', required: true, value: ctx.businessDate });
            count.field({ key: 'countedBy', label: 'Counted by', required: true, value: ctx.session?.user?.name ?? '' });
            count.field({
                key: 'location',
                label: 'Location',
                type: 'select',
                options: [['depot', 'Depot'], ['quarantine', 'Quarantine']],
            });
            const countLines = rowEditor(
                [
                    { key: 'itemKind', label: 'Kind', type: 'select', options: [['material', 'material'], ['finished', 'finished']], value: 'material' },
                    { key: 'item', label: 'Item', required: true, placeholder: 'Film' },
                    { key: 'lot', label: 'Lot', required: true, placeholder: 'FL-2026-119' },
                    { key: 'countedQuantity', label: 'Counted', type: 'number', min: 0, step: '0.01', required: true },
                    { key: 'unit', label: 'Unit', placeholder: 'kg' },
                    { key: 'unitCost', label: 'Unit cost · GH¢', type: 'number', min: 0, step: '0.01' },
                ],
                'Add line',
                [{ itemKind: 'material' }],
            );
            count.add(countLines.node);
            countsPanel.append(count.details);

            const transfer = detailsForm('Transfer stock', 'Post the transfer', feedback, async (controls) => {
                await api(ctx, '/stock/transfers', {
                    method: 'POST',
                    body: {
                        businessDate: controls.businessDate.value,
                        itemKind: controls.itemKind.value,
                        item: controls.item.value.trim(),
                        lot: controls.lot.value.trim(),
                        fromLocation: controls.fromLocation.value,
                        toLocation: controls.toLocation.value,
                        quantity: Number(controls.quantity.value || 0),
                        reason: controls.reason.value.trim() || null,
                    },
                });
                ctx.refresh();
            });
            transfer.field({ key: 'businessDate', label: 'Date', type: 'date', required: true, value: ctx.businessDate });
            transfer.field({
                key: 'itemKind',
                label: 'Kind',
                type: 'select',
                options: [['material', 'material'], ['finished', 'finished']],
            });
            transfer.field({ key: 'item', label: 'Item', required: true, placeholder: 'Film' });
            transfer.field({ key: 'lot', label: 'Lot', required: true, placeholder: 'FL-2026-119' });
            transfer.field({
                key: 'fromLocation',
                label: 'From',
                type: 'select',
                options: [['depot', 'Depot'], ['quarantine', 'Quarantine']],
                value: 'depot',
            });
            transfer.field({
                key: 'toLocation',
                label: 'To',
                type: 'select',
                options: [['quarantine', 'Quarantine'], ['depot', 'Depot']],
                value: 'quarantine',
            });
            transfer.field({ key: 'quantity', label: 'Quantity', type: 'number', min: 0, step: '0.01', required: true });
            transfer.field({ key: 'reason', label: 'Reason', placeholder: 'Transfer out' });
            transfersPanel.append(transfer.details);
        }

        screen.append(countsPanel);
        screen.append(transfersPanel);

        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    async function renderPayables(ctx) {
        const asOf = ctx.businessDate;
        const [data, suppliersData, accountsData, payoutsData] = await Promise.all([
            api(ctx, withQuery('/payables/register', { asOf })),
            api(ctx, '/payables/suppliers').catch(() => ({ items: [] })),
            api(ctx, '/money/accounts').catch(() => ({ accounts: [] })),
            api(ctx, '/payables/payouts').catch(() => ({ items: [] })),
        ]);
        const suppliers = suppliersData.items ?? [];
        const accounts = accountsData.accounts ?? [];
        const payouts = payoutsData.items ?? [];
        const canWrite = hasGrant(ctx, 'Payables.Bills.Write') || hasGrant(ctx, 'Receivables.CreditNotes.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.statusLine ?? 'Payables · by bill'));
        screen.append(toolbar(ctx));
        screen.append(stats([
            { label: 'Payables', value: money(data.payablesMinor), note: `${data.billsCount ?? 0} bills` },
            { label: 'Past due', value: money(data.pastDueMinor), note: data.banner ?? '' },
            { label: 'Billed', value: money(data.billedMinor) },
            { label: 'Unbilled', value: money(data.unbilledMinor) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const billPanel = panel('Bills', { subtitle: data.asOfLabel ?? `As of ${dateLabel(asOf)}` });
        billPanel.append(table(
            [
                { label: 'Payable', key: 'payable' },
                { label: 'Supplier', key: 'supplierName' },
                { label: 'Bill', render: (row) => row.bill ?? '—' },
                { label: 'Description', key: 'description' },
                { label: 'Due', render: (row) => row.dueLabel ?? (row.due ? dateLabel(row.due) : '—') },
                { label: 'Ageing', key: 'ageing' },
                { label: 'Balance', align: 'num', render: (row) => plainMoney(row.balanceMinor) },
            ],
            data.rows ?? [],
            {
                empty: 'No supplier bills',
                footer: { Payable: 'Total', Balance: plainMoney(data.totalMinor) },
            },
        ));
        if (canWrite) {
            const supplier = detailsForm('Record a supplier', 'Record the supplier', feedback, async (controls) => {
                await api(ctx, '/payables/suppliers', {
                    method: 'POST',
                    body: {
                        code: controls.code.value.trim(),
                        name: controls.name.value.trim(),
                        type: controls.type.value,
                    },
                });
                ctx.refresh();
            });
            supplier.field({ key: 'code', label: 'Code', required: true, placeholder: 'SUP-FILM' });
            supplier.field({ key: 'name', label: 'Name', required: true, placeholder: 'Polymer Ghana Ltd' });
            supplier.field({
                key: 'type',
                label: 'Type',
                type: 'select',
                options: [['supplier', 'Supplier'], ['service', 'Service'], ['utility', 'Utility'], ['other', 'Other']],
            });
            billPanel.append(supplier.details);

            const bill = detailsForm('Record a supplier bill', 'Record the bill', feedback, async (controls) => {
                const lines = billLines.rows().map((row) => ({
                    item: row.item.value.trim(),
                    costKind: row.costKind.value.trim() || null,
                    lot: row.lot.value.trim() || null,
                    quantity: Number(row.quantity.value || 0),
                    unit: row.unit.value.trim() || 'bill',
                    unitPriceMinor: Math.round(Number(row.unitPrice.value || 0) * 100),
                    taxMinor: row.tax.value ? Math.round(Number(row.tax.value) * 100) : 0,
                }));
                await api(ctx, '/payables/bills', {
                    method: 'POST',
                    body: {
                        docNo: controls.docNo.value.trim(),
                        supplierCode: controls.supplierCode.value,
                        supplierInvoiceNo: controls.supplierInvoiceNo.value.trim() || null,
                        description: controls.description.value.trim(),
                        issuedDate: controls.issuedDate.value,
                        dueDate: controls.dueDate.value,
                        basis: controls.basis.value,
                        serviceFrom: controls.serviceFrom.value || null,
                        serviceTo: controls.serviceTo.value || null,
                        currency: 'GHS',
                        lines,
                    },
                });
                ctx.refresh();
            });
            bill.field({ key: 'docNo', label: 'Document', required: true, placeholder: 'FB-8850' });
            bill.field({
                key: 'supplierCode',
                label: 'Supplier',
                type: 'select',
                options: suppliers.length > 0
                    ? suppliers.map((item) => [item.code, `${item.code} · ${item.name}`])
                    : [['', '—']],
            });
            bill.field({ key: 'supplierInvoiceNo', label: 'Supplier invoice' });
            bill.field({ key: 'description', label: 'Description', required: true, placeholder: 'Film delivery' });
            bill.field({ key: 'issuedDate', label: 'Issued date', type: 'date', required: true, value: ctx.businessDate });
            bill.field({ key: 'dueDate', label: 'Due date', type: 'date', required: true, value: ctx.businessDate });
            bill.field({
                key: 'basis',
                label: 'Basis',
                type: 'select',
                options: [['actual', 'Actual'], ['estimated', 'Estimated']],
            });
            bill.field({ key: 'serviceFrom', label: 'Service from', type: 'date' });
            bill.field({ key: 'serviceTo', label: 'Service to', type: 'date' });
            const billLines = rowEditor(
                [
                    { key: 'item', label: 'Item', required: true, placeholder: 'BOPP film' },
                    { key: 'costKind', label: 'Cost kind', placeholder: 'film' },
                    { key: 'lot', label: 'Lot', placeholder: 'FL-2026-119' },
                    { key: 'quantity', label: 'Quantity', type: 'number', min: 0, step: '0.01', required: true },
                    { key: 'unit', label: 'Unit', value: 'bill' },
                    { key: 'unitPrice', label: 'Unit price · GH¢', type: 'number', min: 0, step: '0.01', required: true },
                    { key: 'tax', label: 'Tax · GH¢', type: 'number', min: 0, step: '0.01' },
                ],
                'Add line',
                [{ unit: 'bill' }],
            );
            bill.add(billLines.node);
            billPanel.append(bill.details);
        }
        screen.append(billPanel);
        if (data.tieLabel) {
            screen.append(el('p', 'panel-note', data.tieLabel));
        }

        const payoutsPanel = panel('Payouts', { subtitle: `${payouts.length} ${payouts.length === 1 ? 'payout' : 'payouts'}` });
        payoutsPanel.append(table(
            [
                { label: 'Voucher', key: 'voucherNo' },
                { label: 'Supplier', key: 'supplierName' },
                { label: 'Bill', key: 'billDocNo' },
                { label: 'Paid', align: 'num', render: (row) => plainMoney(row.paidMinor) },
                { label: 'Account', render: (row) => row.accountLabel ?? row.accountCode },
                { label: 'Date', render: (row) => row.businessDate ? dateLabel(row.businessDate) : '—' },
                { label: 'Posted by', render: (row) => row.postedBy || '—' },
            ],
            payouts,
            { empty: 'No payouts' },
        ));
        if (canWrite) {
            const openBills = (data.rows ?? []).filter((row) => row.bill && Number(row.balanceMinor ?? 0) > 0);
            const payout = detailsForm('Post a payout', 'Post the payout', feedback, async (controls) => {
                const body = {
                    billDocNo: controls.billDocNo.value,
                    accountCode: controls.accountCode.value,
                    businessDate: controls.businessDate.value,
                    reference: controls.reference.value.trim() || null,
                    note: controls.note.value.trim() || null,
                };
                const amount = moneyInput(controls, 'amount');
                if (amount !== null) {
                    body.amountMinor = amount;
                }
                await api(ctx, '/payables/payouts', { method: 'POST', body });
                ctx.refresh();
            });
            payout.field({
                key: 'billDocNo',
                label: 'Bill',
                type: 'select',
                options: openBills.length > 0
                    ? openBills.map((row) => [row.bill, `${row.bill} · ${row.supplierName} · ${plainMoney(row.balanceMinor)}`])
                    : [['', '—']],
            });
            payout.field({ key: 'amount', label: 'Amount · GH¢', type: 'number', min: 0, step: '0.01' });
            payout.field({
                key: 'accountCode',
                label: 'Account',
                type: 'select',
                options: accounts.length > 0
                    ? accounts.map((item) => [item.code, item.label ?? item.name ?? item.code])
                    : [['cash', 'Cash box']],
            });
            payout.field({ key: 'businessDate', label: 'Date', type: 'date', required: true, value: ctx.businessDate });
            payout.field({ key: 'reference', label: 'Reference', placeholder: 'PV-0007' });
            payout.field({ key: 'note', label: 'Note' });
            payoutsPanel.append(payout.details);
        }
        screen.append(payoutsPanel);

        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    async function renderUtilities(ctx) {
        const month = (ctx.businessDate || '').slice(0, 7);
        const [data, schedulesData, suppliersData] = await Promise.all([
            api(ctx, withQuery('/utilities', { month })),
            api(ctx, '/utilities/schedules').catch(() => ({ items: [] })),
            api(ctx, '/payables/suppliers').catch(() => ({ items: [] })),
        ]);
        const suppliers = suppliersData.items ?? [];
        const schedules = schedulesData.items ?? [];
        const accruals = data.accruals ?? [];
        const canWrite = hasGrant(ctx, 'Payables.Bills.Write') || hasGrant(ctx, 'Receivables.CreditNotes.Write');
        const [yearText, monthText] = month.split('-');
        const year = Number(yearText);
        const monthIndex = Number(monthText) - 1;
        const periodStart = `${month}-01`;
        const periodEnd = new Date(Date.UTC(year, monthIndex + 1, 0)).toISOString().slice(0, 10);
        const nextMonthStart = new Date(Date.UTC(year, monthIndex + 1, 1)).toISOString().slice(0, 10);
        const supplierOptions = suppliers.length > 0
            ? suppliers.map((item) => [item.code, `${item.code} · ${item.name}`])
            : [['', '—']];
        const utilityKinds = [['water', 'water'], ['electricity', 'electricity'], ['raw_water', 'raw_water']];

        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.subtitle ?? data.statusLine ?? 'Utilities · bills · accruals'));
        screen.append(toolbar(ctx));
        const feedback = feedbackBox();
        screen.append(feedback);

        const lanes = el('div', 'stat-grid');
        for (const lane of data.lanes ?? []) {
            lanes.append(stat(
                lane.caption,
                lane.value,
                lane.basis,
                lane.live ? 'Live' : 'Awaiting bill',
                lane.live ? 'neutral' : 'warning',
            ));
        }
        screen.append(lanes);
        screen.append(stats([
            { label: 'Utility total', value: money(data.utilityTotalMinor), note: data.periodLabel ?? '' },
            { label: 'Electricity', value: money(data.electricityTotalMinor) },
            { label: 'Water', value: money(data.waterTotalMinor) },
            { label: 'Accrued', value: money(data.accruedMinor), note: `${data.accruedCount ?? 0} accrued` },
        ]));

        const rowsPanel = panel('Bills', { subtitle: `${data.rowCount ?? (data.rows ?? []).length} bills · ${data.receivedCount ?? 0} received` });
        rowsPanel.append(table(
            [
                { label: 'Month', key: 'month' },
                { label: 'Utility', key: 'utility' },
                { label: 'Bill', render: (row) => row.bill ?? '—' },
                { label: 'Quantity', key: 'quantity' },
                { label: 'Amount', align: 'num', render: (row) => plainMoney(row.amountMinor) },
                { label: 'Due', render: (row) => row.dueLabel ?? (row.due ? dateLabel(row.due) : '—') },
                { label: 'Status', render: (row) => stateChip(row.status ?? '—', row.status === 'Received' ? 'neutral' : 'warning') },
            ],
            data.rows ?? [],
            { empty: 'No utility bills' },
        ));
        screen.append(rowsPanel);

        if (accruals.length > 0 || canWrite) {
            const accrualsPanel = panel('Accruals', {
                subtitle: `${accruals.length} ${accruals.length === 1 ? 'accrual' : 'accruals'}`,
            });
            accrualsPanel.append(table(
                [
                    { label: 'Accrual', key: 'accrualNo' },
                    { label: 'Supplier', key: 'supplierName' },
                    { label: 'Utility', key: 'costKind' },
                    { label: 'Period', key: 'periodLabel' },
                    { label: 'Basis', key: 'basis' },
                    { label: 'Source bill', key: 'sourceBillDoc' },
                    { label: 'Amount', align: 'num', render: (row) => plainMoney(row.amountMinor) },
                    { label: 'State', render: (row) => stateChip(row.state ?? '—', row.state === 'open' ? 'warning' : 'neutral') },
                ],
                accruals,
                { empty: 'No accruals' },
            ));
            if (canWrite) {
                const accrualForm = detailsForm('Record a utility accrual', 'Record the accrual', feedback, async (controls) => {
                    await api(ctx, '/utilities/accruals', {
                        method: 'POST',
                        body: {
                            supplierCode: controls.supplierCode.value,
                            accountRef: controls.accountRef.value.trim() || null,
                            costKind: controls.costKind.value,
                            periodStart: controls.periodStart.value,
                            periodEnd: controls.periodEnd.value,
                        },
                    });
                    ctx.refresh();
                });
                accrualForm.field({ key: 'supplierCode', label: 'Supplier', type: 'select', options: supplierOptions });
                accrualForm.field({ key: 'accountRef', label: 'Account', placeholder: 'GWCL 04-1182' });
                accrualForm.field({ key: 'costKind', label: 'Cost kind', type: 'select', options: utilityKinds });
                accrualForm.field({ key: 'periodStart', label: 'Period start', type: 'date', required: true, value: periodStart });
                accrualForm.field({ key: 'periodEnd', label: 'Period end', type: 'date', required: true, value: periodEnd });
                accrualsPanel.append(accrualForm.details);
            }
            screen.append(accrualsPanel);
        }

        const schedulesPanel = panel('Schedules', {
            subtitle: `${schedules.length} ${schedules.length === 1 ? 'schedule' : 'schedules'}`,
        });
        schedulesPanel.append(table(
            [
                { label: 'Schedule', key: 'scheduleNo' },
                { label: 'Supplier', key: 'supplierName' },
                { label: 'Account', key: 'accountRef' },
                { label: 'Cost kind', key: 'costKind' },
                { label: 'Next due', render: (row) => row.nextDueLabel ?? (row.nextDue ? dateLabel(row.nextDue) : '—') },
                { label: 'Frequency', key: 'frequency' },
                { label: 'State', render: (row) => stateChip(row.state ?? '—', row.state === 'paused' ? 'warning' : 'neutral') },
            ],
            schedules,
            { empty: 'No schedules' },
        ));
        if (canWrite) {
            const scheduleForm = detailsForm('Record a utility schedule', 'Record the schedule', feedback, async (controls) => {
                await api(ctx, '/utilities/schedules', {
                    method: 'POST',
                    body: {
                        supplierCode: controls.supplierCode.value,
                        accountRef: controls.accountRef.value.trim(),
                        costKind: controls.costKind.value,
                        nextDue: controls.nextDue.value,
                        frequency: controls.frequency.value,
                        state: controls.state.value,
                    },
                });
                ctx.refresh();
            });
            scheduleForm.field({ key: 'supplierCode', label: 'Supplier', type: 'select', options: supplierOptions });
            scheduleForm.field({ key: 'accountRef', label: 'Account', required: true, placeholder: 'GWCL 04-1182' });
            scheduleForm.field({ key: 'costKind', label: 'Cost kind', type: 'select', options: utilityKinds });
            scheduleForm.field({ key: 'nextDue', label: 'Next due', type: 'date', required: true, value: nextMonthStart });
            scheduleForm.field({
                key: 'frequency',
                label: 'Frequency',
                type: 'select',
                options: [['monthly', 'monthly'], ['quarterly', 'quarterly'], ['annual', 'annual']],
            });
            scheduleForm.field({
                key: 'state',
                label: 'State',
                type: 'select',
                options: [['active', 'active'], ['paused', 'paused']],
            });
            schedulesPanel.append(scheduleForm.details);
        }
        screen.append(schedulesPanel);

        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    async function renderPeriodClose(ctx) {
        const month = (ctx.businessDate || '').slice(0, 7);
        const data = await api(ctx, withQuery('/close/period', { month }));
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.periodLabel ?? `${data.monthLabel ?? month} · period close`));
        screen.append(toolbar(ctx));

        const feedback = feedbackBox();
        const actions = el('div', 'action-row');
        const closed = String(data.status ?? '').toLowerCase() === 'closed';
        if (!closed) {
            const closeButton = button('Close period', 'btn btn-primary', () => {});
            if (!data.canClose) {
                closeButton.disabled = true;
                closeButton.title = data.statusLabel ?? 'Close period';
            }
            closeButton.addEventListener('click', actionRunner(closeButton, feedback, async () => {
                await api(ctx, withQuery('/close/period/close', { month }), { method: 'POST' });
                ctx.refresh();
            }));
            actions.append(closeButton);
        } else {
            const reason = el('input', 'inline-input');
            reason.type = 'text';
            reason.placeholder = 'Reopen reason';
            reason.setAttribute('aria-label', 'Reopen reason');
            const reopen = button('Reopen period', 'btn', () => {});
            reopen.addEventListener('click', actionRunner(reopen, feedback, async () => {
                await api(ctx, withQuery('/close/period/reopen', { month }), {
                    method: 'POST',
                    body: { reason: reason.value.trim() },
                });
                ctx.refresh();
            }));
            add(actions, reason, reopen);
        }
        screen.append(actions);
        screen.append(feedback);
        screen.append(el('div', 'status-line', `${data.statusLabel ?? ''} · ${data.statusChip ?? ''}`));

        screen.append(stats([
            { label: 'Days closed', value: `${data.daysClosed ?? 0} of ${data.daysInMonth ?? 0}`, note: `${data.daysRemaining ?? 0} remaining` },
            { label: 'Trips settled', value: `${data.tripsSettled ?? 0} of ${data.tripsTotal ?? 0}` },
            { label: 'Wallets reconciled', value: `${data.walletsReconciled ?? 0} of ${data.walletsTotal ?? 0}` },
            { label: 'Returns filed', value: `${data.returnsFiled ?? 0} of ${data.returnsTotal ?? 0}` },
            { label: 'Debit', value: money(data.debitMinor) },
            { label: 'Credit', value: money(data.creditMinor), note: `Difference ${plainMoney(data.differenceMinor)}` },
            { label: 'Receivables', value: money(data.receivablesMinor) },
        ]));

        const blockerPanel = panel('Blockers', { subtitle: 'Period close readiness' });
        blockerPanel.append(table(
            [
                { label: 'Check', key: 'label' },
                { label: 'Detail', key: 'detail' },
                { label: 'State', render: (row) => stateChip(row.clear ? 'Clear' : 'Blocked', row.clear ? 'neutral' : 'warning') },
            ],
            data.blockers ?? [],
            { empty: 'No blockers' },
        ));
        screen.append(blockerPanel);

        const docsPanel = panel('Documents', { subtitle: `${data.documentCount ?? (data.documents ?? []).length} document kinds` });
        docsPanel.append(table(
            [
                { label: 'Document', key: 'kind' },
                { label: 'Count', align: 'num', render: (row) => qty(row.count) },
            ],
            data.documents ?? [],
            { empty: 'No documents' },
        ));
        screen.append(docsPanel);
        return screen;
    }

    async function renderLedger(ctx) {
        const data = await api(ctx, withQuery('/ledger', { asOf: ctx.businessDate }));
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(`${data.basis ?? 'Derived ledger'} · ${data.mappingVersion ?? ''}`));
        screen.append(toolbar(ctx));

        const accounts = data.accounts ?? [];
        screen.append(stats([
            { label: 'Accounts', value: qty(data.count ?? accounts.length), note: data.asOfLabel ?? '' },
        ]));

        const detailHost = el('div', 'statement-host');
        const accountsPanel = panel('General ledger', { subtitle: `${accounts.length} accounts` });
        accountsPanel.append(table(
            [
                { label: 'Code', key: 'code' },
                { label: 'Account', key: 'name' },
                { label: 'Type', render: (row) => row.typeLabel ?? row.type },
                { label: 'Debit', align: 'num', render: (row) => plainMoney(row.debitMinor) },
                { label: 'Credit', align: 'num', render: (row) => plainMoney(row.creditMinor) },
                { label: 'Closing', align: 'num', render: (row) => plainMoney(row.closingMinor) },
                {
                    label: 'Ledger',
                    render: (row) => button('Open', 'btn', () => { void openLedgerAccount(ctx, row.code, detailHost); }),
                },
            ],
            accounts,
            { empty: 'No ledger accounts' },
        ));
        screen.append(accountsPanel);
        screen.append(detailHost);
        return screen;
    }

    async function openLedgerAccount(ctx, code, host) {
        host.replaceChildren(loadingNote());
        try {
            const data = await api(ctx, withQuery('/ledger', { asOf: ctx.businessDate, account: code }));
            const node = panel(data.title ?? `General ledger · ${code}`, {
                subtitle: data.subtitle ?? data.rangeLabel ?? '',
                actions: button('Close', 'btn', () => host.replaceChildren()),
            });
            node.append(stats([
                { label: 'Opening', value: money(data.openingMinor), note: data.openingLabel ?? '' },
                { label: 'Debits', value: money(data.debitsMinor), note: data.debitsLabel ?? '' },
                { label: 'Credits', value: money(data.creditsMinor), note: data.creditsLabel ?? '' },
                { label: 'Closing', value: money(data.closingMinor), note: data.closingLabel ?? '' },
            ]));
            node.append(table(
                [
                    { label: 'Date', render: (row) => row.dateLabel ?? dateLabel(row.date) },
                    { label: 'Document', key: 'document' },
                    { label: 'Party', render: (row) => row.party || '—' },
                    { label: 'Due', render: (row) => row.dueLabel ?? (row.due ? dateLabel(row.due) : '—') },
                    { label: 'Debit', align: 'num', render: (row) => row.debitLabel ?? plainMoney(row.debitMinor) },
                    { label: 'Credit', align: 'num', render: (row) => row.creditLabel ?? plainMoney(row.creditMinor) },
                    { label: 'Balance', align: 'num', render: (row) => row.balanceLabel ?? plainMoney(row.balanceMinor) },
                ],
                data.rows ?? [],
                { empty: data.emptyNote ?? 'No ledger rows' },
            ));
            const controlPanel = el('div', 'checks');
            for (const control of data.controls ?? []) {
                const row = el('div', `check-row${control.holds === false ? ' check-fail' : ''}`);
                add(
                    row,
                    el('span', 'check-label', `${control.label} · ${control.basis ?? ''}`),
                    el('span', 'check-value', control.value ?? ''),
                    stateChip(control.holds ? 'Holds' : 'Open', control.holds ? 'neutral' : 'warning'),
                );
                controlPanel.append(row);
            }
            if ((data.controls ?? []).length > 0) {
                node.append(controlPanel);
            }
            host.replaceChildren(node);
        } catch (error) {
            host.replaceChildren(el('p', 'empty-state', errorMessage(error)));
        }
    }

    function signOffPanel(ctx, title, signatures, month) {
        const node = panel(title, { subtitle: signatures.statusLabel ?? '' });
        const feedback = feedbackBox();
        node.append(feedback);
        node.append(kv([
            {
                label: 'Prepared',
                value: signatures.prepared
                    ? `${signatures.prepared.actor} · ${signatures.prepared.signedAtLabel ?? ''}`
                    : '—',
            },
            {
                label: 'Approved',
                value: signatures.approved
                    ? `${signatures.approved.actor} · ${signatures.approved.signedAtLabel ?? ''}`
                    : '—',
            },
        ]));
        if ((signatures.history ?? []).length > 0) {
            node.append(table(
                [
                    { label: 'Signature', key: 'signatureNo' },
                    { label: 'Role', key: 'role' },
                    { label: 'Actor', key: 'actor' },
                    { label: 'Signed at', key: 'signedAtLabel' },
                ],
                signatures.history,
            ));
        }
        if (String(signatures.status ?? '') !== 'open') {
            const actions = el('div', 'action-row');
            const canPrepare = (hasGrant(ctx, 'Reporting.ReportSignatures.Prepare')
                || hasGrant(ctx, 'Reporting.TrialBalance.Read')) && !signatures.prepared;
            const canApprove = hasGrant(ctx, 'Reporting.ReportSignatures.Approve')
                && signatures.prepared && !signatures.approved;
            if (canPrepare) {
                const prepare = button('Prepare sign-off', 'btn', () => {});
                prepare.addEventListener('click', actionRunner(prepare, feedback, async () => {
                    await api(ctx, '/close/signatures/prepare', {
                        method: 'POST',
                        body: { kind: 'trial_balance', month },
                    });
                    ctx.refresh();
                }));
                actions.append(prepare);
            }
            if (canApprove) {
                const approve = button('Approve sign-off', 'btn btn-primary', () => {});
                approve.addEventListener('click', actionRunner(approve, feedback, async () => {
                    await api(ctx, '/close/signatures/approve', {
                        method: 'POST',
                        body: { kind: 'trial_balance', month },
                    });
                    ctx.refresh();
                }));
                actions.append(approve);
            }
            if (actions.childElementCount > 0) {
                node.append(actions);
            }
        }
        return node;
    }

    async function renderTrialBalance(ctx) {
        const data = await api(ctx, withQuery('/trial-balance', { date: ctx.businessDate }));
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.subtitle ?? data.mappingStatus ?? 'Accounts · debit · credit'));
        screen.append(toolbar(ctx));
        screen.append(el('div', 'status-line', `${data.chipLabel ?? ''} · ${data.statusLabel ?? ''}`));
        screen.append(stats([
            { label: 'Total debits', value: money(data.totalDebitsMinor), note: data.totalDebitsLabel ?? '' },
            { label: 'Total credits', value: money(data.totalCreditsMinor), note: data.totalCreditsLabel ?? '' },
            { label: 'Difference', value: money(data.differenceMinor), note: data.differenceLabel ?? '' },
            { label: 'Accounts', value: qty(data.accountCount ?? (data.rows ?? []).length), note: data.periodLabel ?? '' },
        ]));
        const trialPanel = panel(data.title ?? 'Trial balance', { chip: stateChip(data.statusLabel ?? 'Open', data.status === 'balanced' ? 'neutral' : 'warning') });
        trialPanel.append(table(
            [
                { label: 'Code', key: 'code' },
                { label: 'Account', key: 'account' },
                { label: 'Type', render: (row) => row.typeLabel ?? row.type },
                { label: 'Debit', align: 'num', render: (row) => row.debitLabel ?? plainMoney(row.debitMinor) },
                { label: 'Credit', align: 'num', render: (row) => row.creditLabel ?? plainMoney(row.creditMinor) },
                { label: 'Closing', align: 'num', render: (row) => row.closingLabel ?? plainMoney(row.closingMinor) },
            ],
            data.rows ?? [],
            {
                empty: 'No accounts',
                footer: {
                    Account: 'Total',
                    Debit: data.totalDebitsLabel ?? plainMoney(data.totalDebitsMinor),
                    Credit: data.totalCreditsLabel ?? plainMoney(data.totalCreditsMinor),
                    Closing: data.differenceLabel ?? plainMoney(data.differenceMinor),
                },
            },
        ));
        screen.append(trialPanel);

        if ((data.checks ?? []).length > 0) {
            const checkPanel = panel('Checks');
            const rows = el('div', 'checks');
            for (const check of data.checks) {
                const row = el('div', `check-row${check.holds === false ? ' check-fail' : ''}`);
                add(
                    row,
                    el('span', 'check-label', check.label),
                    el('span', 'check-value', check.value ?? ''),
                    stateChip(check.stateLabel ?? (check.holds ? 'Holds' : 'Open'), check.holds ? 'neutral' : 'warning'),
                );
                rows.append(row);
            }
            checkPanel.append(rows);
            screen.append(checkPanel);
        }

        if ((data.mapping ?? []).length > 0) {
            const mappingPanel = panel('Mapping', { subtitle: `${data.mappingVersion ?? ''} · ${data.mappingStatus ?? ''}` });
            mappingPanel.append(table(
                [
                    { label: 'Event', key: 'name' },
                    { label: 'Debit', key: 'debit' },
                    { label: 'Credit', key: 'credit' },
                ],
                data.mapping,
            ));
            screen.append(mappingPanel);
        }
        if (data.signatures) {
            screen.append(signOffPanel(ctx, 'Signatures', data.signatures, (data.periodStart ?? '').slice(0, 7)));
        }
        return screen;
    }

    async function renderAuditTrail(ctx) {
        const data = await api(ctx, withQuery('/audit', {
            from: ctx.businessDate,
            to: ctx.businessDate,
            limit: 200,
        }));
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(`${data.periodLabel ?? dateLabel(ctx.businessDate)} · ${data.basis ?? 'Audit rows'}`));
        screen.append(toolbar(ctx));
        const exportHref = `/api/v1/tenants/${encodeURIComponent(ctx.tenant)}/audit/export?from=${encodeURIComponent(ctx.businessDate)}&to=${encodeURIComponent(ctx.businessDate)}&format=csv`;
        screen.append(stats([
            { label: 'Audit rows', value: qty(data.count ?? (data.rows ?? []).length), note: data.statusLabel ?? '' },
            { label: 'Documents', value: qty(data.documentCount), note: `${(data.rows ?? []).length} rows shown` },
        ]));
        const actions = el('div', 'action-row');
        actions.append(linkButton('Export audit · CSV', exportHref, 'btn', true));
        screen.append(actions);
        const auditPanel = panel('Audit trail', { subtitle: data.footer ?? `${data.count ?? 0} rows` });
        auditPanel.append(table(
            [
                { label: 'Recorded', render: (row) => row.recordedLabel ?? row.recordedAt ?? '—' },
                { label: 'Actor', key: 'actor' },
                { label: 'Object', key: 'object' },
                { label: 'Action', key: 'action' },
                { label: 'Reason', key: 'reason' },
                { label: 'Document', key: 'document' },
                { label: 'Source', key: 'source' },
            ],
            data.rows ?? [],
            { empty: 'No audit rows' },
        ));
        screen.append(auditPanel);
        if ((data.checks ?? []).length > 0) {
            const checkPanel = panel('Checks');
            checkPanel.append(table(
                [
                    { label: 'Check', key: 'label' },
                    { label: 'Value', key: 'value' },
                    { label: 'State', render: (row) => stateChip(row.clear ? 'Clear' : 'Blocked', row.clear ? 'neutral' : 'warning') },
                ],
                data.checks,
            ));
            screen.append(checkPanel);
        }
        return screen;
    }

    let fieldSequence = 0;

    function fieldControl(field) {
        const wrap = el('div', 'inline-field');
        const id = `field-${++fieldSequence}`;
        const label = el('label', 'inline-label', field.label);
        label.htmlFor = id;
        wrap.append(label);
        let control;
        if (field.type === 'select') {
            control = el('select', 'inline-input');
            for (const option of field.options ?? []) {
                const [value, labelText] = Array.isArray(option) ? option : [option, option];
                const item = el('option', '', labelText);
                item.value = value;
                if (field.value !== undefined && String(field.value) === String(value)) {
                    item.selected = true;
                }
                control.append(item);
            }
        } else if (field.type === 'checkbox') {
            control = el('input', 'inline-checkbox');
            control.type = 'checkbox';
            control.checked = field.value === true;
        } else {
            control = el('input', 'inline-input');
            control.type = field.type ?? 'text';
            if (field.value !== undefined) {
                control.value = field.value;
            }
        }
        control.id = id;
        if (field.placeholder) {
            control.placeholder = field.placeholder;
        }
        if (field.required) {
            control.required = true;
        }
        if (field.min !== undefined) {
            control.min = String(field.min);
        }
        if (field.step) {
            control.step = field.step;
        }
        wrap.append(control);
        return { wrap, control };
    }

    function collapsibleForm(summary, fields, submitLabel, onSubmit, feedback) {
        const details = el('details', 'inline-details');
        details.append(el('summary', 'inline-summary', summary));
        const form = el('form', 'inline-form');
        const controls = {};
        for (const field of fields) {
            const { wrap, control } = fieldControl(field);
            controls[field.key] = control;
            form.append(wrap);
        }
        const submit = el('button', 'btn btn-primary', submitLabel);
        submit.type = 'submit';
        form.append(submit);
        form.addEventListener('submit', async (event) => {
            event.preventDefault();
            submit.disabled = true;
            const original = submit.textContent;
            submit.textContent = 'Saving';
            if (feedback) {
                feedback.hidden = true;
                feedback.replaceChildren();
            }
            try {
                await onSubmit(controls);
                submit.disabled = false;
                submit.textContent = original;
            } catch (error) {
                submit.disabled = false;
                submit.textContent = original;
                if (feedback) {
                    feedback.hidden = false;
                    feedback.replaceChildren(el('span', 'message-text', errorMessage(error)));
                }
            }
        });
        details.append(form);
        return details;
    }

    function detailsForm(summary, submitLabel, feedback, onSubmit) {
        const details = el('details', 'inline-details');
        details.append(el('summary', 'inline-summary', summary));
        const form = el('form', 'inline-form');
        const controls = {};
        const submit = el('button', 'btn btn-primary', submitLabel);
        submit.type = 'submit';
        const field = (definition) => {
            const { wrap, control } = fieldControl(definition);
            controls[definition.key] = control;
            form.insertBefore(wrap, submit);
            return control;
        };
        const add = (node) => {
            form.insertBefore(node, submit);
            return node;
        };
        form.append(submit);
        form.addEventListener('submit', async (event) => {
            event.preventDefault();
            submit.disabled = true;
            const original = submit.textContent;
            submit.textContent = 'Saving';
            if (feedback) {
                feedback.hidden = true;
                feedback.replaceChildren();
            }
            try {
                await onSubmit(controls);
                submit.disabled = false;
                submit.textContent = original;
            } catch (error) {
                submit.disabled = false;
                submit.textContent = original;
                if (feedback) {
                    feedback.hidden = false;
                    feedback.replaceChildren(el('span', 'message-text', errorMessage(error)));
                }
            }
        });
        details.append(form);
        return { details, form, field, add, controls };
    }

    function rowEditor(columns, addLabel, initialRows = []) {
        const node = el('div', 'inline-rows');
        const list = el('div', 'inline-rows');
        const entries = [];
        const addRow = (values = {}) => {
            const row = el('div', 'inline-row');
            const controls = {};
            for (const column of columns) {
                const value = values[column.key] !== undefined ? values[column.key] : column.value;
                const { wrap, control } = fieldControl({ ...column, value });
                controls[column.key] = control;
                row.append(wrap);
            }
            const remove = button('Remove', 'btn', () => {
                const index = entries.findIndex((entry) => entry.row === row);
                if (index >= 0) {
                    entries.splice(index, 1);
                }
                row.remove();
            });
            row.append(remove);
            entries.push({ row, controls });
            list.append(row);
        };
        const add = button(addLabel, 'btn', () => addRow());
        add.type = 'button';
        node.append(list, add);
        for (const row of initialRows) {
            addRow(row);
        }
        return {
            node,
            addRow,
            setRows: (rows) => {
                entries.length = 0;
                list.replaceChildren();
                for (const row of rows) {
                    addRow(row);
                }
            },
            rows: () => entries.map((entry) => entry.controls),
        };
    }

    async function renderTaxReturn(ctx) {
        const period = (ctx.businessDate || '').slice(0, 7);
        const data = await api(ctx, withQuery('/tax/return', { period }));
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.subtitle ?? data.statusLine ?? 'Tax return · period · parts'));
        screen.append(toolbar(ctx));
        const feedback = feedbackBox();
        const actions = el('div', 'action-row');
        if (!data.filed) {
            const file = button('File return', 'btn btn-primary', () => {});
            file.addEventListener('click', actionRunner(file, feedback, async () => {
                await api(ctx, '/tax/return/file', {
                    method: 'POST',
                    body: { period: data.period ?? period },
                });
                ctx.refresh();
            }));
            actions.append(file);
        }
        actions.append(el('span', 'status-line-text', data.statusLine ?? data.statusLabel ?? ''));
        screen.append(actions);
        screen.append(feedback);

        screen.append(stats([
            { label: 'Supplies', value: money(data.valueMinor), note: `${data.lineCount ?? (data.lines ?? []).length} lines` },
            { label: 'Taxable base', value: money(data.taxableBaseMinor) },
            { label: 'Output tax', value: money(data.outputTaxMinor) },
            { label: 'Net payable', value: money(data.position?.netPayableMinor), note: data.position?.filedLabel ?? '' },
        ]));

        const linesPanel = panel('Return lines', { subtitle: `${data.periodLabel ?? ''} · ${data.basis ?? ''}` });
        linesPanel.append(table(
            [
                { label: 'Line', key: 'line' },
                { label: 'Designation', key: 'designation' },
                { label: 'Quantity', align: 'num', render: (row) => qty(row.quantity) },
                { label: 'Value', align: 'num', render: (row) => plainMoney(row.valueMinor) },
                { label: 'Taxable base', align: 'num', render: (row) => plainMoney(row.taxableBaseMinor) },
                { label: 'Tax', align: 'num', render: (row) => plainMoney(row.totalTaxMinor) },
            ],
            data.lines ?? [],
            { empty: 'No tax lines' },
        ));
        screen.append(linesPanel);

        const regime = data.regime ?? {};
        if ((regime.parts ?? []).length > 0) {
            const regimePanel = panel('Regime', { subtitle: `${regime.label ?? ''} · ${regime.sumLabel ?? ''}` });
            regimePanel.append(table(
                [
                    { label: 'Seq', align: 'num', key: 'seq' },
                    { label: 'Part', key: 'name' },
                    { label: 'Percent', align: 'num', render: (row) => row.percentLabel ?? `${row.percent}%` },
                    { label: 'Amount type', key: 'amountType' },
                    { label: 'Posting key', key: 'postingKey' },
                ],
                regime.parts,
            ));
            screen.append(regimePanel);
        }
        const input = data.input;
        if (input) {
            const inputPanel = panel('Input tax');
            inputPanel.append(kv([
                { label: 'Charged', value: plainMoney(input.chargedMinor) },
                { label: 'Claimable', value: plainMoney(input.claimableMinor) },
                { label: 'Not claimable', value: plainMoney(input.notClaimableMinor) },
                { label: 'Bills', value: qty(input.billCount) },
            ]));
            screen.append(inputPanel);
        }
        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    async function renderTaxRegister(ctx) {
        const period = (ctx.businessDate || '').slice(0, 7);
        const data = await api(ctx, withQuery('/tax/register', { period }));
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(`${data.periodLabel ?? ''} · ${data.statusLabel ?? 'Tax register'}`));
        screen.append(toolbar(ctx));
        screen.append(stats([
            { label: 'Documents', value: qty(data.documentCount), note: `${data.familyCount ?? (data.families ?? []).length} families` },
            { label: 'Bags', value: qty(data.bags) },
            { label: 'Value', value: money(data.valueMinor) },
            { label: 'Output tax', value: money(data.outputTaxMinor), note: data.tiesToReturn ? 'Ties to the return' : 'Open' },
        ]));
        const familyPanel = panel('Families', { subtitle: data.basis ?? '' });
        familyPanel.append(table(
            [
                { label: 'Family', key: 'family' },
                { label: 'Range', key: 'range' },
                { label: 'Designation', key: 'designation' },
                { label: 'Count', align: 'num', render: (row) => qty(row.count) },
                { label: 'Bags', align: 'num', render: (row) => qty(row.bags) },
                { label: 'Value', align: 'num', render: (row) => plainMoney(row.valueMinor) },
                { label: 'Taxable base', align: 'num', render: (row) => plainMoney(row.taxableBaseMinor) },
                { label: 'Tax', align: 'num', render: (row) => plainMoney(row.totalTaxMinor) },
            ],
            data.families ?? [],
            { empty: 'No tax register families' },
        ));
        screen.append(familyPanel);
        if ((data.partTotals ?? []).length > 0) {
            const partPanel = panel('Part totals');
            partPanel.append(table(
                [
                    { label: 'Part', key: 'name' },
                    { label: 'Base', align: 'num', render: (row) => plainMoney(row.baseMinor) },
                    { label: 'Tax', align: 'num', render: (row) => plainMoney(row.taxMinor) },
                ],
                data.partTotals,
            ));
            screen.append(partPanel);
        }
        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    async function renderProductLines(ctx) {
        const [lines, products] = await Promise.all([
            api(ctx, '/configuration/product-lines'),
            api(ctx, '/configuration/products'),
        ]);
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Product lines · atomic unit · pack · volume'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Product lines', value: qty(lines.total ?? (lines.items ?? []).length) },
            { label: 'In use', value: qty(lines.inUse) },
            { label: 'Products', value: qty((products.items ?? []).length) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const linesPanel = panel('Product lines');
        linesPanel.append(table(
            [
                { label: 'Code', key: 'code' },
                { label: 'Label', key: 'label' },
                { label: 'Atomic unit', key: 'atomicUnit' },
                { label: 'Units per sellable', align: 'num', render: (row) => qty(row.unitsPerSellable) },
                { label: 'Unit volume · mL', align: 'num', render: (row) => qty(row.unitVolumeMl) },
                { label: 'Sellable volume · mL', align: 'num', render: (row) => qty(row.sellableVolumeMl) },
                { label: 'Returnable', render: (row) => row.returnable ? 'Yes' : 'No' },
                { label: 'Tax rate', render: (row) => row.taxRateCode ?? '—' },
                { label: 'State', render: (row) => stateChip(row.state ?? '—') },
            ],
            lines.items ?? [],
            { empty: 'No product lines' },
        ));
        linesPanel.append(collapsibleForm(
            'New product line',
            [
                {
                    key: 'code',
                    label: 'Code',
                    type: 'select',
                    options: [['sachet', 'Sachet'], ['bottled', 'Bottled'], ['dispenser19l', '19 L dispenser']],
                    value: 'sachet',
                },
                { key: 'atomicUnit', label: 'Atomic unit', required: true, value: 'sachet' },
                { key: 'unitsPerSellable', label: 'Units per sellable', type: 'number', min: 1, value: '30', required: true },
                { key: 'unitVolumeMl', label: 'Unit volume · mL', type: 'number', min: 1, value: '500', required: true },
                { key: 'returnable', label: 'Returnable', type: 'checkbox' },
            ],
            'Create product line',
            async (controls) => {
                await api(ctx, '/configuration/product-lines', {
                    method: 'POST',
                    body: {
                        code: controls.code.value,
                        atomicUnit: controls.atomicUnit.value.trim(),
                        unitsPerSellable: Number(controls.unitsPerSellable.value),
                        unitVolumeMl: Number(controls.unitVolumeMl.value),
                        returnable: controls.returnable.checked,
                    },
                });
                ctx.refresh();
            },
            feedback,
        ));
        if (hasGrant(ctx, 'Configuration.ProductLines.Write') && (lines.items ?? []).length > 0) {
            const changeLine = detailsForm('Change a product line', 'Change the line', feedback, async (controls) => {
                await api(ctx, `/configuration/product-lines/${encodeURIComponent(controls.code.value)}`, {
                    method: 'PUT',
                    body: {
                        atomicUnit: controls.atomicUnit.value.trim(),
                        unitsPerSellable: Number(controls.unitsPerSellable.value),
                        unitVolumeMl: Number(controls.unitVolumeMl.value),
                        returnable: controls.returnable.checked,
                    },
                });
                ctx.refresh();
            });
            changeLine.field({
                key: 'code',
                label: 'Line',
                type: 'select',
                options: (lines.items ?? []).map((item) => [item.code, `${item.label ?? item.code} · ${item.code}`]),
            });
            changeLine.field({ key: 'atomicUnit', label: 'Atomic unit', required: true, placeholder: 'bag' });
            changeLine.field({ key: 'unitsPerSellable', label: 'Units per sellable', type: 'number', min: 1, required: true });
            changeLine.field({ key: 'unitVolumeMl', label: 'Unit volume · mL', type: 'number', min: 1, required: true });
            changeLine.field({ key: 'returnable', label: 'Returnable', type: 'checkbox' });
            linesPanel.append(changeLine.details);
        }
        screen.append(linesPanel);

        const productsPanel = panel('Products');
        productsPanel.append(table(
            [
                { label: 'SKU', key: 'sku' },
                { label: 'Product', key: 'name' },
                { label: 'Line', key: 'lineCode' },
                { label: 'Volume · mL', align: 'num', render: (row) => qty(row.volumeMl) },
                { label: 'Shelf life · days', align: 'num', render: (row) => qty(row.shelfLifeDays) },
                { label: 'Tax rate', render: (row) => row.taxRateCode ?? '—' },
            ],
            products.items ?? [],
            { empty: 'No products' },
        ));
        productsPanel.append(collapsibleForm(
            'New product',
            [
                {
                    key: 'lineCode',
                    label: 'Product line',
                    type: 'select',
                    options: [['sachet', 'Sachet'], ['bottled', 'Bottled'], ['dispenser19l', '19 L dispenser']],
                    value: 'sachet',
                },
                { key: 'sku', label: 'SKU', required: true, placeholder: 'SACHET-500-30' },
                { key: 'name', label: 'Name', required: true, placeholder: 'Sachet water 500 ml × 30' },
                { key: 'volumeMl', label: 'Volume · mL', type: 'number', min: 1, value: '15000', required: true },
                { key: 'shelfLifeDays', label: 'Shelf life · days', type: 'number', min: 1, value: '30', required: true },
                { key: 'taxRateCode', label: 'Tax rate code' },
            ],
            'Create product',
            async (controls) => {
                await api(ctx, '/configuration/products', {
                    method: 'POST',
                    body: {
                        lineCode: controls.lineCode.value,
                        sku: controls.sku.value.trim(),
                        name: controls.name.value.trim(),
                        volumeMl: Number(controls.volumeMl.value),
                        shelfLifeDays: Number(controls.shelfLifeDays.value),
                        taxRateCode: controls.taxRateCode.value.trim() || null,
                    },
                });
                ctx.refresh();
            },
            feedback,
        ));
        if (hasGrant(ctx, 'Configuration.Products.Write') && (products.items ?? []).length > 0) {
            const changeProduct = detailsForm('Change a product', 'Change the product', feedback, async (controls) => {
                await api(ctx, `/configuration/products/${encodeURIComponent(controls.sku.value)}`, {
                    method: 'PUT',
                    body: {
                        name: controls.name.value.trim(),
                        volumeMl: Number(controls.volumeMl.value),
                        shelfLifeDays: Number(controls.shelfLifeDays.value),
                        taxRateCode: controls.taxRateCode.value.trim() || null,
                    },
                });
                ctx.refresh();
            });
            changeProduct.field({
                key: 'sku',
                label: 'Product',
                type: 'select',
                options: (products.items ?? []).map((item) => [item.sku, `${item.sku} · ${item.name}`]),
            });
            changeProduct.field({ key: 'name', label: 'Name', required: true });
            changeProduct.field({ key: 'volumeMl', label: 'Volume · mL', type: 'number', min: 1, required: true });
            changeProduct.field({ key: 'shelfLifeDays', label: 'Shelf life · days', type: 'number', min: 1, required: true });
            changeProduct.field({ key: 'taxRateCode', label: 'Tax rate code' });
            productsPanel.append(changeProduct.details);
        }
        screen.append(productsPanel);
        return screen;
    }

    async function renderPriceList(ctx) {
        const data = await api(ctx, withQuery('/configuration/price-lists', { asOf: ctx.businessDate }));
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Price list · tier · effective date'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Items', value: qty(data.total ?? (data.items ?? []).length) },
            { label: 'Current', value: qty(data.current) },
            { label: 'Scheduled', value: qty(data.scheduled) },
            { label: 'Superseded', value: qty(data.superseded) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const pricePanel = panel('Price list');
        pricePanel.append(table(
            [
                { label: 'SKU', key: 'sku' },
                { label: 'Unit', key: 'unitLabel' },
                { label: 'Tier', key: 'customerTier' },
                { label: 'Scope', key: 'scope' },
                { label: 'Price', align: 'num', render: (row) => plainMoney(row.priceMinor) },
                { label: 'Effective from', render: (row) => dateLabel(row.effectiveFrom) },
                { label: 'Effective to', render: (row) => row.effectiveTo ? dateLabel(row.effectiveTo) : '—' },
                { label: 'Status', render: (row) => stateChip(row.status ?? '—') },
                { label: 'Used by', key: 'usedBy' },
            ],
            data.items ?? [],
            { empty: 'No price list items' },
        ));
        pricePanel.append(collapsibleForm(
            'New price',
            [
                { key: 'sku', label: 'SKU', required: true, placeholder: 'SACHET-500-30' },
                { key: 'customerTier', label: 'Tier', type: 'select', options: [['retail', 'Retail'], ['distributor', 'Distributor'], ['institution', 'Institution']] },
                { key: 'scope', label: 'Scope', required: true, value: 'standard' },
                { key: 'price', label: 'Price · GH¢', type: 'number', min: 0, step: '0.01', required: true },
                { key: 'effectiveFrom', label: 'Effective from', type: 'date', value: ctx.businessDate },
                { key: 'currency', label: 'Currency', value: 'GHS' },
            ],
            'Create price',
            async (controls) => {
                await api(ctx, '/configuration/price-lists', {
                    method: 'POST',
                    body: {
                        sku: controls.sku.value.trim(),
                        customerTier: controls.customerTier.value,
                        scope: controls.scope.value.trim(),
                        priceMinor: Math.round(Number(controls.price.value || 0) * 100),
                        currency: controls.currency.value.trim(),
                        effectiveFrom: controls.effectiveFrom.value,
                    },
                });
                ctx.refresh();
            },
            feedback,
        ));
        screen.append(pricePanel);
        return screen;
    }

    function taxRateStateLabel(state) {
        if (!state) {
            return '—';
        }
        return state === 'in force' ? 'In force' : String(state);
    }

    async function renderTaxRates(ctx) {
        const [data, linesData] = await Promise.all([
            api(ctx, '/configuration/tax-rates'),
            api(ctx, '/configuration/product-lines').catch(() => ({ items: [] })),
        ]);
        const rates = data.items ?? [];
        const lines = linesData.items ?? [];
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Tax rates · ordered parts · effective dating'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Tax rates', value: qty(data.total ?? rates.length) },
            { label: 'Parts', value: qty(data.parts) },
            { label: 'In force', value: qty(data.inForce) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const panelNode = panel('Tax rates');
        panelNode.append(table(
            [
                { label: 'Code', key: 'code' },
                { label: 'Name', key: 'name' },
                { label: 'Line', render: (row) => row.lineCode || '—' },
                { label: 'Base', key: 'base' },
                { label: 'Effective from', render: (row) => dateLabel(row.effectiveFrom) },
                { label: 'Effective to', render: (row) => row.effectiveTo ? dateLabel(row.effectiveTo) : '—' },
                { label: 'Total · %', align: 'num', render: (row) => `${num(row.totalPercent, 2)}%` },
                { label: 'Parts', align: 'num', render: (row) => qty((row.parts ?? []).length) },
                { label: 'State', render: (row) => stateChip(taxRateStateLabel(row.state), row.state === 'in force' ? 'neutral' : 'warning') },
            ],
            rates,
            { empty: 'No tax rates' },
        ));

        if (hasGrant(ctx, 'Configuration.TaxRates.Write')) {
            if (lines.length === 0) {
                panelNode.append(el('p', 'panel-note', 'Product line · none'));
            } else {
                const partColumns = [
                    { key: 'seq', label: 'Seq', type: 'number', min: 1, value: 1 },
                    { key: 'name', label: 'Part', required: true, placeholder: 'VAT' },
                    { key: 'percent', label: 'Percent', type: 'number', step: '0.01', value: 0 },
                    { key: 'amountType', label: 'Type', type: 'select', options: [['percent', 'percent'], ['fixed_per_unit', 'fixed']], value: 'percent' },
                    { key: 'direction', label: 'Direction', type: 'select', options: [['output', 'output'], ['input', 'input']], value: 'output' },
                    { key: 'inclusive', label: 'Inclusive', type: 'checkbox' },
                    { key: 'postingKey', label: 'Posting key', required: true, placeholder: '2200' },
                    { key: 'base', label: 'Base', type: 'select', options: [['line_net', 'line_net'], ['ex_factory', 'ex_factory']], value: 'line_net' },
                    { key: 'fixed', label: 'Fixed · GH¢', type: 'number', min: 0, step: '0.01' },
                ];
                const create = detailsForm('Record a tax rate', 'Record the rate', feedback, async (controls) => {
                    const parts = partsEditor.rows().map((row) => {
                        const amountType = row.amountType.value;
                        const part = {
                            seq: Number(row.seq.value || 0),
                            name: row.name.value.trim(),
                            percent: amountType === 'percent' ? Number(row.percent.value || 0) : 0,
                            amountType,
                            direction: row.direction.value,
                            inclusive: row.inclusive.checked,
                            postingKey: row.postingKey.value.trim(),
                            base: row.base.value,
                        };
                        if (amountType === 'fixed_per_unit') {
                            part.fixedAmountMinor = Math.round(Number(row.fixed.value || 0) * 100);
                            part.fixedAmountCurrency = 'GHS';
                        }
                        return part;
                    });
                    await api(ctx, '/configuration/tax-rates', {
                        method: 'POST',
                        body: {
                            code: controls.code.value.trim(),
                            name: controls.name.value.trim(),
                            lineCode: controls.lineCode.value,
                            base: controls.base.value,
                            effectiveFrom: controls.effectiveFrom.value,
                            effectiveTo: controls.effectiveTo.value || null,
                            parts,
                        },
                    });
                    ctx.refresh();
                });
                create.field({ key: 'code', label: 'Code', required: true, placeholder: 'VAT-STD' });
                create.field({ key: 'name', label: 'Name', required: true, placeholder: 'Standard rate' });
                create.field({
                    key: 'lineCode',
                    label: 'Product line',
                    type: 'select',
                    options: lines.map((line) => [line.code, line.label ?? line.code]),
                });
                create.field({
                    key: 'base',
                    label: 'Base',
                    type: 'select',
                    options: [['line_net', 'Line net'], ['ex_factory', 'Ex-factory']],
                });
                create.field({ key: 'effectiveFrom', label: 'Effective from', type: 'date', required: true, value: ctx.businessDate });
                create.field({ key: 'effectiveTo', label: 'Effective to', type: 'date' });
                const partsEditor = rowEditor(partColumns, 'Add part', [{ seq: 1, name: 'VAT', percent: 15, postingKey: '2200' }]);
                create.add(partsEditor.node);
                panelNode.append(create.details);
            }

            if (rates.length > 0) {
                const close = detailsForm('Close a tax rate', 'Close the rate', feedback, async (controls) => {
                    await api(ctx, `/configuration/tax-rates/${encodeURIComponent(controls.rate.value)}/close`, {
                        method: 'POST',
                        body: { effectiveTo: controls.effectiveTo.value },
                    });
                    ctx.refresh();
                });
                close.field({
                    key: 'rate',
                    label: 'Rate',
                    type: 'select',
                    options: rates.map((rate) => [rate.id, `${rate.code} · ${rate.name}`]),
                });
                close.field({ key: 'effectiveTo', label: 'Effective to', type: 'date', required: true, value: ctx.businessDate });
                panelNode.append(close.details);
            }
        }
        screen.append(panelNode);
        return screen;
    }

    async function renderCustomers(ctx) {
        const [data, termsData] = await Promise.all([
            api(ctx, '/dispatch/customers'),
            api(ctx, '/configuration/credit-terms').catch(() => ({ items: [] })),
        ]);
        const terms = termsData.items ?? [];
        const customers = data.items ?? [];
        const canWriteTerms = hasGrant(ctx, 'Configuration.CreditTerms.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Customers · tier · credit terms'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Customers', value: qty(data.total ?? (data.items ?? []).length) },
            { label: 'Credit limits', value: money(data.limitsMinor) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const customersPanel = panel('Customers');
        customersPanel.append(table(
            [
                { label: 'Code', key: 'code' },
                { label: 'Customer', key: 'name' },
                { label: 'Area', key: 'area' },
                { label: 'Phone', render: (row) => row.phone || '—' },
                { label: 'Type', key: 'type' },
                { label: 'Tier', key: 'tier' },
                { label: 'Credit limit', align: 'num', render: (row) => plainMoney(row.creditLimitMinor) },
                { label: 'Credit days', align: 'num', render: (row) => qty(row.creditDays) },
                { label: 'Active', render: (row) => stateChip(row.active ? 'Active' : 'Inactive') },
            ],
            data.items ?? [],
            { empty: 'No customers' },
        ));
        customersPanel.append(collapsibleForm(
            'New customer',
            [
                { key: 'code', label: 'Code', required: true, placeholder: 'C-010' },
                { key: 'name', label: 'Name', required: true },
                { key: 'area', label: 'Area', required: true },
                { key: 'phone', label: 'Phone' },
                { key: 'type', label: 'Type', type: 'select', options: ['Retailer', 'Distributor', 'Institution'] },
                { key: 'tier', label: 'Tier', type: 'select', options: ['Retail', 'Distributor', 'Institution'] },
                { key: 'limit', label: 'Credit limit · GH¢', type: 'number', min: 0, step: '0.01', value: '0' },
                { key: 'days', label: 'Credit days', type: 'number', min: 0, value: '0' },
            ],
            'Create customer',
            async (controls) => {
                await api(ctx, '/dispatch/customers', {
                    method: 'POST',
                    body: {
                        code: controls.code.value.trim(),
                        name: controls.name.value.trim(),
                        area: controls.area.value.trim(),
                        phone: controls.phone.value.trim() || null,
                        type: controls.type.value,
                        tier: controls.tier.value,
                        creditLimitMinor: Math.round(Number(controls.limit.value || 0) * 100),
                        creditDays: Number(controls.days.value || 0),
                    },
                });
                ctx.refresh();
            },
            feedback,
        ));
        screen.append(customersPanel);
        const termsPanel = panel('Credit terms', {
            subtitle: `${terms.length} ${terms.length === 1 ? 'record' : 'records'}`,
        });
        termsPanel.append(table(
            [
                { label: 'Customer', key: 'customer' },
                { label: 'Limit', align: 'num', render: (row) => plainMoney(row.limitMinor) },
                { label: 'Terms · days', align: 'num', render: (row) => qty(row.days) },
                { label: 'Effective from', render: (row) => row.effectiveFrom ? dateLabel(row.effectiveFrom) : '—' },
                { label: 'Approved by', key: 'approvedBy' },
                { label: 'Note', render: (row) => row.note || '—' },
            ],
            terms,
            { empty: 'No credit terms' },
        ));
        if (canWriteTerms) {
            const limitForm = detailsForm('Set a credit limit', 'Set the limit', feedback, async (controls) => {
                await api(ctx, '/configuration/credit-terms', {
                    method: 'POST',
                    body: {
                        customer: controls.customer.value,
                        limitMinor: moneyInput(controls, 'limit'),
                        currency: 'GHS',
                        days: Number(controls.days.value || 0),
                        effectiveFrom: controls.effectiveFrom.value,
                        note: controls.note.value.trim() || null,
                    },
                });
                ctx.refresh();
            });
            limitForm.field({
                key: 'customer',
                label: 'Customer',
                type: 'select',
                options: customers.length > 0
                    ? customers.map((item) => [item.name, `${item.name} · ${item.code}`])
                    : [['', '—']],
            });
            limitForm.field({ key: 'limit', label: 'New limit · GH¢', type: 'number', min: 0, step: '0.01', required: true });
            limitForm.field({ key: 'days', label: 'Terms · days', type: 'number', min: 0, required: true, value: '7' });
            limitForm.field({ key: 'effectiveFrom', label: 'Effective from', type: 'date', required: true, value: ctx.businessDate });
            limitForm.field({ key: 'note', label: 'Note', placeholder: 'limit review' });
            termsPanel.append(limitForm.details);
        }
        screen.append(termsPanel);
        return screen;
    }

    async function renderRoutes(ctx) {
        const [data, vehiclesData, ridersData, customersData] = await Promise.all([
            api(ctx, '/dispatch/routes'),
            api(ctx, '/dispatch/vehicles').catch(() => ({ items: [] })),
            api(ctx, '/dispatch/riders').catch(() => ({ items: [] })),
            api(ctx, '/dispatch/customers').catch(() => ({ items: [] })),
        ]);
        const routes = data.items ?? [];
        const vehicles = vehiclesData.items ?? [];
        const riders = ridersData.items ?? [];
        const customers = customersData.items ?? [];
        const canWrite = hasGrant(ctx, 'Dispatch.Routes.Write') || hasGrant(ctx, 'Dispatch.Vehicles.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Routes · rider · vehicle · ordered stops'));
        screen.append(toolbar(ctx, { date: false }));
        const feedback = feedbackBox();
        screen.append(feedback);
        screen.append(stats([
            { label: 'Routes', value: qty(data.total ?? routes.length) },
            { label: 'Stops', value: qty(data.stops) },
            { label: 'Vehicles', value: qty(data.vehicles ?? vehicles.length) },
            { label: 'Planned bags', value: qty(data.plannedBags) },
        ]));
        const routePanel = panel('Routes');
        const stopsPanels = [];
        routePanel.append(table(
            [
                { label: 'Route', key: 'name' },
                { label: 'Rider', render: (row) => row.versions?.[0]?.riderName ?? row.versions?.[0]?.riderCode ?? '—' },
                { label: 'Vehicle', render: (row) => row.versions?.[0]?.vehiclePlate ?? '—' },
                {
                    label: 'Weekday',
                    render: (row) => row.weekday
                        ? row.weekday.charAt(0).toUpperCase() + row.weekday.slice(1)
                        : '—',
                },
                { label: 'Stops', align: 'num', render: (row) => qty((row.versions?.[0]?.stops ?? []).length) },
                { label: 'First stop', render: (row) => row.versions?.[0]?.stops?.[0]?.customerName ?? '—' },
                {
                    label: 'Last stop',
                    render: (row) => {
                        const stops = row.versions?.[0]?.stops ?? [];
                        return stops.length > 0 ? stops[stops.length - 1].customerName : '—';
                    },
                },
                {
                    label: 'Version',
                    render: (row) => row.versions?.[0]
                        ? `v${row.versions[0].version} · ${dateLabel(row.versions[0].effectiveFrom)}`
                        : '—',
                },
            ],
            routes,
            { empty: 'No routes' },
        ));
        for (const route of routes) {
            const stops = route.versions?.[0]?.stops ?? [];
            if (stops.length === 0) {
                continue;
            }
            const stopsPanel = panel(`${route.name} · ordered stops`, {
                subtitle: `${stops.length} ${stops.length === 1 ? 'stop' : 'stops'}`,
            });
            stopsPanel.append(table(
                [
                    { label: 'Seq', align: 'num', render: (row) => qty(row.sequence) },
                    { label: 'Customer', key: 'customerName' },
                    { label: 'Planned', align: 'num', render: (row) => qty(row.defaultBags) },
                ],
                stops,
                {
                    footer: {
                        Seq: `${stops.length} ordered list`,
                        Planned: qty(stops.reduce((total, stop) => total + Number(stop.defaultBags ?? 0), 0)),
                    },
                },
            ));
            stopsPanels.push(stopsPanel);
        }

        const customerOptions = customers.length > 0
            ? customers.map((item) => [item.code, `${item.code} · ${item.name}`])
            : [['', '—']];
        const riderOptions = riders.length > 0
            ? riders.map((item) => [item.code, `${item.name} · ${item.code}`])
            : [['', '—']];
        const vehicleOptions = vehicles.length > 0
            ? vehicles.map((item) => [item.plate, `${item.plate} · ${item.type}`])
            : [['', '—']];
        const weekdays = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']
            .map((day) => [day, day]);

        if (canWrite) {
            if (hasGrant(ctx, 'Dispatch.Vehicles.Write')) {
                const vehicleForm = detailsForm('Record a vehicle', 'Record the vehicle', feedback, async (controls) => {
                    await api(ctx, '/dispatch/vehicles', {
                        method: 'POST',
                        body: {
                            plate: controls.plate.value.trim(),
                            type: controls.type.value.trim(),
                            capacityBags: Number(controls.capacityBags.value || 0),
                        },
                    });
                    ctx.refresh();
                });
                vehicleForm.field({ key: 'plate', label: 'Plate', required: true, placeholder: 'GT-4521-24' });
                vehicleForm.field({ key: 'type', label: 'Type', required: true, placeholder: 'Tricycle' });
                vehicleForm.field({ key: 'capacityBags', label: 'Capacity bags', type: 'number', min: 1, required: true });
                routePanel.append(vehicleForm.details);
            }
            if (hasGrant(ctx, 'Dispatch.Routes.Write')) {
                const routeForm = detailsForm('Record a route', 'Record the route', feedback, async (controls) => {
                    const stops = routeStops.rows().map((row) => ({
                        customerCode: row.customerCode.value,
                        defaultBags: Number(row.defaultBags.value || 0),
                    }));
                    await api(ctx, '/dispatch/routes', {
                        method: 'POST',
                        body: {
                            name: controls.name.value.trim(),
                            weekday: controls.weekday.value,
                            riderCode: controls.riderCode.value,
                            vehiclePlate: controls.vehiclePlate.value,
                            effectiveFrom: controls.effectiveFrom.value,
                            stops,
                        },
                    });
                    ctx.refresh();
                });
                routeForm.field({ key: 'name', label: 'Name', required: true, placeholder: 'ASH-01' });
                routeForm.field({ key: 'weekday', label: 'Weekday', type: 'select', options: weekdays });
                routeForm.field({ key: 'riderCode', label: 'Rider', type: 'select', options: riderOptions });
                routeForm.field({ key: 'vehiclePlate', label: 'Vehicle', type: 'select', options: vehicleOptions });
                routeForm.field({ key: 'effectiveFrom', label: 'Effective from', type: 'date', required: true, value: ctx.businessDate });
                const routeStops = rowEditor(
                    [
                        { key: 'customerCode', label: 'Customer', type: 'select', options: customerOptions, required: true },
                        { key: 'defaultBags', label: 'Default bags', type: 'number', min: 0, required: true },
                    ],
                    'Add stop',
                    [{ defaultBags: 0 }],
                );
                routeForm.add(routeStops.node);
                routePanel.append(routeForm.details);

                if (routes.length > 0) {
                    const versionForm = detailsForm('Record a route version', 'Record the version', feedback, async (controls) => {
                        const stops = versionStops.rows().map((row) => ({
                            customerCode: row.customerCode.value,
                            defaultBags: Number(row.defaultBags.value || 0),
                        }));
                        await api(ctx, `/dispatch/routes/${encodeURIComponent(controls.routeName.value)}/versions`, {
                            method: 'POST',
                            body: {
                                riderCode: controls.riderCode.value,
                                vehiclePlate: controls.vehiclePlate.value,
                                effectiveFrom: controls.effectiveFrom.value,
                                effectiveTo: controls.effectiveTo.value || null,
                                stops,
                            },
                        });
                        ctx.refresh();
                    });
                    versionForm.field({
                        key: 'routeName',
                        label: 'Route',
                        type: 'select',
                        options: routes.map((item) => [item.name, item.name]),
                    });
                    versionForm.field({ key: 'riderCode', label: 'Rider', type: 'select', options: riderOptions });
                    versionForm.field({ key: 'vehiclePlate', label: 'Vehicle', type: 'select', options: vehicleOptions });
                    versionForm.field({ key: 'effectiveFrom', label: 'Effective from', type: 'date', required: true, value: ctx.businessDate });
                    versionForm.field({ key: 'effectiveTo', label: 'Effective to', type: 'date' });
                    const versionStops = rowEditor(
                        [
                            { key: 'customerCode', label: 'Customer', type: 'select', options: customerOptions, required: true },
                            { key: 'defaultBags', label: 'Default bags', type: 'number', min: 0, required: true },
                        ],
                        'Add stop',
                        [{ defaultBags: 0 }],
                    );
                    versionForm.add(versionStops.node);
                    routePanel.append(versionForm.details);
                }
            }
        }
        screen.append(routePanel);
        for (const stopsPanel of stopsPanels) {
            screen.append(stopsPanel);
        }
        return screen;
    }

    async function renderRiders(ctx) {
        const data = await api(ctx, '/dispatch/riders');
        const riders = data.items ?? [];
        const canWrite = hasGrant(ctx, 'Dispatch.Riders.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Riders · trips · open variance'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Riders', value: qty(data.total ?? riders.length) },
            { label: 'Active', value: qty(data.active) },
            { label: 'Trips', value: qty(data.trips) },
            { label: 'Open variance', value: money(data.openVarianceMinor) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const ridersPanel = panel('Riders');
        ridersPanel.append(table(
            [
                { label: 'Code', key: 'code' },
                { label: 'Rider', key: 'name' },
                { label: 'Phone', render: (row) => row.phone || '—' },
                { label: 'Login', render: (row) => row.accountLogin || '—' },
                { label: 'Trips', align: 'num', render: (row) => qty(row.trips) },
                { label: 'Open variance', align: 'num', render: (row) => plainMoney(row.openVarianceMinor) },
                {
                    label: 'State',
                    render: (row) => stateChip(row.active ? 'Active' : 'Inactive', row.active ? 'neutral' : 'warning'),
                },
            ],
            riders,
            { empty: 'No riders' },
        ));
        const riderOptions = riders.length > 0
            ? riders.map((item) => [item.code, `${item.code} · ${item.name}`])
            : [['', '—']];
        if (canWrite) {
            const hire = detailsForm('Hire a rider', 'Hire the rider', feedback, async (controls) => {
                await api(ctx, '/dispatch/riders', {
                    method: 'POST',
                    body: {
                        code: controls.code.value.trim(),
                        name: controls.name.value.trim(),
                        phone: controls.phone.value.trim(),
                        accountLogin: controls.accountLogin.value.trim() || null,
                    },
                });
                ctx.refresh();
            });
            hire.field({ key: 'code', label: 'Code', required: true, placeholder: 'R-01' });
            hire.field({ key: 'name', label: 'Name', required: true });
            hire.field({ key: 'phone', label: 'Phone', required: true });
            hire.field({ key: 'accountLogin', label: 'Login' });
            ridersPanel.append(hire.details);

            if (riders.length > 0) {
                const correct = detailsForm('Correct a rider', 'Correct the rider', feedback, async (controls) => {
                    await api(ctx, `/dispatch/riders/${encodeURIComponent(controls.riderCode.value)}`, {
                        method: 'PUT',
                        body: {
                            name: controls.name.value.trim(),
                            phone: controls.phone.value.trim(),
                        },
                    });
                    ctx.refresh();
                });
                correct.field({ key: 'riderCode', label: 'Rider', type: 'select', options: riderOptions });
                correct.field({ key: 'name', label: 'Name', required: true });
                correct.field({ key: 'phone', label: 'Phone', required: true });
                ridersPanel.append(correct.details);

                const link = detailsForm('Link a rider account', 'Link the account', feedback, async (controls) => {
                    await api(ctx, `/dispatch/riders/${encodeURIComponent(controls.riderCode.value)}/account`, {
                        method: 'PUT',
                        body: { accountLogin: controls.accountLogin.value.trim() || null },
                    });
                    ctx.refresh();
                });
                link.field({ key: 'riderCode', label: 'Rider', type: 'select', options: riderOptions });
                link.field({ key: 'accountLogin', label: 'Login', placeholder: 'rider@shop.local' });
                ridersPanel.append(link.details);

                const activeRiders = riders.filter((item) => item.active);
                if (activeRiders.length > 0) {
                    const retire = detailsForm('Retire a rider', 'Retire the rider', feedback, async (controls) => {
                        await api(ctx, `/dispatch/riders/${encodeURIComponent(controls.riderCode.value)}/active`, {
                            method: 'POST',
                            body: { active: false, reason: controls.reason.value.trim() },
                        });
                        ctx.refresh();
                    });
                    retire.field({
                        key: 'riderCode',
                        label: 'Rider',
                        type: 'select',
                        options: activeRiders.map((item) => [item.code, `${item.code} · ${item.name}`]),
                    });
                    retire.field({ key: 'reason', label: 'Reason', required: true, placeholder: 'Left the route' });
                    ridersPanel.append(retire.details);
                }
                const inactiveRiders = riders.filter((item) => !item.active);
                if (inactiveRiders.length > 0) {
                    const reinstate = detailsForm('Reinstate a rider', 'Reinstate the rider', feedback, async (controls) => {
                        await api(ctx, `/dispatch/riders/${encodeURIComponent(controls.riderCode.value)}/active`, {
                            method: 'POST',
                            body: { active: true },
                        });
                        ctx.refresh();
                    });
                    reinstate.field({
                        key: 'riderCode',
                        label: 'Rider',
                        type: 'select',
                        options: inactiveRiders.map((item) => [item.code, `${item.code} · ${item.name}`]),
                    });
                    ridersPanel.append(reinstate.details);
                }
            }
        }
        screen.append(ridersPanel);
        return screen;
    }

    async function renderRetention(ctx) {
        const data = await api(ctx, '/configuration/retention');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Retention · record class · period'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Unconfigured classes', value: qty(data.classesUnconfigured), note: data.importBlocked ? `Import blocked · ${data.blockCode ?? ''}` : 'Import open' },
            { label: 'Classes', value: qty((data.classes ?? []).length) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const retentionPanel = panel('Retention register');
        retentionPanel.append(table(
            [
                { label: 'Record class', key: 'recordClassLabel' },
                { label: 'Period · months', align: 'num', render: (row) => row.periodMonths === null || row.periodMonths === undefined ? '—' : qty(row.periodMonths) },
                { label: 'Effective from', render: (row) => row.effectiveFrom ? dateLabel(row.effectiveFrom) : '—' },
                { label: 'Authority', render: (row) => row.authority || '—' },
                { label: 'Note', render: (row) => row.note || '—' },
                { label: 'State', render: (row) => stateChip(row.state ?? '—', row.state === 'configured' ? 'neutral' : 'warning') },
            ],
            data.classes ?? [],
            { empty: 'No retention classes' },
        ));
        retentionPanel.append(collapsibleForm(
            'Set retention class',
            [
                {
                    key: 'recordClass',
                    label: 'Record class',
                    type: 'select',
                    options: (data.classes ?? []).map((row) => [row.recordClass, row.recordClassLabel]),
                },
                { key: 'periodMonths', label: 'Period · months', type: 'number', min: 1, required: true },
                { key: 'effectiveFrom', label: 'Effective from', type: 'date', value: ctx.businessDate },
                { key: 'authority', label: 'Authority', placeholder: 'Ghana FDA' },
                { key: 'note', label: 'Note' },
            ],
            'Save retention',
            async (controls) => {
                await api(ctx, '/configuration/retention', {
                    method: 'POST',
                    body: {
                        recordClass: controls.recordClass.value,
                        periodMonths: Number(controls.periodMonths.value),
                        effectiveFrom: controls.effectiveFrom.value,
                        authority: controls.authority.value.trim() || null,
                        note: controls.note.value.trim() || null,
                    },
                });
                ctx.refresh();
            },
            feedback,
        ));
        const purgeHost = el('div', 'statement-host');
        if (hasGrant(ctx, 'Configuration.Retention.Write')) {
            const actions = el('div', 'action-row');
            const checkPurge = button('Check purge', 'btn', () => {});
            checkPurge.addEventListener('click', actionRunner(checkPurge, feedback, async () => {
                const result = await api(ctx, '/retention/purge', { method: 'POST' });
                const purgePanel = panel('Purge gate', { subtitle: result.stateLabel ?? result.state ?? '' });
                purgePanel.append(kv([
                    { label: 'State', value: result.stateLabel ?? result.state ?? '—' },
                    { label: 'Block code', value: result.blockCode ?? '—' },
                    { label: 'Note', value: result.note ?? '—' },
                ]));
                purgePanel.append(table(
                    [
                        { label: 'Record class', key: 'recordClassLabel' },
                        {
                            label: 'Period · months',
                            align: 'num',
                            render: (row) => row.periodMonths === null || row.periodMonths === undefined ? '—' : qty(row.periodMonths),
                        },
                        { label: 'Effective from', render: (row) => row.effectiveFrom ? dateLabel(row.effectiveFrom) : '—' },
                        { label: 'Cutoff', render: (row) => row.cutoffDate ? dateLabel(row.cutoffDate) : '—' },
                        { label: 'State', render: (row) => stateChip(row.stateLabel ?? row.state ?? '—', row.state === 'set' ? 'neutral' : 'warning') },
                    ],
                    result.classes ?? [],
                    { empty: 'No retention classes' },
                ));
                purgeHost.replaceChildren(purgePanel);
            }));
            actions.append(checkPurge);
            retentionPanel.append(actions);
        }
        screen.append(retentionPanel);
        screen.append(purgeHost);
        return screen;
    }

    async function renderSettings(ctx) {
        const data = await api(ctx, '/configuration/settings');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Shop settings · effective dating · authority'));
        screen.append(toolbar(ctx, { date: false }));
        const feedback = feedbackBox();
        screen.append(feedback);
        const actions = el('div', 'action-row');
        actions.append(linkButton(
            'Export backup',
            `/api/v1/tenants/${encodeURIComponent(ctx.tenant)}/backup/export`,
            'btn',
            true,
        ));
        screen.append(actions);
        const settingsPanel = panel('Shop settings', { subtitle: `${(data.items ?? []).length} settings` });
        settingsPanel.append(table(
            [
                { label: 'Key', key: 'key' },
                { label: 'Value', key: 'value' },
                { label: 'Effective from', render: (row) => dateLabel(row.effectiveFrom) },
                { label: 'Authority', key: 'authority' },
            ],
            data.items ?? [],
            { empty: 'No settings' },
        ));
        settingsPanel.append(collapsibleForm(
            'Update setting',
            [
                { key: 'key', label: 'Key', required: true, placeholder: 'shop.timezone' },
                { key: 'value', label: 'Value', required: true },
                { key: 'effectiveFrom', label: 'Effective from', type: 'date', value: ctx.businessDate },
            ],
            'Save setting',
            async (controls) => {
                const key = controls.key.value.trim();
                await api(ctx, `/configuration/settings/${encodeURIComponent(key)}`, {
                    method: 'PUT',
                    body: { value: controls.value.value.trim(), effectiveFrom: controls.effectiveFrom.value },
                });
                ctx.refresh();
            },
            feedback,
        ));
        screen.append(settingsPanel);
        return screen;
    }

    // The signed-in user's own email (CHIGA-D-132): the recovery channel for
    // the forgot-password flow. Setting an address sends a code; the code
    // verifies it. Any role manages its own address.
    function emailPanel(ctx, state, feedback) {
        const verified = state.verified === true;
        const address = state.email ?? '';
        const pending = state.notice === 'Code sent';
        const canMail = state.mailReady === true;
        const node = panel('Email', {
            subtitle: verified ? 'Verified' : address ? 'Not verified' : 'No email on file',
        });
        if (address) {
            node.append(el('div', 'email-line', `${state.masked ?? address} · ${verified ? 'Verified' : 'Not verified'}`));
        }
        if (!canMail) {
            node.append(el('p', 'access-note', 'Email sending is not set up for this shop yet'));
        }
        if (pending) {
            node.append(el('p', 'access-note', 'Code sent · check the inbox'));
        }
        if (canMail) {
            node.append(collapsibleForm(
                'Email address',
                [{ key: 'email', label: 'Email address', type: 'email', required: true, value: address }],
                'Send code',
                async (controls) => {
                    await api(ctx, '/access/email', {
                        method: 'POST',
                        body: { email: controls.email.value.trim() },
                    });
                    ctx.refresh();
                },
                feedback,
            ));
        }
        if (pending) {
            node.append(collapsibleForm(
                'Verify code',
                [{ key: 'code', label: 'Code', required: true }],
                'Verify',
                async (controls) => {
                    await api(ctx, '/access/email/verify', {
                        method: 'POST',
                        body: { code: controls.code.value.trim() },
                    });
                    ctx.refresh();
                },
                feedback,
            ));
        }
        return node;
    }

    async function renderRoles(ctx) {
        const [data, users, email] = await Promise.all([
            api(ctx, '/access/roles'),
            api(ctx, '/access/users'),
            api(ctx, '/access/email'),
        ]);
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Roles · users · grants'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Default roles', value: qty(data.defaultCount) },
            { label: 'Custom roles', value: qty(data.customCount) },
            { label: 'Users', value: qty((users.users ?? []).length) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        screen.append(emailPanel(ctx, email, feedback));

        const detailHost = el('div', 'statement-host');
        const rolesPanel = panel('Roles');
        rolesPanel.append(table(
            [
                { label: 'Role', key: 'name' },
                { label: 'Description', key: 'description' },
                { label: 'Members', align: 'num', render: (row) => qty(row.memberCount) },
                { label: 'Grants', align: 'num', render: (row) => qty(row.grantCount) },
                {
                    label: 'People',
                    render: (row) => (row.members ?? []).map((member) => member.name).join(', ') || '—',
                },
                {
                    label: 'Detail',
                    render: (row) => button('Open', 'btn', () => {
                        void openRoleDetail(ctx, row.name, detailHost, feedback);
                    }),
                },
            ],
            data.roles ?? [],
            { empty: 'No roles' },
        ));
        if (hasGrant(ctx, 'IdentityLocal.Roles.Manage')) {
            const roleForm = detailsForm('Create a custom role', 'Create the role', feedback, async (controls) => {
                await api(ctx, '/access/roles', {
                    method: 'POST',
                    body: {
                        name: controls.name.value.trim(),
                        description: controls.description.value.trim(),
                    },
                });
                ctx.refresh();
            });
            roleForm.field({ key: 'name', label: 'Name', required: true, placeholder: 'batch-reader' });
            roleForm.field({ key: 'description', label: 'Description', required: true, placeholder: 'Reads batch lineage' });
            rolesPanel.append(roleForm.details);
        }
        screen.append(rolesPanel);
        screen.append(detailHost);

        const usersPanel = panel('Users');
        usersPanel.append(table(
            [
                { label: 'Name', key: 'name' },
                { label: 'Login', key: 'login' },
                { label: 'Roles', render: (row) => (row.roles ?? []).join(', ') || '—' },
                { label: 'Active', render: (row) => stateChip(row.active ? 'Active' : 'Inactive', row.active ? 'neutral' : 'warning') },
                { label: 'Created', render: (row) => row.createdAt ? String(row.createdAt).slice(0, 10) : '—' },
            ],
            users.users ?? [],
            { empty: 'No users' },
        ));
        usersPanel.append(collapsibleForm(
            'New user',
            [
                { key: 'name', label: 'Name', required: true },
                { key: 'login', label: 'Phone or email', required: true },
                { key: 'password', label: 'Password', type: 'password', required: true },
                {
                    key: 'role',
                    label: 'Role',
                    type: 'select',
                    options: (data.roles ?? []).map((role) => [role.name, role.name]),
                },
            ],
            'Create user',
            async (controls) => {
                const login = controls.login.value.trim();
                const password = controls.password.value;
                const prehash = await passwordPrehash(login, password);
                const created = await api(ctx, '/access/users', {
                    method: 'POST',
                    body: {
                        name: controls.name.value.trim(),
                        login,
                        ...(prehash ? { prehash } : { password }),
                    },
                });
                await api(ctx, `/access/roles/${encodeURIComponent(controls.role.value)}/members/${created.id}`, {
                    method: 'PUT',
                });
                ctx.refresh();
            },
            feedback,
        ));
        screen.append(usersPanel);
        return screen;
    }

    async function openRoleDetail(ctx, roleName, host, feedback) {
        host.replaceChildren(loadingNote());
        try {
            const data = await api(ctx, '/access/roles');
            const role = (data.roles ?? []).find((item) => item.name === roleName);
            if (!role) {
                host.replaceChildren(el('p', 'empty-state', 'Role · not found'));
                return;
            }
            const node = panel(role.name, {
                subtitle: `${role.system ? 'System' : 'Custom'} · ${role.grantCount} ${role.grantCount === 1 ? 'grant' : 'grants'}`,
                actions: button('Close', 'btn', () => host.replaceChildren()),
            });
            const canGrant = hasGrant(ctx, 'Authorization.Grants.Manage');
            const permissionsPanel = panel('Permissions');
            const checksBox = el('div', 'checks');
            for (const permission of data.catalog ?? []) {
                const row = el('label', 'check-row');
                const box = el('input');
                box.type = 'checkbox';
                box.checked = (role.grants ?? []).includes(permission.name);
                box.disabled = !canGrant;
                const label = el('span', 'check-label', permission.label ?? permission.name);
                row.append(box, label);
                if (canGrant) {
                    box.addEventListener('change', async () => {
                        box.disabled = true;
                        try {
                            await api(
                                ctx,
                                `/access/roles/${encodeURIComponent(role.name)}/grants/${encodeURIComponent(permission.name)}`,
                                { method: box.checked ? 'PUT' : 'DELETE' },
                            );
                            await openRoleDetail(ctx, role.name, host, feedback);
                        } catch (error) {
                            box.checked = !box.checked;
                            box.disabled = false;
                            feedback.textContent = errorMessage(error);
                        }
                    });
                }
                checksBox.append(row);
            }
            permissionsPanel.append(checksBox);
            node.append(permissionsPanel);

            const canMembers = hasGrant(ctx, 'Identity.Roles.Manage');
            const membersPanel = panel('Members', {
                subtitle: (role.members ?? []).length > 0
                    ? `${role.members.length} ${role.members.length === 1 ? 'member' : 'members'}`
                    : 'No member assigned',
            });
            if ((role.members ?? []).length > 0) {
                membersPanel.append(table(
                    [
                        { label: 'Member', key: 'name' },
                        { label: 'Login', key: 'login' },
                        {
                            label: 'Action',
                            render: (member) => {
                                if (!canMembers) {
                                    return el('span', 'muted-text', '—');
                                }
                                const remove = button('Remove', 'btn', () => {});
                                remove.addEventListener('click', actionRunner(remove, feedback, async () => {
                                    await api(
                                        ctx,
                                        `/access/roles/${encodeURIComponent(role.name)}/members/${member.id}`,
                                        { method: 'DELETE' },
                                    );
                                    await openRoleDetail(ctx, role.name, host, feedback);
                                }));
                                return remove;
                            },
                        },
                    ],
                    role.members,
                ));
            }
            if (canMembers) {
                const usersData = await api(ctx, '/access/users');
                const available = (usersData.users ?? []).filter((user) => !(role.members ?? [])
                    .some((member) => member.id === user.id));
                const select = el('select', 'inline-select');
                select.id = 'role-member-select';
                const placeholder = el('option', '', 'Select');
                placeholder.value = '';
                select.append(placeholder);
                for (const user of available) {
                    const option = el('option', '', `${user.name} · ${user.login}`);
                    option.value = String(user.id);
                    select.append(option);
                }
                const label = el('label', 'inline-label', 'User');
                label.htmlFor = select.id;
                const assign = button('Assign', 'btn', () => {});
                assign.addEventListener('click', actionRunner(assign, feedback, async () => {
                    if (!select.value) {
                        throw new Error('Role · user required');
                    }
                    await api(
                        ctx,
                        `/access/roles/${encodeURIComponent(role.name)}/members/${encodeURIComponent(select.value)}`,
                        { method: 'PUT' },
                    );
                    await openRoleDetail(ctx, role.name, host, feedback);
                }));
                const assignRow = el('div', 'action-row');
                assignRow.append(label, select, assign);
                membersPanel.append(assignRow);
            }
            node.append(membersPanel);
            host.replaceChildren(node);
        } catch (error) {
            host.replaceChildren(el('p', 'empty-state', errorMessage(error)));
        }
    }

    const OPENING_KIND_LABELS = {
        customer_debt: 'Customer debt',
        supplier_balance: 'Supplier balance',
        cash: 'Cash',
        finished_goods: 'Finished goods',
    };

    async function renderOpeningBalances(ctx) {
        const data = await api(ctx, '/opening');
        const documents = data.documents ?? [];
        const count = data.count ?? documents.length;
        const currency = documents[0]?.currency ?? 'GHS';
        const locked = data.locked === true;
        const canWrite = hasGrant(ctx, 'Configuration.Settings.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Opening balances · go-live migration · go-live lock'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            {
                label: 'Opening documents',
                value: qty(count),
                note: 'customer debt · supplier balance · cash · finished goods',
            },
            {
                label: 'Go-live date',
                value: dateLabel(data.goLiveDate),
                note: 'No posting on or before it once locked',
            },
            {
                label: 'Opening value',
                value: plainMoney(data.amountMinor),
                note: `${qty(count)} documents · ${currency}`,
            },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);

        const documentsPanel = panel('Opening documents', {
            chip: stateChip(
                locked ? 'Go-live · locked' : 'Go-live · open',
                locked ? 'warning' : 'neutral',
            ),
        });
        documentsPanel.append(table(
            [
                { label: 'Opening no', key: 'openingNo' },
                {
                    label: 'Kind',
                    render: (row) => OPENING_KIND_LABELS[row.kind] ?? row.kind ?? '—',
                },
                { label: 'Date', render: (row) => dateLabel(row.businessDate) },
                { label: 'Subject', key: 'subject' },
                { label: 'Reference', key: 'referenceNo' },
                {
                    label: 'Qty',
                    align: 'num',
                    render: (row) => (row.quantity ? qty(row.quantity) : '—'),
                },
                {
                    label: 'Amount',
                    align: 'num',
                    render: (row) => plainMoney(row.amountMinor),
                },
                { label: 'Evidence', key: 'evidence' },
            ],
            documents,
            {
                empty: 'No opening documents',
                footer: {
                    openingNo: `${qty(count)} documents`,
                    Amount: plainMoney(data.amountMinor),
                    evidence: currency,
                },
            },
        ));
        screen.append(documentsPanel);

        if (locked) {
            screen.append(panel('Go-live lock', {
                note: `Locked ${dateLabel(data.lockedAt)} · ${data.lockedBy ?? '—'}`,
            }));
            return screen;
        }
        if (!canWrite) {
            return screen;
        }

        const businessDate = data.goLiveDate || ctx.businessDate || '';
        const post = async (path, body) => {
            await api(ctx, `/opening/${path}`, { method: 'POST', body });
            ctx.refresh();
        };
        const opening = (title, summary, fields, submitLabel, path, build) => {
            const node = panel(title);
            node.append(collapsibleForm(
                summary,
                fields,
                submitLabel,
                (controls) => post(path, build(controls)),
                feedback,
            ));
            return node;
        };
        const businessDateField = {
            key: 'businessDate',
            label: 'Business date',
            type: 'date',
            required: true,
            value: businessDate,
        };
        const amountField = {
            key: 'amount',
            label: 'Amount · GH¢',
            type: 'number',
            min: 0.01,
            step: '0.01',
            required: true,
        };
        const currencyField = {
            key: 'currency',
            label: 'Currency',
            value: currency,
            required: true,
        };
        const evidenceField = { key: 'evidence', label: 'Evidence', required: true };

        screen.append(opening(
            'Opening customer debt',
            'Record opening customer debt',
            [
                businessDateField,
                { key: 'customerCode', label: 'Customer code', required: true, placeholder: 'C-001' },
                {
                    key: 'customerName',
                    label: 'Customer name',
                    required: true,
                    placeholder: 'Maame Serwaa Provisions',
                },
                amountField,
                currencyField,
                { key: 'dueDate', label: 'Due date', type: 'date' },
                { ...evidenceField, placeholder: 'Notebook page 4' },
            ],
            'Post customer debt',
            'customer-debt',
            (controls) => ({
                businessDate: controls.businessDate.value,
                customerCode: controls.customerCode.value.trim(),
                customerName: controls.customerName.value.trim(),
                amountMinor: moneyInput(controls, 'amount'),
                currency: controls.currency.value.trim(),
                dueDate: controls.dueDate.value,
                evidence: controls.evidence.value.trim(),
            }),
        ));

        screen.append(opening(
            'Opening supplier balance',
            'Record an opening supplier balance',
            [
                businessDateField,
                { key: 'supplierCode', label: 'Supplier code', required: true, placeholder: 'SUP-001' },
                { key: 'supplierName', label: 'Supplier name', required: true, placeholder: 'PolyPack Ghana' },
                amountField,
                currencyField,
                { key: 'dueDate', label: 'Due date', type: 'date' },
                { ...evidenceField, placeholder: 'Invoice FB-8841' },
            ],
            'Post supplier balance',
            'supplier-balance',
            (controls) => ({
                businessDate: controls.businessDate.value,
                supplierCode: controls.supplierCode.value.trim(),
                supplierName: controls.supplierName.value.trim(),
                amountMinor: moneyInput(controls, 'amount'),
                currency: controls.currency.value.trim(),
                dueDate: controls.dueDate.value,
                evidence: controls.evidence.value.trim(),
            }),
        ));

        screen.append(opening(
            'Opening cash · MoMo · bank',
            'Record opening cash',
            [
                businessDateField,
                { key: 'accountCode', label: 'Account code', required: true, placeholder: 'CASH-01' },
                { key: 'accountName', label: 'Account name', placeholder: 'Cash box' },
                {
                    key: 'accountKind',
                    label: 'Account kind',
                    type: 'select',
                    options: [['cash', 'Cash'], ['momo', 'MoMo'], ['bank', 'Bank']],
                    value: 'cash',
                },
                amountField,
                currencyField,
                { ...evidenceField, placeholder: 'Count 1 Dec 2026' },
            ],
            'Post opening cash',
            'cash',
            (controls) => ({
                businessDate: controls.businessDate.value,
                accountCode: controls.accountCode.value.trim(),
                accountName: controls.accountName.value.trim(),
                accountKind: controls.accountKind.value,
                amountMinor: moneyInput(controls, 'amount'),
                currency: controls.currency.value.trim(),
                evidence: controls.evidence.value.trim(),
            }),
        ));

        screen.append(opening(
            'Opening finished goods',
            'Record opening finished goods',
            [
                businessDateField,
                { key: 'batchCode', label: 'Batch code', required: true, placeholder: 'B-0412-A' },
                { key: 'productSku', label: 'Product SKU', required: true, placeholder: 'SACHET-BAG' },
                { key: 'productName', label: 'Product name', required: true, placeholder: 'Sachet water · bag' },
                { key: 'goodBags', label: 'Good bags', type: 'number', min: 1, step: '1', required: true },
                {
                    key: 'costPerGoodBag',
                    label: 'Cost per good bag · GH¢',
                    type: 'number',
                    min: 0,
                    step: '0.01',
                    required: true,
                },
                { key: 'expiryDate', label: 'Expiry date', type: 'date', required: true },
                currencyField,
                { ...evidenceField, placeholder: 'Count 1 Dec 2026' },
            ],
            'Post finished goods',
            'finished-goods',
            (controls) => ({
                businessDate: controls.businessDate.value,
                batchCode: controls.batchCode.value.trim(),
                productSku: controls.productSku.value.trim(),
                productName: controls.productName.value.trim(),
                goodBags: Math.round(Number(controls.goodBags.value)),
                costPerGoodBagMinor: moneyInput(controls, 'costPerGoodBag'),
                expiryDate: controls.expiryDate.value,
                currency: controls.currency.value.trim(),
                evidence: controls.evidence.value.trim(),
            }),
        ));

        const lockPanel = panel('Go-live lock', {
            note: 'No posting on or before the go-live date once locked',
        });
        lockPanel.append(collapsibleForm(
            'Lock the go-live date',
            [{ ...evidenceField, placeholder: 'Go-live checklist signed' }],
            'Lock go-live',
            (controls) => post('lock', { evidence: controls.evidence.value.trim() }),
            feedback,
        ));
        screen.append(lockPanel);
        return screen;
    }

    const PAY_BASIS_LABELS = {
        daily: 'Daily',
        monthly: 'Monthly',
    };

    function payBasisLabel(value) {
        return PAY_BASIS_LABELS[String(value ?? '')] ?? (value ? String(value) : '—');
    }

    function payCodeLines(text) {
        // "PAYE 20.00; SSNIT-EE 10.00" → [{ code, label, amountMinor }]; null on a malformed entry.
        const out = [];
        for (const piece of String(text ?? '').split(';')) {
            const trimmed = piece.trim();
            if (!trimmed) {
                continue;
            }
            const match = trimmed.match(/^(\S+)\s+([0-9]+(?:\.[0-9]+)?)$/);
            if (!match) {
                return null;
            }
            const amountMinor = Math.round(Number(match[2]) * 100);
            if (amountMinor <= 0) {
                return null;
            }
            out.push({ code: match[1], label: match[1], amountMinor });
        }
        return out;
    }

    async function renderPayroll(ctx) {
        const [employeesData, advancesData, runsData, accountsData] = await Promise.all([
            api(ctx, '/payroll/employees'),
            api(ctx, '/payroll/advances'),
            api(ctx, '/payroll/runs'),
            api(ctx, '/money/accounts').catch(() => ({ accounts: [] })),
        ]);
        const employees = employeesData.items ?? [];
        const advances = advancesData.items ?? [];
        const runs = runsData.items ?? [];
        const accounts = accountsData.accounts ?? [];
        const canWrite = hasGrant(ctx, 'Configuration.Settings.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Payroll · staff register · advances · posted runs'));
        screen.append(toolbar(ctx, { date: false }));
        const daily = employees.filter((item) => item.payBasis === 'daily').length;
        const monthly = employees.filter((item) => item.payBasis === 'monthly').length;
        screen.append(stats([
            {
                label: 'Staff on payroll',
                value: qty(employeesData.count ?? employees.length),
                note: `${qty(daily)} daily · ${qty(monthly)} monthly`,
            },
            {
                label: 'Advances outstanding',
                value: plainMoney(advancesData.outstandingMinor),
                note: `${qty(advancesData.count ?? advances.length)} ${advances.length === 1 ? 'advance' : 'advances'}`,
            },
            {
                label: 'Net paid',
                value: plainMoney(runsData.netMinor),
                note: `${qty(runsData.count ?? runs.length)} ${runs.length === 1 ? 'run' : 'runs'}`,
            },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);

        const staffCount = employeesData.count ?? employees.length;
        const runCount = runsData.count ?? runs.length;
        const staffPanel = panel('Staff', {
            chip: stateChip(`${qty(staffCount)} staff · ${qty(runCount)} ${runCount === 1 ? 'run' : 'runs'} posted`),
        });
        staffPanel.append(table(
            [
                { label: 'Code', key: 'code' },
                { label: 'Name', key: 'name' },
                { label: 'Pay basis', render: (row) => payBasisLabel(row.payBasis) },
                { label: 'Rate', align: 'num', render: (row) => plainMoney(row.rateMinor) },
                { label: 'Advance balance', align: 'num', render: (row) => plainMoney(row.advanceBalanceMinor) },
                { label: 'Active', render: (row) => (row.active ? 'Active' : 'Inactive') },
            ],
            employees,
            {
                empty: 'No staff on payroll',
                footer: {
                    code: `${qty(employeesData.count ?? employees.length)} staff`,
                    'Advance balance': plainMoney(employees.reduce(
                        (sum, row) => sum + (row.advanceBalanceMinor ?? 0), 0)),
                    Active: `${qty(employees.filter((row) => row.active).length)} active`,
                },
            },
        ));
        screen.append(staffPanel);

        const advancePanel = panel('Advances');
        advancePanel.append(table(
            [
                { label: 'Advance no', key: 'advanceNo' },
                { label: 'Employee', render: (row) => row.employeeName ?? row.employeeCode ?? '—' },
                { label: 'Date', render: (row) => dateLabel(row.businessDate) },
                { label: 'Amount', align: 'num', render: (row) => plainMoney(row.amountMinor) },
                { label: 'Outstanding', align: 'num', render: (row) => plainMoney(row.outstandingMinor) },
                { label: 'Pay account', key: 'payAccountCode' },
                { label: 'Evidence', key: 'evidence' },
            ],
            advances,
            {
                empty: 'No advances',
                footer: {
                    advanceNo: `${qty(advancesData.count ?? advances.length)} ${(advancesData.count ?? advances.length) === 1 ? 'advance' : 'advances'}`,
                    'Outstanding': plainMoney(advancesData.outstandingMinor),
                },
            },
        ));
        screen.append(advancePanel);

        const runsPanel = panel('Payroll runs');
        runsPanel.append(table(
            [
                { label: 'Run no', key: 'runNo' },
                { label: 'Period', key: 'periodKey' },
                { label: 'Date', render: (row) => dateLabel(row.businessDate) },
                { label: 'Gross', align: 'num', render: (row) => plainMoney(row.grossMinor) },
                { label: 'Deductions', align: 'num', render: (row) => plainMoney(row.deductionMinor) },
                { label: 'Advance', align: 'num', render: (row) => plainMoney(row.advanceRepaymentMinor) },
                { label: 'Net', align: 'num', render: (row) => plainMoney(row.netMinor) },
                { label: 'Employer', align: 'num', render: (row) => plainMoney(row.employerCostMinor) },
                { label: 'Tax withheld', align: 'num', render: (row) => plainMoney(row.taxWithheldMinor) },
                { label: 'Status', render: (row) => stateChip(row.status === 'posted' ? 'Posted' : (row.status ?? '—'), 'neutral') },
            ],
            runs,
            {
                empty: 'No payroll runs',
                footer: {
                    runNo: `${qty(runsData.count ?? runs.length)} ${(runsData.count ?? runs.length) === 1 ? 'run' : 'runs'}`,
                    Gross: plainMoney(runsData.grossMinor),
                    Net: plainMoney(runsData.netMinor),
                },
            },
        ));
        screen.append(runsPanel);

        if (!canWrite) {
            return screen;
        }
        const post = async (path, body) => {
            await api(ctx, `/payroll/${path}`, { method: 'POST', body });
            ctx.refresh();
        };
        const amountField = {
            key: 'amount',
            label: 'Amount · GH¢',
            type: 'number',
            min: 0.01,
            step: '0.01',
            required: true,
        };
        const accountField = {
            key: 'payAccountCode',
            label: 'Pay account',
            type: 'select',
            options: accounts.length
                ? accounts.map((item) => [item.code, item.label ?? item.name ?? item.code])
                : [['CASH-01', 'CASH-01']],
            required: true,
        };

        const staffCard = panel('Record employee');
        staffCard.append(collapsibleForm(
            'Add an employee',
            [
                { key: 'code', label: 'Code', required: true, placeholder: 'E-DAILY' },
                { key: 'name', label: 'Name', required: true, placeholder: 'Ama Packer' },
                {
                    key: 'payBasis',
                    label: 'Pay basis',
                    type: 'select',
                    options: [['daily', 'Daily'], ['monthly', 'Monthly']],
                    value: 'daily',
                },
                { key: 'rate', label: 'Rate · GH¢', type: 'number', min: 0.01, step: '0.01', required: true },
                {
                    key: 'active',
                    label: 'Active',
                    type: 'select',
                    options: [['true', 'Yes'], ['false', 'No']],
                    value: 'true',
                },
            ],
            'Add employee',
            (controls) => post('employees', {
                code: controls.code.value.trim(),
                name: controls.name.value.trim(),
                payBasis: controls.payBasis.value,
                rateMinor: moneyInput(controls, 'rate'),
                active: controls.active.value === 'true',
            }),
            feedback,
        ));
        screen.append(staffCard);

        if (employees.length > 0) {
            const advanceCard = panel('Record advance');
            advanceCard.append(collapsibleForm(
                'Pay an advance',
                [
                    {
                        key: 'employeeCode',
                        label: 'Employee',
                        type: 'select',
                        options: employees.map((item) => [item.code, `${item.code} · ${item.name}`]),
                    },
                    {
                        key: 'businessDate',
                        label: 'Business date',
                        type: 'date',
                        required: true,
                        value: ctx.businessDate || '',
                    },
                    amountField,
                    accountField,
                    { key: 'evidence', label: 'Evidence', required: true, placeholder: 'signed advance slip' },
                ],
                'Post advance',
                (controls) => post('advances', {
                    employeeCode: controls.employeeCode.value,
                    businessDate: controls.businessDate.value,
                    amountMinor: moneyInput(controls, 'amount'),
                    payAccountCode: controls.payAccountCode.value,
                    evidence: controls.evidence.value.trim(),
                }),
                feedback,
            ));
            screen.append(advanceCard);

            const runPanel = panel('Post payroll run');
            const runForm = detailsForm('Post a run', 'Post run', feedback, async (controls) => {
                const rows = payLines.rows().filter((row) => row.employeeCode.value);
                if (rows.length === 0) {
                    throw new Error('Payroll · lines required');
                }
                const lines = rows.map((row) => {
                    const line = { employeeCode: row.employeeCode.value };
                    if (String(row.daysWorked.value ?? '').trim() !== '') {
                        line.daysWorked = Math.round(Number(row.daysWorked.value));
                    }
                    if (String(row.grossOverride.value ?? '').trim() !== '') {
                        line.grossMinor = Math.round(Number(row.grossOverride.value) * 100);
                    }
                    if (String(row.advanceRepayment.value ?? '').trim() !== '') {
                        line.advanceRepaymentMinor = Math.round(Number(row.advanceRepayment.value) * 100);
                    }
                    const deductions = payCodeLines(row.deductions.value);
                    if (deductions === null) {
                        throw new Error('Payroll · deduction reads CODE AMOUNT');
                    }
                    if (deductions.length > 0) {
                        line.deductions = deductions;
                    }
                    const employer = payCodeLines(row.employer.value);
                    if (employer === null) {
                        throw new Error('Payroll · employer reads CODE AMOUNT');
                    }
                    if (employer.length > 0) {
                        line.employerContributions = employer;
                    }
                    return line;
                });
                await post('runs', {
                    runNo: controls.runNo.value.trim(),
                    periodKey: controls.periodKey.value.trim(),
                    businessDate: controls.businessDate.value,
                    payAccountCode: controls.payAccountCode.value,
                    note: controls.note.value.trim(),
                    lines,
                });
            });
            runForm.field({ key: 'runNo', label: 'Run no', required: true, placeholder: 'PAY-2026-12' });
            runForm.field({
                key: 'periodKey',
                label: 'Period key',
                required: true,
                placeholder: '2026-12',
                value: String(ctx.businessDate ?? '').slice(0, 7),
            });
            runForm.field({
                key: 'businessDate',
                label: 'Business date',
                type: 'date',
                required: true,
                value: ctx.businessDate || '',
            });
            runForm.field(accountField);
            runForm.field({ key: 'note', label: 'Note', placeholder: 'December payroll' });
            const payLines = rowEditor(
                [
                    {
                        key: 'employeeCode',
                        label: 'Employee',
                        type: 'select',
                        options: [['', '—'], ...employees.map((item) => [item.code, `${item.code} · ${item.name}`])],
                    },
                    { key: 'daysWorked', label: 'Days worked', type: 'number', min: 1, step: '1' },
                    { key: 'grossOverride', label: 'Gross override · GH¢', type: 'number', min: 0, step: '0.01' },
                    { key: 'advanceRepayment', label: 'Advance repayment · GH¢', type: 'number', min: 0, step: '0.01' },
                    { key: 'deductions', label: 'Deductions', placeholder: 'PAYE 20.00; SSNIT-EE 10.00' },
                    { key: 'employer', label: 'Employer', placeholder: 'SSNIT-ER 25.00' },
                ],
                'Add line',
                [{
                    employeeCode: '',
                    daysWorked: '',
                    grossOverride: '',
                    advanceRepayment: '',
                    deductions: '',
                    employer: '',
                }],
            );
            runForm.add(payLines.node);
            runPanel.append(runForm.details);
            screen.append(runPanel);
        }
        return screen;
    }

    const STATEMENT_STATE_LABELS = {
        matched: 'Matched',
        unmatched: 'Unmatched',
        accepted: 'Accepted',
        rejected: 'Rejected',
    };

    const STATEMENT_DIRECTION_LABELS = {
        in: 'In',
        out: 'Out',
    };

    function statementLineActions(ctx, batchNo, line, feedback) {
        if (line.state === 'accepted' || line.state === 'rejected') {
            return el('span', 'muted-text', '—');
        }
        const wrap = el('div', 'action-stack');
        const accept = button('Accept', 'btn btn-primary', () => {});
        accept.addEventListener('click', actionRunner(accept, feedback, async () => {
            await api(ctx, `/statement-imports/${encodeURIComponent(batchNo)}/lines/${line.lineNo}/accept`, {
                method: 'POST',
            });
            ctx.refresh();
        }));
        const reason = el('input', 'inline-input');
        reason.type = 'text';
        reason.placeholder = 'Reject reason';
        reason.setAttribute('aria-label', `Reject reason · line ${line.lineNo}`);
        const reject = button('Reject', 'btn', () => {});
        reject.addEventListener('click', actionRunner(reject, feedback, async () => {
            await api(ctx, `/statement-imports/${encodeURIComponent(batchNo)}/lines/${line.lineNo}/reject`, {
                method: 'POST',
                body: { reason: reason.value.trim() || null },
            });
            ctx.refresh();
        }));
        add(wrap, accept, reason, reject);
        return wrap;
    }

    async function renderStatementImports(ctx) {
        const [listData, accountsData] = await Promise.all([
            api(ctx, '/statement-imports'),
            api(ctx, '/money/accounts').catch(() => ({ accounts: [] })),
        ]);
        const batches = listData.items ?? [];
        const accounts = accountsData.accounts ?? [];
        const lines = batches.flatMap((batch) => (batch.lines ?? []).map((line) => ({ ...line, batchNo: batch.batchNo })));
        const canWrite = hasGrant(ctx, 'Configuration.Settings.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Statement imports · bank and MoMo statement import · accept or reject lines'));
        screen.append(toolbar(ctx, { date: false }));
        const acceptedLines = lines.filter((line) => line.state === 'accepted');
        const linked = acceptedLines.filter((line) => line.postedMovementNo && line.postedMovementNo === line.matchedMovementNo).length;
        const posted = acceptedLines.length - linked;
        const sourceCount = new Set(batches.map((batch) => batch.sourceName)).size;
        const accountCount = new Set(batches.map((batch) => batch.accountCode)).size;
        const duplicates = batches.reduce((sum, batch) => sum + (batch.duplicateCount ?? 0), 0);
        const added = batches.reduce((sum, batch) => sum + (batch.addedCount ?? 0), 0);
        const acceptedTotal = batches.reduce((sum, batch) => sum + (batch.acceptedCount ?? 0), 0);
        const rejectedTotal = batches.reduce((sum, batch) => sum + (batch.rejectedCount ?? 0), 0);
        const unmatchedTotal = lines.filter((line) => line.state === 'unmatched').length;
        const rejectedLines = lines.filter((line) => line.state === 'rejected').length;
        screen.append(stats([
            {
                label: 'Batches',
                value: qty(listData.count ?? batches.length),
                note: `${qty(accountCount)} account · ${qty(sourceCount)} source`,
            },
            {
                label: 'Lines',
                value: qty(listData.lineCount ?? lines.length),
                note: `${qty(duplicates)} duplicates · ${qty(added)} added`,
            },
            {
                label: 'Accepted',
                value: qty(acceptedLines.length),
                note: `${qty(linked)} linked · ${qty(posted)} posted`,
            },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);

        const batchPanel = panel('Batches');
        batchPanel.append(table(
            [
                { label: 'Batch', key: 'batchNo' },
                { label: 'Account', key: 'accountCode' },
                { label: 'Source', key: 'sourceName' },
                { label: 'Statement ref', render: (row) => row.statementRef ?? '—' },
                { label: 'Imported', render: (row) => dateLabel(row.importedAt) },
                { label: 'Added', align: 'num', render: (row) => qty(row.addedCount) },
                { label: 'Duplicates', align: 'num', render: (row) => qty(row.duplicateCount) },
                { label: 'Accepted', align: 'num', render: (row) => qty(row.acceptedCount) },
                { label: 'Rejected', align: 'num', render: (row) => qty(row.rejectedCount) },
            ],
            batches,
            {
                empty: 'No statement batches',
                footer: {
                    Batch: `${qty(batches.length)} ${batches.length === 1 ? 'batch' : 'batches'}`,
                    Added: qty(added),
                    Duplicates: qty(duplicates),
                    Accepted: qty(acceptedTotal),
                    Rejected: qty(rejectedTotal),
                },
            },
        ));
        screen.append(batchPanel);

        const linesPanel = panel('Lines', {
            subtitle: `Lines · ${qty(lines.length)} ${lines.length === 1 ? 'line' : 'lines'} · ${qty(acceptedLines.length)} accepted · ${qty(unmatchedTotal)} unmatched · ${qty(rejectedLines)} rejected`,
        });
        const lineColumns = [
            { label: 'Batch', key: 'batchNo' },
            { label: 'Line', align: 'num', render: (row) => qty(row.lineNo) },
            { label: 'Date', render: (row) => dateLabel(row.valueDate) },
            { label: 'Narration', key: 'narration' },
            { label: 'Payee', render: (row) => row.payee ?? '—' },
            { label: 'Amount', align: 'num', render: (row) => plainMoney(row.amountMinor) },
            { label: 'Direction', render: (row) => STATEMENT_DIRECTION_LABELS[row.direction] ?? (row.direction ?? '—') },
            { label: 'State', render: (row) => row.stateLabel ?? STATEMENT_STATE_LABELS[row.state] ?? (row.state ?? '—') },
            { label: 'Movement', render: (row) => row.postedMovementNo ?? row.matchedMovementNo ?? '—' },
            { label: 'Reason', render: (row) => row.rejectReason ?? '—' },
        ];
        if (canWrite) {
            lineColumns.push({
                label: 'Action',
                render: (row) => statementLineActions(ctx, row.batchNo, row, feedback),
            });
        }
        linesPanel.append(table(lineColumns, lines, { empty: 'No statement lines' }));
        screen.append(linesPanel);

        screen.append(panel('Ledger note', {
            note: 'Original narration and payee are kept · duplicates are dropped by fingerprint · nothing posts until a line is accepted',
        }));

        if (!canWrite) {
            return screen;
        }
        const importPanel = panel('Import statement');
        const importForm = detailsForm(
            'Import a statement',
            'Import statement',
            feedback,
            async (controls) => {
                const rows = importLines.rows();
                if (rows.length === 0) {
                    throw new Error('Statement import · lines required');
                }
                const payload = rows.map((row, index) => ({
                    lineNo: index + 1,
                    valueDate: row.valueDate.value,
                    narration: row.narration.value.trim(),
                    payee: row.payee.value.trim() || null,
                    amountMinor: moneyInput(row, 'amount'),
                    direction: row.direction.value,
                    reference: row.reference.value.trim() || null,
                }));
                await api(ctx, '/statement-imports', {
                    method: 'POST',
                    body: {
                        accountCode: controls.accountCode.value,
                        sourceName: controls.sourceName.value.trim(),
                        statementRef: controls.statementRef.value.trim() || null,
                        lines: payload,
                    },
                });
                ctx.refresh();
            },
        );
        importForm.field({
            key: 'accountCode',
            label: 'Account code',
            type: 'select',
            options: accounts.length
                ? accounts.map((item) => [item.code, `${item.code} · ${item.label ?? item.name ?? item.code}`])
                : [['', '—']],
            required: true,
        });
        importForm.field({ key: 'sourceName', label: 'Source name', required: true, placeholder: 'GCB statement' });
        importForm.field({ key: 'statementRef', label: 'Statement ref', placeholder: 'ST-12' });
        const importLines = rowEditor(
            [
                { key: 'valueDate', label: 'Value date', type: 'date', required: true },
                { key: 'narration', label: 'Narration', required: true },
                { key: 'payee', label: 'Payee' },
                { key: 'amount', label: 'Amount · GH¢', type: 'number', min: 0.01, step: '0.01', required: true },
                { key: 'direction', label: 'Direction', type: 'select', options: [['out', 'Out'], ['in', 'In']] },
                { key: 'reference', label: 'Reference' },
            ],
            'Add line',
            [{ valueDate: ctx.businessDate || '', narration: '', payee: '', amount: '', direction: 'out', reference: '' }],
        );
        importForm.add(importLines.node);
        importPanel.append(importForm.details);
        screen.append(importPanel);
        return screen;
    }

    async function renderReplenishment(ctx) {
        const [dashData, settingsData, ordersData] = await Promise.all([
            api(ctx, withQuery('/replenishment', { date: ctx.businessDate })),
            api(ctx, '/replenishment/settings').catch(() => ({ items: [] })),
            api(ctx, '/replenishment/orders'),
        ]);
        const items = dashData.items ?? [];
        const settings = settingsData.items ?? [];
        const orders = ordersData.items ?? [];
        const canWrite = hasGrant(ctx, 'Stock.GoodsReceived.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Replenishment · materials and purchase orders'));
        screen.append(toolbar(ctx, { date: false }));
        const openOrders = orders.filter((order) => order.status === 'draft' || order.status === 'sent');
        const drafts = orders.filter((order) => order.status === 'draft');
        const sent = orders.filter((order) => order.status === 'sent');
        const lowItems = items.filter((item) => item.state === 'low');
        const lowCount = dashData.lowCount ?? lowItems.length;
        screen.append(stats([
            {
                label: 'Materials',
                value: qty(dashData.count ?? items.length),
                note: items.length === 1
                    ? `${items[0].material} · ${items[0].unit}`
                    : `${qty(items.length)} materials`,
            },
            {
                label: 'Low cover',
                value: qty(lowCount),
                note: lowItems.length > 0
                    ? `cover below ${qty(lowItems[0].coverDays)} days`
                    : 'all at cover',
            },
            {
                label: 'Open orders',
                value: qty(openOrders.length),
                note: openOrders.length === 1
                    ? `${qty(openOrders[0].quantity)} ${openOrders[0].unit} · ${openOrders[0].poNo}`
                    : `${qty(openOrders.length)} orders`,
            },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);

        const materialsPanel = panel('Materials', {
            subtitle: `Materials · cover as of ${dateLabel(dashData.asOf)}`,
        });
        const onOrderTotal = items.reduce((sum, item) => sum + (item.openOrderQuantity ?? 0), 0);
        materialsPanel.append(table(
            [
                { label: 'Material', key: 'material' },
                { label: 'Unit', key: 'unit' },
                { label: 'On hand', align: 'num', render: (row) => num(row.onHandQuantity, 2) },
                { label: 'Reorder point', align: 'num', render: (row) => num(row.reorderPointQuantity, 2) },
                { label: 'Cover days', align: 'num', render: (row) => qty(row.coverDays) },
                { label: 'Avg daily use', align: 'num', render: (row) => num(row.averageDailyUse, 2) },
                {
                    label: 'Days cover',
                    align: 'num',
                    render: (row) => (row.daysCover === null || row.daysCover === undefined ? '—' : num(row.daysCover, 1)),
                },
                { label: 'On order', align: 'num', render: (row) => num(row.openOrderQuantity, 2) },
                { label: 'State', render: (row) => row.stateLabel ?? (row.state === 'low' ? 'Low' : 'Covered') },
            ],
            items,
            {
                empty: 'No materials watched',
                footer: {
                    Material: `${qty(items.length)} ${items.length === 1 ? 'material' : 'materials'}`,
                    'On order': num(onOrderTotal, 2),
                    State: `${qty(lowCount)} low`,
                },
            },
        ));
        screen.append(materialsPanel);

        const ordersPanel = panel('Purchase orders', {
            subtitle: `Purchase orders · ${qty(orders.length)} ${orders.length === 1 ? 'order' : 'orders'}`,
        });
        ordersPanel.append(table(
            [
                { label: 'PO', key: 'poNo' },
                { label: 'Supplier', render: (row) => row.supplierName ?? row.supplierCode ?? '—' },
                { label: 'Material', key: 'material' },
                { label: 'Quantity', align: 'num', render: (row) => `${num(row.quantity, 2)} ${row.unit ?? ''}`.trim() },
                { label: 'Unit cost', align: 'num', render: (row) => plainMoney(row.unitCostMinor) },
                { label: 'Order date', render: (row) => dateLabel(row.orderDate) },
                { label: 'Expected', render: (row) => (row.expectedDate ? dateLabel(row.expectedDate) : '—') },
                { label: 'Status', render: (row) => row.statusLabel ?? (row.status ?? '—') },
                { label: 'Goods received', render: (row) => row.goodsReceivedDocNo ?? '—' },
            ],
            orders,
            {
                empty: 'No purchase orders',
                footer: {
                    PO: `${qty(orders.length)} ${orders.length === 1 ? 'order' : 'orders'}`,
                    Status: orders.length === 1 ? (orders[0].statusLabel ?? '') : '',
                    'Goods received': orders.length === 1 ? (orders[0].goodsReceivedDocNo ?? '—') : '',
                },
            },
        ));
        screen.append(ordersPanel);

        screen.append(panel('Alert rule', {
            note: 'Alerts never write stock: a low-cover alert clears only when the goods received is recorded',
        }));

        if (!canWrite) {
            return screen;
        }
        const post = async (path, body) => {
            const init = { method: 'POST' };
            if (body !== undefined) {
                init.body = body;
            }
            await api(ctx, path, init);
            ctx.refresh();
        };

        const coverPanel = panel('Set cover');
        coverPanel.append(collapsibleForm(
            'Set a material cover',
            [
                { key: 'material', label: 'Material', required: true, placeholder: 'film' },
                { key: 'reorderPointQuantity', label: 'Reorder point', type: 'number', min: 0, step: '0.01', value: settings[0]?.reorderPointQuantity ?? 0 },
                { key: 'coverDays', label: 'Cover days', type: 'number', min: 0, step: '1', required: true, value: settings[0]?.coverDays ?? 7 },
                { key: 'unit', label: 'Unit', value: settings[0]?.unit ?? 'kg' },
            ],
            'Save cover',
            (controls) => post('/replenishment/settings', {
                material: controls.material.value.trim(),
                reorderPointQuantity: Number(controls.reorderPointQuantity.value || 0),
                coverDays: Number(controls.coverDays.value),
                unit: controls.unit.value.trim() || 'kg',
            }),
            feedback,
        ));
        screen.append(coverPanel);

        const raisePanel = panel('Raise purchase order');
        raisePanel.append(collapsibleForm(
            'Raise a purchase order',
            [
                { key: 'poNo', label: 'PO no', placeholder: 'PO-0001' },
                { key: 'supplierCode', label: 'Supplier code', required: true, placeholder: 'SUP-FILM' },
                { key: 'supplierName', label: 'Supplier name', placeholder: 'PolyPack Ghana' },
                { key: 'material', label: 'Material', required: true, placeholder: 'film' },
                { key: 'quantity', label: 'Quantity', type: 'number', min: 0.01, step: '0.01', required: true },
                { key: 'unit', label: 'Unit', value: 'kg' },
                { key: 'unitCost', label: 'Unit cost · GH¢', type: 'number', min: 0, step: '0.01', required: true },
                { key: 'orderDate', label: 'Order date', type: 'date', required: true, value: ctx.businessDate || '' },
                { key: 'expectedDate', label: 'Expected date', type: 'date' },
                { key: 'note', label: 'Note' },
            ],
            'Raise order',
            (controls) => post('/replenishment/orders', {
                poNo: controls.poNo.value.trim() || null,
                supplierCode: controls.supplierCode.value.trim(),
                supplierName: controls.supplierName.value.trim() || null,
                material: controls.material.value.trim(),
                quantity: Number(controls.quantity.value),
                unit: controls.unit.value.trim() || 'kg',
                unitCostMinor: moneyInput(controls, 'unitCost'),
                currency: 'GHS',
                orderDate: controls.orderDate.value,
                expectedDate: controls.expectedDate.value || null,
                note: controls.note.value.trim() || null,
            }),
            feedback,
        ));
        screen.append(raisePanel);

        if (drafts.length > 0) {
            const sendPanel = panel('Send order');
            sendPanel.append(collapsibleForm(
                'Send the order to the supplier',
                [
                    {
                        key: 'poNo',
                        label: 'Purchase order',
                        type: 'select',
                        options: drafts.map((order) => [order.poNo, `${order.poNo} · ${order.supplierName ?? order.supplierCode}`]),
                    },
                ],
                'Send order',
                (controls) => post(`/replenishment/orders/${encodeURIComponent(controls.poNo.value)}/send`),
                feedback,
            ));
            screen.append(sendPanel);
        }
        if (sent.length > 0) {
            const receivePanel = panel('Receive order');
            receivePanel.append(collapsibleForm(
                'Receive against a goods received',
                [
                    {
                        key: 'poNo',
                        label: 'Purchase order',
                        type: 'select',
                        options: sent.map((order) => [order.poNo, `${order.poNo} · ${order.supplierName ?? order.supplierCode}`]),
                    },
                    { key: 'goodsReceivedDocNo', label: 'Goods received', required: true, placeholder: 'GR-0002' },
                ],
                'Receive order',
                (controls) => post(`/replenishment/orders/${encodeURIComponent(controls.poNo.value)}/receive`, {
                    goodsReceivedDocNo: controls.goodsReceivedDocNo.value.trim(),
                }),
                feedback,
            ));
            screen.append(receivePanel);
        }
        return screen;
    }

    const FINANCE_FREQUENCY_LABELS = {
        weekly: 'Weekly',
        monthly: 'Monthly',
        quarterly: 'Quarterly',
        annual: 'Annual',
    };

    const FINANCE_LOAN_STATUS_LABELS = {
        active: 'Active',
        repaying: 'Repaying',
        settled: 'Settled',
    };

    async function renderFinance(ctx) {
        const [recData, assetData, loanData, accountsData] = await Promise.all([
            api(ctx, '/recurring'),
            api(ctx, '/fixed-assets'),
            api(ctx, '/loans'),
            api(ctx, '/money/accounts').catch(() => ({ accounts: [] })),
        ]);
        const templates = recData.items ?? [];
        const assets = assetData.items ?? [];
        const loans = loanData.items ?? [];
        const accounts = accountsData.accounts ?? [];
        const canWrite = hasGrant(ctx, 'Cash.CashBook.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Finance · recurring templates · fixed assets · loans'));
        screen.append(toolbar(ctx, { date: false }));
        const activeTemplates = templates.filter((row) => row.state === 'active');
        const expectedSum = activeTemplates.reduce((sum, row) => sum + (row.expectedMinor ?? 0), 0);
        screen.append(stats([
            {
                label: 'Recurring',
                value: qty(recData.total ?? templates.length),
                note: `${qty(recData.active ?? activeTemplates.length)} active · ${plainMoney(expectedSum)} monthly`,
            },
            {
                label: 'Fixed assets',
                value: qty(assetData.total ?? assets.length),
                note: `cost ${plainMoney(assetData.costMinor ?? 0)} · net ${plainMoney(assetData.netBookValueMinor ?? 0)}`,
            },
            {
                label: 'Loans',
                value: qty(loanData.total ?? loans.length),
                note: `outstanding ${plainMoney(loanData.outstandingPrincipalMinor ?? 0)}`,
            },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);

        const recurringPanel = panel('Recurring templates', {
            subtitle: `Recurring templates · ${qty(templates.length)} ${templates.length === 1 ? 'template' : 'templates'}`,
        });
        recurringPanel.append(table(
            [
                { label: 'Template', key: 'templateNo' },
                { label: 'Name', key: 'name' },
                { label: 'Category', key: 'category' },
                { label: 'Supplier', key: 'supplierCode' },
                { label: 'Expected', align: 'num', render: (row) => plainMoney(row.expectedMinor) },
                { label: 'Frequency', render: (row) => FINANCE_FREQUENCY_LABELS[row.frequency] ?? (row.frequency ?? '—') },
                { label: 'Next due', render: (row) => dateLabel(row.nextDue) },
                { label: 'State', render: (row) => (row.state === 'active' ? 'Active' : 'Paused') },
                { label: 'Last bill', render: (row) => row.lastBillDocNo ?? '—' },
            ],
            templates,
            {
                empty: 'No recurring templates',
                footer: {
                    Template: `${qty(templates.length)} ${templates.length === 1 ? 'template' : 'templates'}`,
                    Expected: plainMoney(expectedSum),
                    State: `${qty(activeTemplates.length)} active`,
                },
            },
        ));
        screen.append(recurringPanel);

        const assetsPanel = panel('Fixed assets', {
            subtitle: `Fixed assets · ${qty(assets.length)} ${assets.length === 1 ? 'asset' : 'assets'}`,
        });
        const accumulatedSum = assets.reduce((sum, row) => sum + (row.accumulatedDepreciationMinor ?? 0), 0);
        assetsPanel.append(table(
            [
                { label: 'Asset', key: 'assetNo' },
                { label: 'Name', key: 'name' },
                { label: 'Category', key: 'category' },
                { label: 'Acquired', render: (row) => dateLabel(row.acquisitionDate) },
                { label: 'Cost', align: 'num', render: (row) => plainMoney(row.costMinor) },
                { label: 'Life', align: 'num', render: (row) => qty(row.usefulLifeMonths) },
                { label: 'Monthly', align: 'num', render: (row) => plainMoney(row.monthlyDepreciationMinor) },
                { label: 'Accumulated', align: 'num', render: (row) => plainMoney(row.accumulatedDepreciationMinor) },
                { label: 'Net book', align: 'num', render: (row) => plainMoney(row.netBookValueMinor) },
                { label: 'Status', render: (row) => (row.status === 'depreciated' ? 'Depreciated' : 'Active') },
            ],
            assets,
            {
                empty: 'No fixed assets',
                footer: {
                    Asset: `${qty(assets.length)} ${assets.length === 1 ? 'asset' : 'assets'}`,
                    Cost: plainMoney(assetData.costMinor ?? 0),
                    Accumulated: plainMoney(accumulatedSum),
                    'Net book': plainMoney(assetData.netBookValueMinor ?? 0),
                },
            },
        ));
        screen.append(assetsPanel);

        const loansPanel = panel('Loans', {
            subtitle: `Loans · ${qty(loans.length)} ${loans.length === 1 ? 'loan' : 'loans'}`,
        });
        const principalSum = loans.reduce((sum, row) => sum + (row.principalMinor ?? 0), 0);
        const repaying = loans.filter((row) => row.status === 'repaying').length;
        loansPanel.append(table(
            [
                { label: 'Loan', key: 'loanNo' },
                { label: 'Lender', key: 'lenderName' },
                { label: 'Principal', align: 'num', render: (row) => plainMoney(row.principalMinor) },
                { label: 'Rate', align: 'num', render: (row) => `${(Number(row.annualRateBps ?? 0) / 100).toFixed(2)}%` },
                { label: 'Term', align: 'num', render: (row) => qty(row.termMonths) },
                { label: 'Start', render: (row) => dateLabel(row.startDate) },
                { label: 'Outstanding', align: 'num', render: (row) => plainMoney(row.outstandingPrincipalMinor) },
                { label: 'Status', render: (row) => FINANCE_LOAN_STATUS_LABELS[row.status] ?? (row.status ?? '—') },
            ],
            loans,
            {
                empty: 'No loans',
                footer: {
                    Loan: `${qty(loans.length)} ${loans.length === 1 ? 'loan' : 'loans'}`,
                    Principal: plainMoney(principalSum),
                    Outstanding: plainMoney(loanData.outstandingPrincipalMinor ?? 0),
                    Status: `${qty(repaying)} repaying`,
                },
            },
        ));
        screen.append(loansPanel);

        const focus = loans[0];
        if (focus && (focus.schedule ?? []).length > 0) {
            const schedule = focus.schedule;
            const schedulePanel = panel('Schedule', { subtitle: `Schedule · ${focus.loanNo}` });
            const paid = schedule.filter((row) => row.state === 'paid').length;
            const principalTotal = schedule.reduce((sum, row) => sum + (row.principalMinor ?? 0), 0);
            const interestTotal = schedule.reduce((sum, row) => sum + (row.interestMinor ?? 0), 0);
            const totalTotal = schedule.reduce((sum, row) => sum + (row.totalMinor ?? 0), 0);
            schedulePanel.append(table(
                [
                    { label: 'Installment', key: 'installmentNo' },
                    { label: 'Due', render: (row) => dateLabel(row.dueDate) },
                    { label: 'Principal', align: 'num', render: (row) => plainMoney(row.principalMinor) },
                    { label: 'Interest', align: 'num', render: (row) => plainMoney(row.interestMinor) },
                    { label: 'Total', align: 'num', render: (row) => plainMoney(row.totalMinor) },
                    { label: 'State', render: (row) => (row.state === 'paid' ? 'Paid' : 'Due') },
                ],
                schedule,
                {
                    empty: 'No schedule yet',
                    footer: {
                        Installment: `${qty(schedule.length)} ${schedule.length === 1 ? 'installment' : 'installments'}`,
                        Principal: plainMoney(principalTotal),
                        Interest: plainMoney(interestTotal),
                        Total: plainMoney(totalTotal),
                        State: `${qty(paid)} paid`,
                    },
                },
            ));
            screen.append(schedulePanel);
        }

        screen.append(panel('No auto-post rule', {
            note: 'Templates never auto-post: an occurrence posts a supplier bill only when it is recorded',
        }));

        if (!canWrite) {
            return screen;
        }
        const post = async (path, body) => {
            await api(ctx, path, { method: 'POST', body });
            ctx.refresh();
        };
        const accountField = {
            key: 'accountCode',
            label: 'Account code',
            type: 'select',
            options: accounts.length
                ? accounts.map((item) => [item.code, `${item.code} · ${item.label ?? item.name ?? item.code}`])
                : [['', '—']],
            required: true,
        };

        const templatePanel = panel('Raise recurring template');
        templatePanel.append(collapsibleForm(
            'Raise a recurring template',
            [
                { key: 'name', label: 'Name', required: true, placeholder: 'Shop rent' },
                { key: 'category', label: 'Category', required: true, placeholder: 'rent' },
                { key: 'supplierCode', label: 'Supplier code', required: true, placeholder: 'SUP-RENT' },
                { key: 'accountRef', label: 'Account ref' },
                { key: 'expected', label: 'Expected · GH¢', type: 'number', min: 0.01, step: '0.01', required: true },
                { key: 'frequency', label: 'Frequency', type: 'select', options: [['monthly', 'Monthly'], ['weekly', 'Weekly'], ['quarterly', 'Quarterly'], ['annual', 'Annual']] },
                { key: 'nextDue', label: 'Next due', type: 'date', required: true, value: ctx.businessDate || '' },
                { key: 'evidence', label: 'Evidence', required: true, placeholder: 'tenancy agreement' },
            ],
            'Raise template',
            (controls) => post('/recurring', {
                name: controls.name.value.trim(),
                category: controls.category.value.trim(),
                supplierCode: controls.supplierCode.value.trim(),
                accountRef: controls.accountRef.value.trim() || null,
                expectedMinor: moneyInput(controls, 'expected'),
                frequency: controls.frequency.value,
                nextDue: controls.nextDue.value,
                evidence: controls.evidence.value.trim(),
            }),
            feedback,
        ));
        screen.append(templatePanel);

        if (templates.length > 0) {
            const occurrencePanel = panel('Post occurrence');
            occurrencePanel.append(collapsibleForm(
                'Post a recurring occurrence',
                [
                    {
                        key: 'templateNo',
                        label: 'Template',
                        type: 'select',
                        options: templates.map((row) => [row.templateNo, `${row.templateNo} · ${row.name}`]),
                    },
                    { key: 'businessDate', label: 'Business date', type: 'date', required: true, value: ctx.businessDate || '' },
                    { key: 'actual', label: 'Actual · GH¢', type: 'number', min: 0.01, step: '0.01', required: true },
                    { key: 'evidence', label: 'Evidence', required: true, placeholder: 'December rent invoice' },
                ],
                'Post occurrence',
                (controls) => post(`/recurring/${encodeURIComponent(controls.templateNo.value)}/post`, {
                    businessDate: controls.businessDate.value,
                    actualMinor: moneyInput(controls, 'actual'),
                    evidence: controls.evidence.value.trim(),
                }),
                feedback,
            ));
            screen.append(occurrencePanel);
        }

        const assetPanel = panel('Register fixed asset');
        assetPanel.append(collapsibleForm(
            'Register a fixed asset',
            [
                { key: 'acquisitionDate', label: 'Acquisition date', type: 'date', required: true, value: ctx.businessDate || '' },
                { key: 'name', label: 'Name', required: true, placeholder: 'Sealing machine #3' },
                { key: 'category', label: 'Category', required: true, placeholder: 'machinery' },
                { key: 'cost', label: 'Cost · GH¢', type: 'number', min: 0.01, step: '0.01', required: true },
                { key: 'residual', label: 'Residual · GH¢', type: 'number', min: 0, step: '0.01' },
                { key: 'usefulLifeMonths', label: 'Useful life months', type: 'number', min: 1, step: '1', required: true },
                accountField,
                { key: 'evidence', label: 'Evidence', required: true, placeholder: 'supplier invoice 991' },
            ],
            'Register asset',
            (controls) => post('/fixed-assets', {
                acquisitionDate: controls.acquisitionDate.value,
                name: controls.name.value.trim(),
                category: controls.category.value.trim(),
                costMinor: moneyInput(controls, 'cost'),
                residualMinor: moneyInput(controls, 'residual') ?? 0,
                usefulLifeMonths: Math.round(Number(controls.usefulLifeMonths.value)),
                accountCode: controls.accountCode.value,
                evidence: controls.evidence.value.trim(),
            }),
            feedback,
        ));
        screen.append(assetPanel);

        const depreciationPanel = panel('Post depreciation');
        depreciationPanel.append(collapsibleForm(
            'Post the period depreciation',
            [
                { key: 'periodKey', label: 'Period key', required: true, value: String(ctx.businessDate ?? '').slice(0, 7) },
                { key: 'businessDate', label: 'Business date', type: 'date', required: true, value: ctx.businessDate || '' },
                { key: 'evidence', label: 'Evidence', required: true, placeholder: 'December depreciation' },
            ],
            'Post depreciation',
            (controls) => post('/fixed-assets/depreciation', {
                periodKey: controls.periodKey.value.trim(),
                businessDate: controls.businessDate.value,
                evidence: controls.evidence.value.trim(),
            }),
            feedback,
        ));
        screen.append(depreciationPanel);

        const loanPanel = panel('Raise loan');
        loanPanel.append(collapsibleForm(
            'Raise a loan',
            [
                { key: 'lenderName', label: 'Lender', required: true, placeholder: 'Ghana SME Bank' },
                { key: 'principal', label: 'Principal · GH¢', type: 'number', min: 0.01, step: '0.01', required: true },
                { key: 'annualRateBps', label: 'Annual rate (bps)', type: 'number', min: 0, step: '1', required: true },
                { key: 'termMonths', label: 'Term months', type: 'number', min: 1, step: '1', required: true },
                { key: 'startDate', label: 'Start date', type: 'date', required: true, value: ctx.businessDate || '' },
                accountField,
                { key: 'evidence', label: 'Evidence', required: true, placeholder: 'facility letter' },
            ],
            'Raise loan',
            (controls) => post('/loans', {
                lenderName: controls.lenderName.value.trim(),
                principalMinor: moneyInput(controls, 'principal'),
                annualRateBps: Math.round(Number(controls.annualRateBps.value)),
                termMonths: Math.round(Number(controls.termMonths.value)),
                startDate: controls.startDate.value,
                accountCode: controls.accountCode.value,
                evidence: controls.evidence.value.trim(),
            }),
            feedback,
        ));
        screen.append(loanPanel);

        if (loans.length > 0) {
            const nextInstallment = (loans[0].schedule ?? []).find((row) => row.state === 'due')?.installmentNo ?? 1;
            const installmentPanel = panel('Pay installment');
            installmentPanel.append(collapsibleForm(
                'Pay a loan instalment',
                [
                    {
                        key: 'loanNo',
                        label: 'Loan',
                        type: 'select',
                        options: loans.map((row) => [row.loanNo, `${row.loanNo} · ${row.lenderName}`]),
                    },
                    { key: 'installmentNo', label: 'Installment', type: 'number', min: 1, step: '1', required: true, value: nextInstallment },
                    { key: 'businessDate', label: 'Business date', type: 'date', required: true, value: ctx.businessDate || '' },
                    { ...accountField, value: loans[0].accountCode },
                    { key: 'evidence', label: 'Evidence', required: true, placeholder: 'direct debit 1' },
                ],
                'Pay installment',
                (controls) => post(`/loans/${encodeURIComponent(controls.loanNo.value)}/payments`, {
                    installmentNo: Math.round(Number(controls.installmentNo.value)),
                    businessDate: controls.businessDate.value,
                    accountCode: controls.accountCode.value,
                    evidence: controls.evidence.value.trim(),
                }),
                feedback,
            ));
            screen.append(installmentPanel);
        }
        return screen;
    }

    async function renderTaxFilings(ctx) {
        const periodKey = String(ctx.businessDate || new Date().toISOString().slice(0, 7)).slice(0, 7);
        const year = periodKey.slice(0, 4);
        const [paye, corporate, filingsData] = await Promise.all([
            api(ctx, withQuery('/tax-breadth/paye', { period: periodKey })),
            api(ctx, withQuery('/tax-breadth/corporate', { year })),
            api(ctx, '/tax-breadth/filings'),
        ]);
        const payeFilings = filingsData.payeFilings ?? [];
        const corporateFilings = filingsData.corporateFilings ?? [];
        const canFile = hasGrant(ctx, 'Reporting.TaxReturn.File');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Tax filings · PAYE and corporate'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            {
                label: 'PAYE tax withheld',
                value: plainMoney(paye.taxWithheldMinor),
                note: `${paye.periodKey ?? periodKey} · ${qty(paye.runCount)} run · gross ${plainMoney(paye.grossMinor)}`,
            },
            {
                label: 'Corporate tax',
                value: plainMoney(corporate.taxMinor),
                note: `${corporate.year ?? year} · ${corporate.rateLabel ?? '0%'} · taxable ${plainMoney(corporate.taxableProfitMinor)}`,
            },
            {
                label: 'Filings',
                value: qty(payeFilings.length + corporateFilings.length),
                note: `${qty(payeFilings.length)} PAYE · ${qty(corporateFilings.length)} corporate`,
            },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);

        const payePanel = panel('PAYE return', {
            subtitle: `PAYE return · ${paye.periodKey ?? periodKey}`,
        });
        payePanel.append(kv([
            { label: 'Period', value: `${dateLabel(paye.periodStart)} – ${dateLabel(paye.periodEnd)}` },
            { label: 'Gross', value: plainMoney(paye.grossMinor) },
            { label: 'Tax withheld', value: plainMoney(paye.taxWithheldMinor) },
            { label: 'Deductions', value: plainMoney(paye.deductionMinor) },
            { label: 'Employer cost', value: plainMoney(paye.employerCostMinor) },
            { label: 'Runs', value: qty(paye.runCount) },
            { label: 'Filing', value: paye.filed ? `${paye.filingNo} · filed` : 'Not filed' },
        ]));
        screen.append(payePanel);

        const corporatePanel = panel('Corporate tax return', {
            subtitle: `Corporate tax · ${corporate.year ?? year}`,
        });
        corporatePanel.append(kv([
            { label: 'Period', value: `${dateLabel(corporate.periodStart)} – ${dateLabel(corporate.periodEnd)}` },
            { label: 'Revenue', value: plainMoney(corporate.revenueMinor) },
            { label: 'Expenses', value: plainMoney(corporate.expensesMinor) },
            { label: 'Taxable profit', value: plainMoney(corporate.taxableProfitMinor) },
            { label: 'Rate', value: corporate.rateLabel ?? '0%' },
            { label: 'Tax', value: plainMoney(corporate.taxMinor) },
            { label: 'Filing', value: corporate.filed ? `${corporate.filingNo} · filed` : 'Not filed' },
            { label: 'Note', value: corporate.note ?? '—' },
        ]));
        screen.append(corporatePanel);

        const payeFilingsPanel = panel('PAYE filings', {
            subtitle: `PAYE filings · ${qty(payeFilings.length)} ${payeFilings.length === 1 ? 'filing' : 'filings'}`,
        });
        payeFilingsPanel.append(table(
            [
                { label: 'Filing', key: 'filingNo' },
                { label: 'Period', key: 'periodKey' },
                { label: 'Gross', align: 'num', render: (row) => plainMoney(row.grossMinor) },
                { label: 'Tax withheld', align: 'num', render: (row) => plainMoney(row.taxWithheldMinor) },
                { label: 'Filed by', key: 'filedBy' },
                { label: 'Filed at', render: (row) => dateLabel(row.filedAt) },
            ],
            payeFilings,
            {
                empty: 'No PAYE filings',
                footer: {
                    Filing: `${qty(payeFilings.length)} ${payeFilings.length === 1 ? 'filing' : 'filings'}`,
                    Gross: plainMoney(payeFilings.reduce((sum, row) => sum + (row.grossMinor ?? 0), 0)),
                    'Tax withheld': plainMoney(payeFilings.reduce((sum, row) => sum + (row.taxWithheldMinor ?? 0), 0)),
                },
            },
        ));
        screen.append(payeFilingsPanel);

        const corporateFilingsPanel = panel('Corporate filings', {
            subtitle: `Corporate filings · ${qty(corporateFilings.length)} ${corporateFilings.length === 1 ? 'filing' : 'filings'}`,
        });
        corporateFilingsPanel.append(table(
            [
                { label: 'Filing', key: 'filingNo' },
                { label: 'Year', key: 'year' },
                { label: 'Revenue', align: 'num', render: (row) => plainMoney(row.revenueMinor) },
                { label: 'Expenses', align: 'num', render: (row) => plainMoney(row.expensesMinor) },
                { label: 'Taxable', align: 'num', render: (row) => plainMoney(row.taxableProfitMinor) },
                { label: 'Rate', align: 'num', render: (row) => `${(Number(row.taxRateBps ?? 0) / 100).toFixed(0)}%` },
                { label: 'Tax', align: 'num', render: (row) => plainMoney(row.taxMinor) },
                { label: 'Note', render: (row) => row.note ?? '—' },
            ],
            corporateFilings,
            {
                empty: 'No corporate filings',
                footer: {
                    Filing: `${qty(corporateFilings.length)} ${corporateFilings.length === 1 ? 'filing' : 'filings'}`,
                    Revenue: plainMoney(corporateFilings.reduce((sum, row) => sum + (row.revenueMinor ?? 0), 0)),
                    Expenses: plainMoney(corporateFilings.reduce((sum, row) => sum + (row.expensesMinor ?? 0), 0)),
                    Taxable: plainMoney(corporateFilings.reduce((sum, row) => sum + (row.taxableProfitMinor ?? 0), 0)),
                    Tax: plainMoney(corporateFilings.reduce((sum, row) => sum + (row.taxMinor ?? 0), 0)),
                },
            },
        ));
        screen.append(corporateFilingsPanel);

        screen.append(panel('Lock rule', {
            note: "PAYE comes from the posted payroll runs of the period; corporate tax comes from the year's profit — a filed return is locked",
        }));

        if (!canFile) {
            return screen;
        }
        const post = async (path, body) => {
            const init = { method: 'POST' };
            if (body !== undefined) {
                init.body = body;
            }
            await api(ctx, path, init);
            ctx.refresh();
        };

        const payeCard = panel('File PAYE');
        payeCard.append(collapsibleForm(
            'File a PAYE return',
            [
                { key: 'periodKey', label: 'Period key', required: true, value: periodKey },
            ],
            'File PAYE',
            (controls) => post(`/tax-breadth/paye?period=${encodeURIComponent(controls.periodKey.value.trim())}`),
            feedback,
        ));
        screen.append(payeCard);

        const corporateCard = panel('File corporate tax');
        corporateCard.append(collapsibleForm(
            'File a corporate tax return',
            [
                { key: 'year', label: 'Year', required: true, value: year },
                { key: 'taxRateBps', label: 'Rate (bps)', type: 'number', min: 0, max: 10000, step: '1', required: true, value: '2500' },
                { key: 'note', label: 'Note', placeholder: 'annual return' },
            ],
            'File corporate tax',
            (controls) => post('/tax-breadth/corporate', {
                year: controls.year.value.trim(),
                taxRateBps: Math.round(Number(controls.taxRateBps.value)),
                note: controls.note.value.trim() || null,
            }),
            feedback,
        ));
        screen.append(corporateCard);
        return screen;
    }

    const GUARDRAIL_STATUS_LABELS = {
        current: 'Current',
        scheduled: 'Scheduled',
        expired: 'Expired',
    };

    const PRICE_OVERRIDE_STATUS_LABELS = {
        pending: 'Pending',
        approved: 'Approved',
        rejected: 'Rejected',
    };

    async function renderPricingGuardrails(ctx) {
        const [guardrailData, overrideData] = await Promise.all([
            api(ctx, '/pricing/guardrails'),
            api(ctx, '/pricing/overrides'),
        ]);
        const guardrails = guardrailData.items ?? [];
        const overrides = overrideData.items ?? [];
        const guardrailTotal = guardrailData.total ?? guardrails.length;
        const current = guardrailData.current ?? 0;
        const overrideTotal = overrideData.total ?? overrides.length;
        const pending = overrideData.pending ?? 0;
        const scheduled = guardrails.filter((row) => row.status === 'scheduled').length;
        const expired = guardrails.filter((row) => row.status === 'expired').length;
        const approved = overrides.filter((row) => row.status === 'approved').length;
        const rejected = overrides.filter((row) => row.status === 'rejected').length;
        const canGuard = hasGrant(ctx, 'Configuration.PriceLists.Write');
        const canRequest = hasGrant(ctx, 'Dispatch.LoadOut.Write');
        const canDecide = hasGrant(ctx, 'Dispatch.CreditOverride.Decide');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Pricing guardrails · floors and overrides'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            {
                label: 'Guardrails',
                value: qty(guardrailTotal),
                note: `${qty(current)} current · ${qty(scheduled)} scheduled · ${qty(expired)} expired`,
            },
            {
                label: 'Overrides',
                value: qty(overrideTotal),
                note: `${qty(approved)} approved · ${qty(rejected)} rejected`,
            },
            {
                label: 'Pending',
                value: qty(pending),
                note: 'waits for a second actor',
            },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);

        const guardrailPanel = panel('Guardrails', {
            subtitle: 'Guardrails · price floors and ceilings',
        });
        guardrailPanel.append(table(
            [
                { label: 'Guardrail', key: 'guardrailNo' },
                { label: 'Product', key: 'productSku' },
                { label: 'Tier', key: 'customerTier' },
                { label: 'Scope', key: 'scope' },
                { label: 'Floor', align: 'num', render: (row) => plainMoney(row.floorMinor) },
                { label: 'Ceiling', align: 'num', render: (row) => plainMoney(row.ceilingMinor) },
                { label: 'From', render: (row) => dateLabel(row.effectiveFrom) },
                { label: 'To', render: (row) => (row.effectiveTo ? dateLabel(row.effectiveTo) : '—') },
                { label: 'Evidence', key: 'evidence' },
                {
                    label: 'Status',
                    render: (row) => GUARDRAIL_STATUS_LABELS[row.status] ?? (row.status ?? '—'),
                },
            ],
            guardrails,
            {
                empty: 'No guardrails',
                footer: {
                    guardrailNo: `${qty(guardrailTotal)} ${guardrailTotal === 1 ? 'guardrail' : 'guardrails'}`,
                    Status: `${qty(current)} current`,
                },
            },
        ));
        screen.append(guardrailPanel);

        const overridePanel = panel('Overrides', {
            subtitle: 'Overrides · requests that break a guardrail',
        });
        overridePanel.append(table(
            [
                { label: 'Override', key: 'overrideNo' },
                { label: 'Date', render: (row) => dateLabel(row.businessDate) },
                { label: 'Customer', render: (row) => row.customerName ?? row.customerCode ?? '—' },
                { label: 'Product', key: 'productSku' },
                { label: 'Proposed', align: 'num', render: (row) => plainMoney(row.proposedPriceMinor) },
                { label: 'Floor', align: 'num', render: (row) => plainMoney(row.floorMinor) },
                { label: 'Ceiling', align: 'num', render: (row) => plainMoney(row.ceilingMinor) },
                { label: 'Reason', key: 'reason' },
                {
                    label: 'Status',
                    render: (row) => PRICE_OVERRIDE_STATUS_LABELS[row.status] ?? (row.status ?? '—'),
                },
                { label: 'Decision', render: (row) => row.decisionNo ?? '—' },
                { label: 'By', render: (row) => row.decidedBy ?? '—' },
            ],
            overrides,
            {
                empty: 'No overrides',
                footer: {
                    overrideNo: `${qty(overrideTotal)} ${overrideTotal === 1 ? 'override' : 'overrides'}`,
                    Status: `${qty(approved)} approved`,
                },
            },
        ));
        screen.append(overridePanel);

        screen.append(panel('Floor rule', {
            note: 'A price below the floor or above the ceiling needs an override approved by another actor',
        }));
        screen.append(panel('Self-approval rule', {
            note: 'Same-actor approval is refused — the requester can never decide their own override',
        }));

        const post = async (path, body) => {
            await api(ctx, path, { method: 'POST', body });
            ctx.refresh();
        };
        if (canGuard) {
            const guardCard = panel('Record guardrail');
            guardCard.append(collapsibleForm(
                'Record a price guardrail',
                [
                    { key: 'productSku', label: 'Product SKU', required: true, placeholder: 'SACHET-500' },
                    { key: 'customerTier', label: 'Customer tier', required: true, placeholder: 'retail' },
                    { key: 'scope', label: 'Scope', required: true, placeholder: 'association' },
                    { key: 'floor', label: 'Floor · GH¢', type: 'number', min: 0, step: '0.01', required: true },
                    { key: 'ceiling', label: 'Ceiling · GH¢', type: 'number', min: 0, step: '0.01', required: true },
                    { key: 'effectiveFrom', label: 'Effective from', type: 'date', required: true, value: ctx.businessDate || '' },
                    { key: 'effectiveTo', label: 'Effective to', type: 'date' },
                    { key: 'evidence', label: 'Evidence', required: true, placeholder: 'association circular 12' },
                ],
                'Record guardrail',
                (controls) => post('/pricing/guardrails', {
                    productSku: controls.productSku.value.trim(),
                    customerTier: controls.customerTier.value.trim(),
                    scope: controls.scope.value.trim(),
                    floorMinor: moneyInput(controls, 'floor'),
                    ceilingMinor: moneyInput(controls, 'ceiling'),
                    effectiveFrom: controls.effectiveFrom.value,
                    effectiveTo: controls.effectiveTo.value || null,
                    evidence: controls.evidence.value.trim(),
                }),
                feedback,
            ));
            screen.append(guardCard);
        }
        if (canRequest) {
            const requestCard = panel('Request override');
            requestCard.append(collapsibleForm(
                'Request a price override',
                [
                    { key: 'businessDate', label: 'Business date', type: 'date', required: true, value: ctx.businessDate || '' },
                    { key: 'customerCode', label: 'Customer code', required: true, placeholder: 'C-01' },
                    { key: 'customerName', label: 'Customer name', required: true, placeholder: 'Maame Serwaa Provisions' },
                    { key: 'productSku', label: 'Product SKU', required: true, placeholder: 'SACHET-500' },
                    { key: 'customerTier', label: 'Customer tier', placeholder: 'retail' },
                    { key: 'scope', label: 'Scope', placeholder: 'association' },
                    { key: 'proposed', label: 'Proposed price · GH¢', type: 'number', min: 0.01, step: '0.01', required: true },
                    { key: 'reason', label: 'Reason', required: true, placeholder: 'market day promotion' },
                    { key: 'evidence', label: 'Evidence', required: true, placeholder: 'promo brief' },
                ],
                'Request override',
                (controls) => post('/pricing/overrides', {
                    businessDate: controls.businessDate.value,
                    customerCode: controls.customerCode.value.trim(),
                    customerName: controls.customerName.value.trim(),
                    productSku: controls.productSku.value.trim(),
                    customerTier: controls.customerTier.value.trim() || null,
                    scope: controls.scope.value.trim() || null,
                    proposedPriceMinor: moneyInput(controls, 'proposed'),
                    reason: controls.reason.value.trim(),
                    evidence: controls.evidence.value.trim(),
                }),
                feedback,
            ));
            screen.append(requestCard);
        }
        const waiting = overrides.filter((row) => row.status === 'pending');
        if (canDecide && waiting.length > 0) {
            const decideCard = panel('Decide override');
            decideCard.append(collapsibleForm(
                'Decide a price override',
                [
                    {
                        key: 'overrideNo',
                        label: 'Override',
                        type: 'select',
                        options: waiting.map((row) => [
                            row.overrideNo,
                            `${row.overrideNo} · ${row.customerName ?? row.customerCode} · ${plainMoney(row.proposedPriceMinor)}`,
                        ]),
                    },
                    {
                        key: 'outcome',
                        label: 'Outcome',
                        type: 'select',
                        options: [['Approved', 'Approved'], ['Rejected', 'Rejected']],
                    },
                    { key: 'note', label: 'Note', placeholder: 'approved for market day' },
                ],
                'Decide override',
                (controls) => post(
                    `/pricing/overrides/${encodeURIComponent(controls.overrideNo.value)}/decide`,
                    {
                        outcome: controls.outcome.value.toLowerCase(),
                        note: controls.note.value.trim() || null,
                    },
                ),
                feedback,
            ));
            screen.append(decideCard);
        }
        return screen;
    }

    const CONSIGNMENT_STATUS_LABELS = {
        open: 'Open',
        'part-settled': 'Part-settled',
        settled: 'Settled',
    };

    const CONSIGNMENT_KIND_LABELS = {
        send: 'Send',
        settle: 'Settle',
        return: 'Return',
    };

    const CONSIGNMENT_BUCKET_LABELS = {
        current: 'Current',
        '1-30': '1–30',
        '31-60': '31–60',
        '61-90': '61–90',
        over90: 'Over 90',
    };

    async function renderConsignments(ctx) {
        const [listData, agingData] = await Promise.all([
            api(ctx, '/consignments'),
            api(ctx, '/consignments/aging'),
        ]);
        const items = listData.items ?? [];
        const aging = agingData.rows ?? [];
        const canWrite = hasGrant(ctx, 'Dispatch.LoadOut.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Consignments · distributor stock · settlement · returns'));
        screen.append(toolbar(ctx, { date: false }));
        const customers = new Set(items.map((row) => row.customerCode)).size;
        const batches = new Set(items.map((row) => row.batchCode)).size;
        const sent = items.reduce((sum, row) => sum + (row.quantitySent ?? 0), 0);
        const sold = items.reduce((sum, row) => sum + (row.quantitySold ?? 0), 0);
        const returned = items.reduce((sum, row) => sum + (row.quantityReturned ?? 0), 0);
        screen.append(stats([
            {
                label: 'Consignments',
                value: qty(listData.total ?? items.length),
                note: `${qty(customers)} customer · ${qty(batches)} batch`,
            },
            {
                label: 'Bags out',
                value: qty(listData.openQuantity),
                note: `${qty(sent)} sent · ${qty(sold)} sold · ${qty(returned)} returned`,
            },
            {
                label: 'Value outstanding',
                value: plainMoney(listData.valueOutstandingMinor),
                note: 'open bags × unit price',
            },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);

        const listPanel = panel('Consignments');
        listPanel.append(table(
            [
                { label: 'Consignment', key: 'consignmentNo' },
                { label: 'Customer', render: (row) => row.customerName ?? row.customerCode ?? '—' },
                { label: 'Date', render: (row) => dateLabel(row.businessDate) },
                { label: 'Sent', align: 'num', render: (row) => qty(row.quantitySent) },
                { label: 'Sold', align: 'num', render: (row) => qty(row.quantitySold) },
                { label: 'Returned', align: 'num', render: (row) => qty(row.quantityReturned) },
                { label: 'Out', align: 'num', render: (row) => qty(row.quantityOutstanding) },
                { label: 'Value', align: 'num', render: (row) => plainMoney(row.valueOutstandingMinor) },
                { label: 'Due', render: (row) => (row.dueDate ? dateLabel(row.dueDate) : '—') },
                {
                    label: 'Status',
                    render: (row) => stateChip(
                        CONSIGNMENT_STATUS_LABELS[row.status] ?? (row.status ?? '—'), 'neutral'),
                },
            ],
            items,
            {
                empty: 'No consignments',
                footer: {
                    consignmentNo: `${qty(listData.total ?? items.length)} ${(listData.total ?? items.length) === 1 ? 'consignment' : 'consignments'}`,
                    Sent: qty(sent),
                    Sold: qty(sold),
                    Returned: qty(returned),
                    Out: qty(listData.openQuantity),
                    Value: plainMoney(listData.valueOutstandingMinor),
                },
            },
        ));
        screen.append(listPanel);

        const agingPanel = panel('Aging', {
            subtitle: `Aging · as of ${dateLabel(agingData.asOfDate)}`,
        });
        agingPanel.append(table(
            [
                { label: 'Consignment', key: 'consignmentNo' },
                { label: 'Customer', render: (row) => row.customerName ?? row.customerCode ?? '—' },
                { label: 'Due', render: (row) => dateLabel(row.dueDate) },
                { label: 'Days past due', align: 'num', render: (row) => qty(row.daysOutstanding) },
                { label: 'Bags', align: 'num', render: (row) => qty(row.quantityOutstanding) },
                { label: 'Value', align: 'num', render: (row) => plainMoney(row.valueOutstandingMinor) },
                {
                    label: 'Bucket',
                    render: (row) => CONSIGNMENT_BUCKET_LABELS[row.bucket] ?? (row.bucket ?? '—'),
                },
            ],
            aging,
            {
                empty: 'Nothing outstanding',
                footer: {
                    consignmentNo: `${qty(aging.length)} open`,
                    Bags: qty(agingData.totalQuantity),
                    Value: plainMoney(agingData.totalValueMinor),
                },
            },
        ));
        screen.append(agingPanel);

        const focus = items[0];
        if (focus && (focus.movements ?? []).length > 0) {
            const movementPanel = panel('Movements', {
                subtitle: `Movements · ${focus.consignmentNo}`,
            });
            movementPanel.append(table(
                [
                    {
                        label: 'Kind',
                        render: (row) => CONSIGNMENT_KIND_LABELS[row.kind] ?? (row.kind ?? '—'),
                    },
                    { label: 'Date', render: (row) => dateLabel(row.businessDate) },
                    { label: 'Bags', align: 'num', render: (row) => qty(row.quantity) },
                    { label: 'Document', render: (row) => row.docNo ?? '—' },
                    { label: 'Evidence', key: 'evidence' },
                    { label: 'By', key: 'createdBy' },
                ],
                focus.movements,
                { empty: 'No movements' },
            ));
            screen.append(movementPanel);
        }

        if (!canWrite) {
            return screen;
        }
        const send = async (body) => {
            await api(ctx, '/consignments', { method: 'POST', body });
            ctx.refresh();
        };
        const act = async (path, body) => {
            await api(ctx, `/consignments/${path}`, { method: 'POST', body });
            ctx.refresh();
        };
        const businessDateField = {
            key: 'businessDate',
            label: 'Business date',
            type: 'date',
            required: true,
            value: ctx.businessDate || '',
        };

        const sendCard = panel('Send consignment');
        sendCard.append(collapsibleForm(
            'Send bags on consignment',
            [
                businessDateField,
                { key: 'customerCode', label: 'Customer code', required: true, placeholder: 'C-CONS' },
                { key: 'customerName', label: 'Customer name', required: true, placeholder: 'Adenta Distributor' },
                { key: 'productSku', label: 'Product SKU', required: true, placeholder: 'SACHET-BAG' },
                { key: 'batchCode', label: 'Batch code', required: true, placeholder: 'B-CONS-01' },
                { key: 'quantity', label: 'Quantity · bags', type: 'number', min: 1, step: '1', required: true },
                { key: 'unitPrice', label: 'Unit price · GH¢', type: 'number', min: 0.01, step: '0.01', required: true },
                { key: 'dueDays', label: 'Due days', type: 'number', min: 0, step: '1', required: true },
                { key: 'evidence', label: 'Evidence', required: true, placeholder: 'consignment note 01' },
            ],
            'Send consignment',
            (controls) => send({
                businessDate: controls.businessDate.value,
                customerCode: controls.customerCode.value.trim(),
                customerName: controls.customerName.value.trim(),
                productSku: controls.productSku.value.trim(),
                batchCode: controls.batchCode.value.trim(),
                quantity: Math.round(Number(controls.quantity.value)),
                unitPriceMinor: moneyInput(controls, 'unitPrice'),
                settlementDueDays: Math.round(Number(controls.dueDays.value)),
                evidence: controls.evidence.value.trim(),
            }),
            feedback,
        ));
        screen.append(sendCard);

        if (items.length > 0) {
            const options = items.map((row) => [
                row.consignmentNo,
                `${row.consignmentNo} · ${row.customerName ?? row.customerCode}`,
            ]);
            const settleCard = panel('Settle consignment');
            settleCard.append(collapsibleForm(
                'Settle bags sold',
                [
                    { key: 'consignmentNo', label: 'Consignment', type: 'select', options },
                    businessDateField,
                    { key: 'quantity', label: 'Quantity · bags', type: 'number', min: 1, step: '1', required: true },
                    { key: 'unitPrice', label: 'Unit price · GH¢', type: 'number', min: 0, step: '0.01' },
                    { key: 'evidence', label: 'Evidence', required: true, placeholder: '6 bags sold' },
                    { key: 'reference', label: 'Reference', placeholder: '—' },
                ],
                'Settle consignment',
                (controls) => act(`${encodeURIComponent(controls.consignmentNo.value)}/settle`, {
                    businessDate: controls.businessDate.value,
                    quantity: Math.round(Number(controls.quantity.value)),
                    unitPriceMinor: moneyInput(controls, 'unitPrice'),
                    evidence: controls.evidence.value.trim(),
                    reference: controls.reference.value.trim(),
                }),
                feedback,
            ));
            screen.append(settleCard);

            const returnCard = panel('Return from consignment');
            returnCard.append(collapsibleForm(
                'Return unsold bags',
                [
                    { key: 'consignmentNo', label: 'Consignment', type: 'select', options },
                    businessDateField,
                    { key: 'quantity', label: 'Quantity · bags', type: 'number', min: 1, step: '1', required: true },
                    { key: 'evidence', label: 'Evidence', required: true, placeholder: '4 unsold returned' },
                    { key: 'reference', label: 'Reference', placeholder: '—' },
                ],
                'Return bags',
                (controls) => act(`${encodeURIComponent(controls.consignmentNo.value)}/return`, {
                    businessDate: controls.businessDate.value,
                    quantity: Math.round(Number(controls.quantity.value)),
                    evidence: controls.evidence.value.trim(),
                    reference: controls.reference.value.trim(),
                }),
                feedback,
            ));
            screen.append(returnCard);
        }
        return screen;
    }

    const RETURNABLE_KIND_LABELS = {
        collect: 'Collect',
        return: 'Return',
    };

    async function renderReturnables(ctx) {
        const data = await api(ctx, '/returnables');
        const custody = data.custody ?? [];
        const movements = data.movements ?? [];
        const canWrite = hasGrant(ctx, 'Cash.CashBook.Write');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Returnables · returnable containers · customer deposits'));
        screen.append(toolbar(ctx, { date: false }));
        const customers = new Set(custody.map((row) => row.customerCode)).size;
        const kinds = new Set(custody.map((row) => row.containerKind)).size;
        const held = custody.reduce((sum, row) => sum + (row.quantityWithCustomer ?? 0), 0);
        const singleKind = kinds === 1 ? (custody[0]?.containerKind ?? null) : null;
        const collected = movements.filter((row) => row.kind === 'collect').length;
        const returned = movements.filter((row) => row.kind === 'return').length;
        const missing = movements.reduce((sum, row) => sum + (row.missingQuantity ?? 0), 0);
        const change = movements.reduce((sum, row) => sum + (row.depositChangeMinor ?? 0), 0);
        const refunded = movements.reduce((sum, row) => sum + (row.refundMinor ?? 0), 0);
        const forfeited = movements.reduce((sum, row) => sum + (row.forfeitMinor ?? 0), 0);
        screen.append(stats([
            {
                label: 'Containers with customers',
                value: qty(data.containersWithCustomers),
                note: `${qty(customers)} customer · ${qty(kinds)} container kind`,
            },
            {
                label: 'Deposit held',
                value: plainMoney(data.depositHeldMinor),
                note: `${qty(held)} ${singleKind ?? 'containers'} · customer liability`,
            },
            {
                label: 'Entries',
                value: qty(movements.length),
                note: `${qty(collected)} collect · ${qty(returned)} return`,
            },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);

        const custodyPanel = panel('Custody', {
            subtitle: 'Custody · containers with customers',
        });
        custodyPanel.append(table(
            [
                { label: 'Customer', render: (row) => row.customerName ?? row.customerCode ?? '—' },
                { label: 'Product', render: (row) => row.productName ?? row.productSku ?? '—' },
                { label: 'Container', key: 'containerKind' },
                { label: 'With customer', align: 'num', render: (row) => qty(row.quantityWithCustomer) },
                { label: 'Deposit held', align: 'num', render: (row) => plainMoney(row.depositHeldMinor) },
            ],
            custody,
            {
                empty: 'No containers with customers',
                footer: {
                    Customer: `${qty(customers)} customer${customers === 1 ? '' : 's'}`,
                    'With customer': qty(held),
                    'Deposit held': plainMoney(data.depositHeldMinor),
                },
            },
        ));
        screen.append(custodyPanel);

        const ledgerPanel = panel('Ledger', {
            subtitle: 'Ledger · deposits collected, refunded, forfeited',
        });
        ledgerPanel.append(table(
            [
                { label: 'Entry', key: 'entryNo' },
                { label: 'Kind', render: (row) => RETURNABLE_KIND_LABELS[row.kind] ?? (row.kind ?? '—') },
                { label: 'Date', render: (row) => dateLabel(row.businessDate) },
                { label: 'Customer', render: (row) => row.customerName ?? row.customerCode ?? '—' },
                { label: 'Container', key: 'containerKind' },
                { label: 'Qty', align: 'num', render: (row) => qty(row.quantity) },
                { label: 'Missing', align: 'num', render: (row) => (row.missingQuantity ? qty(row.missingQuantity) : '—') },
                { label: 'Deposit change', align: 'num', render: (row) => plainMoney(row.depositChangeMinor) },
                { label: 'Refund', align: 'num', render: (row) => (row.refundMinor ? plainMoney(row.refundMinor) : '—') },
                { label: 'Forfeit', align: 'num', render: (row) => (row.forfeitMinor ? plainMoney(row.forfeitMinor) : '—') },
                { label: 'Movement', render: (row) => row.movementNo ?? row.refundMovementNo ?? '—' },
            ],
            movements,
            {
                empty: 'No returnable movements',
                footer: {
                    Entry: `${qty(movements.length)} ${movements.length === 1 ? 'entry' : 'entries'}`,
                    Missing: qty(missing),
                    'Deposit change': plainMoney(change),
                    Refund: plainMoney(refunded),
                    Forfeit: plainMoney(forfeited),
                },
            },
        ));
        screen.append(ledgerPanel);

        screen.append(panel('Ledger rules', {
            note: 'Deposits are cash against a customer-deposit liability; a return refunds or forfeits them and never nets against receivables',
        }));
        screen.append(panel('Sachet line', {
            note: 'A sachet-only line never enters this ledger · a collect on a non-returnable line is refused',
        }));

        if (!canWrite) {
            return screen;
        }
        const businessDateField = {
            key: 'businessDate',
            label: 'Business date',
            type: 'date',
            required: true,
            value: ctx.businessDate || '',
        };
        const accountField = {
            key: 'accountCode',
            label: 'Account code',
            required: true,
            placeholder: 'CASH-01',
        };

        const collectCard = panel('Collect deposit');
        collectCard.append(collapsibleForm(
            'Collect a container deposit',
            [
                businessDateField,
                { key: 'customerCode', label: 'Customer code', required: true, placeholder: 'C-10' },
                { key: 'customerName', label: 'Customer name', required: true, placeholder: 'Ashaiman Lorry Station Kiosk #4' },
                { key: 'productSku', label: 'Product SKU', required: true, placeholder: 'DISP-19L' },
                { key: 'containerKind', label: 'Container kind', required: true, placeholder: 'bottle' },
                { key: 'quantity', label: 'Quantity', type: 'number', min: 1, step: '1', required: true },
                { key: 'deposit', label: 'Deposit · GH¢', type: 'number', min: 0.01, step: '0.01', required: true },
                accountField,
                { key: 'reference', label: 'Reference', placeholder: 'DEP-20-01' },
                { key: 'evidence', label: 'Evidence', required: true, placeholder: '10 bottles signed out' },
            ],
            'Collect deposit',
            async (controls) => {
                await api(ctx, '/returnables/deposits', {
                    method: 'POST',
                    body: {
                        businessDate: controls.businessDate.value,
                        customerCode: controls.customerCode.value.trim(),
                        customerName: controls.customerName.value.trim(),
                        productSku: controls.productSku.value.trim(),
                        containerKind: controls.containerKind.value.trim(),
                        quantity: Math.round(Number(controls.quantity.value)),
                        depositMinor: moneyInput(controls, 'deposit'),
                        accountCode: controls.accountCode.value.trim(),
                        reference: controls.reference.value.trim(),
                        evidence: controls.evidence.value.trim(),
                    },
                });
                ctx.refresh();
            },
            feedback,
        ));
        screen.append(collectCard);

        const returnCard = panel('Return containers');
        returnCard.append(collapsibleForm(
            'Return containers · refund or forfeit the deposit',
            [
                businessDateField,
                { key: 'customerCode', label: 'Customer code', required: true, placeholder: 'C-10' },
                { key: 'productSku', label: 'Product SKU', required: true, placeholder: 'DISP-19L' },
                { key: 'containerKind', label: 'Container kind', required: true, placeholder: 'bottle' },
                { key: 'quantity', label: 'Quantity', type: 'number', min: 0, step: '1', required: true },
                { key: 'missingQuantity', label: 'Missing quantity', type: 'number', min: 0, step: '1' },
                { key: 'refund', label: 'Refund · GH¢', type: 'number', min: 0, step: '0.01' },
                accountField,
                { key: 'reference', label: 'Reference', placeholder: 'RET-20-01' },
                { key: 'evidence', label: 'Evidence', required: true, placeholder: '6 returned, 2 missing' },
            ],
            'Return containers',
            async (controls) => {
                await api(ctx, '/returnables/returns', {
                    method: 'POST',
                    body: {
                        businessDate: controls.businessDate.value,
                        customerCode: controls.customerCode.value.trim(),
                        productSku: controls.productSku.value.trim(),
                        containerKind: controls.containerKind.value.trim(),
                        quantity: Math.round(Number(controls.quantity.value)),
                        missingQuantity: Math.round(Number(controls.missingQuantity.value || 0)),
                        refundMinor: controls.refund.value ? moneyInput(controls, 'refund') : 0,
                        accountCode: controls.accountCode.value.trim(),
                        reference: controls.reference.value.trim(),
                        evidence: controls.evidence.value.trim(),
                    },
                });
                ctx.refresh();
            },
            feedback,
        ));
        screen.append(returnCard);
        return screen;
    }

    async function renderDevices(ctx) {
        const data = await api(ctx, '/dispatch/devices');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Devices · rider handsets · wipe'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Devices', value: qty(data.total ?? (data.items ?? []).length) },
            { label: 'Active', value: qty(data.active) },
            { label: 'Revoked', value: qty(data.revoked) },
            { label: 'Wiped', value: qty(data.wiped) },
        ]));
        const feedback = feedbackBox();
        screen.append(feedback);
        const devicePanel = panel('Devices');
        devicePanel.append(table(
            [
                { label: 'Device', key: 'deviceId' },
                { label: 'Rider', key: 'riderName' },
                { label: 'Label', key: 'label' },
                { label: 'Platform', key: 'platform' },
                { label: 'Version', key: 'appVersion' },
                { label: 'State', render: (row) => stateChip(row.stateLabel ?? row.status ?? '—', row.status === 'active' ? 'neutral' : 'warning') },
                { label: 'Last seen', render: (row) => row.lastSeenLabel ?? '—' },
                {
                    label: 'Action',
                    render: (row) => {
                        if (row.status !== 'active') {
                            return el('span', 'muted-text', '—');
                        }
                        const revoke = button('Revoke', 'btn', () => {});
                        revoke.addEventListener('click', actionRunner(revoke, feedback, async () => {
                            await api(ctx, `/dispatch/devices/${encodeURIComponent(row.deviceId)}/revoke`, { method: 'POST' });
                            ctx.refresh();
                        }));
                        return revoke;
                    },
                },
            ],
            data.items ?? [],
            { empty: 'No devices' },
        ));
        screen.append(devicePanel);
        return screen;
    }

    // CHIGA-D-156 (BO-02): the six shop states, the trade's words for them
    // and the reason codes every access removal carries.
    const PLATFORM_LIFECYCLE = [
        ['active', 'Active'],
        ['grace', 'Grace'],
        ['restricted', 'Restricted'],
        ['suspended', 'Suspended'],
        ['canceled', 'Canceled'],
        ['closed', 'Closed'],
    ];

    const PLATFORM_STATE_LABELS = {
        active: 'Active',
        grace: 'Grace period',
        restricted: 'Restricted · read only',
        suspended: 'Suspended',
        canceled: 'Canceled',
        closed: 'Closed',
    };

    const PLATFORM_REASON_CODES = [
        ['invoice_overdue', 'Invoice overdue'],
        ['abuse', 'Abuse'],
        ['legal', 'Legal'],
        ['security', 'Security'],
        ['owner_request', 'Owner request'],
    ];

    const PLATFORM_OPERATOR_ROLES = [
        ['owner', 'Owner'],
        ['billing', 'Billing'],
        ['engineer', 'Engineer'],
        ['support', 'Support'],
    ];

    function platformOperatorRoleLabel(role) {
        return PLATFORM_OPERATOR_ROLES.find(([key]) => key === role)?.[1]
            ?? (role ? role[0].toUpperCase() + role.slice(1) : 'Owner');
    }

    const PLATFORM_APPROVAL_ACTIONS = {
        'tenant.suspend': 'Suspend',
        'tenant.cancel': 'Cancel',
    };

    const PLATFORM_APPROVAL_STATES = {
        pending: 'Pending',
        approved: 'Approved',
        declined: 'Declined',
        used: 'Used',
        expired: 'Expired',
    };

    function platformTenantLifecycle(row) {
        if (row?.lifecycle) {
            return row.lifecycle;
        }
        return row?.suspended === true ? 'suspended' : 'active';
    }

    function platformTenantState(row) {
        if (row?.lifecycleLabel) {
            return row.lifecycleLabel;
        }
        return PLATFORM_STATE_LABELS[platformTenantLifecycle(row)] ?? 'Active';
    }

    function platformLifecycleTone(state) {
        return state === 'active' ? 'neutral' : 'warning';
    }

    function platformLifecycleCounts(rows) {
        const counts = {};
        for (const [key] of PLATFORM_LIFECYCLE) {
            counts[key] = 0;
        }
        for (const row of rows) {
            const key = platformTenantLifecycle(row);
            counts[key] = (counts[key] ?? 0) + 1;
        }
        return counts;
    }

    function platformLifecycleSummary(rows) {
        const counts = platformLifecycleCounts(rows);
        const parts = [];
        for (const [key] of PLATFORM_LIFECYCLE) {
            if ((counts[key] ?? 0) > 0) {
                parts.push(`${qty(counts[key])} ${key}`);
            }
        }
        return parts.join(' · ');
    }

    function platformApprovalActionLabel(action) {
        return PLATFORM_APPROVAL_ACTIONS[action] ?? action ?? '—';
    }

    function platformApprovalStateLabel(state) {
        return PLATFORM_APPROVAL_STATES[state] ?? state ?? '—';
    }

    function platformTenantDate(value) {
        return value ? dateLabel(value) : '—';
    }

    // The moves the transition table allows from each state (CHIGA-D-156).
    function platformLifecycleMoves(state) {
        const suspend = {
            key: 'suspend',
            label: 'Suspend shop',
            request: 'Suspension',
            approval: true,
            reason: true,
        };
        const cancel = {
            key: 'cancel',
            label: 'Cancel shop',
            request: 'Cancellation',
            approval: true,
            reason: true,
            closeOn: true,
        };
        if (state === 'active') {
            return [
                { key: 'grace', label: 'Start grace', graceEnds: true },
                suspend,
                cancel,
            ];
        }
        if (state === 'grace') {
            return [
                { key: 'restrict', label: 'Restrict shop', request: 'Restriction', reason: true },
                suspend,
                cancel,
                { key: 'resume', label: 'Resume shop' },
            ];
        }
        if (state === 'restricted') {
            return [suspend, cancel, { key: 'resume', label: 'Resume shop' }];
        }
        if (state === 'suspended') {
            return [{ key: 'resume', label: 'Resume shop' }, cancel];
        }
        if (state === 'canceled') {
            return [
                { key: 'resume', label: 'Reactivate shop' },
                { key: 'close', label: 'Close shop' },
            ];
        }
        return [];
    }

    function platformLifecycleForm(move, data, ctx, feedback, refresh) {
        const form = detailsForm(move.label, move.label, feedback, async (controls) => {
            const body = {};
            if (controls.approvalNo !== undefined) {
                body.approvalNo = controls.approvalNo.value.trim();
            }
            if (controls.reasonCode !== undefined) {
                body.reasonCode = controls.reasonCode.value;
            }
            if (controls.graceEndsOn !== undefined) {
                body.graceEndsOn = controls.graceEndsOn.value.trim();
            }
            if (controls.closeOn !== undefined) {
                body.closeOn = controls.closeOn.value.trim();
            }
            if (controls.invoiceNo !== undefined) {
                body.invoiceNo = controls.invoiceNo.value.trim();
            }
            if (controls.note !== undefined) {
                body.note = controls.note.value.trim();
            }
            await platformApi(`/tenants/${encodeURIComponent(data.tenant)}/${move.key}`, {
                method: 'POST',
                csrf: ctx.platformCsrf,
                body,
            });
            await refresh();
        });
        if (move.approval) {
            form.field({ key: 'approvalNo', label: 'Approval', placeholder: 'AP-0001' });
        }
        if (move.reason) {
            form.field({
                key: 'reasonCode',
                label: 'Reason code',
                type: 'select',
                options: PLATFORM_REASON_CODES,
                value: 'invoice_overdue',
            });
        }
        if (move.graceEnds) {
            form.field({ key: 'graceEndsOn', label: 'Grace ends on', placeholder: '2027-01-12' });
        }
        if (move.closeOn) {
            form.field({ key: 'closeOn', label: 'Closes on', placeholder: '2027-01-24' });
        }
        if (move.key !== 'resume' && move.key !== 'close') {
            form.field({ key: 'invoiceNo', label: 'Shop bill', placeholder: 'SB-0001' });
            form.field({ key: 'note', label: 'Note', placeholder: 'Optional' });
        }
        return form.details;
    }

    async function openPlatformTenant(ctx, tenant, host, feedback, reload) {
        host.replaceChildren(loadingNote());
        let data;
        try {
            data = await platformApi(`/tenants/${encodeURIComponent(tenant)}`);
        } catch (error) {
            host.replaceChildren(el('p', 'empty-state', errorMessage(error)));
            return;
        }
        const state = platformTenantLifecycle(data);
        const stateLabel = platformTenantState(data);
        const refresh = async () => {
            await reload();
            await openPlatformTenant(ctx, tenant, host, feedback, reload);
        };

        const shopPanel = panel(`Shop · ${data.name || data.tenant}`, {
            subtitle: `Platform registry · ${data.tenant} · ${stateLabel}`,
            chip: stateChip(`${stateLabel} · plan ${data.plan || 'standard'}`),
            actions: button('Close', 'btn', () => {
                host.replaceChildren();
                void reload();
            }),
        });
        shopPanel.append(kv([
            { label: 'Trading name', value: data.name || '—' },
            { label: 'Shop code', value: data.tenant || '—' },
            { label: 'Plan', value: data.plan || '—' },
            {
                label: 'Owner',
                value: data.ownerName || data.ownerEmail
                    ? `${data.ownerName || '—'} · ${data.ownerEmail || '—'}`
                    : '—',
            },
            { label: 'Opened', value: platformTenantDate(data.createdAt) },
            { label: 'Last change', value: platformTenantDate(data.updatedAt) },
        ]));

        const statePanel = panel('Shop state', {
            note: 'Writes refused in Restricted and Suspended · reads and export stay',
        });
        statePanel.append(kv([
            {
                label: 'State',
                value: data.lifecycleSince
                    ? `${stateLabel} · since ${platformTenantDate(data.lifecycleSince)}`
                    : stateLabel,
            },
            { label: 'Reason code', value: data.lifecycleReason || '—' },
            { label: 'Shop bill', value: data.lifecycleInvoice || '—' },
            { label: 'Grace ends', value: data.graceEndsOn ? platformTenantDate(data.graceEndsOn) : '—' },
            { label: 'Closes', value: data.closeOn ? platformTenantDate(data.closeOn) : '—' },
        ]));

        const moves = platformLifecycleMoves(state);
        const nodes = [shopPanel, statePanel];
        if (moves.length > 0) {
            const actionPanel = panel('Shop state actions', {
                note: 'No shop state deletes or edits a ledger row · every move writes the shop audit trail',
            });
            for (const move of moves) {
                actionPanel.append(platformLifecycleForm(move, data, ctx, feedback, refresh));
            }
            nodes.push(actionPanel);
        }
        const requests = moves.filter((move) => move.approval);
        if (requests.length > 0) {
            const requestPanel = panel('Two-operator approval', {
                note: 'A second operator approves the request before the move applies',
            });
            for (const move of requests) {
                requestPanel.append(collapsibleForm(
                    `Request ${move.request.toLowerCase()} approval`,
                    [{ key: 'reason', label: 'Reason', placeholder: 'Why the shop state changes' }],
                    'Request approval',
                    async (controls) => {
                        const result = await platformApi('/approvals', {
                            method: 'POST',
                            csrf: ctx.platformCsrf,
                            body: {
                                action: `tenant.${move.key}`,
                                subject: data.tenant,
                                reason: controls.reason.value.trim(),
                            },
                        });
                        feedback.hidden = false;
                        feedback.replaceChildren(el(
                            'span',
                            'message-text',
                            `Approval ${result?.approvalNo ?? ''} requested · a second operator decides`,
                        ));
                        await refresh();
                    },
                    feedback,
                ));
            }
            nodes.push(requestPanel);
        }
        const actions = el('div', 'action-row');
        actions.append(button('Edit shop', 'btn btn-primary', () => {
            openPlatformTenantEdit(ctx, data, host, feedback, refresh);
        }));
        const refreshShop = button('Refresh shop', 'btn', () => {});
        refreshShop.addEventListener('click', actionRunner(refreshShop, feedback, async () => {
            await platformApi(`/tenants/${encodeURIComponent(data.tenant)}/refresh`, {
                method: 'POST',
                csrf: ctx.platformCsrf,
            });
            await refresh();
        }));
        actions.append(refreshShop);
        nodes.push(actions);
        host.replaceChildren(...nodes);
    }

    function openPlatformTenantEdit(ctx, data, host, feedback, reopen) {
        const node = panel('Edit shop', {
            subtitle: `Platform registry · ${data.tenant} · draft`,
            chip: stateChip('Draft · nothing posted'),
        });
        node.append(kv([
            { label: 'Shop code', value: data.tenant || '—' },
            { label: 'State', value: platformTenantState(data) },
        ]));
        const form = detailsForm('Edit shop', 'Save changes', feedback, async (controls) => {
            await platformApi(`/tenants/${encodeURIComponent(data.tenant)}`, {
                method: 'PUT',
                csrf: ctx.platformCsrf,
                body: {
                    name: controls.name.value.trim(),
                    plan: controls.plan.value.trim(),
                },
            });
            await reopen();
        });
        form.field({ key: 'name', label: 'Trading name', value: data.name || '' });
        form.field({ key: 'plan', label: 'Plan', value: data.plan || 'standard' });
        form.form.append(button('Cancel', 'btn', () => { void reopen(); }));
        node.append(form.details);
        node.append(el('p', 'panel-note', 'Shop code and shop state are not edited here · the shop state has its own actions'));
        host.replaceChildren(node);
    }

    async function renderPlatformTenants(ctx) {
        const state = { search: '', filter: 'all' };
        let rows = [];
        let approvals = [];
        let approvalsError = false;
        let attempts = [];
        let attemptsError = false;
        const screen = el('div', 'screen');
        const feedback = feedbackBox();
        const host = el('div', 'statement-host');
        const listHost = el('div');
        const approvalsHost = el('div');
        const attemptsHost = el('div');

        const searchForm = el('form', 'toolbar-search');
        const searchInput = el('input', 'search-input');
        searchInput.type = 'search';
        searchInput.placeholder = 'Search shop, code or plan';
        searchInput.setAttribute('aria-label', 'Search shop, code or plan');
        const searchButton = el('button', 'btn', 'Search');
        searchButton.type = 'submit';
        searchForm.append(searchInput, searchButton);
        searchForm.addEventListener('submit', (event) => {
            event.preventDefault();
            state.search = searchInput.value.trim().toLowerCase();
            drawList();
        });
        searchInput.addEventListener('input', () => {
            state.search = searchInput.value.trim().toLowerCase();
            drawList();
        });

        const filterRow = el('div', 'filter-chips');

        const matches = (row) => {
            const haystack = `${row.name ?? ''} ${row.tenant ?? ''} ${row.plan ?? ''} ${row.ownerName ?? ''}`.toLowerCase();
            const bySearch = !state.search || haystack.includes(state.search);
            const byFilter = state.filter === 'all' || platformTenantLifecycle(row) === state.filter;
            return bySearch && byFilter;
        };

        const drawList = () => {
            const counts = platformLifecycleCounts(rows);
            filterRow.replaceChildren();
            const chips = [['all', 'All', rows.length]];
            for (const [key, label] of PLATFORM_LIFECYCLE) {
                chips.push([key, label, counts[key] ?? 0]);
            }
            for (const [key, label, count] of chips) {
                const chip = button(
                    `${label} ${qty(count)}`,
                    `filter-chip${state.filter === key ? ' filter-chip-active' : ''}`,
                    () => {
                        state.filter = key;
                        drawList();
                    },
                );
                chip.setAttribute('aria-pressed', state.filter === key ? 'true' : 'false');
                filterRow.append(chip);
            }
            const shown = rows.filter(matches);
            const listPanel = panel('Shops', {
                note: 'Writes refused in Restricted and Suspended · reads and export stay',
            });
            listPanel.append(table(
                [
                    {
                        label: 'Shop',
                        render: (row) => button(row.name || row.tenant || '—', 'btn', () => {
                            void openPlatformTenant(ctx, row.tenant, host, feedback, loadList);
                        }),
                    },
                    { label: 'Shop code', key: 'tenant' },
                    { label: 'Plan', key: 'plan' },
                    {
                        label: 'State',
                        render: (row) => stateChip(
                            platformTenantState(row),
                            platformLifecycleTone(platformTenantLifecycle(row)),
                        ),
                    },
                    { label: 'Owner', render: (row) => row.ownerName || '—' },
                    { label: 'Modified', render: (row) => platformTenantDate(row.updatedAt) },
                ],
                shown,
                {
                    empty: 'No shops match the search',
                    footer: {
                        Shop: `${qty(shown.length)} ${shown.length === 1 ? 'shop' : 'shops'}`,
                        State: platformLifecycleSummary(shown),
                    },
                },
            ));
            listHost.replaceChildren(listPanel);
        };

        const drawApprovals = () => {
            const pending = approvals.filter((row) => row.state === 'pending').length;
            const approvalPanel = panel('Approvals', {
                note: 'Suspend and cancel wait for a second operator · each approval lasts 30 minutes',
            });
            approvalPanel.append(table(
                [
                    { label: 'Approval', key: 'approvalNo' },
                    { label: 'Action', render: (row) => platformApprovalActionLabel(row.action) },
                    { label: 'Shop', key: 'subject' },
                    { label: 'Requested by', key: 'requestedBy' },
                    {
                        label: 'State',
                        render: (row) => stateChip(
                            platformApprovalStateLabel(row.state),
                            row.state === 'pending' ? 'warning' : 'neutral',
                        ),
                    },
                    {
                        label: 'Decide',
                        render: (row) => {
                            if (row.state !== 'pending') {
                                return el('span', 'muted-text', '—');
                            }
                            const cell = el('div', 'action-row');
                            for (const [decision, label] of [['approve', 'Approve'], ['decline', 'Decline']]) {
                                const decide = button(label, 'btn', () => {});
                                decide.addEventListener('click', actionRunner(decide, feedback, async () => {
                                    await platformApi(`/approvals/${encodeURIComponent(row.approvalNo)}/decide`, {
                                        method: 'POST',
                                        csrf: ctx.platformCsrf,
                                        body: { decision: decision },
                                    });
                                    await loadList();
                                }));
                                cell.append(decide);
                            }
                            return cell;
                        },
                    },
                ],
                approvals,
                {
                    empty: approvalsError ? 'Approvals · unreadable' : 'No approvals',
                    footer: {
                        Approval: `${qty(approvals.length)} ${approvals.length === 1 ? 'approval' : 'approvals'}`,
                        State: pending > 0 ? `${qty(pending)} pending` : '',
                    },
                },
            ));
            approvalsHost.replaceChildren(approvalPanel);
        };

        const drawAttempts = () => {
            const waiting = attempts.filter((row) => row.stateLabel === 'Waiting').length;
            const attemptPanel = panel('Setup attempts', {
                note: 'Code requested · shop not opened',
            });
            attemptPanel.append(table(
                [
                    { label: 'Email', key: 'maskedEmail' },
                    { label: 'Trading name', render: (row) => row.shopName || '—' },
                    { label: 'Code sent', render: (row) => platformTenantDate(row.lastCodeAt) },
                    { label: 'Codes sent', align: 'num', render: (row) => qty(row.codeSends ?? 0) },
                    {
                        label: 'State',
                        render: (row) => stateChip(
                            row.stateLabel || 'Expired',
                            row.stateLabel === 'Waiting' ? 'warning' : 'neutral',
                        ),
                    },
                    { label: 'Follow-up', render: (row) => platformTenantDate(row.lastFollowUpAt) },
                    {
                        label: 'Actions',
                        render: (row) => {
                            const follow = button(
                                row.canFollowUp ? 'Send follow-up' : 'Followed up',
                                'btn',
                                () => {},
                            );
                            follow.disabled = row.canFollowUp === false;
                            follow.addEventListener('click', actionRunner(follow, feedback, async () => {
                                const result = await platformApi(
                                    `/signup-attempts/${encodeURIComponent(row.id)}/follow-up`,
                                    { method: 'POST', csrf: ctx.platformCsrf },
                                );
                                feedback.hidden = false;
                                feedback.replaceChildren(el(
                                    'span',
                                    'message-text',
                                    `Follow-up sent · ${result?.maskedEmail ?? row.maskedEmail}`,
                                ));
                                await loadList();
                            }));
                            return follow;
                        },
                    },
                ],
                attempts,
                {
                    empty: attemptsError ? 'Attempts · unreadable' : 'No open setup attempts',
                    footer: {
                        Email: `${qty(attempts.length)} ${attempts.length === 1 ? 'attempt' : 'attempts'}`,
                        State: waiting > 0 ? `${qty(waiting)} waiting` : '',
                    },
                },
            ));
            attemptsHost.replaceChildren(attemptPanel);
        };

        const loadList = async () => {
            const data = await platformApi('/tenants');
            rows = data.tenants ?? [];
            drawList();
            approvalsError = false;
            try {
                const approvalData = await platformApi('/approvals');
                approvals = approvalData?.approvals ?? [];
            } catch {
                approvals = [];
                approvalsError = true;
            }
            drawApprovals();
            attemptsError = false;
            try {
                const attemptData = await platformApi('/signup-attempts');
                attempts = attemptData?.attempts ?? [];
            } catch {
                attempts = [];
                attemptsError = true;
            }
            drawAttempts();
        };

        // CHIGA-D-152: one call re-reads every registered tenant into the
        // registry record, so legacy rows show their real name and plan.
        const refreshAll = button('Refresh all', 'btn', () => {});
        refreshAll.addEventListener('click', actionRunner(refreshAll, feedback, async () => {
            const result = await platformApi('/tenants/refresh-all', {
                method: 'POST',
                csrf: ctx.platformCsrf,
            });
            const total = result?.total ?? 0;
            const parts = [
                `Refreshed ${qty(result?.refreshed ?? 0)} of ${qty(total)} ${total === 1 ? 'shop' : 'shops'}`,
            ];
            if ((result?.failed ?? 0) > 0) {
                parts.push(`${qty(result.failed)} unreachable`);
            }
            if ((result?.remaining ?? 0) > 0) {
                parts.push(`${qty(result.remaining)} left`);
            }
            feedback.hidden = false;
            feedback.replaceChildren(el('span', 'message-text', parts.join(' · ')));
            await loadList();
        }));
        const toolbarActions = el('div', 'action-row');
        toolbarActions.append(refreshAll);

        screen.append(pageSubtitle('Platform registry · every shop on this installation'));
        screen.append(toolbar(ctx, { date: false, leading: searchForm, actions: toolbarActions }));
        screen.append(filterRow);
        screen.append(feedback);
        screen.append(listHost);
        screen.append(approvalsHost);
        screen.append(attemptsHost);
        screen.append(host);
        await loadList();
        return screen;
    }

    async function renderPlatformBackup(ctx) {
        const data = await platformApi('/backup');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.asOfLabel ?? 'Tenant backup · restore · retention'));
        screen.append(toolbar(ctx, { date: false }));
        const feedback = feedbackBox();
        screen.append(feedback);
        screen.append(stats([
            { label: 'Tenants', value: qty(data.tenantCount) },
            { label: 'Backups', value: qty(data.backupCount), note: `${data.verifiedCount ?? 0} verified` },
            { label: 'Audit exports', value: qty(data.auditExportCount) },
            { label: 'Retention set', value: qty(data.retentionSetCount) },
            { label: 'Blocked', value: qty(data.blockedCount) },
        ]));
        const backupPanel = panel('Tenants', { note: data.note });
        backupPanel.append(table(
            [
                { label: 'Tenant', key: 'tenant' },
                { label: 'Snapshot', key: 'snapshotLabel' },
                { label: 'Backup', key: 'backupLabel' },
                { label: 'Restore', key: 'restoreLabel' },
                { label: 'Audit export', key: 'auditExportLabel' },
                { label: 'Retention', key: 'retentionLabel' },
                { label: 'Purge', key: 'purgeLabel' },
                { label: 'State', render: (row) => stateChip(row.stateLabel ?? row.state ?? '—') },
                {
                    label: 'Action',
                    render: (row) => {
                        const tenant = String(row.tenant ?? '').replace(/^tenant:/, '');
                        if (!tenant) {
                            return el('span', 'muted-text', '—');
                        }
                        const wrap = el('div', 'action-row');
                        const backup = button('Backup', 'btn', () => {});
                        backup.addEventListener('click', actionRunner(backup, feedback, async () => {
                            await platformTenantApi(ctx, tenant, '/backup', { method: 'POST' });
                            ctx.refresh();
                        }));
                        const restore = button('Restore', 'btn', () => {});
                        restore.addEventListener('click', actionRunner(restore, feedback, async () => {
                            await platformTenantApi(ctx, tenant, '/restore', { method: 'POST' });
                            ctx.refresh();
                        }));
                        wrap.append(backup, restore);
                        return wrap;
                    },
                },
            ],
            data.rows ?? [],
            { empty: 'No tenants registered' },
        ));
        screen.append(backupPanel);

        const checkRow = (data.rows ?? []).find((item) => (item.checks ?? []).length > 0);
        if (checkRow) {
            const checkItems = checkRow.checks;
            const bagsCheck = checkItems
                .find((item) => String(item.label ?? '').includes('bags'))?.label ?? '—';
            const moneyCheck = checkItems
                .find((item) => String(item.label ?? '').includes('value loaded'))?.label ?? '—';
            const checkPanel = panel('Restore check');
            checkPanel.append(kv([
                { label: 'Tenant', value: checkRow.tenant },
                { label: 'Snapshot', value: checkRow.snapshotLabel },
                { label: 'Bags identity', value: bagsCheck },
                { label: 'Money identity', value: moneyCheck },
                { label: 'Audit export', value: checkRow.auditExportLabel },
                { label: 'Retention', value: checkRow.retentionLabel },
                { label: 'Purge', value: checkRow.purgeLabel },
            ]));
            screen.append(checkPanel);
        }

        const importPanel = panel('Import backup', { subtitle: 'Tenant export package · format 2' });
        const importRow = el('div', 'action-row');
        const tenantLabel = el('label', 'inline-label', 'Tenant');
        tenantLabel.htmlFor = 'platform-import-tenant';
        const tenantInput = el('input', 'inline-input');
        tenantInput.id = 'platform-import-tenant';
        tenantInput.type = 'text';
        tenantInput.placeholder = 'adom-nsuo';
        const fileLabel = el('label', 'inline-label', 'Package file');
        fileLabel.htmlFor = 'platform-import-file';
        const fileInput = el('input', 'inline-input');
        fileInput.id = 'platform-import-file';
        fileInput.type = 'file';
        fileInput.accept = '.json,application/json';
        const importButton = button('Import the package', 'btn btn-primary', () => {});
        importButton.addEventListener('click', actionRunner(importButton, feedback, async () => {
            const tenant = tenantInput.value.trim();
            if (!tenant) {
                throw new Error('Backup · tenant required');
            }
            const file = fileInput.files && fileInput.files[0];
            if (!file) {
                throw new Error('Backup · package required');
            }
            let payload;
            try {
                payload = JSON.parse(await file.text());
            } catch {
                throw new Error('Backup · unreadable');
            }
            await platformApi(`/backup/${encodeURIComponent(tenant)}/import`, {
                method: 'POST',
                csrf: ctx.platformCsrf,
                body: payload,
            });
            ctx.refresh();
        }));
        importRow.append(tenantLabel, tenantInput, fileLabel, fileInput, importButton);
        importPanel.append(importRow);
        screen.append(importPanel);
        return screen;
    }

    async function renderPlatformMail(ctx) {
        const data = await platformApi('/mail');
        const screen = el('div', 'screen');
        const feedback = feedbackBox();
        const modeLabels = { resend: 'Resend', sink: 'Dev sink', off: 'Off' };
        const sourceLabels = {
            platform: 'Platform',
            environment: 'Environment',
            sink: 'Dev sink',
            off: 'Off',
        };
        const fromSourceLabels = {
            platform: 'Platform',
            environment: 'Environment',
            default: 'Default',
        };
        const modeLabel = modeLabels[data.mode] ?? 'Off';
        const sourceLabel = sourceLabels[data.source] ?? 'Off';
        const fromSourceLabel = fromSourceLabels[data.fromSource] ?? 'Default';

        screen.append(pageSubtitle('Access mail · verification codes and password reset'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(feedback);
        screen.append(stats([
            { label: 'Mode', value: modeLabel, note: data.ready ? 'Ready' : 'Off' },
            { label: 'Credential', value: sourceLabel },
            { label: 'Sender', value: data.from || '—', note: fromSourceLabel },
            {
                label: 'Saved',
                value: data.saved ? platformTenantDate(data.updatedAt) : '—',
                note: data.updatedBy || '',
            },
        ]));

        const statusPanel = panel('Access mail', {
            note: 'Used for email verification and password reset · a saved key takes priority over the deploy settings',
        });
        const statusRows = [
            { label: 'Mode', value: modeLabel },
            { label: 'Credential', value: sourceLabel },
            { label: 'Sender', value: data.from || '—' },
            { label: 'Sender from', value: fromSourceLabel },
            { label: 'Saved', value: data.saved ? platformTenantDate(data.updatedAt) : '—' },
            { label: 'Saved by', value: data.updatedBy || '—' },
        ];
        if (data.lastSend && data.lastSend.at) {
            statusRows.push({
                label: 'Last send',
                value: `${data.lastSend.ok ? 'Sent' : 'Failed'} · ${platformTenantDate(data.lastSend.at)}`,
            });
            if (!data.lastSend.ok && data.lastSend.detail) {
                statusRows.push({ label: 'Provider reply', value: data.lastSend.detail, tone: 'wrap' });
            }
        }
        statusPanel.append(kv(statusRows));
        screen.append(statusPanel);

        const settingsPanel = panel('Delivery settings', {
            note: 'Stored on the platform · the provider key is never shown again',
        });
        const form = detailsForm('Mail settings', 'Save settings', feedback, async (controls) => {
            await platformApi('/mail', {
                method: 'PUT',
                csrf: ctx.platformCsrf,
                body: {
                    from: controls.from.value.trim(),
                    apiKey: controls.apiKey.value.trim(),
                },
            });
            ctx.refresh();
        });
        form.details.open = true;
        form.field({
            key: 'from',
            label: 'Sender',
            value: data.fromSource === 'default' ? '' : data.from,
            placeholder: 'Chiga <no-reply@chiga.app>',
        });
        form.field({
            key: 'apiKey',
            label: 'Provider key',
            type: 'password',
            placeholder: data.source === 'platform'
                ? 'Saved · leave blank to keep'
                : 'Paste the Resend key',
        });
        settingsPanel.append(form.details);
        if (data.saved) {
            const clear = button('Clear saved settings', 'btn', () => {});
            clear.addEventListener('click', actionRunner(clear, feedback, async () => {
                await platformApi('/mail', {
                    method: 'DELETE',
                    csrf: ctx.platformCsrf,
                });
                ctx.refresh();
            }));
            const clearRow = el('div', 'action-row');
            clearRow.append(clear);
            settingsPanel.append(clearRow);
        }
        screen.append(settingsPanel);

        const testPanel = panel('Test email', {
            note: 'Sends one message with the current delivery settings',
        });
        const testRow = el('div', 'action-row');
        const toField = fieldControl({
            key: 'to',
            label: 'Send test to',
            placeholder: 'owner@adomnsuo.gh',
        });
        const testButton = button('Send test email', 'btn btn-primary', () => {});
        testButton.addEventListener('click', actionRunner(testButton, feedback, async () => {
            const to = toField.control.value.trim();
            if (!to) {
                throw new Error('Mail · recipient required');
            }
            const result = await platformApi('/mail/test', {
                method: 'POST',
                csrf: ctx.platformCsrf,
                body: { to },
            });
            feedback.hidden = false;
            feedback.replaceChildren(
                el('span', 'message-text', `Test email sent · ${modeLabels[result?.mode] ?? modeLabel}`),
            );
        }));
        testRow.append(toField.wrap, testButton);
        testPanel.append(testRow);
        screen.append(testPanel);

        return screen;
    }

    async function renderPlatformSettings(ctx) {
        const [settings, operators] = await Promise.all([
            platformApi('/settings'),
            platformApi('/operators'),
        ]);
        const screen = el('div', 'screen');
        const feedback = feedbackBox();
        const modeLabels = { open: 'Open', invite: 'Invite code', closed: 'Closed' };
        const modeLabel = modeLabels[settings.onboardingMode] ?? 'Open';

        screen.append(pageSubtitle('Platform settings · operators · onboarding · monitoring'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(feedback);

        const operatorPanel = panel('Operators', {
            note: operators.environmentOperator
                ? 'Deploy operator still signs in · add a named operator before rotating the deploy secret'
                : 'Named operators sign in with their own login · the password is never shown',
        });
        operatorPanel.append(table(
            [
                { label: 'Login', key: 'login' },
                { label: 'Name', key: 'name' },
                { label: 'Role', render: (row) => platformOperatorRoleLabel(row.role) },
                {
                    label: 'State',
                    render: (row) => stateChip(
                        row.active ? 'Active' : 'Disabled',
                        row.active ? 'neutral' : 'warning',
                    ),
                },
                { label: 'Updated', render: (row) => platformTenantDate(row.updatedAt) },
                {
                    label: 'Action',
                    render: (row) => {
                        const toggle = button(row.active ? 'Disable' : 'Enable', 'btn', () => {});
                        toggle.addEventListener('click', actionRunner(toggle, feedback, async () => {
                            await platformApi(`/operators/${encodeURIComponent(row.login)}`, {
                                method: 'PUT',
                                csrf: ctx.platformCsrf,
                                body: { active: !row.active },
                            });
                            ctx.refresh();
                        }));
                        return toggle;
                    },
                },
            ],
            operators.operators ?? [],
            { empty: 'No named operators' },
        ));
        const addOperator = detailsForm('Add operator', 'Add operator', feedback, async (controls) => {
            const login = controls.login.value.trim();
            const name = controls.name.value.trim();
            const prehash = await platformPasswordPrehash(login, controls.password.value);
            if (!prehash) {
                throw new Error('Operator · password required');
            }
            await platformApi('/operators', {
                method: 'POST',
                csrf: ctx.platformCsrf,
                body: { login, name, role: controls.role.value, prehash },
            });
            ctx.refresh();
        });
        addOperator.field({ key: 'login', label: 'Login', placeholder: 'owner@chiga.app' });
        addOperator.field({ key: 'name', label: 'Name', placeholder: 'Ama Mensah' });
        addOperator.field({
            key: 'role',
            label: 'Role',
            type: 'select',
            options: PLATFORM_OPERATOR_ROLES,
            value: 'owner',
        });
        addOperator.field({ key: 'password', label: 'Initial password', type: 'password' });
        operatorPanel.append(addOperator.details);

        const resetOperator = detailsForm('Reset password', 'Reset password', feedback, async (controls) => {
            const login = controls.login.value.trim();
            const prehash = await platformPasswordPrehash(login, controls.password.value);
            if (!prehash) {
                throw new Error('Operator · password required');
            }
            await platformApi(`/operators/${encodeURIComponent(login)}`, {
                method: 'PUT',
                csrf: ctx.platformCsrf,
                body: { prehash },
            });
            ctx.refresh();
        });
        resetOperator.field({ key: 'login', label: 'Login', placeholder: 'owner@chiga.app' });
        resetOperator.field({ key: 'password', label: 'New password', type: 'password' });
        operatorPanel.append(resetOperator.details);

        const setRole = detailsForm('Set role', 'Set role', feedback, async (controls) => {
            const login = controls.login.value.trim();
            await platformApi(`/operators/${encodeURIComponent(login)}`, {
                method: 'PUT',
                csrf: ctx.platformCsrf,
                body: { role: controls.role.value },
            });
            ctx.refresh();
        });
        setRole.field({ key: 'login', label: 'Login', placeholder: 'owner@chiga.app' });
        setRole.field({
            key: 'role',
            label: 'Role',
            type: 'select',
            options: PLATFORM_OPERATOR_ROLES,
            value: 'billing',
        });
        operatorPanel.append(setRole.details);

        const signOutAll = button('Sign out all sessions', 'btn', () => {});
        signOutAll.addEventListener('click', actionRunner(signOutAll, feedback, async () => {
            await platformApi('/sessions/sign-out-all', {
                method: 'POST',
                csrf: ctx.platformCsrf,
            });
            feedback.hidden = false;
            feedback.replaceChildren(el('span', 'message-text', 'Sessions cleared · sign in again'));
        }));
        const signOutRow = el('div', 'action-row');
        signOutRow.append(signOutAll);
        operatorPanel.append(signOutRow);
        screen.append(operatorPanel);

        const onboardingPanel = panel('Onboarding', {
            note: 'Open · any shop can set up · Invite code · a code is needed · Closed · no new shops',
        });
        onboardingPanel.append(kv([
            { label: 'Mode', value: modeLabel },
            { label: 'Invite code', value: settings.inviteCode || '—' },
            { label: 'Default plan', value: settings.defaultPlan || '—' },
            { label: 'Plans', value: (settings.plans ?? []).join(' · ') || '—' },
        ]));
        const onboardingForm = detailsForm('Onboarding policy', 'Save onboarding', feedback, async (controls) => {
            await platformApi('/settings', {
                method: 'PUT',
                csrf: ctx.platformCsrf,
                body: {
                    onboardingMode: controls.onboardingMode.value,
                    inviteCode: controls.inviteCode.value.trim(),
                    defaultPlan: controls.defaultPlan.value.trim(),
                    plans: controls.plans.value
                        .split(',')
                        .map((item) => item.trim())
                        .filter(Boolean),
                },
            });
            ctx.refresh();
        });
        onboardingForm.field({
            key: 'onboardingMode',
            label: 'Mode',
            type: 'select',
            value: settings.onboardingMode,
            options: [['open', 'Open'], ['invite', 'Invite code'], ['closed', 'Closed']],
        });
        onboardingForm.field({ key: 'inviteCode', label: 'Invite code', value: settings.inviteCode });
        onboardingForm.field({ key: 'defaultPlan', label: 'Default plan', value: settings.defaultPlan, placeholder: 'standard' });
        onboardingForm.field({
            key: 'plans',
            label: 'Plans',
            value: (settings.plans ?? []).join(', '),
            placeholder: 'standard, pro',
        });
        onboardingPanel.append(onboardingForm.details);
        screen.append(onboardingPanel);

        const monitoringPanel = panel('Monitoring', {
            note: 'Watchdog certificate · the platform health check reads these when set',
        });
        monitoringPanel.append(kv([
            { label: 'TLS host', value: settings.tlsHost || '—' },
            {
                label: 'Certificate expires',
                value: settings.tlsExpiresOn ? platformTenantDate(settings.tlsExpiresOn) : '—',
            },
        ]));
        const monitoringForm = detailsForm('Watchdog certificate', 'Save monitoring', feedback, async (controls) => {
            await platformApi('/settings', {
                method: 'PUT',
                csrf: ctx.platformCsrf,
                body: {
                    tlsHost: controls.tlsHost.value.trim(),
                    tlsExpiresOn: controls.tlsExpiresOn.value.trim(),
                },
            });
            ctx.refresh();
        });
        monitoringForm.field({
            key: 'tlsHost',
            label: 'TLS host',
            value: settings.tlsHost,
            placeholder: 'shop.example.com',
        });
        monitoringForm.field({
            key: 'tlsExpiresOn',
            label: 'Certificate expires',
            value: settings.tlsExpiresOn,
            placeholder: '2027-01-31',
        });
        monitoringPanel.append(monitoringForm.details);
        screen.append(monitoringPanel);

        const maintenancePanel = panel('Maintenance and notice', {
            note: 'Maintenance refuses shop writes · platform screens keep working · the notice shows in the shop shell',
        });
        maintenancePanel.append(kv([
            { label: 'Maintenance', value: settings.maintenance ? 'On' : 'Off' },
            { label: 'Maintenance notice', value: settings.maintenanceNotice || '—' },
            { label: 'Announcement', value: settings.announcement || '—' },
        ]));
        const maintenanceForm = detailsForm('Maintenance and notice', 'Save notice', feedback, async (controls) => {
            await platformApi('/settings', {
                method: 'PUT',
                csrf: ctx.platformCsrf,
                body: {
                    maintenance: controls.maintenance.checked,
                    maintenanceNotice: controls.maintenanceNotice.value.trim(),
                    announcement: controls.announcement.value.trim(),
                },
            });
            ctx.refresh();
        });
        maintenanceForm.field({
            key: 'maintenance',
            label: 'Maintenance · refuse shop writes',
            type: 'checkbox',
            value: settings.maintenance === true,
        });
        maintenanceForm.field({
            key: 'maintenanceNotice',
            label: 'Maintenance notice',
            value: settings.maintenanceNotice,
            placeholder: 'System maintenance · writes paused',
        });
        maintenanceForm.field({
            key: 'announcement',
            label: 'Announcement',
            value: settings.announcement,
            placeholder: 'Tax filing closes Friday',
        });
        maintenancePanel.append(maintenanceForm.details);
        screen.append(maintenancePanel);

        return screen;
    }

    async function renderPlatformHealth(ctx) {
        const data = await platformApi('/health');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(`${data.checkedAtLabel ?? ''} · ${data.healthTarget ?? 'Platform health'}`));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'State', value: data.stateLabel ?? data.state ?? '—' },
            { label: 'Tenants', value: `${data.tenantsHealthy ?? 0} of ${data.tenants ?? 0} healthy` },
            { label: 'Open alerts', value: qty(data.openAlerts) },
        ]));
        const healthPanel = panel('Checks', { note: data.note });
        healthPanel.append(table(
            [
                { label: 'Check', key: 'check' },
                { label: 'Target', render: (row) => row.target || '—' },
                { label: 'Observed', render: (row) => row.observed || '—' },
                { label: 'State', render: (row) => stateChip(row.stateLabel ?? row.state ?? '—', row.ok ? 'neutral' : 'warning') },
            ],
            data.checks ?? [],
            { empty: 'No health checks' },
        ));
        screen.append(healthPanel);
        if ((data.fleet ?? []).length > 0) {
            const fleetPanel = panel('Fleet', {
                note: 'Tenant backups · sweeps · schema · day checks',
            });
            fleetPanel.append(table(
                [
                    { label: 'Check', key: 'check' },
                    { label: 'Target', render: (row) => row.target || '—' },
                    { label: 'Observed', render: (row) => row.observed || '—' },
                    { label: 'State', render: (row) => stateChip(row.stateLabel ?? row.state ?? '—', row.ok ? 'neutral' : 'warning') },
                ],
                data.fleet ?? [],
                { empty: 'No fleet checks' },
            ));
            screen.append(fleetPanel);
        }
        const details = panel('Schedule · certificate');
        details.append(kv([
            { label: 'Cron · schedule', value: data.cron?.schedule ?? '—', note: data.cron?.stateLabel ?? '' },
            { label: 'Cron · last run', value: data.cron?.lastRunLabel ?? '—' },
            { label: 'SSL · host', value: data.ssl?.host ?? '—', note: data.ssl?.stateLabel ?? '' },
            { label: 'SSL · expires', value: data.ssl?.expiresOnLabel ?? '—', note: data.ssl?.daysLeft !== null && data.ssl?.daysLeft !== undefined ? `${data.ssl.daysLeft} days left` : '' },
        ]));
        screen.append(details);
        return screen;
    }

    async function renderPlatformAlerts(ctx) {
        const data = await platformApi('/alerts');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.asOfLabel ?? 'Alerts · platform sweep'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Open', value: qty(data.openCount) },
            { label: 'Clear', value: qty(data.clearCount) },
        ]));
        const alertPanel = panel('Alerts', { note: data.note });
        alertPanel.append(kv([
            { label: 'Schedule', value: data.schedule ?? '—' },
            { label: 'Last sweep', value: data.lastSweepLabel ?? '—' },
            { label: 'Next sweep', value: data.nextSweepLabel ?? '—' },
        ]));
        alertPanel.append(table(
            [
                { label: 'Kind', key: 'kindLabel' },
                { label: 'Tenant', key: 'tenant' },
                { label: 'Subject', key: 'subject' },
                { label: 'Basis', key: 'basis' },
                { label: 'State', render: (row) => stateChip(row.stateLabel ?? row.state ?? '—', row.state === 'open' ? 'warning' : 'neutral') },
            ],
            data.rows ?? [],
            { empty: 'No alerts' },
        ));
        screen.append(alertPanel);
        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    async function renderPlatformErrors(ctx) {
        const data = await platformApi('/errors');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Errors · refused and failed requests by shop'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Occurrences', value: qty(data.total), note: `last ${qty(data.days)} days` },
            { label: 'Tenants', value: qty(data.tenants) },
            { label: 'Rows', value: qty((data.rows ?? []).length) },
        ]));
        const errorPanel = panel('Errors', { note: data.note });
        errorPanel.append(table(
            [
                { label: 'Tenant', key: 'tenant' },
                { label: 'Route', key: 'route' },
                { label: 'Status', render: (row) => row.statusLabel ?? String(row.status ?? '—') },
                { label: 'Count', align: 'num', render: (row) => qty(row.count) },
                { label: 'Last', render: (row) => row.lastAtLabel ?? '—' },
                { label: 'Ref', render: (row) => row.lastRef || '—' },
            ],
            data.rows ?? [],
            { empty: 'No refused or failed requests recorded' },
        ));
        screen.append(errorPanel);
        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    async function renderPlatformTelemetry(ctx) {
        const data = await platformApi('/telemetry');
        const screen = el('div', 'screen');
        screen.append(pageSubtitle(data.asOfLabel ?? 'Telemetry · accepted events · derivations'));
        screen.append(toolbar(ctx, { date: false }));
        screen.append(stats([
            { label: 'Accepted', value: qty(data.acceptedCount) },
            { label: 'Duplicates', value: qty(data.duplicateCount) },
        ]));
        const rowsPanel = panel('Events', { note: data.note });
        rowsPanel.append(table(
            [
                { label: 'Tenant', key: 'tenant' },
                { label: 'Machine', key: 'machine' },
                { label: 'Channel', key: 'channelLabel' },
                { label: 'Sequence', align: 'num', render: (row) => qty(row.sequence) },
                { label: 'Reading', align: 'num', render: (row) => row.readingLabel ?? String(row.reading ?? '—') },
                { label: 'Run', render: (row) => row.runNo || '—' },
                { label: 'State', render: (row) => stateChip(row.stateLabel ?? row.state ?? '—') },
                { label: 'Recorded', render: (row) => row.recordedLabel ?? '—' },
            ],
            data.rows ?? [],
            { empty: 'No telemetry events' },
        ));
        screen.append(rowsPanel);
        if ((data.derivations ?? []).length > 0) {
            const derivationPanel = panel('Derivations');
            derivationPanel.append(table(
                [
                    { label: 'Tenant', key: 'tenant' },
                    { label: 'Run', key: 'runNo' },
                    { label: 'Batch', key: 'batchCode' },
                    { label: 'Bags', align: 'num', render: (row) => qty(row.bags) },
                    { label: 'Film · kg', align: 'num', render: (row) => num(row.filmKg, 2) },
                    { label: 'Film · g/bag', align: 'num', render: (row) => row.filmGramsPerBag !== null && row.filmGramsPerBag !== undefined ? num(row.filmGramsPerBag, 1) : '—' },
                    { label: 'Norm', render: (row) => stateChip(row.normStateLabel ?? row.normState ?? '—') },
                ],
                data.derivations,
            ));
            screen.append(derivationPanel);
        }
        const checkNode = checks(data.checks);
        if (checkNode) {
            screen.append(checkNode);
        }
        return screen;
    }

    async function renderPlatformVerification(ctx) {
        const screen = el('div', 'screen');
        screen.append(pageSubtitle('Verification · the day checks on a shop’s own books'));
        screen.append(toolbar(ctx, { date: false }));
        const feedback = feedbackBox();
        screen.append(feedback);

        const registry = await platformApi('/tenants');
        const tenants = registry.tenants ?? [];

        const form = el('div', 'action-row');
        const tenantLabel = el('label', 'inline-label', 'Tenant');
        tenantLabel.htmlFor = 'platform-verification-tenant';
        const tenantSelect = el('select', 'inline-select');
        tenantSelect.id = 'platform-verification-tenant';
        for (const row of tenants) {
            const option = el('option', '', `${row.name || row.tenant} · ${row.tenant}`);
            option.value = row.tenant;
            tenantSelect.append(option);
        }
        const dateLabel = el('label', 'inline-label', 'Business date');
        dateLabel.htmlFor = 'platform-verification-date';
        const dateInput = el('input', 'inline-input');
        dateInput.id = 'platform-verification-date';
        dateInput.type = 'date';
        const runButton = button('Run the checks', 'btn btn-primary', () => {});
        form.append(tenantLabel, tenantSelect, dateLabel, dateInput, runButton);

        const setupPanel = panel('Verification', {
            note: 'The checks read the shop’s own figures back · leave the date blank for the latest day',
        });
        setupPanel.append(form);
        screen.append(setupPanel);

        const resultHost = el('div');
        screen.append(resultHost);

        const draw = (data) => {
            const holder = el('div');
            if (data.evaluated !== true) {
                const node = panel('Day checks', { note: data.summary ?? '' });
                node.append(emptyState('No day loaded for this tenant'));
                holder.append(node);
                resultHost.replaceChildren(holder);
                return;
            }
            holder.append(stats([
                { label: 'Checked', value: qty(data.checked), note: data.businessDate ?? '' },
                { label: 'Failed', value: qty(data.failed), tone: (data.failed ?? 0) > 0 ? 'warning' : 'neutral' },
                { label: 'Not evaluable', value: qty(data.skipped) },
            ]));
            const sourceLabel = data.source === 'live'
                ? 'Live books'
                : data.source === 'fixture' ? 'Fixture day' : '';
            const note = [data.summary ?? '', sourceLabel].filter(Boolean).join(' · ');
            const node = panel(`Day checks · ${data.tenant ?? ''} · ${data.businessDate ?? ''}`, {
                note,
            });
            node.append(table(
                [
                    { label: 'Check', key: 'label' },
                    { label: 'Value', key: 'value' },
                    { label: 'Expected', render: (row) => row.expected ?? '—' },
                    {
                        label: 'State',
                        render: (row) => stateChip(
                            row.state ?? '—',
                            row.state === 'FAIL' ? 'warning' : 'neutral',
                        ),
                    },
                ],
                data.rows ?? [],
                { empty: 'No checks on this day' },
            ));
            holder.append(node);
            resultHost.replaceChildren(holder);
        };

        runButton.addEventListener('click', actionRunner(runButton, feedback, async () => {
            const tenant = tenantSelect.value;
            if (!tenant) {
                throw new Error('Verification · tenant required');
            }
            const date = dateInput.value.trim();
            const suffix = date ? `?date=${encodeURIComponent(date)}` : '';
            const data = await platformApi(`/tenants/${encodeURIComponent(tenant)}/verification${suffix}`);
            draw(data);
        }));

        return screen;
    }

    const SCREENS = {
        'Overview': renderOverview,
        'Approvals': renderApprovals,
        'Debtors': renderDebtors,
        'Cash book': renderCashBook,
        'Day close': renderDayClose,
        'Reports': renderReports,
        'Management reports': renderManagementReports,
        'Production': renderProduction,
        'Batches': renderBatches,
        'Goods received': renderGoodsReceived,
        'Load-out': renderLoadOut,
        'Dispatch': renderDispatch,
        'Settlement': renderSettlement,
        'Statements': renderStatements,
        'Stock': renderStock,
        'Rider variance': renderRiderVariance,
        'Release queue': renderReleaseQueue,
        'Payables': renderPayables,
        'Utilities': renderUtilities,
        'Period close': renderPeriodClose,
        'Ledger': renderLedger,
        'Trial balance': renderTrialBalance,
        'Audit trail': renderAuditTrail,
        'Tax return': renderTaxReturn,
        'Tax register': renderTaxRegister,
        'Product lines': renderProductLines,
        'Price list': renderPriceList,
        'Pricing guardrails': renderPricingGuardrails,
        'Tax rates': renderTaxRates,
        'Customers': renderCustomers,
        'Routes': renderRoutes,
        'Riders': renderRiders,
        'Retention': renderRetention,
        'Shop settings': renderSettings,
        'Roles': renderRoles,
        'Opening balances': renderOpeningBalances,
        'Payroll': renderPayroll,
        'Consignments': renderConsignments,
        'Returnables': renderReturnables,
        'Statement imports': renderStatementImports,
        'Replenishment': renderReplenishment,
        'Finance': renderFinance,
        'Tax filings': renderTaxFilings,
        'Devices': renderDevices,
        'Shops': renderPlatformTenants,
        'Alerts': renderPlatformAlerts,
        'Errors': renderPlatformErrors,
        'Health': renderPlatformHealth,
        'Telemetry': renderPlatformTelemetry,
        'Backup': renderPlatformBackup,
        'Verification': renderPlatformVerification,
        'Mail': renderPlatformMail,
        'Settings': renderPlatformSettings,
    };

    async function mount(surface, ctx) {
        surface.replaceChildren(loadingNote());
        const renderer = SCREENS[ctx.screen];
        if (!renderer) {
            const node = panel('Screen', { subtitle: ctx.screen });
            node.append(emptyState('No screen'));
            surface.replaceChildren(node);
            return;
        }
        try {
            const node = await renderer(ctx);
            if (!surface.isConnected) {
                return;
            }
            surface.replaceChildren(node);
        } catch (error) {
            if (error?.status === 401) {
                return;
            }
            const node = panel('Screen · unavailable', { subtitle: ctx.screen });
            node.append(emptyState(errorMessage(error)));
            const actions = el('div', 'action-row');
            actions.append(button('Retry', 'btn', () => ctx.refresh()));
            node.append(actions);
            if (surface.isConnected) {
                surface.replaceChildren(node);
            }
        }
    }

    window.ChigaScreens = {
        renderLogin,
        renderPlatformLogin,
        renderSetup,
        mount,
        SCREENS,
    };
})();
