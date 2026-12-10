#!/usr/bin/env bash
set -euo pipefail

PACKAGES_DIR="${1:-}"
EXPECTED_VERSION="${2:-}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

TEMP_DIRS=()
cleanup() {
  for dir in "${TEMP_DIRS[@]}"; do
    if [[ -n "$dir" && -d "$dir" ]]; then
      rm -rf "$dir"
    fi
  done
}
trap cleanup EXIT

if [[ -z "$PACKAGES_DIR" ]]; then
  EXPECTED_VERSION="${EXPECTED_VERSION:-0.1.0-ci.verify}"
  PACKAGES_DIR="$(mktemp -d "${TMPDIR:-/tmp}/sharpflare-verify-pkgs.XXXXXX")"
  TEMP_DIRS+=("$PACKAGES_DIR")

  echo "==> Packing SharpFlare packages (Version=$EXPECTED_VERSION) into $PACKAGES_DIR"
  dotnet pack "$REPO_ROOT/src/SharpFlare/SharpFlare.csproj" -c Release -p:Version="$EXPECTED_VERSION" -o "$PACKAGES_DIR" -nr:false
  dotnet pack "$REPO_ROOT/src/SharpFlare.Sdk/SharpFlare.Sdk.csproj" -c Release -p:Version="$EXPECTED_VERSION" -o "$PACKAGES_DIR" -nr:false
  dotnet pack "$REPO_ROOT/src/SharpFlare.Templates/SharpFlare.Templates.csproj" -c Release -p:Version="$EXPECTED_VERSION" -o "$PACKAGES_DIR" -nr:false
else
  PACKAGES_DIR="$(cd "$PACKAGES_DIR" && pwd)"
fi

shopt -s nullglob
tpl_pkgs=("$PACKAGES_DIR"/SharpFlare.Templates.*.nupkg)
sdk_pkgs=("$PACKAGES_DIR"/SharpFlare.Sdk.*.nupkg)
rt_pkgs=("$PACKAGES_DIR"/SharpFlare.[0-9]*.nupkg)
shopt -u nullglob

if [[ ${#tpl_pkgs[@]} -eq 0 || ${#sdk_pkgs[@]} -eq 0 || ${#rt_pkgs[@]} -eq 0 ]]; then
  echo "Error: expected SharpFlare, SharpFlare.Sdk, and SharpFlare.Templates .nupkg files in '$PACKAGES_DIR'" >&2
  exit 1
fi

if [[ -z "$EXPECTED_VERSION" ]]; then
  tpl_base="$(basename "${tpl_pkgs[0]}")"
  EXPECTED_VERSION="${tpl_base#SharpFlare.Templates.}"
  EXPECTED_VERSION="${EXPECTED_VERSION%.nupkg}"
fi

echo "==> Verifying packages for version '$EXPECTED_VERSION' from '$PACKAGES_DIR'"

WORKSPACE_DIR="$(mktemp -d "${TMPDIR:-/tmp}/sharpflare-verify-ws.XXXXXX")"
HIVE_DIR="$(mktemp -d "${TMPDIR:-/tmp}/sharpflare-verify-hive.XXXXXX")"
TEMP_DIRS+=("$WORKSPACE_DIR" "$HIVE_DIR")

# Clear only matching SharpFlare package version from local NuGet cache if present so restore pulls from PACKAGES_DIR.
NUGET_CACHE="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
rm -rf \
  "$NUGET_CACHE/sharpflare/$EXPECTED_VERSION" \
  "$NUGET_CACHE/sharpflare.sdk/$EXPECTED_VERSION" \
  "$NUGET_CACHE/sharpflare.templates/$EXPECTED_VERSION"

cat > "$WORKSPACE_DIR/nuget.config" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local-verify" value="$PACKAGES_DIR" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="dotnet12" value="https://pkgs.dev.azure.com/dnceng/public/_packaging/dotnet12/nuget/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local-verify">
      <package pattern="SharpFlare*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
    <packageSource key="dotnet12">
      <package pattern="Microsoft.DotNet.ILCompiler*" />
      <package pattern="runtime.*.Microsoft.DotNet.ILCompiler*" />
      <package pattern="Microsoft.NETCore.App.*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
EOF

echo "==> Installing templates into custom hive $HIVE_DIR"
dotnet new install "${tpl_pkgs[0]}" --debug:custom-hive "$HIVE_DIR"

verify_template() {
  local short_name="$1"
  local project_name="$2"
  local expected_slug="$3"
  local build_mode="$4"
  local project_dir="$WORKSPACE_DIR/$project_name"

  echo "==> Scaffolding $short_name -> $project_name (expected slug: $expected_slug)"
  dotnet new "$short_name" -n "$project_name" -o "$project_dir" --debug:custom-hive "$HIVE_DIR"

  if [[ ! -f "$project_dir/src/Worker.cs" ]]; then
    echo "Error: expected '$project_dir/src/Worker.cs' to exist" >&2
    exit 1
  fi
  if [[ -f "$project_dir/Worker.cs" ]]; then
    echo "Error: unexpected root '$project_dir/Worker.cs' exists" >&2
    exit 1
  fi

  local csproj_path="$project_dir/$project_name.csproj"
  if ! grep -Fq "Sdk=\"SharpFlare.Sdk/$EXPECTED_VERSION\"" "$csproj_path"; then
    echo "Error: expected SDK version '$EXPECTED_VERSION' in '$csproj_path':" >&2
    cat "$csproj_path" >&2
    exit 1
  fi

  local wrangler_path="$project_dir/wrangler.jsonc"
  if ! grep -Fq "\"name\": \"$expected_slug\"" "$wrangler_path"; then
    echo "Error: expected '\"name\": \"$expected_slug\"' in '$wrangler_path':" >&2
    cat "$wrangler_path" >&2
    exit 1
  fi

  case "$build_mode" in
    release)
      echo "==> Building $project_name (-c Release)"
      dotnet build "$csproj_path" -c Release -nr:false
      [[ -d "$project_dir/bin/Release" ]] || { echo "Error: expected Release output directory for $project_name" >&2; exit 1; }
      ;;
    wrangler-deploy)
      echo "==> Building $project_name (WRANGLER_COMMAND=deploy auto-Release)"
      WRANGLER_COMMAND=deploy dotnet build "$csproj_path" -nr:false
      [[ -d "$project_dir/bin/Release" ]] || { echo "Error: expected WRANGLER_COMMAND=deploy to auto-select Release for $project_name" >&2; exit 1; }
      ;;
    debug)
      echo "==> Building $project_name (default Debug for wrangler dev)"
      dotnet build "$csproj_path" -nr:false
      [[ -d "$project_dir/bin/Debug" ]] || { echo "Error: expected Debug output directory for $project_name" >&2; exit 1; }
      ;;
    *)
      echo "Error: unknown build mode '$build_mode'" >&2
      exit 1
      ;;
  esac

  if [[ ! -f "$project_dir/build/worker/shim.mjs" ]]; then
    echo "Error: missing '$project_dir/build/worker/shim.mjs'" >&2
    exit 1
  fi

  shopt -s nullglob
  local wasm_files=("$project_dir/build/worker/"*.wasm)
  shopt -u nullglob
  if [[ ${#wasm_files[@]} -eq 0 ]]; then
    echo "Error: no .wasm files produced under '$project_dir/build/worker/'" >&2
    exit 1
  fi

  echo "    Verified $project_name ($build_mode): shim.mjs and ${wasm_files[0]} built cleanly."
}

verify_template "sharpflare-http" "VerifyHttpApi" "verify-http-api" "release"
verify_template "sharpflare-scheduled" "VerifyCronJob" "verify-cron-job" "wrangler-deploy"
verify_template "sharpflare-durable" "VerifyDurableCounter" "verify-durable-counter" "debug"
verify_template "sharpflare-queue" "VerifyQueueWorker" "verify-queue-worker" "debug"

SDK_MAJOR="$(dotnet --version | cut -d. -f1)"
if [[ "$SDK_MAJOR" -ge 12 ]]; then
  echo "==> Verifying <TargetFramework>net12.0-wasi</TargetFramework> switch on VerifyHttpApi"
  sed -i 's|<TargetFramework>net10.0-netwasm</TargetFramework>|<TargetFramework>net12.0-wasi</TargetFramework>|' "$WORKSPACE_DIR/VerifyHttpApi/VerifyHttpApi.csproj"
  dotnet build "$WORKSPACE_DIR/VerifyHttpApi/VerifyHttpApi.csproj" -c Release -nr:false
  if [[ ! -f "$WORKSPACE_DIR/VerifyHttpApi/build/worker/sharpflare-wasi-runtime.mjs" ]]; then
    echo "Error: missing sharpflare-wasi-runtime.mjs after switching VerifyHttpApi to net12.0-wasi" >&2
    exit 1
  fi
  if [[ -d "$WORKSPACE_DIR/VerifyHttpApi/build/worker/netwasm" ]]; then
    echo "Error: stale netwasm/ directory remained after switching VerifyHttpApi to net12.0-wasi" >&2
    exit 1
  fi
  echo "    Verified VerifyHttpApi switched cleanly from net10.0-netwasm to net12.0-wasi."
fi

echo "==> All SharpFlare package and template verifications passed for version '$EXPECTED_VERSION'."
