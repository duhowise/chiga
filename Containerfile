# Local NsuoSika (Chiga) runtime image.
#
# The SharpFlare WASM worker is compiled on the host with `dotnet build`
# (the NetWasm compiler needs more RAM than a default Podman machine gives a
# build). This image serves the prebuilt worker bundle, public PWA shell and
# startup fixture seed with Wrangler/workerd on port 8787.
#
#   ./scripts/podman-up.sh
#   podman compose up -d --build
#
# `scripts/podman-up.sh` builds the worker first when its output is missing or
# stale, then delegates to `podman compose up -d --build`.
FROM node:22-bookworm-slim

ENV WRANGLER_SEND_METRICS=false \
    WRANGLER_HIDE_BANNER=true \
    WRANGLER_LOG=warn \
    CHIGA_LOAD_FIXTURE=1 \
    CHIGA_TENANT=ashaiman \
    CHIGA_FIXTURE=/app/docs/product/fixtures/ashaiman-tuesday.json

RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates \
    && rm -rf /var/lib/apt/lists/* \
    && npm install --global wrangler@4.176.0 \
    && wrangler --version

WORKDIR /app

COPY src/Chiga.Worker/wrangler.container.jsonc ./wrangler.container.jsonc
COPY src/Chiga.Worker/public ./public
COPY src/Chiga.Worker/build/worker ./build/worker
COPY docs/product/fixtures ./docs/product/fixtures
COPY scripts/container-seed.mjs ./scripts/container-seed.mjs
COPY scripts/container-entrypoint.sh ./scripts/container-entrypoint.sh

RUN chmod +x ./scripts/container-entrypoint.sh \
    && test -f ./build/worker/shim.mjs \
    && mkdir -p /data \
    && chmod 0777 /data

VOLUME ["/data"]
EXPOSE 8787

ENTRYPOINT ["/app/scripts/container-entrypoint.sh"]
