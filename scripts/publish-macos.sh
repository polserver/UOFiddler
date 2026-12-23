#!/usr/bin/env bash
set -euo pipefail

project_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
runtime="${1:-osx-$(uname -m)}"
if [[ "$runtime" == osx-x86_64 ]]; then runtime=osx-x64; fi
case "$runtime" in
    osx-arm64|osx-x64) ;;
    *) echo "Usage: $0 [osx-arm64|osx-x64]" >&2; exit 2 ;;
esac

dotnet_command="${DOTNET_ROOT:+$DOTNET_ROOT/}dotnet"
output_root="$project_root/artifacts/macos/$runtime"
bundle="$output_root/UOFiddler.app"
if [[ -e "$bundle" ]]; then
    echo "Output already exists: $bundle. Move it aside before publishing again." >&2
    exit 1
fi
staging="$(mktemp -d "${TMPDIR:-/tmp}/uofiddler-publish.XXXXXX")"
trap 'rm -rf "$staging"' EXIT

"$dotnet_command" publish "$project_root/UoFiddler.CrossPlatform/UoFiddler.CrossPlatform.csproj" \
    --configuration Release --runtime "$runtime" --self-contained true --output "$staging/publish"

mkdir -p "$staging/UOFiddler.app/Contents/MacOS"
cp -R "$staging/publish/." "$staging/UOFiddler.app/Contents/MacOS/"
cat > "$staging/UOFiddler.app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleExecutable</key><string>UoFiddler.CrossPlatform</string>
  <key>CFBundleIdentifier</key><string>org.polserver.uofiddler.preview</string>
  <key>CFBundleName</key><string>UOFiddler</string>
  <key>CFBundleDisplayName</key><string>UOFiddler macOS Preview</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>5.0.0</string>
  <key>CFBundleVersion</key><string>5.0.0</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSPrincipalClass</key><string>NSApplication</string>
</dict></plist>
PLIST

# Local ad-hoc signing supports development on Apple Silicon. Distribution still needs
# the maintainer's Developer ID signature and notarization.
if [[ "$(uname -s)" == Darwin ]]; then
    codesign --force --deep --sign - "$staging/UOFiddler.app"
    codesign --verify --deep --strict "$staging/UOFiddler.app"
fi
mkdir -p "$output_root"
mv "$staging/UOFiddler.app" "$bundle"
echo "Created $bundle"
