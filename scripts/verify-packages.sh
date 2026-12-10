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

  if [[ ! -f "$project_dir/Worker.cs" ]]; then
    echo "Error: expected '$project_dir/Worker.cs' to exist" >&2
    exit 1
  fi
  if [[ -f "$project_dir/src/Worker.cs" ]]; then
    echo "Error: unexpected '$project_dir/src/Worker.cs' exists" >&2
    exit 1
  fi
  shopt -s nullglob
  local unexpected_csprojs=("$project_dir/"*.csproj)
  shopt -u nullglob
  if [[ ${#unexpected_csprojs[@]} -gt 0 ]]; then
    echo "Error: unexpected .csproj file(s) found in file-based template '$project_dir': ${unexpected_csprojs[*]}" >&2
    exit 1
  fi

  local worker_path="$project_dir/Worker.cs"
  if ! grep -Fq "#:sdk SharpFlare.Sdk@$EXPECTED_VERSION" "$worker_path"; then
    echo "Error: expected '#:sdk SharpFlare.Sdk@$EXPECTED_VERSION' in '$worker_path':" >&2
    cat "$worker_path" >&2
    exit 1
  fi

  local wrangler_path="$project_dir/wrangler.jsonc"
  if ! grep -Fq "\"name\": \"$expected_slug\"" "$wrangler_path"; then
    echo "Error: expected '\"name\": \"$expected_slug\"' in '$wrangler_path':" >&2
    cat "$wrangler_path" >&2
    exit 1
  fi
  if ! grep -Fq "\"command\": \"dotnet build Worker.cs\"" "$wrangler_path"; then
    echo "Error: expected '\"command\": \"dotnet build Worker.cs\"' in '$wrangler_path':" >&2
    cat "$wrangler_path" >&2
    exit 1
  fi

  case "$build_mode" in
    release)
      echo "==> Building $project_name (-c Release)"
      local build_log
      build_log="$(dotnet build "$worker_path" -c Release)"
      echo "$build_log"
      if ! grep -Fq "wasm-opt -Oz" <<< "$build_log"; then
        echo "Error: expected Release build to run wasm-opt -Oz for $project_name" >&2
        exit 1
      fi
      ;;
    wrangler-deploy)
      echo "==> Building $project_name (WRANGLER_COMMAND=deploy auto-Release)"
      local resolved_cfg
      resolved_cfg="$(WRANGLER_COMMAND=deploy dotnet build "$worker_path" -getProperty:Configuration | tr -d '\r\n')"
      if [[ "$resolved_cfg" != "Release" ]]; then
        echo "Error: expected WRANGLER_COMMAND=deploy to resolve Configuration=Release, got '$resolved_cfg'" >&2
        exit 1
      fi
      local deploy_log
      deploy_log="$(WRANGLER_COMMAND=deploy dotnet build "$worker_path")"
      echo "$deploy_log"
      if ! grep -Fq "wasm-opt -Oz" <<< "$deploy_log"; then
        echo "Error: expected WRANGLER_COMMAND=deploy build to run wasm-opt -Oz for $project_name" >&2
        exit 1
      fi
      ;;
    debug)
      echo "==> Building $project_name (default Debug for wrangler dev)"
      local resolved_cfg
      resolved_cfg="$(dotnet build "$worker_path" -getProperty:Configuration | tr -d '\r\n')"
      if [[ "$resolved_cfg" != "Debug" ]]; then
        echo "Error: expected default build to resolve Configuration=Debug, got '$resolved_cfg'" >&2
        exit 1
      fi
      dotnet build "$worker_path"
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
  echo "==> Verifying #:property TargetFramework=net12.0-wasi switch on VerifyHttpApi"
  sed -i 's|^// #:property TargetFramework=net12.0-wasi|#:property TargetFramework=net12.0-wasi|' "$WORKSPACE_DIR/VerifyHttpApi/Worker.cs"
  dotnet publish "$WORKSPACE_DIR/VerifyHttpApi/Worker.cs" -c Release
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
