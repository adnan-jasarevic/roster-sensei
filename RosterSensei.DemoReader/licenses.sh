#!/usr/bin/env bash
# Writes the licenses of everything in the demo reader next to it, where they have to ship with it.
# Run by build.sh.
set -euo pipefail
export LC_ALL=C
cd "$(dirname "$0")"
part() { printf '\n================================================================================\n%s\n\n' "$1"; tr -d '\r' < "$2"; }
{
  echo "The demo reader (demo-reader.wasm, wasm_exec.js and sha256.umd.min.js) contains this software."
  part "Go (standard library and wasm_exec.js)" "$(go env GOROOT)/LICENSE"
  GOOS=js GOARCH=wasm go list -deps -f '{{with .Module}}{{if not .Main}}{{.Path}} {{.Dir}}{{end}}{{end}}' ./cmd/wasm | sort -u |
    while read -r module dir; do part "$module" "$(ls "$dir"/LICENSE*)"; done
  part "hash-wasm (sha256.umd.min.js)" hash-wasm-license.txt
} > ../RosterSensei.Client/public/demo-reader/licenses.txt
