# MediaDock 1.0.0 - Test Report

**Date:** 2026-12-19 · **Environment:** Ubuntu 24.04 sandbox (datacenter IP, TLS-intercepting proxy), .NET 8.0.428, yt-dlp 2026.12.12 (official standalone build), Deno 2.9.9, FFmpeg/ffprobe.
**Totals:** 70 tests - **66 passed, 0 failed, 4 skipped** (3 blocked by the platform for this network, 1 had no test input). Raw results: `results.trx`.

> The sandbox needed `MEDIADOCK_INSECURE_TLS=1` (disables certificate checks) because of its intercepting proxy. This is a test-environment setting only; it is **off** in the shipped app.

## 1. Unit tests (58 - all passed)
| Area | Tests | Result |
|---|---|---|
| URL detection - 17 valid URL shapes across 3 platforms (watch, youtu.be, m., music., shorts, live, &list=, IG p/reel/reels/user-prefixed/stories, Pinterest regional domains, slug-style pins, pin.it) | 17 | Pass |
| URL rejection - empty, non-URL, ftp, other sites, look-alike domain, channel, playlist, bad video id, IG profile, Pinterest board | 10 | Pass |
| Safe filenames - illegal chars, reserved names (CON, NUL), trailing dots, control chars, emoji, surrogate-safe truncation, unique suffix | 9 | Pass |
| Error mapping - 18 real yt-dlp/OS error strings -> categories; every category has a user message | 19 | Pass |
| Progress parsing (incl. multi-stream, unknown totals), low-disk guard, verifier rejects empty/garbage video and fake image | 3 | Pass |
| History DB - save, duplicate lookup, deleted-file is not a duplicate, crash -> Interrupted | 1 | Pass |

## 2. Live integration tests (real downloads, real sites)
| Test | Result | Evidence |
|---|---|---|
| Pinterest video pin -> MP4, progress, thumbnail, verification | **PASS** | 18.4 MB MP4, 18 progress updates to 100%, ffprobe-verified |
| Instagram public video post (`/p/aye83DjauH`) without login | **PASS** | 1.0 MB MP4, verified |
| Instagram reel needing login -> clear "log in + Use browser login" message | **PASS** (correct refusal) | AuthRequired |
| YouTube unavailable video -> "not found / expired" message | **PASS** | NotFoundOrExpired |
| Cancel at ~20% -> `.part` kept, not marked duplicate -> Retry **resumes** (first progress > 5%) -> Completed -> duplicate detected | **PASS** | Pinterest 1920p |
| Graceful shutdown mid-download -> process tree killed, status Interrupted | **PASS** | |
| YouTube video (240p), YouTube audio-only (m4a), YouTube Short | **NOT VERIFIED - blocked** | YouTube metadata worked (titles, formats, thumbnails), but YouTube refused the media download from this datacenter IP (HTTP 403 / "confirm you're not a bot" / DRM on the TV client). Plain yt-dlp gets the same result here, so it is the network, not MediaDock. The app shows the 403 message correctly. **Must be confirmed on a normal home connection.** |
| Pinterest image pin (og:image fallback) | **NOT RUN** | No known public image-pin URL was available; the code path is implemented but untested. |

## 3. Build and packaging
| Item | Result |
|---|---|
| Core + tests build (Linux) | Pass, 0 warnings |
| WPF app compiles for win-x64 (XAML + C#) | Pass |
| Self-contained single-file `MediaDock.exe` | Built (PE32+ GUI x64) |
| Bundled yt-dlp.exe SHA-256 checked against the official SHA2-256SUMS | Pass |
| FFmpeg essentials zip SHA-256 checked against gyan.dev | Pass |
| NSIS installer `MediaDock-Setup-1.0.0.exe` (per-user, no admin), portable zip | Built |

## 4. Not tested here (needs a Windows PC)
The sandbox is Linux, so the **Windows UI was compiled but never launched**. Not yet exercised:
- the window itself, dark theme rendering, tabs, buttons, drag-and-drop, clipboard paste;
- the installer and uninstaller, shortcuts, SmartScreen behaviour;
- `--cookies-from-browser` on Windows browsers;
- yt-dlp self-update in the install folder;
- a real low-disk condition (only simulated);
- long file paths on Windows.

**Recommended first-run checklist on Windows:** install, then paste these and confirm each shows Completed and plays:
1. a YouTube video;
2. a Short;
3. "Audio only";
4. the Pinterest pin `https://www.pinterest.com/pin/664281013778109217/`;
5. the Instagram post `https://www.instagram.com/p/aye83DjauH/`.

Then try cancel -> Retry, and close the app during a download -> Retry.

## 5. Known limitations
- YouTube: no playlists/channels; live streams only after they end. YouTube periodically breaks downloaders; the daily yt-dlp update usually fixes it within days, but MediaDock cannot guarantee it. Some networks (VPNs, datacenters) get blocked as shown above.
- Instagram: unreliable without login; photo-only posts not supported; stories need login; heavy use can get the account or IP rate-limited (MediaDock spaces Instagram requests ≥4 s apart).
- Pinterest: boards/profiles not supported; image-pin path untested.
- Quality labels show the real pixel height, so vertical videos show e.g. "1920p".
- Installer is not code-signed, so SmartScreen will show a warning.
- No proxy settings UI (the system proxy is used through environment variables only).
