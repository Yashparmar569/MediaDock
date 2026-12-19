#!/usr/bin/env bash
# Builds MediaDock: tests, win-x64 publish, bundles official tools (checksum-verified), NSIS installer + portable zip.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")" && pwd); OUT=$ROOT/out; DIST=$ROOT/dist; DL=$ROOT/.cache
mkdir -p "$OUT" "$DIST" "$DL"
dotnet test "$ROOT/tests/MediaDock.Tests" -nologo
dotnet publish "$ROOT/src/MediaDock.App/MediaDock.App.csproj" -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o "$OUT/MediaDock"
T=$OUT/MediaDock/tools; L=$OUT/MediaDock/licenses; mkdir -p "$T" "$L"
cd "$DL"
curl -fsSLo yt-dlp.exe https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe
curl -fsSLo SHA2-256SUMS https://github.com/yt-dlp/yt-dlp/releases/latest/download/SHA2-256SUMS
grep ' yt-dlp.exe$' SHA2-256SUMS | sha256sum -c -
curl -fsSLo ff.zip https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip
echo "$(curl -fsSL https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip.sha256)  ff.zip" | sha256sum -c -
curl -fsSLo deno.zip https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip
rm -rf ffx && mkdir ffx && unzip -q ff.zip -d ffx
cp yt-dlp.exe "$T/"; cp ffx/*/bin/ffmpeg.exe ffx/*/bin/ffprobe.exe "$T/"; cp ffx/*/LICENSE "$L/FFmpeg-LICENSE.txt"; unzip -q -o deno.zip -d "$T"
curl -fsSLo "$L/yt-dlp-LICENSE.txt" https://raw.githubusercontent.com/yt-dlp/yt-dlp/master/LICENSE
curl -fsSLo "$L/deno-LICENSE.md" https://raw.githubusercontent.com/denoland/deno/main/LICENSE.md
cp "$ROOT/docs/LICENSE-NOTICE.txt" "$L/"
cd "$ROOT/installer" && makensis -V2 -DOUTDIR="$DIST" -DSRC="$OUT/MediaDock" MediaDock.nsi
cd "$OUT" && rm -f "$DIST"/*.zip && zip -qr9 "$DIST/MediaDock-1.0.0-portable-win-x64.zip" MediaDock
ls -la "$DIST"
