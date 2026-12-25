#!/usr/bin/env python3
"""Client ↔ worker contract audit for the PWA screens.

The browser suite is gone; this audit is the static half of what it proved.
It reads the real sources and refuses three classes of drift:

  routes  — every `api(ctx, …)` path in `public/screens.js` resolves to a
            route declared in `Worker.cs` (templated paths are checked through
            a wildcard expansion);
  rails   — every rail item on every role in `public/app.js` has a renderer in
            `screens.js` `SCREENS`, and every `SCREENS` key is a rail item;
  tabs    — every phone tab a role lists in `tabs` is one of its rail screens,
            and a role lists at most four (the fifth slot stays `More`);
  grants  — every permission string passed to `hasGrant(ctx, '…')` exists in
            `AccessCatalog` (a typo would silently hide a card);
  bodies  — every request body key posted by `screens.js` is a property of some
            `*Request` DTO in `Chiga.Core` (camelCase), so no made-up field.
  shell   — the static shell boundary: wrangler.jsonc / wrangler.production.jsonc
            keep the shell on the asset store's single-page-application fallback
            (run_worker_first is the ShellPolicy bypass prefixes only, never
            true), public/_headers mirrors ShellPolicy's CSP, security headers,
            cache policy (exact icon rules) and content types, and
            public/_redirects keeps /index.html a direct 200
            (scripts/shell_policy.py, CHIGA-D-157/159).

Exit code 0 means every check passed.
"""
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(Path(__file__).resolve().parent))
import shell_policy  # noqa: E402  (scripts/ is the sibling module directory)
WORKER = ROOT / 'src/Chiga.Worker/Worker.cs'
SCREENS = ROOT / 'src/Chiga.Worker/public/screens.js'
APP = ROOT / 'src/Chiga.Worker/public/app.js'
CATALOG = ROOT / 'src/Chiga.Core/AccessCatalog.cs'
CORE = ROOT / 'src/Chiga.Core'


def read(path):
    return path.read_text(encoding='utf-8')


# ------------------------------------------------------------------- routes

def worker_routes():
    """Tenant-sub-path patterns the worker serves, e.g. /payroll/employees.

    Returns one concrete sample path per route (params replaced with `x`) so a
    templated client pattern can be tested for a match: does at least one
    route this worker declares satisfy the shape the client calls?"""
    samples = []
    for match in re.finditer(r'\.(?:Get|Post|Put|Delete)\("(/api/v1/[^"]+)"', read(WORKER)):
        path = match.group(1)
        prefix = '/api/v1/tenants/:tenant'
        if path.startswith(prefix):
            path = path[len(prefix):]
        elif path.startswith('/api/v1/'):
            continue  # platform and public routes are not called through api()
        if not path:
            path = '/'
        samples.append(re.sub(r':[A-Za-z]+', 'x', path))
    return samples


def client_paths():
    """Every path literal handed to api(ctx, …) in screens.js."""
    source = read(SCREENS)
    found = []
    for match in re.finditer(r'api\(ctx,\s*', source):
        i = match.end()
        if source.startswith('withQuery(', i):
            i += len('withQuery(')
            while i < len(source) and source[i] in ' \n':
                i += 1
        if i >= len(source) or source[i] not in "'`":
            found.append(None)  # dynamic call site, e.g. api(ctx, path, …)
            continue
        quote = source[i]
        j = i + 1
        while j < len(source):
            if source[j] == '\\':
                j += 2
                continue
            if source[j] == quote:
                break
            j += 1
        found.append(source[i + 1:j])
    return found


def client_pattern(raw):
    """Reduce a raw template/string to a path pattern: query dropped, holes → *."""
    path = raw.split('?', 1)[0]
    path = re.sub(r'\$\{[^}]*\}', '*', path)
    return path


def pattern_regex(pattern):
    """Compile a client path pattern: literals escaped, `*` = one or more segments."""
    parts = pattern.split('*')
    body = r'[^/]+(?:/[^/]+)*'.join(re.escape(part) for part in parts)
    return re.compile('^' + body + '$')


def check_routes():
    samples = worker_routes()
    raw_paths = client_paths()
    dynamic = sum(1 for p in raw_paths if p is None)
    static = 0
    wildcard = 0
    unmatched = []
    for raw in raw_paths:
        if raw is None:
            continue
        pattern = client_pattern(raw)
        if '*' in pattern:
            wildcard += 1
        else:
            static += 1
        regex = pattern_regex(pattern)
        if not any(regex.match(sample) for sample in samples):
            unmatched.append(raw)
    return static, wildcard, dynamic, sorted(set(unmatched)), len(samples)


# -------------------------------------------------------------------- rails

def rail_items():
    source = read(APP)
    items = []
    for match in re.finditer(r"\['[A-Za-z ]+',\s*\[([^\]]*)\]\]", source):
        items.extend(re.findall(r"'([^']+)'", match.group(1)))
    return items


def screen_keys():
    source = read(SCREENS)
    start = source.index('const SCREENS = {')
    end = source.index('\n    };', start)
    block = source[start:end]
    return re.findall(r"^\s*'([^']+)':", block, flags=re.M) + \
        re.findall(r'^\s*"([^"]+)":', block, flags=re.M)


# The rider phone tabs are drawn by app.js as the phone's bottom bar, not as
# rail destinations with a screen of their own.
PHONE_TABS = {'Today', 'Stops', 'Cash'}


def check_tabs():
    source = read(APP)
    blocks = re.findall(r'tabs:\s*\[([^\]]*)\]', source)
    names = [name for block in blocks for name in re.findall(r"'([^']+)'", block)]
    allowed = set(rail_items()) & set(screen_keys())
    unknown = sorted({name for name in names if name not in allowed})
    oversized = [block for block in blocks if len(re.findall(r"'([^']+)'", block)) > 4]
    return len(blocks), names, unknown, oversized


def check_rails():
    items = rail_items()
    keys = screen_keys()
    missing = sorted({item for item in items if item not in keys and item not in PHONE_TABS})
    extra = sorted({key for key in keys if key not in items})
    return len(items), len(keys), missing, extra


# ------------------------------------------------------------------- grants

def catalog_permissions():
    return set(re.findall(r'"([A-Z][A-Za-z]*(?:\.[A-Za-z]+){2,})"', read(CATALOG)))


def check_grants():
    source = read(SCREENS)
    used = sorted(set(re.findall(r"hasGrant\(ctx,\s*'([^']+)'\)", source)))
    known = catalog_permissions()
    unknown = [perm for perm in used if perm not in known]
    return len(used), unknown


# ------------------------------------------------------------------- bodies

def request_fields():
    fields = set()
    for path in CORE.glob('*.cs'):
        text = read(path)
        for cls in re.finditer(r'class\s+(\w*Request(?:s|Dto)?)\b[^{]*\{', text):
            start = cls.end()
            depth = 1
            i = start
            while i < len(text) and depth > 0:
                if text[i] == '{':
                    depth += 1
                elif text[i] == '}':
                    depth -= 1
                i += 1
            body = text[start:i - 1]
            for prop in re.finditer(r'public\s+[\w<>,\.\?\[\]]+\s+(\w+)\s*\{', body):
                name = prop.group(1)
                fields.add(name[0].lower() + name[1:])
        # positional request records: record AccessSignInRequest(string Login, string Password);
        for rec in re.finditer(r'record\s+(\w*Request)\s*\(([^;]*?)\)\s*;', text, flags=re.S):
            for param in rec.group(2).split(','):
                token = re.findall(r'[A-Za-z_][A-Za-z0-9_]*', param)
                if token:
                    name = token[-1]
                    fields.add(name[0].lower() + name[1:])
    return fields


def check_bodies():
    source = read(SCREENS)
    known = request_fields()
    used = set()
    for match in re.finditer(r'body:\s*\{', source):
        i = match.end()
        depth = 1
        while i < len(source) and depth > 0:
            if source[i] == '{':
                depth += 1
            elif source[i] == '}':
                depth -= 1
            i += 1
        literal = source[match.end():i - 1]
        for key in re.finditer(r'^\s*([A-Za-z_][A-Za-z0-9_]*)\s*:', literal, flags=re.M):
            used.add(key.group(1))
    unknown = sorted(key for key in used if key not in known)
    return len(used), unknown


def main():
    failures = []

    static, wildcard, dynamic, unmatched, route_count = check_routes()
    print(f'routes  {route_count} worker routes · {static} static + {wildcard} templated '
          'client paths · %d dynamic call sites' % dynamic)
    if unmatched:
        failures.append('unmatched client paths')
        for path in unmatched:
            print(f'  FAIL unmatched path: {path}')

    items, keys, missing, extra = check_rails()
    print(f'rails   {items} rail items · {keys} SCREENS entries')
    if missing:
        failures.append('rail items without a screen')
        for item in missing:
            print(f'  FAIL rail item has no SCREENS entry: {item}')
    if extra:
        failures.append('SCREENS entries with no rail item')
        for key in extra:
            print(f'  FAIL SCREENS entry has no rail item: {key}')

    tab_roles, tab_names, unknown_tabs, oversized_tabs = check_tabs()
    print(f'tabs    {len(tab_names)} phone tab screens across {tab_roles} roles')
    for name in unknown_tabs:
        failures.append('phone tab without a screen')
        print(f'  FAIL phone tab is not a screen: {name}')
    for _ in oversized_tabs:
        failures.append('too many phone tabs')
        print('  FAIL a role lists more than four phone tabs (the fifth slot stays More)')

    grants, unknown_grants = check_grants()
    print(f'grants  {grants} hasGrant checks against AccessCatalog')
    for perm in unknown_grants:
        failures.append('unknown permission')
        print(f'  FAIL hasGrant uses a permission not in the catalog: {perm}')

    bodies, unknown_keys = check_bodies()
    print(f'bodies  {bodies} request body keys against {len(request_fields())} *Request fields')
    for key in unknown_keys:
        failures.append('unknown request body key')
        print(f'  FAIL body key is not a *Request property: {key}')

    bypasses, mirrored, shell_findings = shell_policy.check_repo()
    print(f'shell   {bypasses} bypass prefixes in run_worker_first · '
          f'{mirrored} headers mirrored in public/_headers')
    for finding in shell_findings:
        failures.append('shell policy drift')
        print(f'  FAIL {finding}')

    if failures:
        print(f'\nUI CONTRACT FAIL — {len(failures)} finding(s)')
        return 1
    print('\nUI CONTRACT PASS')
    return 0


if __name__ == '__main__':
    sys.exit(main())
