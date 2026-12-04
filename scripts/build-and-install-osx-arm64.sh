#!/bin/sh
set -eu

script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
"$script_dir/build-osx-arm64.sh"
exec "$script_dir/install-osx-arm64.sh" "$@"
