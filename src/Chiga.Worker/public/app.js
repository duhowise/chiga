/* Chiga PWA shell.
 *
 * Frame sources: `59 Shell states · install · update · offline`,
 * `111 Shell · rail · Setup collapsed`, `112 Shell · rail · pinned action`,
 * `113 Shell · header · status strip`.
 *
 * The shell renders only browser conditions and static chrome; it holds no
 * ledger data and calls no API while booting. A conditional strip is shown one
 * at a time in frame 113's order; Reload is always the operator's choice.
 */
(() => {
    'use strict';

    const ROLES = {
        owner: {
            role: 'Owner',
            person: 'Auntie Akos',
            pinned: 'Approvals',
            tabs: ['Overview', 'Approvals', 'Debtors', 'Day close'],
            groups: [
                ['Money', ['Overview', 'Approvals', 'Debtors', 'Cash book', 'Statement imports', 'Day close', 'Reports']],
                ['Operations', ['Production', 'Batches', 'Goods received', 'Load-out', 'Dispatch', 'Settlement']],
                ['Books', ['Statements', 'Stock', 'Rider variance']],
                ['Setup', ['Product lines', 'Price list', 'Pricing guardrails', 'Tax rates', 'Customers', 'Routes', 'Riders', 'Retention', 'Shop settings', 'Roles', 'Opening balances']],
                ['Staff', ['Payroll']],
            ],
        },
        supervisor: {
            role: 'Supervisor',
            person: 'Yaw Mensah',
            pinned: 'Load-out',
            tabs: ['Production', 'Load-out', 'Dispatch', 'Settlement'],
            groups: [
                ['Operations', ['Production', 'Batches', 'Goods received', 'Replenishment', 'Load-out', 'Dispatch', 'Settlement', 'Stock', 'Devices', 'Consignments']],
            ],
        },
        qa: {
            role: 'QA',
            person: 'Auntie Akos',
            pinned: 'Release queue',
            tabs: ['Release queue', 'Batches', 'Production'],
            groups: [
                ['Quality', ['Release queue', 'Batches']],
                ['Read only', ['Production']],
            ],
        },
        accountant: {
            role: 'Accountant',
            person: 'Comfort Boateng',
            pinned: 'Day close',
            tabs: ['Day close', 'Cash book', 'Debtors', 'Reports'],
            groups: [
                ['Money', ['Cash book', 'Returnables', 'Debtors', 'Payables', 'Utilities', 'Day close', 'Period close']],
                ['Books', ['Reports', 'Management reports', 'Ledger', 'Trial balance', 'Audit trail', 'Statements', 'Rider variance', 'Finance']],
                ['Tax', ['Tax return', 'Tax register', 'Tax filings']],
                ['Read only', ['Settlement']],
            ],
        },
        platform: {
            role: 'Platform',
            person: 'Platform Operator',
            pinned: null,
            tabs: ['Shops', 'Alerts', 'Health', 'Verification'],
            groups: [
                ['Platform', ['Shops', 'Alerts', 'Errors', 'Health', 'Telemetry', 'Backup', 'Verification', 'Mail', 'Settings']],
            ],
        },
        rider: {
            role: 'Rider',
            person: 'Musah Ibrahim',
            pinned: 'Today',
            phone: true,
            groups: [
                ['Rider', ['Today', 'Stops', 'Cash']],
            ],
        },
    };

    function isStandalone() {
        try {
            return window.matchMedia('(display-mode: standalone)').matches
                || navigator.standalone === true;
        } catch {
            return false;
        }
    }

    function roleFromLocation() {
        const key = (new URLSearchParams(window.location.search).get('role') || 'owner').toLowerCase();
        return Object.prototype.hasOwnProperty.call(ROLES, key) ? key : 'owner';
    }

    function isSetupScreen(roleKey, screen) {
        const group = ROLES[roleKey].groups.find(([label]) => label === 'Setup');
        return group !== undefined && group[1].includes(screen);
    }

    function firstScreen(roleKey) {
        return ROLES[roleKey].groups[0][1][0];
    }

    function tenantFromLocation() {
        const query = (new URLSearchParams(window.location.search).get('tenant') || '')
            .trim()
            .toLowerCase();
        if (query) {
            try {
                window.sessionStorage.setItem('chiga.tenant', query);
            } catch {
                // Storage can be blocked; the query tenant still resolves.
            }
            return query;
        }
        try {
            const stored = window.sessionStorage.getItem('chiga.tenant');
            if (stored) {
                return stored;
            }
        } catch {
            // Storage can be blocked; fall back to the local demo tenant.
        }
        return 'ashaiman';
    }

    function screenForRole(roleKey, screen) {
        if (!screen) {
            return null;
        }
        const role = ROLES[roleKey];
        if (!role) {
            return null;
        }
        if (role.pinned === screen) {
            return screen;
        }
        for (const [, items] of role.groups) {
            if (items.includes(screen)) {
                return screen;
            }
        }
        return null;
    }

    function roleFromSession(session) {
        const roles = (session?.user?.roles ?? []).map((item) => String(item).toLowerCase());
        for (const candidate of ['owner', 'accountant', 'supervisor', 'qa', 'rider']) {
            if (roles.includes(candidate)) {
                return candidate;
            }
        }
        const permissions = session?.permissions ?? [];
        if (permissions.some((item) => String(item).startsWith('Close.'))) {
            return 'accountant';
        }
        if (permissions.some((item) => String(item).startsWith('Production.') || String(item).startsWith('Dispatch.'))) {
            return 'supervisor';
        }
        return 'owner';
    }

    function titleCase(value) {
        const text = String(value || '').replace(/[-_]+/g, ' ');
        return text.replace(/\b\w/g, (letter) => letter.toUpperCase());
    }

    function readQueryState() {
        const params = new URLSearchParams(window.location.search);
        const query = {};
        for (const [key, value] of params.entries()) {
            if (!['tenant', 'role', 'date', 'screen', 'preview'].includes(key) && value) {
                query[key] = value;
            }
        }
        return query;
    }

    const state = {
        tenant: tenantFromLocation(),
        role: roleFromLocation(),
        activeScreen: '',
        openSetup: false,
        menuOpen: false,
        online: navigator.onLine !== false,
        installed: isStandalone(),
        installEvent: null,
        updateAvailable: false,
        updateRequired: false,
        swRegistration: null,
        reloadRequested: false,
        reloading: false,
        authState: 'boot',
        session: null,
        platformSession: null,
        branding: null,
        shopName: '',
        businessDate: (new URLSearchParams(window.location.search).get('date') || '').trim(),
        query: readQueryState(),
        loginNotice: new URLSearchParams(window.location.search).get('created') === '1'
            ? 'Shop created · sign in'
            : '',
        tenantStatus: null,
        platformNotice: null,
    };
    state.activeScreen = firstScreen(state.role);
    state.openSetup = isSetupScreen(state.role, state.activeScreen);

    function el(tag, className, text) {
        const node = document.createElement(tag);
        if (className) {
            node.className = className;
        }
        if (text !== undefined) {
            node.textContent = text;
        }
        return node;
    }

    function button(className, text, action, focusKey) {
        const node = el('button', className, text);
        node.type = 'button';
        node.dataset.action = action;
        if (focusKey) {
            node.dataset.focus = focusKey;
        }
        return node;
    }

    function conditionList() {
        const conditions = [];
        if (!state.online) {
            conditions.push({
                key: 'offline',
                title: 'Offline · other roles',
                detail: 'Connection required',
                action: null,
                warning: true,
            });
        }
        if (state.updateRequired) {
            conditions.push({
                key: 'updateRequired',
                title: 'Update required',
                detail: 'Update · required',
                action: { label: 'Reload', kind: 'reload' },
                warning: true,
            });
        }
        if (state.updateAvailable) {
            conditions.push({
                key: 'updateAvailable',
                title: 'Update available',
                detail: 'Update · available',
                action: { label: 'Reload', kind: 'reload' },
                warning: false,
            });
        }
        if (state.installEvent !== null && !state.installed) {
            conditions.push({
                key: 'installable',
                title: 'Installable',
                detail: 'Install · home screen',
                action: { label: 'Install', kind: 'install' },
                warning: false,
            });
        }
        return conditions;
    }

    function shellCards() {
        const cards = conditionList();
        if (state.installed && state.installEvent === null) {
            cards.push({
                key: 'installed',
                title: 'Installed',
                detail: 'Installed · home screen',
                action: null,
                warning: false,
            });
        }
        return cards;
    }

    function renderRail(roleKey) {
        const role = ROLES[roleKey];
        const rail = el('aside', 'rail');
        rail.setAttribute('aria-label', 'Rail');

        rail.append(el('div', 'wordmark', 'Chiga'));

        const badge = el('div', 'role-badge');
        badge.append(
            el('span', 'role-name', role.role),
            el('span', 'role-person', state.session?.user?.name || role.person),
        );
        rail.append(badge);

        if (role.pinned !== null) {
            const pinned = button('rail-pinned', role.pinned, 'screen', 'pinned');
            pinned.dataset.screen = role.pinned;
            if (role.pinned === state.activeScreen) {
                pinned.setAttribute('aria-current', 'page');
            }
            rail.append(pinned);
        }

        for (const [groupLabel, items] of role.groups) {
            if (items.length === 0) {
                continue;
            }

            if (groupLabel === 'Setup') {
                const open = state.openSetup;
                const disclosure = button(
                    'setup-disclosure',
                    '',
                    'toggle-setup',
                    'setup-disclosure',
                );
                disclosure.setAttribute('aria-expanded', open ? 'true' : 'false');
                disclosure.append(
                    el('span', 'setup-caret', open ? '▾' : '▸'),
                    el('span', 'setup-label', `Setup · ${items.length}`),
                );
                rail.append(disclosure);

                if (open) {
                    for (const item of items) {
                        rail.append(navItem(item));
                    }
                }
                continue;
            }

            rail.append(el('div', 'rail-group-label', groupLabel));
            for (const item of items) {
                rail.append(navItem(item));
            }
        }

        const foot = el('div', 'rail-foot');
        foot.append(button('rail-signout', 'Sign out', 'sign-out', 'sign-out'));
        rail.append(foot);
        return rail;
    }

    function navItem(item) {
        const node = button('rail-item', item, 'screen', `screen:${item}`);
        node.dataset.screen = item;
        if (item === state.activeScreen) {
            node.setAttribute('aria-current', 'page');
        }
        return node;
    }

    function headerSubtitle() {
        if (isLiveSurface()) {
            const shop = state.shopName || state.branding?.name || titleCase(state.tenant);
            return state.businessDate ? `${shop} · ${formatBusinessDate(state.businessDate)}` : shop;
        }
        return 'No ledger cached';
    }

    function formatBusinessDate(iso) {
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

    function renderHeader() {
        const header = el('header', 'site-header');
        const top = el('div', 'header-top');
        const titles = el('div', 'header-titles');
        titles.append(
            el('h1', 'header-title', state.activeScreen),
            el('p', 'header-subtitle', headerSubtitle()),
        );
        top.append(titles);
        header.append(top);

        const stripCondition = conditionList()[0];
        if (stripCondition !== undefined) {
            const strip = el(
                'div',
                `header-status-strip${stripCondition.warning ? ' strip-warning' : ''}`,
            );
            strip.setAttribute('role', 'status');
            strip.dataset.condition = stripCondition.key;

            const left = el('div', 'strip-left');
            left.append(
                el('span', 'strip-state', stripCondition.title),
                el('span', 'strip-detail', stripCondition.detail),
            );
            strip.append(left);

            if (stripCondition.action !== null) {
                const action = button(
                    'strip-action',
                    stripCondition.action.label,
                    stripCondition.action.kind,
                    'strip-action',
                );
                strip.append(action);
            }
            header.append(strip);
        }

        return header;
    }

    function renderPhoneHeader() {
        const header = el('header', 'site-header phone-header');
        const top = el('div', 'header-top');
        const titles = el('div', 'header-titles');
        titles.append(
            el('h1', 'wordmark', 'Chiga'),
            el('p', 'header-subtitle', headerSubtitle()),
        );
        top.append(titles);
        if (!state.online) {
            top.append(el('span', 'phone-offline-chip', 'Offline'));
        }
        header.append(top);
        return header;
    }

    // The compact shell (CHIGA-D-122 · CHIGA-D-124). Below 1024px the desktop
    // rail is not rendered at all. The role's top screens sit in a floating
    // tab bar with icons; the three-dot More tab opens a sheet that lists
    // the rest of the functions by group (pinned first) — the phone pattern
    // Teams uses. render() decides from compactShell(); the breakpoint listener
    // re-renders, so both layouts follow the viewport.
    const ICONS = {
        Overview: '<rect x="4" y="4" width="7" height="7" rx="1"/><rect x="13" y="4" width="7" height="7" rx="1"/><rect x="4" y="13" width="7" height="7" rx="1"/><rect x="13" y="13" width="7" height="7" rx="1"/>',
        Approvals: '<path d="M12 3l7 3v6c0 4-3 6.5-7 9-4-2.5-7-5-7-9V6z"/><path d="M9 12l2 2 4-4"/>',
        Debtors: '<circle cx="9" cy="8" r="3"/><path d="M3 20c0-3.3 2.7-6 6-6s6 2.7 6 6"/><path d="M16 8.2a3 3 0 010 5.6"/><path d="M18 20c0-2.4-.9-4.3-2.5-5.3"/>',
        'Day close': '<rect x="4" y="5" width="16" height="16" rx="2"/><path d="M8 3v4M16 3v4M4 10h16"/><path d="M9 15l2 2 4-4"/>',
        'Cash book': '<path d="M5 5a2 2 0 012-2h10a2 2 0 012 2v14a2 2 0 01-2 2H7a2 2 0 01-2-2z"/><path d="M9 8h6M9 12h6M9 16h4"/>',
        Reports: '<path d="M4 20h16"/><path d="M7 16v-5M12 16V7M17 16v-3"/>',
        Production: '<path d="M3 20V10l6 3V10l6 3V6l6 3v11z"/><path d="M8 20v-3M13 20v-3"/>',
        'Load-out': '<path d="M3 7h11v8H3z"/><path d="M14 10h4l3 3v2h-7z"/><circle cx="7" cy="17.5" r="1.8"/><circle cx="17" cy="17.5" r="1.8"/>',
        Dispatch: '<path d="M12 21s-6-5.2-6-10a6 6 0 1112 0c0 4.8-6 10-6 10z"/><circle cx="12" cy="11" r="2.2"/>',
        Settlement: '<rect x="3" y="6" width="18" height="12" rx="2"/><circle cx="12" cy="12" r="2.5"/><path d="M6.5 9.5h.01M17.5 14.5h.01"/>',
        'Release queue': '<path d="M12 3l8 3v6c0 4.5-3.4 7.5-8 9-4.6-1.5-8-4.5-8-9V6z"/><path d="M9 12l2 2 4-4"/>',
        Batches: '<path d="M12 3l9 5-9 5-9-5z"/><path d="M3 13.5l9 5 9-5"/>',
        Shops: '<path d="M4 21V5a2 2 0 012-2h8a2 2 0 012 2v16"/><path d="M16 10h3a1 1 0 011 1v10"/><path d="M8 7h4M8 11h4M8 15h4"/><path d="M2 21h20"/>',
        Alerts: '<path d="M6 16V11a6 6 0 1112 0v5l1.5 2h-15z"/><path d="M10 20a2 2 0 004 0"/>',
        Health: '<path d="M3 12h4l2-6 4 12 2-6h6"/>',
        Verification: '<path d="M9 11l3 3 8-8"/><path d="M20 12v6a2 2 0 01-2 2H6a2 2 0 01-2-2V6a2 2 0 012-2h9"/>',
        More: '<circle cx="5" cy="12" r="1.7" fill="currentColor" stroke="none"/><circle cx="12" cy="12" r="1.7" fill="currentColor" stroke="none"/><circle cx="19" cy="12" r="1.7" fill="currentColor" stroke="none"/>',
        Close: '<path d="M6 6l12 12M18 6L6 18"/>',
        GroupMoney: '<circle cx="12" cy="12" r="8"/><path d="M12 7.5v9M9.5 10c0-1 1.1-1.8 2.5-1.8s2.5.8 2.5 1.8-1.1 1.6-2.5 1.9-2.5.9-2.5 1.9 1.1 1.8 2.5 1.8 2.5-.8 2.5-1.8"/>',
        GroupOperations: '<circle cx="12" cy="12" r="3"/><path d="M12 3v2.5M12 18.5V21M3 12h2.5M18.5 12H21M5.6 5.6l1.8 1.8M16.6 16.6l1.8 1.8M18.4 5.6l-1.8 1.8M7.4 16.6l-1.8 1.8"/>',
        GroupBooks: '<path d="M5 5a2 2 0 012-2h10a2 2 0 012 2v14a2 2 0 01-2 2H7a2 2 0 01-2-2z"/><path d="M9 8h6M9 12h6M9 16h4"/>',
        GroupSetup: '<path d="M4 7h8M16 7h4M4 17h4M12 17h8M4 12h2M10 12h10"/><circle cx="14" cy="7" r="2"/><circle cx="8" cy="17" r="2"/><circle cx="8" cy="12" r="2"/>',
        GroupStaff: '<circle cx="9" cy="8" r="3"/><path d="M3 20c0-3.3 2.7-6 6-6s6 2.7 6 6"/><path d="M16 8.2a3 3 0 010 5.6"/><path d="M18 20c0-2.4-.9-4.3-2.5-5.3"/>',
        GroupQuality: '<path d="M12 3l8 3v6c0 4.5-3.4 7.5-8 9-4.6-1.5-8-4.5-8-9V6z"/><path d="M9 12l2 2 4-4"/>',
        GroupTax: '<path d="M6 3h12v18l-3-2-3 2-3-2-3 2z"/><path d="M9 8h6M9 12h6"/>',
        GroupReadonly: '<path d="M2 12s3.6-6 10-6 10 6 10 6-3.6 6-10 6-10-6-10-6z"/><circle cx="12" cy="12" r="2.5"/>',
        GroupPlatform: '<rect x="4" y="4" width="16" height="7" rx="1.5"/><rect x="4" y="13" width="16" height="7" rx="1.5"/><path d="M8 7.5h.01M8 16.5h.01"/>',
    };

    const GROUP_ICONS = {
        Money: 'GroupMoney',
        Operations: 'GroupOperations',
        Books: 'GroupBooks',
        Setup: 'GroupSetup',
        Staff: 'GroupStaff',
        Quality: 'GroupQuality',
        Tax: 'GroupTax',
        'Read only': 'GroupReadonly',
        Platform: 'GroupPlatform',
    };

    function icon(name) {
        const node = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
        node.setAttribute('viewBox', '0 0 24 24');
        node.setAttribute('width', '20');
        node.setAttribute('height', '20');
        node.setAttribute('fill', 'none');
        node.setAttribute('stroke', 'currentColor');
        node.setAttribute('stroke-width', '1.8');
        node.setAttribute('stroke-linecap', 'round');
        node.setAttribute('stroke-linejoin', 'round');
        node.setAttribute('aria-hidden', 'true');
        node.innerHTML = ICONS[name] ?? '<circle cx="12" cy="12" r="3"/>';
        return node;
    }

    function renderPhoneTopbar() {
        const bar = el('header', 'phone-topbar');
        bar.append(el('div', 'phone-topbar-wordmark', 'Chiga'));
        return bar;
    }

    function phoneTabItems(roleKey) {
        const role = ROLES[roleKey];
        if (role.phone) {
            return role.groups[0][1];
        }
        return role.tabs ?? [];
    }

    function compactTab(item) {
        const tab = button('phone-tab', '', 'screen', `tab:${item}`);
        tab.dataset.screen = item;
        tab.append(icon(item), el('span', 'phone-tab-label', item));
        tab.setAttribute('aria-label', item);
        if (item === state.activeScreen) {
            tab.setAttribute('aria-current', 'page');
        }
        return tab;
    }

    function renderPhoneTabs(roleKey) {
        const role = ROLES[roleKey];
        const tabs = el('nav', 'phone-tabs');
        tabs.setAttribute('aria-label', 'Phone tabs');
        const items = phoneTabItems(roleKey);
        if (role.phone) {
            for (const item of items) {
                const tab = button('phone-tab', item, 'screen', `tab:${item}`);
                tab.dataset.screen = item;
                if (item === state.activeScreen) {
                    tab.setAttribute('aria-current', 'page');
                }
                tabs.append(tab);
            }
            return tabs;
        }
        for (const item of items) {
            tabs.append(compactTab(item));
        }
        const more = button('phone-tab phone-tab-more', '', 'toggle-menu', 'tab:more');
        more.append(icon('More'), el('span', 'phone-tab-label', 'More'));
        more.setAttribute('aria-label', 'More');
        more.setAttribute('aria-expanded', state.menuOpen ? 'true' : 'false');
        more.setAttribute('aria-controls', 'more-sheet');
        if (!items.includes(state.activeScreen)) {
            more.setAttribute('aria-current', 'page');
        }
        tabs.append(more);
        return tabs;
    }

    function moreRow(item, groupLabel) {
        const row = button('more-item', '', 'screen', `more:${item}`);
        row.dataset.screen = item;
        const glyph = Object.prototype.hasOwnProperty.call(ICONS, item)
            ? item
            : (GROUP_ICONS[groupLabel] ?? null);
        row.append(icon(glyph ?? item), el('span', 'more-item-label', item));
        if (item === state.activeScreen) {
            row.setAttribute('aria-current', 'page');
        }
        return row;
    }

    function renderMoreSheet(roleKey) {
        const role = ROLES[roleKey];
        const layer = el('div', 'more-layer');
        const scrim = button('more-scrim', '', 'close-menu');
        scrim.tabIndex = -1;
        scrim.setAttribute('aria-label', 'Close menu');
        layer.append(scrim);

        const sheet = el('div', 'more-sheet');
        sheet.id = 'more-sheet';
        sheet.setAttribute('role', 'dialog');
        sheet.setAttribute('aria-modal', 'true');
        sheet.setAttribute('aria-label', 'More');

        const head = el('div', 'more-head');
        const close = button('more-close', '', 'close-menu', 'more-close');
        close.append(icon('Close'));
        close.setAttribute('aria-label', 'Close');
        head.append(close, el('h2', 'more-title', 'More'), el('span', 'more-head-spacer'));
        sheet.append(head);

        const body = el('div', 'more-body');
        if (role.pinned !== null) {
            body.append(el('div', 'more-caption', 'Pinned'));
            const card = el('div', 'more-card');
            card.append(moreRow(role.pinned, 'Pinned'));
            body.append(card);
        }
        body.append(el('div', 'more-caption', 'All'));
        for (const [groupLabel, items] of role.groups) {
            if (items.length === 0) {
                continue;
            }
            if (groupLabel === 'Setup') {
                const open = state.openSetup;
                const toggle = button('more-item more-toggle', '', 'toggle-setup', 'setup-disclosure');
                toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
                toggle.append(
                    icon('GroupSetup'),
                    el('span', 'more-item-label', `Setup · ${items.length}`),
                    el('span', 'more-toggle-caret', open ? '▾' : '▸'),
                );
                const card = el('div', 'more-card');
                card.append(toggle);
                if (open) {
                    for (const item of items) {
                        card.append(moreRow(item, groupLabel));
                    }
                }
                body.append(card);
                continue;
            }
            body.append(el('div', 'more-group-label', groupLabel));
            const card = el('div', 'more-card');
            for (const item of items) {
                card.append(moreRow(item, groupLabel));
            }
            body.append(card);
        }
        body.append(button('more-item more-signout', 'Sign out', 'sign-out', 'more-signout'));
        sheet.append(body);
        layer.append(sheet);
        return layer;
    }

    function renderSurface() {
        const surface = el('section', 'surface');
        if (isLiveSurface()) {
            surface.setAttribute('aria-label', 'Screen');
            return surface;
        }
        surface.setAttribute('aria-label', 'Shell states');
        const cards = shellCards();
        if (cards.length === 0) {
            surface.append(el('p', 'shell-surface-note', 'No ledger cached'));
            return surface;
        }

        const grid = el('div', 'shell-states');
        grid.setAttribute('aria-live', 'polite');
        for (const card of cards) {
            const node = el('article', 'shell-state');
            node.dataset.state = card.key;
            node.append(
                el('div', 'shell-state-title', card.title),
                el('div', 'shell-state-detail', card.detail),
                el('div', 'shell-state-divider'),
            );
            if (card.action === null) {
                node.append(el('span', 'shell-state-none', '—'));
            } else {
                node.append(button(
                    'shell-state-action',
                    card.action.label,
                    card.action.kind,
                    `card-action:${card.key}`,
                ));
            }
            grid.append(node);
        }
        surface.append(grid);
        return surface;
    }

    function isLiveSurface() {
        return state.authState === 'app' || state.authState === 'platform';
    }

    function renderBoot(root) {
        const shell = el('div', 'access-shell');
        const header = el('header', 'access-head');
        const titles = el('div');
        titles.append(
            el('h1', 'header-title', 'Access'),
            el('p', 'header-subtitle', `${state.shopName || titleCase(state.tenant)} · factory operations`),
        );
        header.append(titles, el('span', 'access-status', 'Session · checking'));
        shell.append(header);
        const loading = el('div', 'screen-loading');
        loading.append(el('span', 'state-chip', 'Loading'), el('span', 'loading-text', 'Reading session'));
        shell.append(loading);
        root.replaceChildren(shell);
    }

    function render(focusKey) {
        const root = document.getElementById('root');
        if (!root) {
            return;
        }

        if (state.authState === 'platform-login') {
            window.ChigaScreens.renderPlatformLogin(root, {
                onSignedIn: (session) => {
                    state.platformSession = session;
                    state.authState = 'platform';
                    state.role = 'platform';
                    const params = new URLSearchParams(window.location.search);
                    state.activeScreen = screenForRole('platform', params.get('screen'))
                        || firstScreen('platform');
                    state.openSetup = false;
                    void (async () => {
                        await loadBusinessDate();
                        render();
                    })();
                },
            });
            return;
        }

        if (state.authState === 'login') {
            window.ChigaScreens.renderLogin(root, {
                tenant: state.tenant,
                tenantLabel: titleCase(state.tenant),
                shopName: state.shopName || state.branding?.name || titleCase(state.tenant),
                ownerLogin: state.tenant === 'ashaiman' ? 'owner@chiga.local' : '',
                notice: state.loginNotice,
                onSignedIn: (session) => {
                    void acceptSession(session);
                },
                onNavigate: (path) => navigateTo(path),
            });
            return;
        }

        if (state.authState === 'setup') {
            window.ChigaScreens.renderSetup(root, {
                onNavigate: (path) => navigateTo(path),
                onCreated: (data) => {
                    const createdTenant = data?.tenantId || state.tenant;
                    try {
                        window.sessionStorage.setItem('chiga.tenant', createdTenant);
                    } catch {
                        // Storage can be blocked; the redirect still carries the tenant.
                    }
                    window.location.assign(
                        `/login?tenant=${encodeURIComponent(createdTenant)}&created=1`,
                    );
                },
            });
            return;
        }

        if (state.authState === 'boot') {
            renderBoot(root);
            return;
        }

        if (state.role === 'rider' && riderState.view !== null) {
            const riderShell = renderRiderSurface();
            root.replaceChildren(riderShell);
            if (focusKey) {
                const riderTarget = root.querySelector(`[data-focus="${focusKey.replaceAll('"', '')}"]`);
                if (riderTarget) {
                    riderTarget.focus();
                }
            }
            return;
        }

        const shell = el('div', 'app-shell');
        shell.dataset.role = state.role;
        let surface;
        if (ROLES[state.role].phone) {
            shell.classList.add('phone-shell');
            const main = el('main', 'main phone-main');
            surface = renderSurface();
            appendNotices(main);
            main.append(renderPhoneHeader(), surface, renderPhoneTabs(state.role));
            shell.append(main);
        } else if (compactShell()) {
            shell.classList.add('compact-shell');
            const main = el('main', 'main');
            surface = renderSurface();
            appendNotices(main);
            main.append(renderPhoneTopbar(), renderHeader(), surface);
            if (state.menuOpen) {
                main.inert = true;
            }
            shell.append(main, renderPhoneTabs(state.role));
            if (state.menuOpen) {
                shell.append(renderMoreSheet(state.role));
            }
        } else {
            shell.append(renderRail(state.role));
            const main = el('main', 'main');
            surface = renderSurface();
            appendNotices(main);
            main.append(renderHeader(), surface);
            shell.append(main);
        }

        root.replaceChildren(shell);

        if (compactShell() && state.menuOpen) {
            const current = root.querySelector('.more-sheet .more-item[aria-current="page"]');
            if (current) {
                current.scrollIntoView({ block: 'center' });
            }
        }

        if (isLiveSurface() && surface) {
            void window.ChigaScreens.mount(surface, screenContext());
        }

        if (focusKey) {
            const target = root.querySelector(`[data-focus="${focusKey.replaceAll('"', '')}"]`);
            if (target) {
                target.focus();
            }
        }
    }

    async function promptInstall() {
        const event = state.installEvent;
        if (event === null) {
            return;
        }
        state.installEvent = null;
        render();
        try {
            await event.prompt();
            await event.userChoice;
        } catch {
            // The browser can refuse the prompt; the condition simply ends.
        }
    }

    async function applyUpdate() {
        if (state.reloading) {
            return;
        }
        state.reloading = true;
        state.reloadRequested = true;

        let registration = state.swRegistration;
        if (registration === null && 'serviceWorker' in navigator) {
            registration = await navigator.serviceWorker.getRegistration();
        }

        if (registration !== null && registration.waiting !== null) {
            registration.waiting.postMessage({ type: 'SKIP_WAITING' });
        } else {
            window.location.reload();
        }
    }

    async function fetchSession() {
        try {
            const response = await fetch(
                `/api/v1/tenants/${encodeURIComponent(state.tenant)}/access/session`,
                {
                    credentials: 'include',
                    headers: { accept: 'application/json' },
                },
            );
            if (!response.ok) {
                return null;
            }
            return await response.json();
        } catch {
            return null;
        }
    }

    async function fetchPlatformSession() {
        try {
            const response = await fetch('/api/v1/ops/session', {
                credentials: 'include',
                headers: { accept: 'application/json' },
            });
            if (!response.ok) {
                return null;
            }
            return await response.json();
        } catch {
            return null;
        }
    }

    async function loadBranding() {
        try {
            const response = await fetch(
                `/api/v1/tenants/${encodeURIComponent(state.tenant)}/branding`,
                { headers: { accept: 'application/json' } },
            );
            if (response.ok) {
                state.branding = await response.json();
                state.shopName = state.branding?.name || titleCase(state.tenant);
                return;
            }
        } catch {
            // Branding is cosmetic; the tenant label remains available.
        }
        if (!state.shopName) {
            state.shopName = titleCase(state.tenant);
        }
    }

    async function loadBusinessDate() {
        if (!state.businessDate) {
            try {
                const stored = window.sessionStorage.getItem('chiga.date');
                if (stored) {
                    state.businessDate = stored.slice(0, 10);
                }
            } catch {
                // Storage can be blocked.
            }
        }
        if (!state.businessDate) {
            try {
                const response = await fetch(
                    `/api/v1/tenants/${encodeURIComponent(state.tenant)}/meta/business_date`,
                    { credentials: 'include', headers: { accept: 'application/json' } },
                );
                if (response.ok) {
                    const data = await response.json();
                    if (data?.value) {
                        state.businessDate = String(data.value).slice(0, 10);
                    }
                }
            } catch {
                // Fall through to the local date.
            }
        }
        if (!state.businessDate) {
            const now = new Date();
            state.businessDate = [
                now.getFullYear(),
                String(now.getMonth() + 1).padStart(2, '0'),
                String(now.getDate()).padStart(2, '0'),
            ].join('-');
        }
    }

    function writeUrl() {
        if (!isLiveSurface()) {
            return;
        }
        const params = new URLSearchParams();
        params.set('tenant', state.tenant);
        if (state.activeScreen !== firstScreen(state.role)) {
            params.set('screen', state.activeScreen);
        }
        if (state.businessDate) {
            params.set('date', state.businessDate);
        }
        for (const [key, value] of Object.entries(state.query)) {
            if (value !== null && value !== undefined && value !== '' && !params.has(key)) {
                params.set(key, value);
            }
        }
        const path = window.location.pathname === '/platform' ? '/platform' : '/';
        window.history.replaceState({}, '', `${path}?${params.toString()}`);
    }

    function screenContext() {
        return {
            tenant: state.tenant,
            businessDate: state.businessDate,
            csrf: state.session?.csrfToken || '',
            session: state.session,
            platform: state.platformSession,
            platformCsrf: state.platformSession?.csrfToken || '',
            role: state.role,
            query: state.query,
            shopName: state.shopName,
            screen: state.activeScreen,
            refresh: () => {
                render();
            },
            navigate: (screen) => setScreen(screen),
            updateQuery: (patch) => {
                state.query = { ...state.query, ...patch };
                writeUrl();
                render();
            },
            setBusinessDate: (date) => {
                state.businessDate = String(date || '').slice(0, 10);
                try {
                    window.sessionStorage.setItem('chiga.date', state.businessDate);
                } catch {
                    // Storage can be blocked.
                }
                writeUrl();
                render();
            },
            onUnauthorized: () => {
                void showLogin('Session · signed out');
            },
        };
    }

    async function acceptSession(session) {
        state.session = session;
        try {
            window.sessionStorage.setItem('chiga.csrf', session.csrfToken || '');
        } catch {
            // Storage can be blocked; the cookie still carries the session.
        }
        state.role = roleFromSession(session);
        state.authState = 'app';
        state.loginNotice = '';
        const params = new URLSearchParams(window.location.search);
        const requested = params.get('screen');
        state.activeScreen = screenForRole(state.role, requested) || firstScreen(state.role);
        state.openSetup = isSetupScreen(state.role, state.activeScreen);
        await loadBusinessDate();
        await loadTenantStatus();
        writeUrl();
        render();
        if (state.role === 'rider') {
            riderState.tenant = state.tenant;
            riderState.initialized = false;
            void initRider();
        }
    }

    async function showLogin(notice = '') {
        state.session = null;
        state.tenantStatus = null;
        state.role = 'owner';
        state.activeScreen = 'Overview';
        state.loginNotice = notice;
        state.authState = 'login';
        try {
            window.sessionStorage.removeItem('chiga.csrf');
        } catch {
            // Storage can be blocked.
        }
        await loadBranding();
        window.history.replaceState(
            {},
            '',
            `/login?tenant=${encodeURIComponent(state.tenant)}`,
        );
        render();
    }

    async function signOut() {
        if (state.role === 'platform') {
            const platform = state.platformSession;
            if (platform?.csrfToken) {
                try {
                    await fetch('/api/v1/ops/sign-out', {
                        method: 'POST',
                        credentials: 'include',
                        headers: {
                            accept: 'application/json',
                            'x-csrf-token': platform.csrfToken,
                        },
                    });
                } catch {
                    // The platform cookie still expires at its server-side session end.
                }
            }
            state.platformSession = null;
            state.authState = 'platform-login';
            state.role = 'platform';
            window.history.replaceState({}, '', '/platform');
            render();
            return;
        }
        const session = state.session;
        if (session?.csrfToken) {
            try {
                await fetch(
                    `/api/v1/tenants/${encodeURIComponent(state.tenant)}/access/sign-out`,
                    {
                        method: 'POST',
                        credentials: 'include',
                        headers: {
                            accept: 'application/json',
                            'x-csrf-token': session.csrfToken,
                        },
                    },
                );
            } catch {
                // A failed sign-out still clears the local view; the cookie
                // expires at its server-side session end.
            }
        }
        await showLogin();
    }

    function navigateTo(path) {
        const url = new URL(path, window.location.origin);
        // A new shop is not scoped to the shop you came from: the setup URL
        // carries no tenant (CHIGA-D-127).
        if (url.pathname !== '/setup' && !url.searchParams.has('tenant')) {
            url.searchParams.set('tenant', state.tenant);
        }
        const target = `${url.pathname}${url.search}`;
        window.history.pushState({}, '', target);
        if (url.pathname === '/setup') {
            state.authState = 'setup';
            render();
            return;
        }
        if (url.pathname === '/login') {
            state.authState = 'login';
            render();
            return;
        }
        window.location.assign(target);
    }

    async function loadPlatformNotice() {
        try {
            const response = await fetch('/api/v1/public/platform-notice', {
                headers: { accept: 'application/json' },
            });
            if (!response.ok) {
                return;
            }
            const data = await response.json();
            if (data && typeof data === 'object') {
                state.platformNotice = data;
            }
        } catch {
            // The notice is cosmetic; the shell renders without it.
        }
    }

    function renderPlatformNoticeStrip() {
        const notice = state.platformNotice;
        if (!notice || (!notice.maintenance && !notice.announcement)) {
            return null;
        }
        const text = notice.maintenance
            ? (notice.maintenanceNotice || 'Maintenance · shop writes paused')
            : notice.announcement;
        const strip = el('div', 'platform-notice', text);
        strip.setAttribute('role', 'status');
        return strip;
    }

    // CHIGA-D-156 (BO-02): the shop's own state strip. Grace, restricted,
    // suspended and canceled each say what the shop can still do; a closed
    // shop never reaches the shell (its tenant API is off).
    async function loadTenantStatus() {
        if (!state.tenant) {
            state.tenantStatus = null;
            return;
        }
        try {
            const response = await fetch(
                `/api/v1/tenants/${encodeURIComponent(state.tenant)}/status`,
                { credentials: 'include', headers: { accept: 'application/json' } },
            );
            if (!response.ok) {
                state.tenantStatus = null;
                return;
            }
            const data = await response.json();
            state.tenantStatus = data && typeof data === 'object' ? data : null;
        } catch {
            // The strip is cosmetic; the shell renders without it.
            state.tenantStatus = null;
        }
    }

    function renderTenantStatusStrip() {
        const status = state.tenantStatus;
        if (!status || !status.lifecycle || status.lifecycle === 'active') {
            return null;
        }
        const parts = [status.stateLabel || 'Shop state'];
        if (status.lifecycle === 'grace' || status.lifecycle === 'restricted') {
            if (status.invoiceNo) {
                parts.push(`Bill ${status.invoiceNo}`);
            }
            if (status.paymentInstructions) {
                parts.push(status.paymentInstructions);
            }
        } else if (status.lifecycle === 'suspended') {
            if (status.invoiceNo) {
                parts.push(`Bill ${status.invoiceNo} · payment overdue`);
            }
        } else if (status.lifecycle === 'canceled') {
            parts.push('Export backup in Shop settings');
        }
        const strip = el('div', 'platform-notice', parts.join(' · '));
        strip.setAttribute('role', 'status');
        return strip;
    }

    function appendNotices(main) {
        const notices = [renderTenantStatusStrip(), renderPlatformNoticeStrip()];
        for (const notice of notices) {
            if (notice) {
                main.append(notice);
            }
        }
    }

    async function bootstrap() {
        const path = window.location.pathname.replace(/\/+$/, '') || '/';
        const params = new URLSearchParams(window.location.search);
        await loadPlatformNotice();

        if (path === '/setup') {
            // The new-shop wizard is not a tenant surface: drop a tenant
            // query left on the URL and read no shop's branding.
            if (params.has('tenant')) {
                params.delete('tenant');
                const rest = params.toString();
                window.history.replaceState({}, '', `/setup${rest ? `?${rest}` : ''}`);
            }
            state.authState = 'setup';
            render();
            return;
        }

        if (params.has('role') && path !== '/login' && path !== '/platform') {
            state.authState = 'preview';
            state.role = roleFromLocation();
            state.activeScreen = screenForRole(state.role, params.get('screen'))
                || firstScreen(state.role);
            state.openSetup = isSetupScreen(state.role, state.activeScreen);
            render();
            if (state.role === 'rider') {
                void initRider();
            }
            return;
        }

        await loadBranding();

        if (path === '/platform') {
            const platformSession = await fetchPlatformSession();
            state.role = 'platform';
            state.activeScreen = screenForRole('platform', params.get('screen'))
                || firstScreen('platform');
            state.openSetup = false;
            if (platformSession) {
                state.platformSession = platformSession;
                state.authState = 'platform';
                await loadBusinessDate();
            } else {
                state.authState = 'platform-login';
            }
            render();
            return;
        }

        if (path === '/login') {
            const session = await fetchSession();
            if (session) {
                await acceptSession(session);
                return;
            }
            state.authState = 'login';
            render();
            return;
        }

        const session = await fetchSession();
        if (session) {
            await acceptSession(session);
            return;
        }
        state.authState = 'login';
        render();
    }

    function setScreen(screen, focusKey) {
        const valid = screenForRole(state.role, screen);
        if (valid === null) {
            return;
        }
        state.activeScreen = valid;
        state.menuOpen = false;
        state.openSetup = isSetupScreen(state.role, valid);
        state.query = {};
        if (isLiveSurface()) {
            writeUrl();
        }
        render(focusKey);
    }

    function onRootClick(event) {
        const target = event.target instanceof Element
            ? event.target.closest('button')
            : null;
        if (target === null) {
            return;
        }

        if (target.dataset.screen !== undefined) {
            setScreen(target.dataset.screen, target.dataset.focus);
            return;
        }

        switch (target.dataset.action) {
            case 'toggle-setup':
                if (isSetupScreen(state.role, state.activeScreen)) {
                    return;
                }
                state.openSetup = !state.openSetup;
                render('setup-disclosure');
                break;
            case 'toggle-menu':
                state.menuOpen = !state.menuOpen;
                render(state.menuOpen ? 'more-close' : 'tab:more');
                break;
            case 'close-menu':
                state.menuOpen = false;
                render('tab:more');
                break;
            case 'install':
                void promptInstall();
                break;
            case 'reload':
                void applyUpdate();
                break;
            case 'sign-out':
                void signOut();
                break;
            default:
                break;
        }
    }

    // ---------------------------------------------------------------- rider handset
    // The rider PWA holds only its own cached trip and sealed outbox. The PIN
    // unwraps a per-device AES-GCM key; only salt, iterations, wrapped key and
    // failure count are stored, never the PIN or a PIN hash. Five wrong attempts
    // clear the handset (wrapped key, cached trip, sealed outbox and shell cache).

    const RIDER_DB_NAME = 'chiga-rider';
    const RIDER_TRIP_ID = 'trip.cache';
    const RIDER_CONFLICT_PREFIX = 'conflict.';
    const RIDER_PIN_ITERATIONS = 600000;
    const RIDER_PIN_MAX_ATTEMPTS = 5;
    const RIDER_CLIENT_VERSION = '1.4.0';
    const RIDER_SKIP_REASONS = ['Shop closed', 'Owner absent', 'Refused delivery'];
    const riderEncoder = new TextEncoder();
    const riderDecoder = new TextDecoder();

    const riderState = {
        initialized: false,
        view: null,
        tenant: '',
        meta: null,
        dek: null,
        pendingTrip: null,
        trip: null,
        events: [],
        queueCount: 0,
        pinError: '',
        attemptsLeft: RIDER_PIN_MAX_ATTEMPTS,
        activeTab: 'Today',
        overlay: null,
        lastSynced: null,
        shopLabel: 'Chiga',
        riderLabel: '',
        unlocking: false,
        pause: null,
        conflicts: [],
        lostQueueCount: 0,
        syncing: false,
        deviceId: '',
        revokedTitle: '',
        revokedIdentity: '',
        overlayReturnFocus: null,
    };

    let riderDbPromise = null;

    function riderOpenDb() {
        if (riderDbPromise !== null) {
            return riderDbPromise;
        }
        riderDbPromise = new Promise((resolve, reject) => {
            const request = indexedDB.open(RIDER_DB_NAME, 1);
            request.onupgradeneeded = () => {
                const db = request.result;
                if (!db.objectStoreNames.contains('meta')) {
                    db.createObjectStore('meta');
                }
                if (!db.objectStoreNames.contains('records')) {
                    db.createObjectStore('records');
                }
            };
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
        return riderDbPromise;
    }

    async function riderIdbGet(storeName, key) {
        const db = await riderOpenDb();
        return new Promise((resolve, reject) => {
            const request = db.transaction(storeName, 'readonly').objectStore(storeName).get(key);
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
    }

    async function riderIdbPut(storeName, key, value) {
        const db = await riderOpenDb();
        return new Promise((resolve, reject) => {
            const tx = db.transaction(storeName, 'readwrite');
            tx.objectStore(storeName).put(value, key);
            tx.oncomplete = () => resolve();
            tx.onerror = () => reject(tx.error);
        });
    }

    async function riderIdbDelete(storeName, key) {
        const db = await riderOpenDb();
        return new Promise((resolve, reject) => {
            const tx = db.transaction(storeName, 'readwrite');
            tx.objectStore(storeName).delete(key);
            tx.oncomplete = () => resolve();
            tx.onerror = () => reject(tx.error);
        });
    }

    async function riderIdbClear(storeName) {
        const db = await riderOpenDb();
        return new Promise((resolve, reject) => {
            const tx = db.transaction(storeName, 'readwrite');
            tx.objectStore(storeName).clear();
            tx.oncomplete = () => resolve();
            tx.onerror = () => reject(tx.error);
        });
    }

    async function riderIdbKeys(storeName) {
        const db = await riderOpenDb();
        return new Promise((resolve, reject) => {
            const request = db.transaction(storeName, 'readonly').objectStore(storeName).getAllKeys();
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
    }

    async function riderIdbGetAll(storeName) {
        const db = await riderOpenDb();
        return new Promise((resolve, reject) => {
            const request = db.transaction(storeName, 'readonly').objectStore(storeName).getAll();
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
    }

    function riderToBase64(bytes) {
        let binary = '';
        for (let index = 0; index < bytes.length; index += 1) {
            binary += String.fromCharCode(bytes[index]);
        }
        return btoa(binary);
    }

    function riderFromBase64(text) {
        const binary = atob(text);
        const bytes = new Uint8Array(binary.length);
        for (let index = 0; index < binary.length; index += 1) {
            bytes[index] = binary.charCodeAt(index);
        }
        return bytes;
    }

    async function riderDeriveKek(pin, salt, iterations) {
        const base = await crypto.subtle.importKey(
            'raw',
            riderEncoder.encode(pin),
            'PBKDF2',
            false,
            ['deriveKey'],
        );
        return crypto.subtle.deriveKey(
            { name: 'PBKDF2', salt, iterations, hash: 'SHA-256' },
            base,
            { name: 'AES-GCM', length: 256 },
            false,
            ['encrypt', 'decrypt'],
        );
    }

    async function riderCreateVault(pin) {
        const salt = crypto.getRandomValues(new Uint8Array(16));
        const kek = await riderDeriveKek(pin, salt, RIDER_PIN_ITERATIONS);
        const rawDek = crypto.getRandomValues(new Uint8Array(32));
        const dek = await crypto.subtle.importKey(
            'raw',
            rawDek,
            { name: 'AES-GCM', length: 256 },
            false,
            ['encrypt', 'decrypt'],
        );
        const iv = crypto.getRandomValues(new Uint8Array(12));
        const wrapped = await crypto.subtle.encrypt(
            { name: 'AES-GCM', iv, additionalData: riderEncoder.encode('chiga.rider.dek') },
            kek,
            rawDek,
        );
        return {
            meta: {
                version: 1,
                salt: riderToBase64(salt),
                iterations: RIDER_PIN_ITERATIONS,
                iv: riderToBase64(iv),
                wrapped: riderToBase64(new Uint8Array(wrapped)),
                failures: 0,
                label: riderState.riderLabel || 'Rider',
                shopLabel: riderState.shopLabel || 'Chiga',
                riderLabel: riderState.riderLabel || 'Rider',
            },
            dek,
        };
    }

    async function riderUnwrapVault(meta, pin) {
        const kek = await riderDeriveKek(pin, riderFromBase64(meta.salt), meta.iterations);
        const raw = await crypto.subtle.decrypt(
            {
                name: 'AES-GCM',
                iv: riderFromBase64(meta.iv),
                additionalData: riderEncoder.encode('chiga.rider.dek'),
            },
            kek,
            riderFromBase64(meta.wrapped),
        );
        return crypto.subtle.importKey(
            'raw',
            raw,
            { name: 'AES-GCM', length: 256 },
            false,
            ['encrypt', 'decrypt'],
        );
    }

    async function riderSeal(dek, id, payload) {
        const iv = crypto.getRandomValues(new Uint8Array(12));
        const data = await crypto.subtle.encrypt(
            { name: 'AES-GCM', iv, additionalData: riderEncoder.encode(id) },
            dek,
            riderEncoder.encode(JSON.stringify(payload)),
        );
        return { id, iv: riderToBase64(iv), data: riderToBase64(new Uint8Array(data)) };
    }

    async function riderUnseal(dek, record) {
        const plain = await crypto.subtle.decrypt(
            {
                name: 'AES-GCM',
                iv: riderFromBase64(record.iv),
                additionalData: riderEncoder.encode(record.id),
            },
            dek,
            riderFromBase64(record.data),
        );
        return JSON.parse(riderDecoder.decode(plain));
    }

    function riderMoney(minor) {
        const value = (Number(minor) || 0) / 100;
        return `GH¢${value.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
    }

    function riderTime() {
        const now = new Date();
        const hours = String(now.getHours()).padStart(2, '0');
        const minutes = String(now.getMinutes()).padStart(2, '0');
        return `${hours}:${minutes}`;
    }

    function riderNewId() {
        if (typeof crypto.randomUUID === 'function') {
            return crypto.randomUUID();
        }
        return `evt-${Date.now()}-${Math.floor(Math.random() * 1000000)}`;
    }

    function riderModeLabel(mode) {
        if (mode === 'momo') {
            return 'MoMo';
        }
        return mode === 'credit' ? 'credit' : 'cash';
    }

    function riderTodayUrl() {
        return `/api/v1/tenants/${encodeURIComponent(riderState.tenant)}/dispatch/rider/today`;
    }

    async function riderQueueCountFromDb() {
        try {
            const keys = await riderIdbKeys('records');
            return keys.filter((key) =>
                key !== RIDER_TRIP_ID && !String(key).startsWith(RIDER_CONFLICT_PREFIX)).length;
        } catch {
            return 0;
        }
    }

    async function riderEnsureDeviceId() {
        if (riderState.deviceId) {
            return riderState.deviceId;
        }
        let stored = '';
        try {
            stored = (await riderIdbGet('meta', 'deviceId')) || '';
        } catch {
            stored = '';
        }
        if (!stored) {
            const suffix = typeof crypto.randomUUID === 'function'
                ? crypto.randomUUID().slice(0, 8)
                : String(Date.now()).slice(-8);
            stored = `dev-${suffix}`;
            try {
                await riderIdbPut('meta', 'deviceId', stored);
            } catch {
                // A browser that refuses IndexedDB still gets an in-memory id.
            }
        }
        riderState.deviceId = stored;
        return stored;
    }

    async function riderWipeHandset(purgeShellCaches = true) {
        riderState.dek = null;
        riderState.trip = null;
        riderState.events = [];
        riderState.conflicts = [];
        riderState.pendingTrip = null;
        riderState.meta = null;
        riderState.queueCount = 0;
        riderState.overlay = null;
        riderState.pause = null;
        riderState.syncing = false;
        riderState.deviceId = '';
        try {
            await riderIdbClear('records');
            await riderIdbClear('meta');
        } catch {
            // The browser can refuse IndexedDB; the screen has nothing left to show.
        }
        if (!purgeShellCaches) {
            return;
        }
        try {
            if ('caches' in window) {
                const names = await caches.keys();
                await Promise.all(names.map((name) => caches.delete(name)));
            }
        } catch {
            // Cache Storage is best-effort on a locked-down browser.
        }
    }

    async function riderLoadHandset(dek, meta) {
        riderState.meta = meta;
        riderState.dek = dek;
        riderState.attemptsLeft = RIDER_PIN_MAX_ATTEMPTS;
        riderState.pinError = '';
        const records = await riderIdbGetAll('records');
        let trip = null;
        const events = [];
        const conflicts = [];
        for (const record of records) {
            if (!record || typeof record.id !== 'string') {
                continue;
            }
            try {
                const payload = await riderUnseal(dek, record);
                if (record.id === RIDER_TRIP_ID) {
                    trip = payload;
                } else if (record.id.startsWith(RIDER_CONFLICT_PREFIX)) {
                    conflicts.push(payload);
                } else {
                    events.push(payload);
                }
            } catch {
                // A record that cannot be opened is treated as absent.
            }
        }
        if (!trip && riderState.pendingTrip) {
            trip = riderState.pendingTrip;
            await riderIdbPut('records', RIDER_TRIP_ID, await riderSeal(dek, RIDER_TRIP_ID, trip));
        }
        if (!trip && riderState.tenant && navigator.onLine) {
            try {
                const response = await fetch(riderTodayUrl(), {
                    credentials: 'include',
                    headers: { accept: 'application/json' },
                });
                if (response.ok) {
                    trip = await response.json();
                    await riderIdbPut('records', RIDER_TRIP_ID, await riderSeal(dek, RIDER_TRIP_ID, trip));
                }
            } catch {
                // Offline without a cache is an error state on the gate, not a crash.
            }
        }
        if (!trip) {
            riderState.dek = null;
            riderState.meta = meta;
            riderState.view = 'unlock';
            riderState.pinError = 'Trip · not cached';
            render();
            return;
        }
        riderState.trip = trip;
        riderState.pendingTrip = null;
        riderState.events = events.sort((left, right) => (left.localSeq || 0) - (right.localSeq || 0));
        riderState.conflicts = conflicts.sort((left, right) =>
            (Number(left.sequence) || 0) - (Number(right.sequence) || 0));
        riderState.queueCount = riderState.events.length;
        riderState.deviceId = (await riderIdbGet('meta', 'deviceId')) || '';
        riderState.pause = null;
        riderState.shopLabel = trip.shopName || 'Chiga';
        riderState.riderLabel = `${trip.riderName || ''} · ${trip.vehiclePlate || ''}`;
        riderState.view = 'handset';
        riderState.activeTab = 'Today';
        riderState.overlay = null;
        render();
    }

    async function initRider() {
        if (state.role !== 'rider' || riderState.initialized) {
            return;
        }
        riderState.initialized = true;
        const params = new URLSearchParams(window.location.search);
        riderState.tenant = params.get('tenant')
            || (state.authState === 'app' ? state.tenant : '');
        try {
            const meta = await riderIdbGet('meta', 'vault');
            riderState.lastSynced = (await riderIdbGet('meta', 'lastSynced')) || null;
            if (meta) {
                riderState.meta = meta;
                riderState.shopLabel = meta.shopLabel || 'Chiga';
                riderState.riderLabel = meta.riderLabel || meta.label || '';
                riderState.attemptsLeft = Math.max(
                    0,
                    RIDER_PIN_MAX_ATTEMPTS - (Number(meta.failures) || 0),
                );
                riderState.queueCount = await riderQueueCountFromDb();
                riderState.view = 'unlock';
                render();
                return;
            }
            if (riderState.tenant && navigator.onLine) {
                const response = await fetch(riderTodayUrl(), {
                    credentials: 'include',
                    headers: { accept: 'application/json' },
                });
                if (response.ok) {
                    const trip = await response.json();
                    riderState.pendingTrip = trip;
                    riderState.shopLabel = trip.shopName || 'Chiga';
                    riderState.riderLabel = `${trip.riderName || ''} · ${trip.vehiclePlate || ''}`;
                    riderState.view = 'setup';
                    render();
                }
            }
        } catch {
            // A failed rider boot stays on the static shell; it is not a crash.
        }
    }

    async function riderSetupPin() {
        const first = document.querySelector('[data-rider-pin="new"]');
        const second = document.querySelector('[data-rider-pin="confirm"]');
        const firstValue = first ? first.value.trim() : '';
        const secondValue = second ? second.value.trim() : '';
        if (!/^\d{6}$/.test(firstValue)) {
            riderState.pinError = 'PIN · 6 digits required';
            render();
            return;
        }
        if (firstValue !== secondValue) {
            riderState.pinError = 'PIN · does not match';
            render();
            return;
        }
        const vault = await riderCreateVault(firstValue);
        const trip = riderState.pendingTrip;
        if (trip) {
            await riderIdbPut(
                'records',
                RIDER_TRIP_ID,
                await riderSeal(vault.dek, RIDER_TRIP_ID, trip),
            );
        }
        await riderIdbPut('meta', 'vault', vault.meta);
        riderState.meta = vault.meta;
        riderState.dek = vault.dek;
        riderState.pendingTrip = null;
        riderState.trip = trip;
        riderState.events = [];
        riderState.conflicts = [];
        riderState.queueCount = 0;
        riderState.pause = null;
        riderState.attemptsLeft = RIDER_PIN_MAX_ATTEMPTS;
        riderState.pinError = '';
        riderState.shopLabel = (trip && trip.shopName) || riderState.shopLabel;
        if (trip) {
            riderState.riderLabel = `${trip.riderName || ''} · ${trip.vehiclePlate || ''}`;
        }
        riderState.view = 'handset';
        riderState.activeTab = 'Today';
        render();
    }

    async function riderAttemptUnlock() {
        if (riderState.unlocking) {
            return;
        }
        const input = document.querySelector('[data-rider-pin="unlock"]');
        const pin = input ? input.value.trim() : '';
        if (!/^\d{6}$/.test(pin)) {
            riderState.pinError = 'PIN · 6 digits required';
            render();
            return;
        }
        riderState.unlocking = true;
        try {
            let meta;
            try {
                meta = await riderIdbGet('meta', 'vault');
            } catch {
                meta = null;
            }
            if (!meta) {
                riderState.view = null;
                render();
                return;
            }
            try {
                const dek = await riderUnwrapVault(meta, pin);
                meta.failures = 0;
                await riderIdbPut('meta', 'vault', meta);
                await riderLoadHandset(dek, meta);
            } catch {
                const failures = (Number(meta.failures) || 0) + 1;
                if (failures >= RIDER_PIN_MAX_ATTEMPTS) {
                    await riderWipeHandset();
                    riderState.view = null;
                    riderState.pinError = '';
                    render();
                    return;
                }
                meta.failures = failures;
                await riderIdbPut('meta', 'vault', meta);
                riderState.attemptsLeft = RIDER_PIN_MAX_ATTEMPTS - failures;
                riderState.pinError = '';
                render();
            }
        } finally {
            riderState.unlocking = false;
        }
    }

    async function riderForgetPin() {
        await riderWipeHandset();
        riderState.view = null;
        riderState.pinError = '';
        render();
    }

    function riderPinField(label, key) {
        const field = el('div', 'rider-pin-field');
        const boxes = el('div', 'rider-pin-boxes');
        const boxList = [];
        for (let index = 0; index < 6; index += 1) {
            const box = el('span', 'rider-pin-box');
            boxes.append(box);
            boxList.push(box);
        }
        const input = el('input', 'rider-pin-input');
        input.type = 'password';
        input.inputMode = 'numeric';
        input.autocomplete = 'off';
        input.maxLength = 6;
        input.setAttribute('aria-label', label);
        input.dataset.riderPin = key;
        input.addEventListener('input', () => {
            input.value = input.value.replace(/\D/g, '').slice(0, 6);
            boxList.forEach((box, index) => {
                box.textContent = index < input.value.length ? '•' : '';
            });
        });
        input.addEventListener('keydown', (event) => {
            if (event.key === 'Enter') {
                event.preventDefault();
                if (key === 'unlock') {
                    void riderAttemptUnlock();
                } else if (key === 'confirm') {
                    void riderSetupPin();
                }
            }
        });
        field.append(boxes, input);
        return field;
    }

    function riderButton(text, className, onClick, focusKey) {
        const node = button(className, text, 'rider-control');
        if (focusKey) {
            node.dataset.focus = focusKey;
        }
        node.addEventListener('click', (event) => {
            event.stopPropagation();
            onClick(event);
        });
        return node;
    }

    function riderShellWrap(extraClass) {
        const shell = el('div', `app-shell phone-shell rider-shell ${extraClass}`);
        shell.dataset.role = 'rider';
        const main = el('main', 'main phone-main');
        shell.append(main);
        return { shell, main };
    }

    function riderGateHeader(shop, identity, chipText) {
        const head = el('header', 'rider-head');
        head.append(el('div', 'rider-shop', shop));
        if (identity) {
            head.append(el('div', 'rider-identity', identity));
        }
        head.append(el('div', 'rider-chip', chipText));
        return head;
    }

    function renderRiderSetup() {
        const { shell, main } = riderShellWrap('rider-pin-setup');
        main.append(riderGateHeader(
            riderState.shopLabel,
            riderState.riderLabel,
            'Signed in · PIN not set',
        ));
        const body = el('section', 'rider-body');
        body.append(
            el('h1', 'rider-title', 'Set PIN'),
            el('p', 'rider-subtitle', '6 digits · unlocks this handset offline'),
            el('label', 'rider-label', 'New PIN'),
            riderPinField('New PIN', 'new'),
            el('label', 'rider-label', 'Confirm PIN'),
            riderPinField('Confirm PIN', 'confirm'),
        );
        if (riderState.pinError) {
            body.append(el('div', 'rider-error', riderState.pinError));
        }
        const setButton = riderButton('Set PIN and unlock', 'rider-primary', () => {
            void riderSetupPin();
        });
        setButton.dataset.focus = 'rider-set-pin';
        body.append(
            setButton,
            riderButton('Cancel', 'rider-muted', () => {
                void riderForgetPin();
            }),
            el('div', 'rider-note', '6 digits minimum · 8 recommended'),
            el('div', 'rider-note', 'Forgotten PIN · clear this handset and sign in again'),
        );
        const foot = el('footer', 'rider-foot');
        foot.append(el('div', 'rider-foot-line', 'PIN stays on this phone · no PIN hash is stored'));
        main.append(body, foot);
        return shell;
    }

    function renderRiderUnlock() {
        const { shell, main } = riderShellWrap('rider-pin-unlock');
        main.append(riderGateHeader(
            riderState.shopLabel,
            riderState.riderLabel,
            `Locked · ${riderState.queueCount} events queued`,
        ));
        const body = el('section', 'rider-body');
        body.append(
            el('h1', 'rider-title', 'Enter PIN'),
            el('p', 'rider-subtitle', '6 digits · unlocks the cached trip offline'),
            riderPinField('PIN', 'unlock'),
        );
        const statusText = riderState.pinError
            || `PIN · ${riderState.attemptsLeft} attempts left`;
        body.append(el('div', 'rider-error', statusText));
        const unlockButton = riderButton('Unlock', 'rider-primary', () => {
            void riderAttemptUnlock();
        });
        unlockButton.dataset.focus = 'rider-unlock';
        body.append(
            unlockButton,
            riderButton('Forgot PIN · sign in', 'rider-muted', () => {
                void riderForgetPin();
            }),
            el('div', 'rider-note', 'Five wrong tries clear this handset\'s cache'),
            el('div', 'rider-note', 'PIN · this handset only'),
        );
        const foot = el('footer', 'rider-foot');
        foot.append(
            el('div', 'rider-foot-line', `Last synced · ${riderState.lastSynced || '—'}`),
            el('div', 'rider-foot-line', `${riderState.queueCount} events queued · trip in transit`),
        );
        main.append(body, foot);
        return shell;
    }

    function riderMergedStops(trip, events) {
        const list = (trip && Array.isArray(trip.stops)) ? trip.stops : [];
        return list.map((stop) => {
            const event = events.find((item) =>
                item.stopId === stop.stopId
                || (item.tripNo === trip.tripNo && Number(item.stopSeq) === Number(stop.sequence)));
            if (!event) {
                return { ...stop };
            }
            if (event.status === 'skipped') {
                return {
                    ...stop,
                    status: 'skipped',
                    statusLabel: 'Skipped · no document',
                    reason: event.reason,
                    countedAsServed: false,
                };
            }
            if (event.status === 'pending_approval') {
                return {
                    ...stop,
                    status: 'pending_approval',
                    statusLabel: 'Pending approval',
                    pendingBags: event.bags,
                    pendingValueMinor: event.amountMinor,
                    pendingValueLabel: riderMoney(event.amountMinor),
                    pendingLabel: `${event.bags} bags · ${riderMoney(event.amountMinor)} credit · stop ${stop.sequence}`,
                    pendingRequestNo: event.requestNo || stop.pendingRequestNo || null,
                    countedAsServed: false,
                };
            }
            return {
                ...stop,
                status: 'recorded',
                statusLabel: 'Recorded',
                recordedBags: event.bags,
                paymentMode: event.paymentMode,
                recordedValueMinor: event.amountMinor,
                recordedValueLabel: riderMoney(event.amountMinor),
                recordedLabel: `${event.bags} bags · ${riderMoney(event.amountMinor)} ${riderModeLabel(event.paymentMode)} · stop ${stop.sequence}`,
                countedAsServed: true,
            };
        });
    }

    function riderTotals(stops) {
        const totals = { cashMinor: 0, momoMinor: 0, creditMinor: 0 };
        for (const stop of stops) {
            if (stop.status !== 'recorded') {
                continue;
            }
            if (stop.paymentMode === 'cash') {
                totals.cashMinor += Number(stop.recordedValueMinor) || 0;
            } else if (stop.paymentMode === 'momo') {
                totals.momoMinor += Number(stop.recordedValueMinor) || 0;
            } else if (stop.paymentMode === 'credit') {
                totals.creditMinor += Number(stop.recordedValueMinor) || 0;
            }
        }
        return totals;
    }

    async function riderRecordStop(stop, kind, mode, bags, reason) {
        const trip = riderState.trip;
        if (!trip || !riderState.dek) {
            return;
        }
        const numericBags = kind === 'sale' ? Number(bags) : 0;
        if (kind === 'sale' && (!Number.isInteger(numericBags) || numericBags <= 0 || numericBags > stop.plannedBags)) {
            riderState.overlay = { ...(riderState.overlay || {}), error: 'Bags must be between 1 and planned' };
            render('sheet');
            return;
        }
        const amountMinor = kind === 'sale' ? numericBags * Number(stop.unitPriceMinor) : 0;
        const paymentMode = kind === 'sale' ? mode : '';
        let status = kind === 'skip' ? 'skipped' : 'recorded';
        if (kind === 'sale' && paymentMode === 'credit' && amountMinor > Number(stop.creditAvailableMinor)) {
            status = 'pending_approval';
        }
        const deviceId = await riderEnsureDeviceId();
        const nextSeq = (riderState.events.reduce(
            (highest, item) => Math.max(highest, Number(item.localSeq) || 0),
            0,
        ) + 1);
        const event = {
            clientEventId: riderNewId(),
            deviceId,
            tripNo: trip.tripNo,
            stopId: stop.stopId,
            stopSeq: stop.sequence,
            customerCode: stop.customerCode,
            customerName: stop.customerName,
            kind,
            paymentMode,
            bags: numericBags,
            amountMinor,
            reason: kind === 'skip' ? reason : null,
            status,
            localSeq: nextSeq,
            occurredAt: new Date().toISOString(),
        };
        await riderIdbPut(
            'records',
            event.clientEventId,
            await riderSeal(riderState.dek, event.clientEventId, event),
        );
        riderState.events = [...riderState.events, event].sort(
            (left, right) => (left.localSeq || 0) - (right.localSeq || 0),
        );
        riderState.queueCount = riderState.events.length;
        riderState.overlay = null;
        riderState.overlayReturnFocus = null;
        riderState.activeTab = 'Stops';
        render();
    }

    function riderOpenOverlay(overlay, returnFocus) {
        riderState.overlay = { ...overlay, returnFocus: returnFocus || null };
        render('sheet');
    }

    function riderCloseOverlay() {
        const returnFocus = riderState.overlay ? riderState.overlay.returnFocus : null;
        riderState.overlay = null;
        render(returnFocus || undefined);
    }

    function renderRiderOverlay(stops) {
        const overlay = riderState.overlay;
        if (!overlay) {
            return null;
        }
        const sheet = el('section', 'rider-sheet');
        sheet.tabIndex = -1;
        sheet.dataset.focus = 'sheet';
        if (overlay.kind === 'sync') {
            sheet.append(
                el('div', 'rider-sheet-title', `Sync · ${riderState.queueCount} events`),
                el('div', 'rider-kv', `Trip · ${riderState.trip ? riderState.trip.tripNo : '—'}`),
                el('div', 'rider-kv', `Events · ${riderState.queueCount}`),
                el('div', 'rider-kv', `Last sync · ${riderState.lastSynced || '—'}`),
                el('div', 'rider-kv', 'Settles by · supervisor'),
            );
            sheet.append(
                riderButton(`Send ${riderState.queueCount} events`, 'rider-primary', () => {
                    void riderFlushQueue();
                }),
                riderButton('Cancel', 'rider-muted', () => {
                    riderCloseOverlay();
                }, 'sheet-cancel'),
            );
            return sheet;
        }
        const stop = stops.find((item) => item.stopId === overlay.stopId);
        if (!stop) {
            return null;
        }
        if (overlay.kind === 'skip') {
            sheet.append(el('div', 'rider-sheet-title', `Skip · ${stop.customerName}`));
            for (const [reasonIndex, reason] of RIDER_SKIP_REASONS.entries()) {
                const chip = riderButton(
                    reason,
                    `rider-reason${overlay.reason === reason ? ' selected' : ''}`,
                    () => {
                        riderState.overlay = { ...overlay, reason };
                        render(`reason:${reasonIndex}`);
                    },
                    `reason:${reasonIndex}`,
                );
                sheet.append(chip);
            }
            sheet.append(
                riderButton('Skip and record reason', 'rider-primary', () => {
                    void riderRecordStop(stop, 'skip', null, 0, overlay.reason || RIDER_SKIP_REASONS[0]);
                }),
                el('div', 'rider-note', 'Skipped · no document'),
                riderButton('Cancel', 'rider-muted', () => {
                    riderState.overlay = null;
                    render();
                }),
            );
            return sheet;
        }
        const mode = overlay.mode || 'cash';
        const bagsValue = overlay.bags !== undefined ? overlay.bags : stop.plannedBags;
        const amountNode = el('span', 'rider-amount', riderMoney(Number(bagsValue) * Number(stop.unitPriceMinor)));
        sheet.append(
            el('div', 'rider-sheet-title', 'Record a sale'),
            el('div', 'rider-sheet-customer', stop.customerName),
        );
        const modes = el('div', 'rider-modes');
        for (const item of [['cash', 'Cash'], ['momo', 'MoMo'], ['credit', 'Credit']]) {
            const modeButton = riderButton(
                item[1],
                `rider-mode${mode === item[0] ? ' selected' : ''}`,
                () => {
                    riderState.overlay = { ...overlay, mode: item[0] };
                    render(`mode:${item[0]}`);
                },
                `mode:${item[0]}`,
            );
            modes.append(modeButton);
        }
        sheet.append(modes);
        const bagsInput = el('input', 'rider-bags-input');
        bagsInput.type = 'number';
        bagsInput.min = '1';
        bagsInput.max = String(stop.plannedBags);
        bagsInput.value = String(bagsValue);
        bagsInput.setAttribute('aria-label', 'Bags');
        bagsInput.addEventListener('input', () => {
            const parsed = parseInt(bagsInput.value, 10) || 0;
            riderState.overlay = { ...overlay, bags: parsed };
            amountNode.textContent = riderMoney(parsed * Number(stop.unitPriceMinor));
        });
        const bagsRow = el('div', 'rider-kv-row');
        bagsRow.append(el('span', 'rider-kv', 'Bags'), bagsInput);
        const amountRow = el('div', 'rider-kv-row');
        amountRow.append(
            el('span', 'rider-kv', `Amount · ${mode === 'momo' ? 'MoMo' : mode}`),
            amountNode,
        );
        sheet.append(bagsRow, amountRow);
        if (overlay.error) {
            sheet.append(el('div', 'rider-error', overlay.error));
        }
        sheet.append(
            el('div', 'rider-note', `Queued · ${riderState.queueCount + 1} events`),
            riderButton('Record · queue offline', 'rider-primary', () => {
                const currentBags = riderState.overlay
                    && riderState.overlay.bags !== undefined
                    ? riderState.overlay.bags
                    : bagsValue;
                void riderRecordStop(stop, 'sale', mode, currentBags, null);
            }),
            riderButton('Cancel', 'rider-muted', () => {
                riderCloseOverlay();
            }, 'sheet-cancel'),
        );
        return sheet;
    }

    function riderTripHead(chipText, titleOverride, identityOverride) {
        const trip = riderState.trip || {};
        const head = el('header', 'rider-head rider-head-trip');
        head.append(
            el(
                'h1',
                'rider-trip-title',
                titleOverride || trip.headerLabel || `${trip.routeCode || ''} · ${trip.tripNo || ''}`,
            ),
            el(
                'div',
                'rider-identity',
                identityOverride || `${trip.riderName || ''} · ${trip.vehiclePlate || ''}`,
            ),
            el('div', 'rider-chip', chipText),
        );
        return head;
    }

    async function riderFlushQueue() {
        if (!navigator.onLine || !riderState.dek || !riderState.tenant || riderState.syncing) {
            return;
        }
        const csrf = window.sessionStorage.getItem('chiga.csrf') || '';
        if (!csrf) {
            return;
        }
        const events = [...riderState.events].sort(
            (left, right) => (left.localSeq || 0) - (right.localSeq || 0),
        );
        if (events.length === 0) {
            riderState.overlay = null;
            render();
            return;
        }
        riderState.syncing = true;
        try {
            const deviceId = await riderEnsureDeviceId();
            let response;
            try {
                response = await fetch(
                    `/api/v1/tenants/${encodeURIComponent(riderState.tenant)}/dispatch/rider/sync`,
                    {
                        method: 'POST',
                        credentials: 'include',
                        headers: {
                            'content-type': 'application/json',
                            'X-CSRF-Token': csrf,
                        },
                        body: JSON.stringify({
                            clientVersion: RIDER_CLIENT_VERSION,
                            deviceId,
                            deviceLabel: riderState.riderLabel || 'Rider handset',
                            platform: 'web',
                            appVersion: RIDER_CLIENT_VERSION,
                            events: events.map((event) => ({
                                stopId: event.stopId || `${event.tripNo}:${event.stopSeq}`,
                                clientEventId: event.clientEventId,
                                deviceId: event.deviceId || deviceId,
                                localSeq: event.localSeq,
                                occurredAt: event.occurredAt,
                                kind: event.kind,
                                paymentMode: event.paymentMode || null,
                                bags: event.bags || null,
                                reason: event.reason || null,
                            })),
                        }),
                    },
                );
            } catch {
                reportClientError('offline_sync', 'rider', riderState.tenant);
                riderState.overlay = null;
                render();
                return;
            }
            if (response.status === 401) {
                riderState.pause = 'auth';
                riderState.overlay = null;
                render();
                return;
            }
            if (!response.ok) {
                reportClientError('offline_sync', 'rider', riderState.tenant);
                riderState.overlay = null;
                render();
                return;
            }
            let payload = null;
            try {
                payload = await response.json();
            } catch {
                payload = null;
            }
            if (!payload) {
                riderState.overlay = null;
                render();
                return;
            }
            if (payload.clientVersionSupported === false || payload.paused) {
                riderState.pause = payload.pauseReason === 'auth' ? 'auth' : 'version';
                riderState.overlay = null;
                render();
                return;
            }
            if (payload.wipe
                || payload.deviceState === 'revoked'
                || payload.deviceState === 'wiped') {
                await riderHandleRevoked(payload, deviceId);
                return;
            }
            if (payload.today) {
                riderState.trip = payload.today;
                await riderIdbPut(
                    'records',
                    RIDER_TRIP_ID,
                    await riderSeal(riderState.dek, RIDER_TRIP_ID, payload.today),
                );
            }
            const results = Array.isArray(payload.results) ? payload.results : [];
            for (const result of results) {
                const eventId = result.clientEventId;
                if (!eventId) {
                    continue;
                }
                if (result.conflict) {
                    const conflict = {
                        clientEventId: eventId,
                        stopId: result.stopId || '',
                        sequence: Number(result.sequence) || 0,
                        customerName: result.customerName || '',
                        winnerDeviceId: result.winnerDeviceId || '',
                        winnerRecordedLabel: result.winnerRecordedLabel || '',
                        winnerBags: result.winnerBags || 0,
                        winnerPaymentMode: result.winnerPaymentMode || '',
                        winnerAmountMinor: result.winnerAmountMinor || 0,
                        message: result.message || 'Earlier receipt wins · late one kept as a suggestion',
                    };
                    const key = `${RIDER_CONFLICT_PREFIX}${eventId}`;
                    await riderIdbPut(
                        'records',
                        key,
                        await riderSeal(riderState.dek, key, conflict),
                    );
                    riderState.conflicts = [...riderState.conflicts, conflict];
                    await riderIdbDelete('records', eventId);
                    riderState.events = riderState.events.filter(
                        (item) => item.clientEventId !== eventId,
                    );
                } else if (result.pending) {
                    // Held for an owner decision; the event stays in the sealed outbox.
                } else if (result.accepted) {
                    await riderIdbDelete('records', eventId);
                    riderState.events = riderState.events.filter(
                        (item) => item.clientEventId !== eventId,
                    );
                }
            }
            riderState.queueCount = riderState.events.length;
            riderState.lastSynced = riderTime();
            await riderIdbPut('meta', 'lastSynced', riderState.lastSynced);
            riderState.overlay = null;
            render();
        } finally {
            riderState.syncing = false;
        }
    }

    async function riderHandleRevoked(payload, oldDeviceId) {
        const lost = riderState.events.length;
        const trip = riderState.trip || {};
        riderState.revokedTitle = trip.headerLabel
            || `${trip.routeCode || ''} · ${trip.tripNo || ''}`;
        riderState.revokedIdentity = `${trip.riderName || ''} · ${trip.vehiclePlate || ''}`;
        const csrf = window.sessionStorage.getItem('chiga.csrf') || '';
        if (csrf && oldDeviceId && riderState.tenant) {
            try {
                await fetch(
                    `/api/v1/tenants/${encodeURIComponent(riderState.tenant)}/dispatch/rider/devices/${encodeURIComponent(oldDeviceId)}/wiped`,
                    {
                        method: 'POST',
                        credentials: 'include',
                        headers: { 'X-CSRF-Token': csrf },
                    },
                );
            } catch {
                // The local purge must never wait for the wipe acknowledgement.
            }
        }
        await riderWipeHandset(false);
        riderState.lostQueueCount = lost;
        riderState.view = 'revoked';
        riderState.activeTab = 'Today';
        render();
    }

    async function riderDismissConflict() {
        const conflict = riderState.conflicts[0];
        if (!conflict) {
            return;
        }
        const key = `${RIDER_CONFLICT_PREFIX}${conflict.clientEventId}`;
        try {
            await riderIdbDelete('records', key);
        } catch {
            // The suggestion also stands on the server; dismissal is local.
        }
        riderState.conflicts = riderState.conflicts.slice(1);
        render();
    }

    function renderRiderPaused() {
        const queue = riderState.events.length;
        const { shell, main } = riderShellWrap('rider-sync-paused');
        main.append(riderTripHead(`Sync · paused · ${queue} queued`));
        const body = el('section', 'rider-body');
        body.append(el('h1', 'rider-title', 'Sync paused'));
        const card = el('article', 'rider-pause-card');
        if (riderState.pause === 'auth') {
            card.append(
                el('div', 'rider-card-title', 'Session · expired'),
                el('div', 'rider-note', `Queue kept · ${queue} events · nothing dropped`),
                riderButton('Sign in', 'rider-primary', () => {
                    window.location.assign('/login');
                }),
            );
        } else {
            card.append(
                el('div', 'rider-card-title', 'Update · required'),
                el('div', 'rider-note', 'Reload accepts the new build · queue kept'),
                riderButton('Reload', 'rider-primary', () => {
                    window.location.reload();
                }),
            );
        }
        body.append(card);
        const foot = el('footer', 'rider-foot');
        foot.append(
            el('div', 'rider-foot-line', `Last synced · ${riderState.lastSynced || '—'}`),
            el('div', 'rider-foot-line', `${queue} events queued · paused`),
        );
        main.append(body, foot);
        return shell;
    }

    function renderRiderConflict() {
        const conflict = riderState.conflicts[0];
        const sequence = Number(conflict.sequence) || 0;
        const { shell, main } = riderShellWrap('rider-stop-conflict');
        main.append(riderTripHead(`Conflict · Stop ${sequence}`));
        const body = el('section', 'rider-body');
        body.append(el('h1', 'rider-title', `Stop ${sequence} · two devices`));
        const card = el('article', 'rider-stop');
        const top = el('div', 'rider-stop-top');
        top.append(
            el('span', 'rider-stop-name', conflict.customerName || ''),
            el('span', 'rider-stop-state success', 'Recorded'),
        );
        card.append(top);
        card.append(el('div', 'rider-stop-meta', conflict.winnerRecordedLabel || ''));
        body.append(card);
        body.append(el(
            'div',
            'rider-note',
            conflict.message || 'Earlier receipt wins · late one kept as a suggestion',
        ));
        const dismiss = riderButton('Dismiss', 'rider-primary', () => {
            void riderDismissConflict();
        });
        dismiss.dataset.focus = 'rider-dismiss-conflict';
        body.append(dismiss);
        const foot = el('footer', 'rider-foot');
        foot.append(
            el('div', 'rider-foot-line', 'Kept as a suggestion'),
            el('div', 'rider-foot-line', `Last synced · ${riderState.lastSynced || '—'}`),
        );
        main.append(body, foot);
        return shell;
    }

    function renderRiderRevoked() {
        const { shell, main } = riderShellWrap('rider-device-revoked');
        main.append(riderTripHead(
            'Device · revoked',
            riderState.revokedTitle,
            riderState.revokedIdentity,
        ));
        const body = el('section', 'rider-body');
        body.append(el('h1', 'rider-title', 'Device revoked'));
        const card = el('article', 'rider-revoked-card');
        for (const [key, value] of [
            ['Queue', 'Cleared'],
            ['Cached trip', 'Cleared'],
            ['Device id', 'Dropped'],
        ]) {
            const row = el('div', 'rider-kv-row');
            row.append(
                el('span', 'rider-kv', key),
                el('span', 'rider-foot-value', value),
            );
            card.append(row);
        }
        card.append(el('div', 'rider-note', 'Posted events stand'));
        body.append(card);
        body.append(riderButton('Sign in', 'rider-primary', () => {
            window.location.assign('/login');
        }));
        const foot = el('footer', 'rider-foot');
        foot.append(
            el('div', 'rider-foot-line', 'Revoked · wipe on next connection'),
            el('div', 'rider-foot-line', `${riderState.lostQueueCount} events unsynced · device_loss`),
        );
        main.append(body, foot);
        return shell;
    }

    function renderRiderHandset() {
        const { shell, main } = riderShellWrap('rider-handset');
        const trip = riderState.trip || { stops: [], tripNo: '', riderName: '', vehiclePlate: '' };
        const stops = riderMergedStops(trip, riderState.events);
        const recordedCount = stops.filter((stop) => stop.status === 'recorded').length;
        const pendingStops = stops.filter((stop) => stop.status === 'pending_approval');
        const queue = riderState.events.length;
        const totals = riderTotals(stops);
        const chipText = queue > 0
            ? `${riderTime()} · offline · ${queue} events queued`
            : `${riderTime()} · synced`;
        const head = el('header', 'rider-head rider-head-trip');
        head.append(
            el('h1', 'rider-trip-title', trip.headerLabel || `${trip.routeCode || ''} · ${trip.tripNo || ''}`),
            el('div', 'rider-identity', `${trip.riderName || ''} · ${trip.vehiclePlate || ''}`),
            el('div', 'rider-chip', chipText),
        );
        main.append(head);
        const body = el('section', 'rider-body');
        body.append(el('div', 'rider-progress', `${recordedCount} of ${stops.length} stops recorded`));
        for (const pendingStop of pendingStops) {
            const card = el('article', 'rider-pending');
            card.append(el('div', 'rider-pending-title', 'Pending approval'));
            const stopBox = el('div', 'rider-stop');
            stopBox.append(
                el('div', 'rider-stop-top', ''),
            );
            stopBox.firstChild.append(
                el('span', 'rider-stop-name', pendingStop.customerName),
                el('span', 'rider-stop-state warning', 'Pending approval'),
            );
            stopBox.append(
                el('div', 'rider-stop-meta', pendingStop.pendingLabel || ''),
                el('div', 'rider-stop-meta', `Limit ${pendingStop.creditLimitLabel} · available ${pendingStop.creditAvailableLabel}`),
            );
            card.append(stopBox);
            card.append(el('div', 'rider-note', 'Stop stays open · not counted as served'));
            if (queue > 0) {
                card.append(riderButton(`Sync ${queue} events`, 'rider-primary', () => {
                    riderOpenOverlay({ kind: 'sync' }, 'pending-sync');
                }, 'pending-sync'));
            }
            body.append(card);
        }
        const list = el('div', 'rider-stops');
        for (const stop of stops) {
            const card = el('article', 'rider-stop');
            const top = el('div', 'rider-stop-top');
            top.append(
                el('span', 'rider-stop-name', stop.customerName),
                el('span', `rider-stop-state${stop.status === 'recorded' ? ' success' : ''}${stop.status === 'pending_approval' ? ' warning' : ''}`, stop.statusLabel || 'To record'),
            );
            card.append(top);
            let meta;
            if (stop.status === 'recorded') {
                meta = stop.recordedLabel
                    || `${stop.recordedBags} bags · ${riderMoney(stop.recordedValueMinor)} ${riderModeLabel(stop.paymentMode)} · stop ${stop.sequence}`;
            } else if (stop.status === 'skipped') {
                meta = 'Skipped · no document';
            } else if (stop.status === 'pending_approval') {
                meta = stop.pendingLabel || '';
            } else {
                meta = `${stop.plannedBags} bags · ${stop.plannedValueLabel || riderMoney(stop.plannedValueMinor)} · stop ${stop.sequence}`;
            }
            card.append(el('div', 'rider-stop-meta', meta));
            if (stop.status === 'to_record' && trip.tripOpen !== false) {
                const actions = el('div', 'rider-actions');
                for (const item of [['cash', 'Cash'], ['momo', 'MoMo'], ['credit', 'Credit']]) {
                    const focusKey = `stop-${item[0]}:${stop.stopId}`;
                    actions.append(riderButton(item[1], 'rider-pay', () => {
                        riderOpenOverlay({
                            kind: 'sale',
                            stopId: stop.stopId,
                            mode: item[0],
                            bags: stop.plannedBags,
                        }, focusKey);
                    }, focusKey));
                }
                card.append(actions);
                const skipFocus = `stop-skip:${stop.stopId}`;
                card.append(riderButton('Skip this stop', 'rider-skip', () => {
                    riderOpenOverlay({
                        kind: 'skip',
                        stopId: stop.stopId,
                        reason: RIDER_SKIP_REASONS[0],
                    }, skipFocus);
                }, skipFocus));
            }
            list.append(card);
        }
        body.append(list);
        const sheet = renderRiderOverlay(stops);
        if (sheet) {
            body.append(sheet);
        }
        const foot = el('footer', 'rider-foot');
        for (const row of [
            ['Cash collected', totals.cashMinor],
            ['MoMo', totals.momoMinor],
            ['Credit issued', totals.creditMinor],
        ]) {
            const line = el('div', 'rider-foot-row');
            line.append(
                el('span', 'rider-foot-label', row[0]),
                el('span', 'rider-foot-value', riderMoney(row[1])),
            );
            foot.append(line);
        }
        foot.append(el(
            'div',
            'rider-foot-line',
            `Stops 1–${recordedCount} · ${trip.tripOpen === false ? 'trip settled' : 'trip open'}`,
        ));
        if (queue > 0) {
            const warning = el('div', 'rider-warning');
            warning.append(
                el('div', 'rider-warning-title', `Settlement blocked · ${queue} events unsynced`),
                el('div', 'rider-warning-detail', 'In transit · closes on supervisor'),
            );
            foot.append(warning);
        }
        foot.append(riderButton(`Sync ${queue} events`, 'rider-primary', () => {
            riderOpenOverlay({ kind: 'sync' }, 'footer-sync');
        }, 'footer-sync'));
        const tabs = el('nav', 'phone-tabs');
        tabs.setAttribute('aria-label', 'Phone tabs');
        for (const item of ['Today', 'Stops', 'Cash']) {
            const tab = button('phone-tab', item, 'rider-tab', `tab:${item}`);
            tab.dataset.screen = item;
            if (item === riderState.activeTab) {
                tab.setAttribute('aria-current', 'page');
            }
            tab.addEventListener('click', (event) => {
                event.stopPropagation();
                riderState.activeTab = item;
                state.activeScreen = item;
                render(`tab:${item}`);
            });
            tabs.append(tab);
        }
        main.append(body, foot, tabs);
        return shell;
    }

    function renderRiderSurface() {
        if (riderState.view === 'setup') {
            return renderRiderSetup();
        }
        if (riderState.view === 'unlock') {
            return renderRiderUnlock();
        }
        if (riderState.view === 'revoked') {
            return renderRiderRevoked();
        }
        if (riderState.pause) {
            return renderRiderPaused();
        }
        if (riderState.conflicts.length > 0) {
            return renderRiderConflict();
        }
        return renderRiderHandset();
    }

    const CLIENT_ERROR_LIMIT = 5;
    let clientErrorsSent = 0;

    // Best-effort error beacon: the platform Errors screen counts that a screen
    // failed, in which shop and on which surface — never the message or a
    // person's data (CHIGA-D-131). Capped per page load.
    function reportClientError(kind, surface, tenantOverride) {
        if (clientErrorsSent >= CLIENT_ERROR_LIMIT) {
            return;
        }
        const tenant = tenantOverride || state.tenant;
        if (!tenant) {
            return;
        }
        clientErrorsSent += 1;
        try {
            const body = JSON.stringify({
                tenant,
                surface: surface || state.activeScreen || 'app',
                kind: kind || 'exception',
            });
            if (navigator.sendBeacon) {
                navigator.sendBeacon(
                    '/api/v1/public/client-errors',
                    new Blob([body], { type: 'application/json' }),
                );
                return;
            }
            void fetch('/api/v1/public/client-errors', {
                method: 'POST',
                headers: { 'content-type': 'application/json' },
                body,
                keepalive: true,
            }).catch(() => {});
        } catch {
            // Reporting a failure must never become a second failure.
        }
    }

    function wireShellEvents() {
        const root = document.getElementById('root');
        root.addEventListener('click', onRootClick);

        window.addEventListener('error', () => {
            reportClientError('exception', state.activeScreen);
        });
        window.addEventListener('unhandledrejection', (event) => {
            const message = String(event?.reason?.message || '');
            const kind = /fetch|network|offline/i.test(message) ? 'network' : 'promise';
            reportClientError(kind, state.activeScreen);
        });

        // On phones a fixed tab bar rides up over the fields when the on-screen
        // keyboard opens; while an input is focused the bar steps aside.
        root.addEventListener('focusin', (event) => {
            const target = event.target;
            if (target instanceof Element && target.closest('input, select, textarea')) {
                const shell = root.querySelector('.app-shell');
                if (shell) {
                    shell.classList.add('typing');
                }
            }
        });
        root.addEventListener('focusout', () => {
            const shell = root.querySelector('.app-shell');
            if (shell) {
                shell.classList.remove('typing');
            }
        });

        window.addEventListener('beforeinstallprompt', (event) => {
            event.preventDefault();
            state.installEvent = event;
            render();
        });

        window.addEventListener('appinstalled', () => {
            state.installed = true;
            state.installEvent = null;
            render();
        });

        window.addEventListener('online', () => {
            state.online = true;
            render();
        });

        window.addEventListener('offline', () => {
            state.online = false;
            render();
        });

        window.addEventListener('chiga:update-required', () => {
            state.updateRequired = true;
            render();
        });

        window.addEventListener('keydown', (event) => {
            if (event.key === 'Escape' && riderState.overlay !== null) {
                event.preventDefault();
                riderCloseOverlay();
                return;
            }
            if (event.key === 'Escape' && state.menuOpen) {
                event.preventDefault();
                state.menuOpen = false;
                render('tab:more');
            }
        });

        try {
            const compact = window.matchMedia('(max-width: 1023px)');
            compact.addEventListener('change', () => {
                state.menuOpen = false;
                render();
            });
        } catch {
            // matchMedia listeners are best-effort; the CSS still switches.
        }
    }

    function compactShell() {
        try {
            return window.matchMedia('(max-width: 1023px)').matches;
        } catch {
            return false;
        }
    }

    function registerServiceWorker() {
        if (!('serviceWorker' in navigator)) {
            return;
        }

        let controlled = navigator.serviceWorker.controller !== null;
        navigator.serviceWorker.addEventListener('controllerchange', () => {
            if (state.reloadRequested) {
                window.location.reload();
                return;
            }
            if (controlled) {
                // A newly activated worker has claimed the page: offer Reload
                // rather than reloading an operator mid-form.
                state.updateAvailable = true;
                render();
            }
            controlled = true;
        });

        const register = async () => {
            try {
                const registration = await navigator.serviceWorker.register('/sw.js', { scope: '/' });
                state.swRegistration = registration;

                if (registration.waiting !== null && navigator.serviceWorker.controller !== null) {
                    state.updateAvailable = true;
                    render();
                }

                registration.addEventListener('updatefound', () => {
                    const worker = registration.installing;
                    if (worker === null) {
                        return;
                    }
                    worker.addEventListener('statechange', () => {
                        if (worker.state === 'installed' && navigator.serviceWorker.controller !== null) {
                            state.updateAvailable = true;
                            render();
                        }
                    });
                });

                const check = () => {
                    if (navigator.onLine) {
                        registration.update().catch(() => {});
                    }
                };
                window.setInterval(check, 15 * 60 * 1000);
                window.addEventListener('online', check);
                document.addEventListener('visibilitychange', () => {
                    if (document.visibilityState === 'visible') {
                        check();
                    }
                });
            } catch {
                // Registration failure is not a shell condition; the frame has
                // no loading or error state for it.
            }
        };

        void register();
    }

    document.addEventListener('visibilitychange', () => {
        if (
            document.visibilityState === 'hidden'
            && riderState.view === 'handset'
            && riderState.meta !== null
        ) {
            riderState.queueCount = riderState.events.length;
            riderState.dek = null;
            riderState.trip = null;
            riderState.events = [];
            riderState.overlay = null;
            riderState.view = 'unlock';
            riderState.pinError = '';
            render();
        }
    });

    wireShellEvents();
    void bootstrap();
    registerServiceWorker();
})();
