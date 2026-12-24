#!/bin/sh
# The Worker Release build (CHIGA-D-145), run by wrangler's build.command from
# src/Chiga.Worker before `wrangler dev` (every smoke gate and the acceptance
# gate) and before a local `wrangler deploy`.
#
# Three paths:
#  1. CI cache hit: the workflow restored the bundle and marked it
#     `build/worker/.from-cache` — the compile is skipped, so a run of 33
#     smokes does not re-enter the ~30-minute NetWasm compile.
#  2. Up to date: no source or project file is newer than the built
#     `build/worker/Chiga.Worker.wasm` — skipped without starting MSBuild
#     (the local gates start up to 8 smokes at once, CHIGA-D-149; 34 serial
#     no-op `dotnet build`s were 50 s of the run).
#  3. Otherwise: the Release build, serialised with a lock directory so
#     concurrent `wrangler dev` instances do not race the same project, then
#     one more Binaryen pass over the emitted wasm (scripts/wasm-postopt.sh,
#     CHIGA-D-153).
set -e
cd "$(dirname "$0")/../src/Chiga.Worker"

if [ -f build/worker/.from-cache ]; then
    exit 0
fi

if [ -f build/worker/Chiga.Worker.wasm ]; then
    newer=$(find . ../Chiga.Core \
        \( -path './build/*' -o -path '*/obj/*' -o -path '*/bin/*' \) -prune -o \
        \( -name '*.cs' -o -name '*.csproj' \) -newer build/worker/Chiga.Worker.wasm -print -quit)
    if [ -z "$newer" ]; then
        exit 0
    fi
fi

mkdir -p build/worker
lock=build/worker/.build.lock
waited=0
while ! mkdir "$lock" 2>/dev/null; do
    if [ "$waited" -ge 2400 ]; then
        echo "worker-build: gave up waiting for the build lock ($lock); remove it if no build is running" >&2
        exit 1
    fi
    waited=$((waited + 1))
    sleep 1
done
rc=0
dotnet build Chiga.Worker.csproj -c Release || rc=$?
rmdir "$lock" 2>/dev/null || true
if [ "$rc" -eq 0 ]; then
    sh ../../scripts/wasm-postopt.sh || true
fi
exit "$rc"
