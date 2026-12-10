#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
OUT_ARGS=()
if [[ $# -gt 0 ]]; then
  mkdir -p "$1"
  OUT_ARGS=(-o "$1")
fi

dotnet pack "$ROOT_DIR/src/SharpFlare/SharpFlare.csproj" -c Release "${OUT_ARGS[@]}"
dotnet pack "$ROOT_DIR/src/SharpFlare.Sdk/SharpFlare.Sdk.csproj" -c Release "${OUT_ARGS[@]}"
dotnet pack "$ROOT_DIR/src/SharpFlare.Templates/SharpFlare.Templates.csproj" -c Release "${OUT_ARGS[@]}"
