#!/bin/sh
# Every gate, in the order a defect is cheapest to fix.
#
#   sh scripts/ci.sh              # the deployment gates: format, test, build
#   sh scripts/ci.sh test         # one gate (see the case below)
#   sh scripts/ci.sh --keep-going # run every gate and report every failure
#   sh scripts/ci.sh local        # the pre-push gates: ui, copy, acceptance,
#                                 # the 33 runtime smokes
#   CHIGA_SKIP="access tenant" sh scripts/ci.sh all
#                                 # skip named gates
#
# A gate is a command with a pass condition, never a claim. The script stops at
# the first failure and names it, so a red run names its own cause.
set -eu

ROOT=$(cd "$(dirname "$0")/.." && pwd)
cd "$ROOT"

KEEP_GOING=0
GATE="all"
for arg in "$@"; do
    case "$arg" in
        --keep-going) KEEP_GOING=1 ;;
        *) GATE="$arg" ;;
    esac
done

if [ "$GATE" != "all" ]; then
    case " ${CHIGA_SKIP:-} " in
        *" $GATE "*)
            printf 'skip  %s (CHIGA_SKIP)\n' "$GATE"
            exit 0
            ;;
    esac
fi

FAILED=""
PASSED=""
SKIPPED=""
SKIPPED_IDS=""

gate() {
    name="$1"
    shift
    id="${name%% · *}"
    case " ${CHIGA_SKIP:-} " in
        *" $id "*)
            SKIPPED="$SKIPPED $name"
            SKIPPED_IDS="$SKIPPED_IDS $id"
            printf '\n=== %s ===\n  skip  %s (CHIGA_SKIP)\n' "$name" "$id"
            return 0
            ;;
    esac
    printf '\n=== %s ===\n' "$name"
    if "$@"; then
        PASSED="$PASSED $name"
        printf '  ok  %s\n' "$name"
    else
        FAILED="$FAILED $name"
        printf '  FAIL  %s\n' "$name"
        if [ "$KEEP_GOING" -eq 0 ]; then
            report
            exit 1
        fi
    fi
}

report() {
    printf '\n--- gates ---\n'
    [ -n "$PASSED" ] && printf 'passed:%s\n' "$PASSED"
    [ -n "$SKIPPED" ] && printf 'skipped:%s\n' "$SKIPPED"
    if [ -n "$FAILED" ]; then
        printf 'failed:%s\n' "$FAILED"
    else
        printf 'failed: none\n'
    fi
}

# --- build and static gates -------------------------------------------------

build_solution() {
    # CI restored the Release bundle from the build cache (CHIGA-D-145) and
    # marked it: the cache key hashes every C# input, so the ~30-minute
    # NetWasm compile is skipped and the runtime gates test the restored
    # bundle. Locally the marker is absent and this is the plain build.
    if [ "${CHIGA_WORKER_PREBUILT:-}" = "true" ] && [ -f src/Chiga.Worker/build/worker/.from-cache ]; then
        printf '  cached  Worker Release bundle (Chiga.Worker.wasm, shim.mjs, sharpflare-manifest.json)\n'
        return 0
    fi
    dotnet build Chiga.slnx --nologo -v q -c Release
    sh scripts/wasm-postopt.sh
}

test_dotnet() {
    dotnet test tests/Chiga.Tests/Chiga.Tests.csproj --nologo --logger "console;verbosity=minimal"
}

format_dotnet() {
    # Restore first so the gate also works as the first gate of a clean clone
    # (CHIGA-D-145 moved it ahead of the build).
    dotnet restore Chiga.slnx --nologo -v q && dotnet format Chiga.slnx --verify-no-changes --no-restore
}

copy_gate() {
    python3 scripts/copy-audit.py
}

ui_gate() {
    python3 scripts/ui-contract.py && node scripts/run-ui-tests.mjs
}

# --- runtime gates ----------------------------------------------------------

acceptance_gate() {
    node scripts/run-acceptance.mjs
}

backup_gate() {
    node scripts/smoke-backup.mjs
}

tenant_smoke() {
    node scripts/smoke-tenant-do.mjs
}

access_smoke() {
    node scripts/smoke-access.mjs
}

configuration_smoke() {
    node scripts/smoke-configuration.mjs
}

products_smoke() {
    node scripts/smoke-products.mjs
}

pricing_smoke() {
    node scripts/smoke-pricing.mjs
}

dispatch_smoke() {
    node scripts/smoke-dispatch.mjs
}

production_smoke() {
    node scripts/smoke-production.mjs
}

costing_smoke() {
    node scripts/smoke-costing.mjs
}

qa_smoke() {
    node scripts/smoke-qa.mjs
}

batch_smoke() {
    node scripts/smoke-batch.mjs
}

credit_smoke() {
    node scripts/smoke-recall-credit.mjs
}

stock_smoke() {
    node scripts/smoke-stock.mjs
}

stock_count_smoke() {
    node scripts/smoke-stock-count.mjs
}

loadout_smoke() {
    node scripts/smoke-loadout.mjs
}

dispatch_day_smoke() {
    node scripts/smoke-dispatch-day.mjs
}

settlement_smoke() {
    node scripts/smoke-settlement.mjs
}

approvals_smoke() {
    node scripts/smoke-approvals.mjs
}

sale_documents_smoke() {
    node scripts/smoke-sale-documents.mjs
}

cashbook_smoke() {
    node scripts/smoke-cashbook.mjs
}

receivables_smoke() {
    node scripts/smoke-receivables.mjs
}

payables_smoke() {
    node scripts/smoke-payables.mjs
}

tax_smoke() {
    node scripts/smoke-tax.mjs
}

close_smoke() {
    node scripts/smoke-close.mjs
}

reporting_smoke() {
    node scripts/smoke-reporting.mjs
}

payroll_smoke() {
    node scripts/smoke-payroll.mjs
}

extensions_smoke() {
    node scripts/smoke-extensions.mjs
}

consignment_smoke() {
    node scripts/smoke-consignment.mjs
}

rider_smoke() {
    node scripts/smoke-rider.mjs
}

passport_smoke() {
    node scripts/smoke-passport.mjs
}

ops_smoke() {
    node scripts/smoke-ops.mjs
}

telemetry_smoke() {
    node scripts/smoke-telemetry.mjs
}

backup_admin_smoke() {
    node scripts/smoke-backup-admin.mjs
}

case "$GATE" in
    build) build_solution ;;
    test) test_dotnet ;;
    format) format_dotnet ;;
    copy) copy_gate ;;
    ui) ui_gate ;;
    acceptance) acceptance_gate ;;
    backup) backup_gate ;;
    tenant) tenant_smoke ;;
    access) access_smoke ;;
    configuration) configuration_smoke ;;
    products) products_smoke ;;
    pricing) pricing_smoke ;;
    dispatch) dispatch_smoke ;;
    production) production_smoke ;;
    costing) costing_smoke ;;
    qa) qa_smoke ;;
    batch) batch_smoke ;;
    credit) credit_smoke ;;
    stock) stock_smoke ;;
    stock-count) stock_count_smoke ;;
    loadout) loadout_smoke ;;
    dispatch-day) dispatch_day_smoke ;;
    settlement) settlement_smoke ;;
    approvals) approvals_smoke ;;
    sale-documents) sale_documents_smoke ;;
    cashbook) cashbook_smoke ;;
    receivables) receivables_smoke ;;
    payables) payables_smoke ;;
    tax) tax_smoke ;;
    close) close_smoke ;;
    reporting) reporting_smoke ;;
    payroll) payroll_smoke ;;
    extensions) extensions_smoke ;;
    consignment) consignment_smoke ;;
    rider) rider_smoke ;;
    passport) passport_smoke ;;
    ops) ops_smoke ;;
    telemetry) telemetry_smoke ;;
    backup-admin) backup_admin_smoke ;;
    all)
        # The deployment gates (CHIGA-D-147, CHIGA-D-148): what fails a deploy
        # before it happens. format and xUnit answer in about a minute, so a
        # typo fails the run before the ~30-minute Worker Release compile
        # starts (CHIGA-D-145); the build produces the bundle Deploy ships.
        #
        # Everything that exercises that bundle — the 33 runtime smokes, the
        # ui gate, copy and acceptance — is a local pre-push gate: run
        # `sh scripts/ci.sh local` before pushing (CHIGA-D-148).
        gate "format · dotnet format --verify-no-changes" format_dotnet
        gate "test · xUnit" test_dotnet
        gate "build · Chiga.slnx" build_solution
        report
        [ -z "$FAILED" ] || exit 1
        if [ -n "$SKIPPED_IDS" ]; then
            printf '\nall gates green (skipped:%s)\n' "$SKIPPED_IDS"
        else
            printf '\nall gates green\n'
        fi
        ;;
    local)
        # The local / pre-push gates (CHIGA-D-119, CHIGA-D-146, CHIGA-D-148,
        # CHIGA-D-149): the screen gate (UI contract audit + jsdom), the
        # operator copy lint, the Ashaiman fixture day and the 33 runtime
        # smokes against the built Worker bundle. They run one after another —
        # concurrent `wrangler dev` instances proved unreliable on one machine
        # (CHIGA-D-149) — and the tracked pre-push hook runs the whole list on
        # every `git push`. CI runs only the deployment gates (`all`). The
        # smokes need the Release bundle: scripts/worker-build.sh (wrangler's
        # build command) builds it when missing or stale and skips it when it
        # is up to date. `npm ci --prefix tests/ui` once.
        gate "ui · screens render, forms post, contract audit" ui_gate
        gate "copy · operator copy audit" copy_gate
        gate "acceptance · Ashaiman fixture day, 35 checks" acceptance_gate
        gate "backup · R2 backup/restore smoke" backup_gate
        gate "tenant · DO migrations, isolation, queue, websocket, cron" tenant_smoke
        gate "access · sessions, CSRF, permissions, roles" access_smoke
        gate "configuration · onboarding, shop settings, retention" configuration_smoke
        gate "products · product line grammar, products, forms" products_smoke
        gate "pricing · price lists, tax rates, credit terms" pricing_smoke
        gate "dispatch · customers, vehicles, riders, routes" dispatch_smoke
        gate "production · runs, material issues, film norm, CPGB" production_smoke
        gate "costing · rate cards, cost lines, reject reasons" costing_smoke
        gate "qa · qc specs, release checklist, hold and expiry" qa_smoke
        gate "batch · batch trace, recall open and notice register" batch_smoke
        gate "credit · recall close, credit note/refund and day-close blocker" credit_smoke
        gate "stock · material ledger, goods received, bills and lot parity" stock_smoke
        gate "stock-count · counts, variance reason, transfers and custody" stock_count_smoke
        gate "loadout · snapshot, FEFO, credit gate and pending approval" loadout_smoke
        gate "dispatch-day · daily tie-out, 19 of 21 stops and delivery list" dispatch_day_smoke
        gate "settlement · stop outcomes, signed variance and locked document" settlement_smoke
        gate "approvals · credit override, self-approval refusal and variance resolution" approvals_smoke
        gate "sale-documents · receipts, invoices, credit notes and payments" sale_documents_smoke
        gate "cashbook · accounts, paired transfers, reconciliation and locks" cashbook_smoke
        gate "receivables · debtors, payments, statements and write-offs" receivables_smoke
        gate "payables · bills, payouts and utility accrual schedules" payables_smoke
        gate "tax · return, register tie and filing lock" tax_smoke
        gate "close · day close, period snapshot and audit trail" close_smoke
        gate "reporting · owner view, ledger, trial balance, statements and report documents" reporting_smoke
        gate "payroll · staff, advance, payroll run, deductions and employer cost" payroll_smoke
        gate "extensions · returnables, finance, pricing guardrails, tax breadth, reports, statement imports, replenishment, security" extensions_smoke
        gate "consignment · custody, settlement, return, aging and refusals" consignment_smoke
        gate "rider · handset today, stop capture, pending credit and replay" rider_smoke
        gate "passport · public batch status, KV cache invalidation and no PII/ledger" passport_smoke
        gate "ops · cron heartbeat, queue reminder sweep, idempotence and watchdog" ops_smoke
        gate "telemetry · websocket/queue ingest, duplicate rejected, film g/bag" telemetry_smoke
        gate "backup-admin · export/import fresh object, retention gate, audit export" backup_admin_smoke
        report
        [ -z "$FAILED" ] || exit 1
        printf '\nlocal gates green\n'
        ;;
    *)
        printf 'unknown gate: %s (build, test, format, copy, ui, acceptance, backup, tenant, access, configuration, products, pricing, dispatch, production, costing, qa, batch, credit, stock, stock-count, loadout, dispatch-day, settlement, approvals, sale-documents, cashbook, receivables, payables, tax, close, reporting, payroll, extensions, consignment, rider, passport, ops, telemetry, backup-admin, local, all)\n' "$GATE" >&2
        exit 2
        ;;
esac
