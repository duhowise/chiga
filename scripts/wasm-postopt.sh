#!/bin/sh
# CHIGA-D-153: one more Binaryen pass over the emitted Worker bundle.
#
# NetWasm's own wasm-opt -Oz step runs with the narrower wasm feature set the
# compiler enables. Run again on the emitted module with every feature enabled
# (-all), the same -Oz pipeline shrinks the bundle by ~48 % raw (46.8 MB ->
# 24.3 MB) and ~6 % gzip / ~2 % Brotli-11; the 36 local gates and the CI smoke
# gates pass on the smaller module. Called only on the compile paths — a
# cache-hit bundle or an up-to-date build is already post-optimized.
#
# Never fails the build: a missing optimizer or a refused module leaves the
# bundle exactly as NetWasm emitted it.
set -e
cd "$(dirname "$0")/.."

wasm=src/Chiga.Worker/build/worker/Chiga.Worker.wasm
manifest=src/Chiga.Worker/build/worker/sharpflare-manifest.json
[ -s "$wasm" ] || exit 0

version=$(sed -n 's:.*<SharpFlareNetWasmSdkVersion>\([^<]*\)</SharpFlareNetWasmSdkVersion>.*:\1:p' \
    src/Chiga.Worker/Chiga.Worker.csproj | head -1)
[ -n "$version" ] || version=0.17.1

optimizer=
for candidate in "$HOME"/.nuget/packages/netwasm.hosttools.*/"$version"/tools/bin/wasm-opt; do
    if [ -x "$candidate" ]; then
        optimizer="$candidate"
        break
    fi
done
if [ -z "$optimizer" ]; then
    echo "wasm-postopt: wasm-opt for NetWasm $version not found; bundle left as built" >&2
    exit 0
fi

before=$(wc -c < "$wasm" | tr -d ' ')
tmp=$wasm.postopt
if ! "$optimizer" "$wasm" -all -Oz --low-memory-unused -o "$tmp"; then
    rm -f "$tmp"
    echo "wasm-postopt: wasm-opt refused the module; bundle left as built" >&2
    exit 0
fi
after=$(wc -c < "$tmp" | tr -d ' ')
if [ "$after" -ge "$before" ]; then
    rm -f "$tmp"
    exit 0
fi
mv "$tmp" "$wasm"
if [ -f "$manifest" ]; then
    sed "s/\"wasmSizeBytes\": [0-9]*/\"wasmSizeBytes\": $after/" "$manifest" > "$manifest.tmp"
    mv "$manifest.tmp" "$manifest"
fi
echo "wasm-postopt: $before -> $after bytes"
