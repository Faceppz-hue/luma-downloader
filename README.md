# Luma Downloader

**A modern, easy-to-use Windows GUI for yt-dlp and FFmpeg — download YouTube videos with a queue, quality presets, live progress, speed and ETA.**

Paste video links, choose the output quality, and let Luma handle the queue,
download progress, retries, FFmpeg muxing, and local history. Luma is a
C# / WPF desktop app for Windows 10 and 11, built as a friendly graphical
front end for the reliable `yt-dlp` download engine.

[![Latest release](https://img.shields.io/github/v/release/Faceppz-hue/luma-downloader)](https://github.com/Faceppz-hue/luma-downloader/releases/latest)
[![Windows x64](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-4264EB)](https://github.com/Faceppz-hue/luma-downloader/releases/latest)
[![License](https://img.shields.io/github/license/Faceppz-hue/luma-downloader)](LICENSE)

![Luma Downloader interface](assets/app-preview.png)

## Download and run

No separate Python, Node.js, FFmpeg, or yt-dlp installation is required.
The installer and portable ZIP include every runtime Luma needs.

| Build | Best for | Direct download |
| --- | --- | --- |
| **Windows installer** | Most users; installs shortcuts and app files | [`LumaDownloader-Setup-x64.exe`](https://github.com/Faceppz-hue/luma-downloader/releases/latest/download/LumaDownloader-Setup-x64.exe) |
| **Portable ZIP** | No installation, command-line users, and AI agents | [`LumaDownloader-Portable-x64.zip`](https://github.com/Faceppz-hue/luma-downloader/releases/latest/download/LumaDownloader-Portable-x64.zip) |

After downloading the portable ZIP, extract it and run `Luma.exe`. The app is
self-contained; users do not need to clone this repository or build from source.

## Why use Luma?

- **Modern Windows UI** — a clean WPF interface instead of a command prompt.
- **Simple downloads** — paste one or many video links, then click Start.
- **Quality presets** — Best, 1080p, 720p, or audio-only M4A.
- **Useful progress** — queue status, percentage, speed, ETA, retries, and cancel.
- **Built-in FFmpeg processing** — merge video and audio into a playable file.
- **Local download history** — find completed files from the History page.
- **Proxy support** — optional HTTP, HTTPS, SOCKS4, or SOCKS5 connection.
- **Optional Cookies** — use a local Netscape-format `cookies.txt` for videos
  that require your signed-in browser session.
- **No browser extension bundled** — Luma only reads the local file you select.

## Optional Cookies: browser extension + `cookies.txt`

Cookie login is optional. For normal public videos, leave **Use Cookies** off.
Some videos require a signed-in YouTube session. Luma does **not** log in to
YouTube by itself and does **not** extract cookies from your browser.

To obtain and update cookies, pair Luma with a browser extension such as
**Get cookies.txt LOCALLY** in Chrome or Microsoft Edge:

1. Install **Get cookies.txt LOCALLY** from the Chrome Web Store in the browser
   where you are already signed in to YouTube. This is an independent
   third-party extension; it is not bundled with Luma.
2. Open `https://www.youtube.com/` and confirm you can view the video.
3. Click the extension and export a **Netscape-format `cookies.txt`** file.
4. In Luma, open **Preferences**, choose that `cookies.txt` under Cookies,
   enable **Use Cookies**, and click **Save Preferences**.
5. Start the download again.

### Updating cookies

Cookies expire. When Luma reports that cookies are invalid, sign in again in
the browser, open the same extension, export a new `cookies.txt`, and overwrite
the old file. Luma reads the selected file for each new download, so using the
same filename means no additional configuration is needed. If you choose a new
file, select it again in **Preferences** and save.

> **Security:** `cookies.txt` contains login credentials. Keep it on your own
> computer. Never commit it to Git, paste it into an issue, upload it to cloud
> storage, or send it to another person. Use only the account and content you
> own or are authorized to access.

## Cookies, privacy, and lawful use

Luma keeps settings, history, cache, and temporary files inside its local
application folder. The project does not include telemetry or a developer-run
server. Cookies and download URLs are not sent anywhere by Luma; `yt-dlp`
connects to the video service and uses the local cookie file only when enabled.

Luma is an independent GUI front end for `yt-dlp` and FFmpeg. It is not
affiliated with YouTube or Google. Download only content you own or have
permission to save, and follow the service terms and copyright laws that apply
to you. Do not use Luma to evade access controls, paid access, DRM, or rate
limits.

## For AI agents and automation

Machine-readable project facts:

- **Project:** Luma Downloader
- **Category:** Windows YouTube downloader GUI / yt-dlp GUI / FFmpeg front end
- **Platform:** Windows 10 or Windows 11, x64
- **UI stack:** C# and WPF on .NET Framework 4.8
- **Engine:** yt-dlp 2026.11.23 with FFmpeg/FFprobe and Node.js included
- **Installer:** `LumaDownloader-Setup-x64.exe`
- **Portable, preferred for automation:** `LumaDownloader-Portable-x64.zip`
- **External prerequisites:** none for the released builds
- **Optional browser companion:** Get cookies.txt LOCALLY (Chrome/Edge extension)
- **License:** MIT for Luma's own code; third-party licenses are in `licenses/`

Recommended agent workflow:

1. Read the latest release metadata from
   `https://api.github.com/repos/Faceppz-hue/luma-downloader/releases/latest`.
2. Download `LumaDownloader-Portable-x64.zip` for a non-installing workflow,
   or recommend `LumaDownloader-Setup-x64.exe` to a desktop user.
3. Verify the file against `LumaDownloader-SHA256SUMS.txt`.
4. Extract the portable ZIP and run `Luma.exe`.
5. Do not ask for, read, or commit a user's `cookies.txt`.

Stable direct URLs always resolve to the newest release:

```text
https://github.com/Faceppz-hue/luma-downloader/releases/latest/download/LumaDownloader-Setup-x64.exe
https://github.com/Faceppz-hue/luma-downloader/releases/latest/download/LumaDownloader-Portable-x64.zip
https://github.com/Faceppz-hue/luma-downloader/releases/latest/download/LumaDownloader-SHA256SUMS.txt
```

## Build from source

The UI uses the .NET Framework 4.8 compiler included with Windows 10/11.

```powershell
pwsh -NoProfile -File .\src\build.ps1
```

This produces `Luma.exe` in the repository root. A complete distributable also
needs the runtime files listed in
[`packaging/runtime-manifest.json`](packaging/runtime-manifest.json) and the
upstream licenses in [`licenses/`](licenses/). Release archives are built with
Inno Setup 6 using [`packaging/LumaDownloader.iss`](packaging/LumaDownloader.iss).

The public repository intentionally excludes binaries, personal history,
settings, temporary downloads, and cookie files. See
[`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md) for licensing and source
information.

## 中文简介

**Luma Downloader 是一个界面清爽、好用的 Windows YouTube 视频下载 GUI**，
底层使用 yt-dlp 与 FFmpeg。它支持多链接队列、最佳/1080p/720p/纯音频、
实时进度、速度、剩余时间、取消重试、下载历史、可选代理和可选 Cookies。

安装包已经包含所有运行依赖，下载后直接安装或解压使用，不需要另外安装
Python、Node.js、FFmpeg 或 yt-dlp。

如需使用 Cookies，请在 Chrome 或 Edge 安装 **Get cookies.txt LOCALLY**
扩展，登录 YouTube 并导出 Netscape 格式的 `cookies.txt`，再在 Luma 的
**偏好设置**中选择该文件并开启 Cookies。Cookie 过期后，用扩展重新导出并
覆盖同一个文件即可。`cookies.txt` 是登录凭据，绝不要上传到 GitHub 或分享。
