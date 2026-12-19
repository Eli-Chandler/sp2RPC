#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
if [[ ! -f sp2rpc.sp2-mod && " $* " != *" --uninstall "* ]]; then
  ./build-plugin.sh
fi
exec python3 install.py "$@"
