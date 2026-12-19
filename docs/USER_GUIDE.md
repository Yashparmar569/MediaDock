# MediaDock - User Guide

## The short version
1. Copy a link (YouTube video/Short, Instagram post/reel, Pinterest pin).
2. Click in MediaDock's link box and press **Ctrl+V** (or click **Paste**, or drag the link onto the window).
3. That's it - the download starts automatically in the best quality. When the item says **Completed** (green), click **Open** or **Folder**.

"Completed" is only shown after MediaDock has checked the file on disk (it exists, isn't empty, and is a readable video/audio/image with the expected length).

## Choosing a quality
Turn off **Settings -> Start downloading as soon as I paste a link**. After pasting you then get a preview (thumbnail, title, length) and a **Quality** list: *Best available*, specific resolutions (e.g. 1080p, 720p) and *Audio only (m4a)*. Approximate sizes are shown when the platform reports them. Videos are saved as MP4 (H.264/AAC preferred so they play everywhere).

## Supported links
| Platform | Works | Not supported |
|---|---|---|
| YouTube | `youtube.com/watch?v=...`, `youtu.be/...`, `/shorts/...`, `/live/...` (after the stream ended), `music.youtube.com/watch?v=...` | Playlists, channels, live streams in progress, DRM/paid content, private videos |
| Instagram | `/p/...` video posts and carousels with videos, `/reel/...`, `/tv/...`, `/stories/...` (login needed) | Photo-only posts, profiles, private accounts you don't follow |
| Pinterest | `pinterest.<any country>/pin/...`, `pin.it/...` short links, video pins and image pins | Boards, profiles, secret boards |

A link with `&list=` (e.g. a video opened from a playlist) downloads only that video.

## Tabs
**YouTube / Instagram / Pinterest** show that platform's downloads; the right tab opens automatically when you paste. **All history** shows everything. Each entry shows thumbnail, name, status, platform, quality, size and date, with buttons:
- **Open** - play/view the file - **Folder** - show it in Explorer - **Retry** - try again (resumes partial downloads) - **Cancel** - stop (partial data is kept so Retry resumes) - **Copy link** - **✕** remove from history (file is kept).

## Duplicates
If you already downloaded the same item in the same quality and the file still exists, MediaDock asks before downloading it again.

## Messages you may see
| Message | What to do |
|---|---|
| "That doesn't look like a web link" / "Only YouTube, Instagram and Pinterest links are supported" | Check what you pasted. |
| "Playlists/Channel/Profile/Board pages aren't supported" | Open a single video/post/pin and copy its link. |
| "Instagram requires you to be logged in" | Log in to instagram.com in Firefox (recommended), then Settings -> Use browser login -> **firefox**, Retry. |
| "age-restricted" / "confirm you're not a bot" / "refused the download (HTTP 403)" | Settings -> **Update downloader now**, then Retry. If it continues, enable browser login (sign in to YouTube in that browser). |
| "rate-limiting" | Wait a few minutes, then Retry. Avoid downloading many Instagram items in a row. |
| "not found - may have been deleted, expired..." | The content is gone or not available in your country. |
| "DRM-protected" / "private" | Not downloadable by design. |
| "Network problem" | Check your connection/VPN/proxy and Retry. |
| "Not enough free disk space" | Free space or choose another folder in Settings. |
| "failed verification" | The file was incomplete or corrupt; press Retry. |

## Browser login (optional)
Only needed for content that requires an account. MediaDock asks yt-dlp to read the selected browser's cookies **on your PC**; your password is never asked for or stored, and you only get access to what your own account can already see. **Firefox works best.** Chrome/Edge on Windows often block cookie reading (close the browser fully first, or export a `cookies.txt` with a browser extension and choose it under "or cookies.txt"). Using your account for downloads may break the platform's terms; use sparingly.

## Closing the app
If downloads are running, MediaDock asks before closing, stops them safely and marks them **Interrupted**. Next time, press **Retry** to continue where it stopped.

## Keeping it working
Sites change often. MediaDock updates its downloader (yt-dlp) automatically once a day (Settings -> keep up to date), or press **Update downloader now**. If something that used to work fails, update first.

## Responsible use
Only download content you own, that is licensed for reuse, or that you have permission to save. MediaDock does not bypass DRM, private accounts or other access controls, and no tool can guarantee every link will work.
