#!/bin/sh
# The Worker Release build (CHIGA-D-145), run by wrangler's build.command from
# src/Chiga.Worker before `wrangler dev` (every smoke gate and the acceptance
# gate) and before a local `wrangler deploy`.
#
# On an exact CI cache hit the workflow restores the Release bundle and marks
# it `build/worker/.from-cache`; the compile is then skipped, so a run of 33
# smokes does not re-enter the ~30-minute NetWasm compile. Everywhere else —
# a local checkout, a cache miss — this is the plain Release build.
set -e
cd "$(dirname "$0")/../src/Chiga.Worker"
if [ -f build/worker/.from-cache ]; then
    exit 0
fi
exec dotnet build Chiga.Worker.csproj -c Release
