#!/bin/sh
# Points Git at the tracked hooks in .githooks (CHIGA-D-149): every `git push`
# runs `sh scripts/ci.sh local` first and aborts on failure.
#
#   sh scripts/install-git-hooks.sh        # once per clone
#   git push --no-verify                   # bypass the pre-push gate once
set -e
cd "$(dirname "$0")/.."
git config core.hooksPath .githooks
chmod +x .githooks/pre-push 2>/dev/null || true
printf 'core.hooksPath -> .githooks\n'
printf 'pre-push runs `sh scripts/ci.sh local` (ui, copy, acceptance, 33 smokes, in parallel);\n'
printf '`git push --no-verify` or CHIGA_PREPUSH_SKIP=1 bypasses it.\n'
