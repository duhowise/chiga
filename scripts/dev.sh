#!/bin/sh
# One-command host dev stack (no container):
#   1. build the SharpFlare WASM worker with `dotnet build` when the bundle is
#      missing or older than the C# sources;
#   2. run it under Wrangler/workerd (Cloudflare's local runtime) with local
#      Durable Object / KV / R2 / queue state under src/Chiga.Worker/.wrangler;
#   3. seed the Ashaiman Tuesday fixture, demo accounts and customers once
#      /health answers (CHIGA_LOAD_FIXTURE=0 disables the seed).
#
# Wrangler's watch_dir rebuilds the worker on C# changes; `public/` assets are
# served live from disk. Stop with Ctrl+C.
#
# Usage:
#   ./scripts/dev.sh
#   CHIGA_PORT=8799 ./scripts/dev.sh
#   CHIGA_LOAD_FIXTURE=0 ./scripts/dev.sh
#   CHIGA_STATE_DIR=/tmp/chiga-state ./scripts/dev.sh
set -eu

ROOT=$(cd "$(dirname "$0")/.." && pwd)
cd "$ROOT"

BUNDLE="src/Chiga.Worker/build/worker/Chiga.Worker.wasm"
if [ ! -f "$BUNDLE" ] || [ -n "$(find src/Chiga.Core src/Chiga.Worker -type f \( -name '*.cs' -o -name '*.csproj' \) -newer "$BUNDLE" -print -quit)" ]; then
    echo "dev: building the worker bundle (dotnet build -c Release) …"
    dotnet build src/Chiga.Worker/Chiga.Worker.csproj -c Release --nologo -v q
else
    echo "dev: worker bundle is current"
fi

PORT=${CHIGA_PORT:-8787}
HOST=${CHIGA_HOST:-127.0.0.1}
STATE_DIR=${CHIGA_STATE_DIR:-$ROOT/src/Chiga.Worker/.wrangler/state}
mkdir -p "$STATE_DIR"

if [ "${CHIGA_LOAD_FIXTURE:-1}" != "0" ]; then
    CHIGA_BASE_URL="http://$HOST:$PORT" node "$ROOT/scripts/container-seed.mjs" &
fi

PLATFORM_LOGIN=${PLATFORM_OPERATOR_LOGIN:-platform@nsuosika.local}
PLATFORM_PASSWORD=${PLATFORM_OPERATOR_PASSWORD:-platform-local-2026}
PLATFORM_NAME=${PLATFORM_OPERATOR_NAME:-Platform Operator}

cd "$ROOT/src/Chiga.Worker"
exec npx --yes wrangler dev \
    --config wrangler.jsonc \
    --ip "$HOST" \
    --port "$PORT" \
    --log-level "${CHIGA_LOG_LEVEL:-info}" \
    --show-interactive-dev-session=false \
    --var "PLATFORM_OPERATOR_LOGIN:$PLATFORM_LOGIN" \
    --var "PLATFORM_OPERATOR_PASSWORD:$PLATFORM_PASSWORD" \
    --var "PLATFORM_OPERATOR_NAME:$PLATFORM_NAME" \
    --persist-to "$STATE_DIR"
