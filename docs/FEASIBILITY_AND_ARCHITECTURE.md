# MediaDock - Feasibility & Architecture

## Feasibility (researched 2026-12-19, then confirmed by live tests)
| Platform | Verdict | Login | Reliability | Notes |
|---|---|---|---|---|
| YouTube | Supported | No (public); browser login for age-restricted | Medium-high on home connections, blocked on many datacenter IPs | Needs a JS runtime (Deno) for yt-dlp's challenge solving; H.264/AAC MP4 preferred. ToS restricts downloading -> authorised content only. |
| Pinterest | Supported (single pins) | No | Medium | Video pins via yt-dlp; image pins via the page's own og:image. |
| Instagram | Supported, best-effort | Often required (user's own browser cookies) | Low-medium | Public video posts can work anonymously; reels/stories often need login. ToS forbids automated collection; no bulk features. |

Official APIs (YouTube Data API, Instagram Graph API, Pinterest API v5) do not let you download other people's media, so the free, open-source **yt-dlp** + **FFmpeg** + **Deno** stack is used. There are no paid dependencies.
Explicitly not done: DRM circumvention, PO-token/bot-check evasion, password login, private-account access, bulk scraping.

## Architecture
```
MediaDock.App (WPF, .NET 8, MVVM, dark theme)
  MainWindow: link box (paste / drag-drop / Enter) -> auto-detect -> preview + quality -> download list
  Tabs: YouTube | Instagram | Pinterest | All history | Settings
MediaDock.Core (.NET 8, cross-platform, unit-tested)
  UrlClassifier   platform + link type, normalisation, clear reasons for unsupported links
  DownloadManager inspect -> duplicate check -> disk check -> download -> verify -> history; concurrency limit, Instagram spacing, graceful shutdown
  YtDlpClient     metadata (-J), quality list, download with machine-readable progress, resume (--continue/.part), self-update (-U)
  PinterestImages pin.it resolution, image-pin fallback
  FileVerifier    exists, size > 0, ffprobe streams + duration check, image magic bytes -> only then "Completed"
  DiskGuard       free space vs estimated size + margin
  ErrorMapper     yt-dlp/OS errors -> 17 categories with plain-language fixes
  HistoryStore    SQLite (WAL); unfinished items -> Interrupted on start
  FileNamer       Windows-safe names; Log: daily log files
tools\  yt-dlp.exe · ffmpeg.exe · ffprobe.exe · deno.exe (official builds, checksums verified)
```
