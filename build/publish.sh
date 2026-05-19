#!/usr/bin/env bash
# build/publish.sh — single-file, self-contained win-x64 release (11 §6)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

OUT="$ROOT/artifacts/publish"
VERSION="${VERSION:-0.7.0}"            # CI passes the tag (e.g. v0.7 → 0.7) via env

echo "==> Publishing single-file self-contained win-x64 host"
rm -rf "$OUT"

# Build React dashboard into wwwroot
pushd web
npm ci --prefer-offline
npm run build
popd
cp -r web/dist/* src/SignalBot.App/wwwroot/ 2>/dev/null || true

dotnet publish src/SignalBot.App -c Release -r win-x64 \
  --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true \
  -p:Version="$VERSION" \
  -p:AssemblyInformationalVersion="$VERSION" \
  -o "$OUT"

echo "==> Staging editable config/ + empty data/ + logs/ next to the exe"
mkdir -p "$OUT/config" "$OUT/data" "$OUT/data/backups" "$OUT/logs"
cp config/manual-levels.json     "$OUT/config/" 2>/dev/null || true
cp config/signal-thresholds.json "$OUT/config/" 2>/dev/null || true
cp config/instruments.json       "$OUT/config/" 2>/dev/null || true

echo "==> Release ready at $OUT (SignalBot.App.exe + config/ + data/ + logs/)"
ls -la "$OUT"
