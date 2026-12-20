#!/bin/sh
# One-command local Podman stack:
#   1. build the SharpFlare worker on the host when its bundle is missing or
#      stale (NetWasm compilation needs host memory; the runtime container
#      only serves the prebuilt bundle);
#   2. build the runtime image and start it with Podman Compose.
#
# Usage:
#   ./scripts/podman-up.sh
#   CHIGA_PORT=8799 CHIGA_LOAD_FIXTURE=0 ./scripts/podman-up.sh
#   ./scripts/podman-up.sh --force-recreate
set -eu

ROOT=$(cd "$(dirname "$0")/.." && pwd)
cd "$ROOT"

BUNDLE="src/Chiga.Worker/build/worker/Chiga.Worker.wasm"
if [ ! -f "$BUNDLE" ] || [ -n "$(find src/Chiga.Core src/Chiga.Worker -type f \( -name '*.cs' -o -name '*.csproj' \) -newer "$BUNDLE" -print -quit)" ]; then
    echo "podman-up: building the worker bundle (dotnet build -c Release) …"
    dotnet build src/Chiga.Worker/Chiga.Worker.csproj -c Release --nologo -v q
else
    echo "podman-up: worker bundle is current"
fi

exec podman compose up -d --build "$@"
