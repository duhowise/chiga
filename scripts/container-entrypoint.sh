#!/bin/sh
# Runs the local Worker with Wrangler/workerd for the container image.
# Optionally seeds the Ashaiman Tuesday fixture once the worker is healthy.
set -eu

if [ ! -f /app/build/worker/shim.mjs ]; then
    echo "container: /app/build/worker/shim.mjs is missing — run ./scripts/podman-up.sh from the repo root so the worker is built." >&2
    exit 1
fi

if [ "${CHIGA_LOAD_FIXTURE:-1}" != "0" ]; then
    node /app/scripts/container-seed.mjs &
fi

PLATFORM_LOGIN=${PLATFORM_OPERATOR_LOGIN:-platform@nsuosika.local}
PLATFORM_PASSWORD=${PLATFORM_OPERATOR_PASSWORD:-platform-local-2026}
PLATFORM_NAME=${PLATFORM_OPERATOR_NAME:-Platform Operator}

exec wrangler dev \
    --config /app/wrangler.container.jsonc \
    --ip 0.0.0.0 \
    --port 8787 \
    --log-level "${CHIGA_LOG_LEVEL:-info}" \
    --show-interactive-dev-session=false \
    --var "PLATFORM_OPERATOR_LOGIN:$PLATFORM_LOGIN" \
    --var "PLATFORM_OPERATOR_PASSWORD:$PLATFORM_PASSWORD" \
    --var "PLATFORM_OPERATOR_NAME:$PLATFORM_NAME" \
    --persist-to /data
