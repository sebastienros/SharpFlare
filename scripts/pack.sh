#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
OUT_DIR="$ROOT_DIR/artifacts/packages"
mkdir -p "$OUT_DIR"

rm -f "$OUT_DIR"/SharpFlare*.nupkg
rm -rf "$HOME/.nuget/packages/sharpflare" "$HOME/.nuget/packages/sharpflare.sdk" "$HOME/.nuget/packages/sharpflare.templates"
dotnet build-server shutdown >/dev/null 2>&1 || true

dotnet pack "$ROOT_DIR/src/SharpFlare/SharpFlare.csproj" -c Release -o "$OUT_DIR"
dotnet pack "$ROOT_DIR/src/SharpFlare.Sdk/SharpFlare.Sdk.csproj" -c Release -o "$OUT_DIR"
dotnet pack "$ROOT_DIR/src/SharpFlare.Templates/SharpFlare.Templates.csproj" -c Release -o "$OUT_DIR"

echo "Packed SharpFlare NuGet packages into $OUT_DIR:"
ls -lh "$OUT_DIR"
