#!/usr/bin/env bash
# Build the Linux Native AOT binary, sign Windows/lib PE artifacts when a
# signing certificate is supplied, pack the NuGet package and write checksums.
# Intended to run inside mcr.microsoft.com/dotnet/sdk:10.0 (local Docker or CI).
# Env: SIGNING_PFX (path inside the container), CSC_KEY_PASSWORD.
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_TELEMETRY_OPTOUT=1
command -v clang >/dev/null 2>&1 || { apt-get update && apt-get install -y clang zlib1g-dev; }
command -v osslsigncode >/dev/null 2>&1 || apt-get install -y osslsigncode
VERSION=$(grep -oPm1 '(?<=<Version>)[^<]+' src/TechDetect/TechDetect.csproj)
OUT="artifacts/v$VERSION"
mkdir -p "$OUT/linux-x64" "$OUT/nuget"
echo "== Linux x64 Native AOT (version $VERSION) =="
dotnet publish src/TechDetect.Cli/TechDetect.Cli.csproj -c Release -r linux-x64 --self-contained true -o "$OUT/linux-x64"
echo "== macOS x64/arm64 trimmed self-contained (Native AOT requires a macOS host) =="
dotnet publish src/TechDetect.Cli/TechDetect.Cli.csproj -c Release -r osx-x64 --self-contained true -p:PublishAot=false -p:PublishTrimmed=true -o "$OUT/osx-x64"
dotnet publish src/TechDetect.Cli/TechDetect.Cli.csproj -c Release -r osx-arm64 --self-contained true -p:PublishAot=false -p:PublishTrimmed=true -o "$OUT/osx-arm64"
tar -czf "$OUT/techdetect-v$VERSION-osx-x64.tar.gz" -C "$OUT/osx-x64" .
tar -czf "$OUT/techdetect-v$VERSION-osx-arm64.tar.gz" -C "$OUT/osx-arm64" .
sign_file() {
  local target="$1"
  if [ -n "${SIGNING_PFX:-}" ] && [ -f "$target" ]; then
    echo "== Signing $target =="
    osslsigncode sign -pkcs12 "$SIGNING_PFX" -pass "$CSC_KEY_PASSWORD" -n "TechDetect" -h sha256 -in "$target" -out "$target.signed"
    mv "$target.signed" "$target"
  fi
}
sign_file "$OUT/win-x64/TechDetect.Cli.exe"
echo "== Build + sign library, pack NuGet =="
dotnet build src/TechDetect/TechDetect.csproj -c Release
sign_file "src/TechDetect/bin/Release/net10.0/TechDetect.dll"
dotnet pack src/TechDetect/TechDetect.csproj -c Release --no-build -o "$OUT/nuget"
echo "== SHA256SUMS =="
(
  cd "$OUT"
  : > SHA256SUMS.txt
  for f in win-x64/TechDetect.Cli.exe linux-x64/TechDetect.Cli osx-x64/TechDetect.Cli osx-arm64/TechDetect.Cli techdetect-v$VERSION-osx-x64.tar.gz techdetect-v$VERSION-osx-arm64.tar.gz nuget/*.nupkg; do
    if [ -f "$f" ]; then sha256sum "$f" >> SHA256SUMS.txt; fi
  done
  cat SHA256SUMS.txt
)
echo "RELEASE_BUILD_OK version=$VERSION"