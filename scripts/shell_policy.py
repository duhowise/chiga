#!/usr/bin/env python3
"""Parity check: Chiga.Core.ShellPolicy ↔ Cloudflare assets config / _headers / _redirects.

`Chiga.Core/ShellPolicy.cs` is the single source for the app origin boundary:
the bypass prefixes (API, health, public passport), the cache policy and the
security headers. The Worker applies them to every response it generates.
Since CHIGA-D-157 the static shell is served by Cloudflare's asset store
instead of the Worker, so three static files must carry the same policy:

  assets    — src/Chiga.Worker/wrangler.jsonc and wrangler.production.jsonc set
              assets.not_found_handling: "single-page-application" (every client
              route answers index.html from the asset store without invoking
              the Worker, CHIGA-D-159) and assets.run_worker_first as a pattern
              list — never true, which invokes the Worker for every static
              asset request and makes the shell billable. The list is exactly
              each bypass prefix and its wildcard; any other rule would route
              shell requests into the Worker.

  headers   — src/Chiga.Worker/public/_headers carries the same CSP and security
              headers as ShellPolicy.SecurityHeaders, the same Cache-Control
              policy (no-cache for the shell and the SPA fallback, immutable for
              each shipped icon file) and the explicit content types the Worker
              used to force. Custom headers in _headers do not apply to
              Worker-generated responses, which keep using
              Worker.WithOriginHeaders.

  redirects — src/Chiga.Worker/public/_redirects proxies /index.html to / with a
              200: Cloudflare's default auto-trailing-slash HTML handling would
              307 /index.html to /, and the service worker precache cannot store
              a redirected response (CHIGA-D-008/159).

Import from scripts/preflight-deploy.py (deploy blocker) and
scripts/ui-contract.py (local ui gate). Exit 0 when every check passes.
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SHELL_POLICY = ROOT / "src" / "Chiga.Core" / "ShellPolicy.cs"
WORKER_DIR = ROOT / "src" / "Chiga.Worker"
PUBLIC_DIR = WORKER_DIR / "public"
WRANGLER_CONFIGS = (
    WORKER_DIR / "wrangler.jsonc",
    WORKER_DIR / "wrangler.production.jsonc",
)

# The Worker forced these content types on static files (Worker.WithOriginHeaders)
# before the asset store answered them; _headers keeps them identical.
CONTENT_TYPES = (
    ("/manifest.webmanifest", "application/manifest+json; charset=utf-8"),
    ("/sw.js", "text/javascript; charset=utf-8"),
    ("/app.js", "text/javascript; charset=utf-8"),
    ("/screens.js", "text/javascript; charset=utf-8"),
    ("/app.css", "text/css; charset=utf-8"),
)

CACHE_MUTABLE = "no-cache, must-revalidate"
CACHE_IMMUTABLE = "public, max-age=31536000, immutable"
CACHE_NO_STORE = "no-store"

# Cloudflare limits for _headers: 100 rules, 2,000 characters per line.
MAX_HEADER_RULES = 100
MAX_HEADER_LINE = 2000


def _quoted(text: str) -> list[str]:
    return re.findall(r'"([^"]*)"', text)


def read_policy() -> dict:
    """Read the boundary facts out of ShellPolicy.cs (no C# changes assumed)."""
    source = SHELL_POLICY.read_text(encoding="utf-8")

    csp_match = re.search(
        r'ContentSecurityPolicy\s*=\s*(.*?")\s*;', source, flags=re.S
    )
    if not csp_match:
        raise ValueError("ShellPolicy.cs: ContentSecurityPolicy constant not found")
    csp = "".join(_quoted(csp_match.group(1)))

    def array(name: str) -> list[str]:
        block = re.search(
            rf"{name}\s*=\s*\{{(.*?)\}};", source, flags=re.S
        )
        if not block:
            raise ValueError(f"ShellPolicy.cs: {name} array not found")
        return _quoted(block.group(1))

    bypass = array("BypassPrefixes")
    immutable = array("ImmutablePrefixes")

    headers_block = re.search(
        r"SecurityHeaders\(bool isHttps\)(.*?)return headers;", source, flags=re.S
    )
    if not headers_block:
        raise ValueError("ShellPolicy.cs: SecurityHeaders method not found")
    headers: dict[str, str] = {}
    for name, value in re.findall(
        r'new(?: KeyValuePair<string, string>)?\(\s*"([^"]+)"\s*,\s*"([^"]+)"\s*\)',
        headers_block.group(1),
        flags=re.S,
    ):
        headers[name] = value
    if re.search(
        r'new\("Content-Security-Policy",\s*ContentSecurityPolicy\)',
        headers_block.group(1),
    ):
        headers["Content-Security-Policy"] = csp

    cache_block = re.search(
        r"CacheControlFor\(string path\)(.*?)SecurityHeaders\(", source, flags=re.S
    )
    if not cache_block:
        raise ValueError("ShellPolicy.cs: CacheControlFor method not found")
    cache_literals = _quoted(cache_block.group(1))

    problems: list[str] = []
    for expected in (CACHE_MUTABLE, CACHE_IMMUTABLE, CACHE_NO_STORE):
        if expected not in cache_literals:
            problems.append(
                f"ShellPolicy.CacheControlFor no longer returns {expected!r}"
            )

    return {
        "csp": csp,
        "bypass": bypass,
        "immutable": immutable,
        "security_headers": headers,
        "cache_literals": cache_literals,
        "problems": problems,
    }


def strip_jsonc(text: str) -> str:
    """Remove // line comments and trailing commas outside strings."""
    out: list[str] = []
    i = 0
    in_string = False
    while i < len(text):
        ch = text[i]
        if in_string:
            out.append(ch)
            if ch == "\\" and i + 1 < len(text):
                out.append(text[i + 1])
                i += 2
                continue
            if ch == '"':
                in_string = False
            i += 1
            continue
        if ch == '"':
            in_string = True
            out.append(ch)
            i += 1
            continue
        if ch == "/" and i + 1 < len(text) and text[i + 1] == "/":
            while i < len(text) and text[i] != "\n":
                i += 1
            continue
        out.append(ch)
        i += 1
    return re.sub(r",(\s*[}\]])", r"\1", "".join(out))


def load_jsonc(path: Path) -> dict:
    return json.loads(strip_jsonc(path.read_text(encoding="utf-8")))


def assets_blockers(config: dict, policy: dict | None = None) -> list[str]:
    """Refuse any assets config that lets the shell invoke the Worker or stops
    the single-page-application fallback from answering client routes."""
    policy = policy or read_policy()
    blockers: list[str] = []
    assets = config.get("assets")
    if not isinstance(assets, dict):
        return ["assets block is missing — expected directory/binding/run_worker_first"]

    if not assets.get("directory"):
        blockers.append("assets.directory is missing")
    if assets.get("binding") != "ASSETS":
        blockers.append(
            f"assets.binding is {assets.get('binding')!r}, expected 'ASSETS'"
        )
    if assets.get("not_found_handling") != "single-page-application":
        blockers.append(
            "assets.not_found_handling must be 'single-page-application' so every "
            "client route answers index.html from the asset store without "
            "invoking the Worker (CHIGA-D-159)"
        )

    rules = assets.get("run_worker_first")
    if isinstance(rules, bool):
        blockers.append(
            "assets.run_worker_first is a boolean — true invokes the Worker for "
            "every static asset request (billable); set the selective list of "
            "ShellPolicy bypass prefixes (CHIGA-D-157)"
        )
        return blockers
    if not isinstance(rules, list):
        blockers.append(
            "assets.run_worker_first is missing — expected the selective pattern "
            "list of ShellPolicy bypass prefixes (CHIGA-D-157)"
        )
        return blockers

    positives: list[str] = []
    for rule in rules:
        if not isinstance(rule, str):
            blockers.append(f"assets.run_worker_first rule {rule!r} is not a string")
        elif rule.startswith("!/"):
            blockers.append(
                f"assets.run_worker_first negative rule {rule!r} is not expected — "
                "only the bypass prefixes should reach the Worker"
            )
        elif not rule.startswith("/"):
            blockers.append(
                f"assets.run_worker_first rule {rule!r} must start with '/'"
            )
        else:
            positives.append(rule)

    expected: set[str] = set()
    for prefix in policy["bypass"]:
        expected.add(prefix)
        expected.add(prefix + "/*")

    for rule in sorted(expected - set(positives)):
        blockers.append(
            f"assets.run_worker_first lacks {rule!r} — that path would be "
            "answered by the SPA fallback instead of its Worker handler"
        )
    for rule in sorted(set(positives) - expected):
        blockers.append(
            f"assets.run_worker_first rule {rule!r} is not a ShellPolicy bypass "
            "prefix — it would make matching shell requests invoke the Worker "
            "(billable) or shadow the SPA fallback"
        )
    if len(positives) != len(set(positives)):
        blockers.append("assets.run_worker_first has duplicate rules")
    return blockers


def parse_headers_file(text: str) -> tuple[list[dict], list[str]]:
    """Parse a Cloudflare _headers file into rule blocks."""
    rules: list[dict] = []
    problems: list[str] = []
    current: dict | None = None
    for number, raw in enumerate(text.splitlines(), start=1):
        if len(raw) > MAX_HEADER_LINE:
            problems.append(
                f"line {number} is {len(raw)} characters (limit {MAX_HEADER_LINE})"
            )
        line = raw.rstrip()
        if not line.strip() or line.lstrip().startswith("#"):
            continue
        if not line[0].isspace():
            current = {"pattern": line.strip(), "set": {}, "detach": set()}
            rules.append(current)
            continue
        if current is None:
            problems.append(f"line {number} is indented before any URL pattern")
            continue
        item = line.strip()
        if item.startswith("!"):
            current["detach"].add(item[1:].strip().lower())
            continue
        if ":" not in item:
            problems.append(f"line {number} is not a `Name: value` header line")
            continue
        name, value = item.split(":", 1)
        current["set"][name.strip().lower()] = value.strip()
    if len(rules) > MAX_HEADER_RULES:
        problems.append(
            f"{len(rules)} rules exceed the Cloudflare limit of {MAX_HEADER_RULES}"
        )
    return rules, problems


def _merged(rules: list[dict], pattern: str) -> tuple[dict[str, str], set[str]]:
    merged: dict[str, str] = {}
    detached: set[str] = set()
    for rule in rules:
        if rule["pattern"] != pattern:
            continue
        merged.update(rule["set"])
        detached.update(rule["detach"])
    return merged, detached


def headers_blockers(public_dir: Path, policy: dict | None = None) -> list[str]:
    """Refuse a _headers file that drifts from ShellPolicy."""
    policy = policy or read_policy()
    path = public_dir / "_headers"
    if not path.exists():
        return [f"{path} is missing — the asset-store shell has no origin headers"]
    try:
        rules, blockers = parse_headers_file(path.read_text(encoding="utf-8"))
    except OSError as error:
        return [f"{path} is unreadable: {error}"]
    blockers = list(blockers)

    broad, _ = _merged(rules, "/*")
    if not broad:
        blockers.append("no /* rule — static assets and the shell document carry no headers")
    for name, value in policy["security_headers"].items():
        actual = broad.get(name.lower())
        if actual != value:
            blockers.append(
                f"/* {name} is {actual!r}, ShellPolicy says {value!r}"
            )
    if broad.get("cache-control") != CACHE_MUTABLE:
        blockers.append(
            f"/* Cache-Control is {broad.get('cache-control')!r}, expected {CACHE_MUTABLE!r}"
        )

    icons_dir = public_dir / "icons"
    icon_files = sorted(
        path.name for path in icons_dir.iterdir() if path.is_file()
    ) if icons_dir.is_dir() else []
    if not icon_files:
        blockers.append("public/icons holds no icon files to pin the immutable rule to")
    if any(rule["pattern"] == "/icons/*" for rule in rules):
        blockers.append(
            "/icons/* rule must list the shipped icon files exactly — the SPA "
            "fallback for a missing /icons/* path would inherit immutable caching"
        )
    for name in icon_files:
        icon_path = f"/icons/{name}"
        icons, icons_detach = _merged(rules, icon_path)
        if "cache-control" not in icons_detach:
            blockers.append(
                f"{icon_path} must detach Cache-Control (! Cache-Control) before setting "
                "the immutable value — otherwise the /* no-cache value is joined"
            )
        if icons.get("cache-control") != CACHE_IMMUTABLE:
            blockers.append(
                f"{icon_path} Cache-Control is {icons.get('cache-control')!r}, expected {CACHE_IMMUTABLE!r}"
            )
    for rule in rules:
        pattern = rule["pattern"]
        if pattern.startswith("/icons/") and "*" not in pattern:
            if not (public_dir / pattern.lstrip("/")).exists():
                blockers.append(
                    f"{pattern} is listed in _headers but the file does not exist"
                )

    for request_path, content_type in CONTENT_TYPES:
        rule, _ = _merged(rules, request_path)
        if rule.get("content-type") != content_type:
            blockers.append(
                f"{request_path} Content-Type is {rule.get('content-type')!r}, expected {content_type!r}"
            )
        file_path = public_dir / request_path.lstrip("/")
        if not file_path.exists():
            blockers.append(
                f"{request_path} is listed in _headers but {file_path.name} does not exist"
            )

    if not policy["security_headers"].get("Content-Security-Policy"):
        blockers.append("ShellPolicy.SecurityHeaders carries no Content-Security-Policy")
    return blockers


def redirects_blockers(public_dir: Path) -> list[str]:
    """Refuse a missing or redirecting /index.html rule in _redirects."""
    path = public_dir / "_redirects"
    if not path.exists():
        return [
            f"{path} is missing — /index.html would 307 to / under auto-trailing-slash "
            "HTML handling and the service worker precache cannot store a redirected "
            "response (CHIGA-D-159)"
        ]
    blockers: list[str] = []
    found = False
    for number, raw in enumerate(path.read_text(encoding="utf-8").splitlines(), start=1):
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        parts = line.split()
        if len(parts) < 2:
            blockers.append(f"line {number} is not a `source target [status]` rule")
            continue
        source, target = parts[0], parts[1]
        status = parts[2] if len(parts) > 2 else "302"
        if source != "/index.html":
            continue
        if target == "/" and status == "200":
            found = True
        else:
            blockers.append(
                f"line {number}: /index.html resolves to {target!r} with status {status} — "
                "it must be a 200 proxy to / so the shell document is a direct 200"
            )
    if not found:
        blockers.append(
            "no `/index.html / 200` proxy rule — auto-trailing-slash would 307 "
            "/index.html to / and the service worker precache cannot store a "
            "redirected response (CHIGA-D-159)"
        )
    return blockers


def check_repo() -> tuple[int, int, list[str]]:
    """Run every check: (bypass prefixes, security headers, findings)."""
    policy = read_policy()
    findings = list(policy["problems"])
    for config_path in WRANGLER_CONFIGS:
        try:
            config = load_jsonc(config_path)
        except (OSError, json.JSONDecodeError) as error:
            findings.append(f"{config_path.name}: unreadable: {error}")
            continue
        for blocker in assets_blockers(config, policy):
            findings.append(f"{config_path.name}: {blocker}")
    for blocker in headers_blockers(PUBLIC_DIR, policy):
        findings.append(f"public/_headers: {blocker}")
    for blocker in redirects_blockers(PUBLIC_DIR):
        findings.append(f"public/_redirects: {blocker}")
    return len(policy["bypass"]), len(policy["security_headers"]), findings


if __name__ == "__main__":
    bypass, headers, findings = check_repo()
    print(
        f"shell   {bypass} bypass prefixes in run_worker_first · "
        f"{headers} headers mirrored in public/_headers"
    )
    for finding in findings:
        print(f"  FAIL {finding}")
    sys.exit(1 if findings else 0)
