# Mohamed Downloader 2.0 Ultra ⚡

A **100% Pure Native Windows 10/11 Desktop Download Manager** (DirectX WPF — **zero webview, zero localhost server, zero external runtime dependencies**), engineered to surpass IDM and classic download managers.

## ✨ Key Features

| Category | Capabilities |
|---|---|
| **64x Turbo File Engine** | Up to **64 parallel TCP/TLS connections** per file with **Dynamic Work-Stealing** (splits slow tail segments automatically), crash-safe `.mdpart` resume, live 64-segment connection map, speed limiter, and Mark-of-the-Web SmartScreen tagging. |
| **4K/8K Video & Audio** | Powered by **yt-dlp + FFmpeg + Deno** for YouTube, TikTok, X, Instagram, Facebook, Twitch & 1,800+ sites + `.m3u8`/`.mpd` streams. Includes **Video Clip Trimmer (`Start` → `End`)**, **SponsorBlock** auto-ad removal, **MP3 320k / FLAC / M4A**, playlists, AR/EN subtitles, and browser cookie import. |
| **Torrents & Magnets** | Powered by **aria2c** with DHT, Peer Exchange, built-in **Turbo Tracker Boost**, instant Bencode `.torrent` file tree selector, seeding option, and auto-closing ports when idle. |
| **Built-in FFmpeg Studio** | Native media converter & compressor right inside the app: extract MP3 320k / FLAC / WAV, compress videos for Discord/WhatsApp, convert to MP4 or Animated GIF, mute audio, or lossless trim. |
| **Site Spider & Batch** | Webpage link spider (extracts all videos, documents, archives & magnets on any URL) + wildcard range batch generator (`https://cdn.site.com/ep-[01-24].mp4`). |
| **Native Browser Extension** | Manifest V3 extension for **Microsoft Edge, Google Chrome & Brave** communicating over pure **Chrome Native Messaging (`stdio`)** + Windows Named Pipes — zero HTTP ports! Captures downloads with cookies/referrer, sniffs HLS/DASH streams, and intercepts `magnet:` clicks. |
| **Desktop Power UX** | Instant **Arabic (RTL) ↔ English (LTR)** switch, **5 native themes** (Cyber Sapphire, Midnight OLED, Matrix Emerald, Ruby Crimson, Fluent Light), animated liquid-wave file icons, 90-second live Bezier speed graph, **Floating Mini Drop Box**, **Night Queue Scheduler**, **SHA-256 / MD5 / SHA-1 / SHA-512** checksum verifier, and System Tray + Clipboard Monitor. |

## 🚀 Install

Download **`MohamedDownloader-2.0-Setup.exe`** from [Releases](../../releases/latest) and run it (per-user install, no administrator rights required):
- Creates Desktop & Start Menu shortcuts
- Registers `magnet:` links and `.torrent` file associations
- Registers Native Messaging host (`com.mohamed.downloader`) for Edge, Chrome, and Brave
- Cleanly uninstalls from **Windows Settings → Apps**

## 🛠️ Build from Source (Windows)

Builds out-of-the-box on Windows using the built-in `.NET Framework 4.x` compiler (no Visual Studio or third-party packages required):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
powershell -ExecutionPolicy Bypass -File .\build_native.ps1
```
