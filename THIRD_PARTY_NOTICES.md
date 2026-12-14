# Third-party notices

Luma Downloader is an independent front end. The Windows release bundles unmodified
third-party runtimes so that users do not need to install them separately.

| Component | Version | License / source | Bundled file |
| --- | --- | --- | --- |
| yt-dlp | 2026.11.23 | [Unlicense and upstream notices](https://github.com/yt-dlp/yt-dlp/blob/2026.11.23/LICENSE) | `tools/yt-dlp.exe` |
| FFmpeg / FFprobe | 2026-07-02 git-95a888b9ca, Gyan essentials build | [GPLv3](https://www.gnu.org/licenses/gpl-3.0.txt), [upstream legal information](https://ffmpeg.org/legal.html), [Gyan build and source information](https://www.gyan.dev/ffmpeg/builds/) | `tools/ffmpeg.exe`, `tools/ffprobe.exe` |
| Node.js | 24.18.0 | [Node.js license and bundled-component notices](https://github.com/nodejs/node/blob/v24.18.0/LICENSE) | `tools/node.exe` |

Full license texts downloaded from those upstream releases are stored in
[`licenses/`](licenses/). The release also contains `tools/runtime-manifest.json`,
which records the exact SHA-256 hashes and upstream source URLs.

## FFmpeg corresponding source

The bundled FFmpeg and FFprobe executables are the unmodified
`essentials_build` produced by Gyan Doshi from FFmpeg commit
`95a888b9ca`. Corresponding FFmpeg source, build scripts, and build
information are available from:

- <https://www.gyan.dev/ffmpeg/builds/>
- <https://github.com/FFmpeg/FFmpeg>

The binaries were built with `--enable-gpl --enable-version3` and include
GPLv3-compatible libraries such as x264 and x265. Their exact configuration
is printed by `ffmpeg.exe -version` and `ffprobe.exe -version`. The GPLv3
text is included in this repository and in the release archive.

## No affiliation

Luma Downloader is not affiliated with, endorsed by, or sponsored by YouTube,
Google, yt-dlp, FFmpeg, Node.js, or the authors of Get cookies.txt LOCALLY.
Product names are used only to identify compatibility and upstream software.
