#!/usr/bin/env bash
set -euo pipefail
TARGET="${1:-antigravity-plugin}"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
shift || true
exec node "$SCRIPT_DIR/install.mjs" --target "$TARGET" "$@"
