#!/usr/bin/env bash
# Build the AWSIM demo players for Linux with Unity in batch mode.
#
# Usage: scripts/build.sh [urp|hdrp|all]   (default: all)
#
# Environment:
#   UNITY_EDITOR       Path to the Unity Editor binary.
#                      Default: ~/Unity/Hub/Editor/<ProjectVersion>/Editor/Unity
#   BUILD_DIR          Output directory. Default: <repo>/Builds
#   ALLOW_NO_SHINJUKU  Set to 1 to build without Shinjuku.unitypackage (test builds only).
#
# Outputs, for each pipeline:
#   HDRP: $BUILD_DIR/AWSIM-Demo/AWSIM-Demo.x86_64 and $BUILD_DIR/AWSIM-Demo.zip
#   URP:  $BUILD_DIR/AWSIM-Demo-Lightweight/AWSIM-Demo-Lightweight.x86_64 and $BUILD_DIR/AWSIM-Demo-Lightweight.zip
# Each player directory also gets sample-config.json (use it with --json_path).
#
# The script changes ProjectSettings to switch the render pipeline and restores them on exit.

set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
version="$(sed -n 's/^m_EditorVersion: //p' "$repo/ProjectSettings/ProjectVersion.txt")"
unity="${UNITY_EDITOR:-$HOME/Unity/Hub/Editor/$version/Editor/Unity}"
build_dir="$(realpath -m "${BUILD_DIR:-$repo/Builds}")"
target="${1:-all}"

case "$target" in
  urp) srps=(URP) ;;
  hdrp) srps=(HDRP) ;;
  all) srps=(HDRP URP) ;;
  *) echo "Usage: $0 [urp|hdrp|all]" >&2; exit 2 ;;
esac

if [[ ! -x "$unity" ]]; then
  echo "Unity Editor not found at: $unity" >&2
  echo "Install Unity $version or set UNITY_EDITOR." >&2
  exit 1
fi

if [[ -n "${ROS_DISTRO:-}" ]]; then
  echo "ROS 2 ($ROS_DISTRO) is sourced. Run this script in a shell without ROS 2 sourced." >&2
  exit 1
fi

if [[ -z "$(find "$repo/Assets/Awsim/Externals" -mindepth 1 -not -name '.gitkeep' -print -quit)" ]]; then
  if [[ "${ALLOW_NO_SHINJUKU:-0}" != 1 ]]; then
    echo "Assets/Awsim/Externals is empty. Import Shinjuku.unitypackage first." >&2
    echo "Set ALLOW_NO_SHINJUKU=1 to build without it (test builds only)." >&2
    exit 1
  fi
  echo "WARNING: building without Shinjuku.unitypackage. Do not release this build." >&2
fi

# Save the files that the build changes, and restore them on exit.
# AwsimBuild.Configure changes the ProjectSettings files. The Editor can also add new platform entries to them.
# The URP and HDRP build steps write shader filter values into the pipeline assets.
settings=(
  ProjectSettings/GraphicsSettings.asset
  ProjectSettings/ProjectSettings.asset
  ProjectSettings/QualitySettings.asset
  Assets/Awsim/Graphics/URP/DefaultUrpAsset.asset
  Assets/Awsim/Graphics/URP/UniversalRenderPipelineGlobalSettings.asset
  Assets/Awsim/Graphics/HDRP/DefaultHdrpAsset.asset
  Assets/Awsim/Graphics/HDRP/HDRenderPipelineGlobalSettings.asset
)
backup="$(mktemp -d)"
for f in "${settings[@]}"; do mkdir -p "$backup/$(dirname "$f")"; cp "$repo/$f" "$backup/$f"; done
restore() {
  for f in "${settings[@]}"; do cp "$backup/$f" "$repo/$f"; done
  rm -rf "$backup"
}
trap restore EXIT

mkdir -p "$build_dir/logs"

run_unity() {
  local log="$1"; shift
  echo "  log: $log"
  if ! "$unity" -batchmode -quit -projectPath "$repo" -buildTarget Linux64 -logFile "$log" "$@"; then
    echo "Unity failed. Last lines of $log:" >&2
    grep -E '\[AwsimBuild\]|error' "$log" | tail -n 20 >&2 || tail -n 40 "$log" >&2
    exit 1
  fi
}

for srp in "${srps[@]}"; do
  if [[ "$srp" == URP ]]; then name=AWSIM-Demo-Lightweight; else name=AWSIM-Demo; fi
  out="$build_dir/$name"

  echo "== $srp: configure"
  run_unity "$build_dir/logs/$name-configure.log" -executeMethod Awsim.Common.Editor.AwsimBuild.Configure -awsimSrp "$srp"

  echo "== $srp: build $out"
  rm -rf "$out" "$build_dir/$name.zip"
  run_unity "$build_dir/logs/$name-build.log" -executeMethod Awsim.Common.Editor.AwsimBuild.Build -awsimSrp "$srp" -awsimOutput "$out"

  echo "== $srp: zip $build_dir/$name.zip"
  rm -rf "$out"/*_BurstDebugInformation_DoNotShip
  cp "$repo/Assets/Awsim/Scenes/AutowareSimulationDemo/sample-config.json" "$out/"
  (cd "$build_dir" && zip -qr "$name.zip" "$name")
done

echo "Done. Outputs are in $build_dir"
