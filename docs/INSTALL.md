# Installing MediaDock (Windows 10/11, 64-bit)

## Option A - Installer (recommended)
1. Run **MediaDock-Setup-1.0.0.exe**.
2. Windows SmartScreen may say "Windows protected your PC" because the installer is not code-signed yet. Click **More info -> Run anyway**.
3. Click through the wizard. MediaDock installs **for your user only** in `%LOCALAPPDATA%\Programs\MediaDock` - no administrator rights needed.
4. Start MediaDock from the Start menu or the desktop shortcut.

## Option B - Portable
Unzip **MediaDock-1.0.0-portable-win-x64.zip** anywhere you can write to (e.g. `Documents\MediaDock`) and run `MediaDock\MediaDock.exe`.
Do not put the portable copy in `C:\Program Files` - the built-in downloader update needs write access to the `tools` folder.

## What's included
Nothing else to install: the .NET runtime, **yt-dlp**, **FFmpeg/ffprobe** and **Deno** (needed by yt-dlp for YouTube) are bundled in the `tools` folder.

## Where things are stored
| What | Location |
|---|---|
| Downloads | `%USERPROFILE%\Downloads\MediaDock\<Platform>\` (changeable in Settings) |
| History, settings, thumbnails | `%LOCALAPPDATA%\MediaDock\` |
| Logs | `%LOCALAPPDATA%\MediaDock\logs\` |

## Uninstall
Settings -> Apps -> MediaDock -> Uninstall. Your downloaded files and history are kept; delete `%LOCALAPPDATA%\MediaDock` to remove history too.

## Building from source (developers)
Requirements: .NET 8 SDK (Windows or Linux), NSIS 3 for the installer.
```
dotnet test tests/MediaDock.Tests                      # unit tests
set MEDIADOCK_IT=1 && dotnet test tests/MediaDock.Tests   # + live integration tests (needs yt-dlp, ffmpeg, deno on PATH)
dotnet publish src/MediaDock.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o out/MediaDock
```
Then copy `yt-dlp.exe`, `ffmpeg.exe`, `ffprobe.exe`, `deno.exe` into `out/MediaDock/tools/` and run
`makensis -DOUTDIR=dist -DSRC=out/MediaDock installer/MediaDock.nsi`. `build.sh` does all of this.
