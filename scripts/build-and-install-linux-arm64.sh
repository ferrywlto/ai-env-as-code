#!/bin/sh
set -eu

script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
"$script_dir/build-linux-arm64.sh"
exec "$script_dir/install-linux-arm64.sh" "$@"
