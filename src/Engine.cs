using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Luma
{
    public static class AppPaths
    {
        public static string Root { get { return Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar); } }
        public static string Tools { get { return Path.Combine(Root, "tools"); } }
        public static string Data { get { return Path.Combine(Root, "data"); } }
        public static string Temp { get { return Path.Combine(Root, "temp"); } }
        public static string YtDlp { get { return Path.Combine(Tools, "yt-dlp.exe"); } }
        public static string Ffmpeg { get { return Path.Combine(Tools, "ffmpeg.exe"); } }
        public static string Ffprobe { get { return Path.Combine(Tools, "ffprobe.exe"); } }
        public static string Node { get { return Path.Combine(Tools, "node.exe"); } }
        public static string SettingsFile { get { return Path.Combine(Data, "settings.json"); } }
        public static string HistoryFile { get { return Path.Combine(Data, "history.json"); } }
        public static void EnsureDirectories()
        {
            Directory.CreateDirectory(Tools); Directory.CreateDirectory(Data);
            Directory.CreateDirectory(Temp); Directory.CreateDirectory(Path.Combine(Data, "cache"));
        }
    }

    [DataContract]
    public sealed class AppSettings
    {
        [DataMember] public string OutputFolder { get; set; }
        [DataMember] public string Proxy { get; set; }
        [DataMember] public bool UseProxy { get; set; }
        [DataMember] public string CookiesPath { get; set; }
        [DataMember] public bool UseCookies { get; set; }
        [DataMember] public bool LiveFromStart { get; set; }
        [DataMember] public bool WindowsFilenames { get; set; }
        [DataMember] public string Quality { get; set; }
        [DataMember] public bool Playlist { get; set; }
        public AppSettings() { Defaults(); }
        private void Defaults()
        {
            string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (String.IsNullOrWhiteSpace(videos)) videos = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            OutputFolder = Path.Combine(videos, "Luma Downloader"); Proxy = "";
            UseProxy = false; CookiesPath = Path.Combine(OutputFolder, "cookies.txt");
            UseCookies = false; LiveFromStart = false; WindowsFilenames = true; Quality = "best"; Playlist = false;
        }
        [OnDeserializing] private void BeforeDeserialize(StreamingContext context) { Defaults(); }
        public AppSettings Copy()
        {
            return new AppSettings { OutputFolder = OutputFolder, Proxy = Proxy, UseProxy = UseProxy,
                CookiesPath = CookiesPath, UseCookies = UseCookies, LiveFromStart = LiveFromStart,
                WindowsFilenames = WindowsFilenames, Quality = Quality, Playlist = Playlist };
        }
        internal void Normalize()
        {
            string defaults = new AppSettings().OutputFolder;
            if (String.IsNullOrWhiteSpace(OutputFolder)) OutputFolder = defaults;
            if (String.IsNullOrWhiteSpace(CookiesPath)) CookiesPath = Path.Combine(OutputFolder, "cookies.txt");
            if (Proxy == null) Proxy = "";
            if (Quality != "best" && Quality != "1080" && Quality != "720" && Quality != "audio") Quality = "best";
        }
    }

    [DataContract]
    public sealed class HistoryEntry
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Title { get; set; }
        [DataMember] public string Url { get; set; }
        [DataMember] public string FilePath { get; set; }
        [DataMember] public string Quality { get; set; }
        [DataMember] public DateTime CompletedAt { get; set; }
        public HistoryEntry() { Id = Guid.NewGuid().ToString("N"); }
    }

    public static class SettingsStore
    {
        private static readonly object Gate = new object();
        public static AppSettings Load()
        {
            lock (Gate)
            {
                AppSettings result = Read<AppSettings>(AppPaths.SettingsFile) ?? Read<AppSettings>(AppPaths.SettingsFile + ".bak") ?? new AppSettings();
                result.Normalize(); return result;
            }
        }
        public static void Save(AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            lock (Gate) { AppSettings snapshot = settings.Copy(); snapshot.Normalize(); Write(AppPaths.SettingsFile, snapshot); }
        }
        public static List<HistoryEntry> LoadHistory()
        {
            lock (Gate)
            {
                return (Read<List<HistoryEntry>>(AppPaths.HistoryFile) ?? Read<List<HistoryEntry>>(AppPaths.HistoryFile + ".bak") ?? new List<HistoryEntry>())
                    .Where(x => x != null).Take(500).ToList();
            }
        }
        public static void SaveHistory(IEnumerable<HistoryEntry> history)
        {
            if (history == null) throw new ArgumentNullException("history");
            lock (Gate) { Write(AppPaths.HistoryFile, history.Where(x => x != null).Take(500).ToList()); }
        }
        private static T Read<T>(string path) where T : class
        {
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 8 * 1024 * 1024) return null;
                using (FileStream stream = File.OpenRead(path)) return new DataContractJsonSerializer(typeof(T)).ReadObject(stream) as T;
            }
            catch (Exception ex)
            {
                if (ex is IOException || ex is UnauthorizedAccessException || ex is SerializationException || ex is ArgumentException) return null;
                throw;
            }
        }
        private static void Write<T>(string path, T value)
        {
            AppPaths.EnsureDirectories();
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value); stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, path + ".bak", true);
                else File.Move(temporary, path);
            }
            finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { } }
        }
    }

    public sealed class DownloadUpdate
    {
        public string Kind { get; set; }
        public string Message { get; set; }
        public double Percent { get; set; }
        public string Speed { get; set; }
        public string Eta { get; set; }
        public string Title { get; set; }
        public string FilePath { get; set; }
        public DownloadUpdate() { Percent = -1; }
    }
    public sealed class DownloadResult
    {
        public bool Success { get; set; }
        public bool Cancelled { get; set; }
        public string Error { get; set; }
        public string FilePath { get; set; }
        public string Title { get; set; }
        public List<string> FilePaths { get; set; }
        public DownloadResult() { FilePaths = new List<string>(); }
    }

    public sealed class DownloadEngine
    {
        private const string ProgressPrefix = "__LUMA_PROGRESS__";
        private const string TitlePrefix = "__LUMA_TITLE__";
        private const string FilePrefix = "__LUMA_FILE__";
        public static bool ValidateUrl(string url)
        {
            if (String.IsNullOrWhiteSpace(url) || url.Length > 8192 || url.Any(Char.IsControl)) return false;
            Uri parsed;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out parsed) || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)) return false;
            if (!String.IsNullOrEmpty(parsed.UserInfo)) return false;
            string host = parsed.DnsSafeHost.TrimEnd('.');
            return host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase) || host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase);
        }
        public Task<DownloadResult> RunAsync(string url, AppSettings settings, Action<DownloadUpdate> update, CancellationToken ct)
        {
            AppSettings snapshot = settings == null ? new AppSettings() : settings.Copy();
            return Task.Run(async delegate { return await RunCoreAsync(url, snapshot, update, ct).ConfigureAwait(false); });
        }
        private async Task<DownloadResult> RunCoreAsync(string url, AppSettings settings, Action<DownloadUpdate> callback, CancellationToken ct)
        {
            RunState state = new RunState(callback);
            if (ct.IsCancellationRequested) return state.Result(false, true, null);
            if (!ValidateUrl(url)) return state.Fail("请输入有效的 YouTube 视频链接（youtube.com 或 youtu.be）。");
            if (settings.Quality != "best" && settings.Quality != "1080" && settings.Quality != "720" && settings.Quality != "audio") return state.Fail("请选择有效的下载画质。");
            if (!settings.Playlist && IsCollectionUrl(new Uri(url.Trim()))) return state.Fail("这是播放列表或频道链接。请开启“下载播放列表”，或粘贴单个视频链接。");
            try
            {
                string validation = ValidateSettings(settings);
                if (validation != null) return state.Fail(validation);
                AppPaths.EnsureDirectories(); settings.OutputFolder = Path.GetFullPath(settings.OutputFolder.Trim());
                Directory.CreateDirectory(settings.OutputFolder);
                if (!File.Exists(AppPaths.YtDlp)) return state.Fail("缺少 yt-dlp.exe，请修复 tools 文件夹中的下载组件。");
                if (!File.Exists(AppPaths.Ffmpeg) || !File.Exists(AppPaths.Ffprobe)) return state.Fail("缺少 FFmpeg 或 FFprobe，请修复 tools 文件夹中的媒体组件。");
                if (!File.Exists(AppPaths.Node)) return state.Fail("缺少 Node.js 运行时，请修复 tools 文件夹中的 node.exe。");
                string taskTemp = Path.Combine(AppPaths.Temp, "job-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(taskTemp);
                try
                {
                    state.Emit(new DownloadUpdate { Kind = "status", Message = "正在连接 YouTube…" });
                    ProcessStartInfo start = new ProcessStartInfo();
                    start.FileName = AppPaths.YtDlp; start.Arguments = BuildArguments(url.Trim(), settings); start.WorkingDirectory = AppPaths.Root;
                    start.UseShellExecute = false; start.CreateNoWindow = true;
                    start.RedirectStandardOutput = true; start.RedirectStandardError = true; start.RedirectStandardInput = true;
                    start.StandardOutputEncoding = new UTF8Encoding(false); start.StandardErrorEncoding = new UTF8Encoding(false);
                    start.EnvironmentVariables["TEMP"] = taskTemp; start.EnvironmentVariables["TMP"] = taskTemp;
                    start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8"; start.EnvironmentVariables["PYTHONUTF8"] = "1";
                    start.EnvironmentVariables["XDG_CACHE_HOME"] = Path.Combine(AppPaths.Data, "cache"); start.EnvironmentVariables["NO_COLOR"] = "1";
                    using (Process process = new Process())
                    using (ProcessJob job = new ProcessJob())
                    {
                        process.StartInfo = start;
                        if (!process.Start()) return state.Fail("下载组件未能启动。");
                        process.StandardInput.Close(); job.TryAssign(process);
                        using (CancellationTokenRegistration registration = ct.Register(delegate { ThreadPool.QueueUserWorkItem(delegate { KillProcessTree(process, job); }); }))
                        {
                            Task output = DrainAsync(process.StandardOutput, state), error = DrainAsync(process.StandardError, state);
                            await Task.Run(delegate { process.WaitForExit(); }).ConfigureAwait(false);
                            // A crashed wrapper must not leave a descendant holding the redirected pipes open.
                            job.Terminate();
                            await Task.WhenAll(output, error).ConfigureAwait(false);
                            if (ct.IsCancellationRequested) return state.Result(false, true, null);
                            if (process.ExitCode != 0) return state.Fail(FriendlyError(state.LastError, state.LastLine));
                            if (state.Files.Count == 0) return state.Fail("下载组件已结束，但未返回完成文件。请检查链接是否为可下载的视频。");
                            string finalPath = state.Files[state.Files.Count - 1];
                            if (!File.Exists(finalPath)) return state.Fail("下载已结束，但最终文件未找到。请检查保存目录的访问权限。");
                            state.Emit(new DownloadUpdate { Kind = "status", Message = "下载完成", Percent = 100, FilePath = finalPath, Title = state.Title });
                            return state.Result(true, false, null);
                        }
                    }
                }
                finally
                {
                    // Only remove the isolated PyInstaller runtime directory, preserving media partials for resume.
                    try { if (Directory.Exists(taskTemp)) Directory.Delete(taskTemp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) return state.Result(false, true, null);
                if (ex is IOException || ex is UnauthorizedAccessException) return state.Fail("无法访问保存目录或下载组件：" + SafeLine(ex.Message));
                if (ex is System.ComponentModel.Win32Exception) return state.Fail("无法启动下载组件：" + SafeLine(ex.Message));
                if (ex is ArgumentException || ex is NotSupportedException) return state.Fail("保存路径无效，请选择可写入的文件夹。");
                return state.Fail("下载未能完成：" + SafeLine(ex.Message));
            }
        }
        private static string ValidateSettings(AppSettings settings)
        {
            if (String.IsNullOrWhiteSpace(settings.OutputFolder)) return "请选择保存文件夹。";
            if (settings.OutputFolder.IndexOfAny(new char[] { '\r', '\n', '\0' }) >= 0 || !Path.IsPathRooted(settings.OutputFolder) ||
                (settings.OutputFolder.Length > 1 && settings.OutputFolder[1] == ':' && (settings.OutputFolder.Length < 3 || (settings.OutputFolder[2] != '\\' && settings.OutputFolder[2] != '/')))) return "保存目录必须是有效的完整路径。";
            if (settings.UseProxy)
            {
                Uri proxy;
                if (String.IsNullOrWhiteSpace(settings.Proxy) || settings.Proxy.Any(Char.IsControl) || !Uri.TryCreate(settings.Proxy.Trim(), UriKind.Absolute, out proxy) ||
                    (proxy.Scheme != "http" && proxy.Scheme != "https" && proxy.Scheme != "socks4" && proxy.Scheme != "socks4a" && proxy.Scheme != "socks5" && proxy.Scheme != "socks5h") ||
                    String.IsNullOrWhiteSpace(proxy.Host) || (proxy.AbsolutePath != "/" && proxy.AbsolutePath != "") || proxy.Query.Length != 0 || proxy.Fragment.Length != 0)
                    return "代理地址无效，请使用 http://主机:端口 或 socks5://主机:端口。";
            }
            if (settings.UseCookies && (String.IsNullOrWhiteSpace(settings.CookiesPath) || !File.Exists(settings.CookiesPath))) return "Cookies 文件不存在。请选择导出的 cookies.txt，或关闭 Cookies。";
            return null;
        }
        private static bool IsCollectionUrl(Uri url)
        {
            string path = url.AbsolutePath.TrimEnd('/').ToLowerInvariant();
            return path == "/playlist" || path.StartsWith("/@") || path.StartsWith("/channel/") || path.StartsWith("/c/") || path.StartsWith("/user/") || path == "/feed" || path.StartsWith("/feed/") || path == "" || path == "/results";
        }
        internal static string BuildArguments(string url, AppSettings settings)
        {
            List<string> args = new List<string> { "--ignore-config", "--no-plugin-dirs", "--no-colors", "--newline", "--encoding", "utf-8", "--no-simulate", "--progress", "--progress-delta", "0.25", "--continue", "--no-overwrites", "--trim-filenames", "200", "--retries", "5", "--fragment-retries", "5", "--extractor-retries", "3", "--socket-timeout", "20", "--retry-sleep", "http:exp=1:8", "--retry-sleep", "fragment:exp=1:8", "--concurrent-fragments", "3", "--no-js-runtimes", "--js-runtimes", "node:" + AppPaths.Node, "--ffmpeg-location", AppPaths.Tools, "--cache-dir", Path.Combine(AppPaths.Data, "cache"), "--paths", "home:" + settings.OutputFolder, "--paths", "temp:" + AppPaths.Temp, "--output", "%(title).150s [%(id)s].%(ext)s", "--print", "before_dl:" + TitlePrefix + "%(title)j", "--print", "after_move:" + FilePrefix + "%(filepath)j", "--progress-template", "download:" + ProgressPrefix + "%(progress.status)s\t%(progress.downloaded_bytes)s\t%(progress.total_bytes)s\t%(progress.total_bytes_estimate)s\t%(progress.speed)s\t%(progress.eta)s", "--progress-template", "postprocess:__LUMA_POST__%(progress.status)s" };
            if (settings.WindowsFilenames) args.Add("--windows-filenames");
            args.Add(settings.Playlist ? "--yes-playlist" : "--no-playlist"); args.Add("--proxy"); args.Add(settings.UseProxy ? settings.Proxy.Trim() : "");
            if (settings.UseCookies) { args.Add("--cookies"); args.Add(Path.GetFullPath(settings.CookiesPath)); }
            args.Add(settings.LiveFromStart ? "--live-from-start" : "--no-live-from-start"); args.Add("--format");
            if (settings.Quality == "audio")
            { args.Add("bestaudio[ext=m4a]/bestaudio/best"); args.Add("--extract-audio"); args.Add("--audio-format"); args.Add("m4a"); }
            else
            {
                string limit = settings.Quality == "1080" ? "[height<=1080]" : settings.Quality == "720" ? "[height<=720]" : "";
                args.Add("bv*" + limit + "+ba/b" + limit); args.Add("--merge-output-format"); args.Add("mp4/mkv");
                args.Add("--format-sort"); args.Add("res,fps,vcodec:h264,acodec:aac");
            }
            args.Add("--"); args.Add(url); return String.Join(" ", args.Select(QuoteArgument).ToArray());
        }
        // CommandLineToArgvW / Microsoft C runtime quoting. No shell is involved.
        internal static string QuoteArgument(string value)
        {
            if (value == null) value = ""; StringBuilder result = new StringBuilder("\""); int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { result.Append('\\', slashes * 2 + 1); result.Append('"'); slashes = 0; continue; }
                result.Append('\\', slashes); slashes = 0; result.Append(c);
            }
            result.Append('\\', slashes * 2); result.Append('"'); return result.ToString();
        }
        private static async Task DrainAsync(StreamReader reader, RunState state)
        { string line; while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null) state.Parse(line); }
        private static void KillProcessTree(Process process, ProcessJob job)
        {
            try
            {
                if (job.Terminate()) return; int id = process.Id; if (process.HasExited) return;
                string taskkill = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "taskkill.exe");
                using (Process killer = Process.Start(new ProcessStartInfo(taskkill, "/PID " + id.ToString(CultureInfo.InvariantCulture) + " /T /F") { UseShellExecute = false, CreateNoWindow = true }))
                { if (killer != null && !killer.WaitForExit(5000)) killer.Kill(); }
                if (!process.HasExited) process.Kill();
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { try { if (!process.HasExited) process.Kill(); } catch { } }
        }
        private static string SafeLine(string line)
        {
            if (String.IsNullOrWhiteSpace(line)) return "未知错误";
            line = Regex.Replace(line, @"https?://[^\s]+", "[链接]", RegexOptions.IgnoreCase);
            line = Regex.Replace(line, @"(?i)(socks\w*://|https?://)[^/@\s]+@", "$1***@"); line = line.Replace('\0', ' ').Trim();
            return line.Length > 700 ? line.Substring(0, 700) + "…" : line;
        }
        private static string FriendlyError(string lastError, string lastLine)
        {
            string text = lastError ?? lastLine ?? "", lower = text.ToLowerInvariant();
            if (lower.Contains("proxy") || lower.Contains("connection refused") || lower.Contains("actively refused") || lower.Contains("10061")) return "无法连接代理。请确认代理软件正在运行，并核对设置中的代理端口。";
            if (lower.Contains("sign in") || lower.Contains("confirm you're not a bot") || lower.Contains("confirm you’re not a bot")) return "YouTube 要求登录验证。请在设置中启用新导出的 Cookies 后重试。";
            if (lower.Contains("cookies") && (lower.Contains("expired") || lower.Contains("no longer valid") || lower.Contains("invalid"))) return "Cookies 已失效，请重新导出 cookies.txt，或关闭 Cookies 后重试。";
            if (lower.Contains("403") || lower.Contains("forbidden")) return "YouTube 拒绝了下载请求（403）。请确认代理可用；需要登录的视频请启用有效 Cookies。";
            if (lower.Contains("429") || lower.Contains("too many requests")) return "YouTube 暂时限制了请求次数，请稍后再试。";
            if (lower.Contains("requested format") || lower.Contains("no video formats")) return "当前视频没有可用的所选画质。请尝试“最佳画质”，并确认下载组件为最新版本。";
            if (lower.Contains("private video")) return "这是私享视频，请启用拥有访问权限的账号 Cookies。";
            if (lower.Contains("video unavailable") || lower.Contains("not available") || lower.Contains("has been removed")) return "视频当前不可用、已删除，或所在地区无法访问。";
            if (lower.Contains("timed out") || lower.Contains("timeout")) return "连接超时，请检查网络或代理后重试。";
            if (lower.Contains("no space left") || lower.Contains("disk full") || lower.Contains("not enough space")) return "磁盘空间不足，请清理保存目录所在磁盘后重试。";
            if (lower.Contains("permission denied") || lower.Contains("access is denied")) return "无法写入文件，请选择有写入权限的保存文件夹。";
            if (lower.Contains("javascript") || lower.Contains("js runtime") || lower.Contains("challenge")) return "YouTube 验证未能完成，请更新下载组件与 Node.js 后重试。";
            return text.Length == 0 ? "下载组件异常退出，请检查网络、代理及视频访问权限。" : SafeLine(text);
        }
        private sealed class RunState
        {
            private readonly Action<DownloadUpdate> callback; private readonly object gate = new object();
            public string Title; public string LastError; public string LastLine; public readonly List<string> Files = new List<string>();
            public RunState(Action<DownloadUpdate> callback) { this.callback = callback; }
            public void Emit(DownloadUpdate update)
            {
                lock (gate)
                { if (update.Title == null) update.Title = Title; if (callback != null) { try { callback(update); } catch { } } }
            }
            public DownloadResult Fail(string message)
            { Emit(new DownloadUpdate { Kind = "error", Message = message }); return Result(false, false, message); }
            public DownloadResult Result(bool success, bool cancelled, string error)
            {
                lock (gate) return new DownloadResult { Success = success, Cancelled = cancelled, Error = error, Title = Title, FilePath = Files.Count > 0 ? Files[Files.Count - 1] : null, FilePaths = new List<string>(Files) };
            }
            public void Parse(string line)
            {
                lock (gate)
                {
                    if (String.IsNullOrWhiteSpace(line)) return;
                    if (line.StartsWith(TitlePrefix, StringComparison.Ordinal))
                    {
                        Title = DecodeJsonString(line.Substring(TitlePrefix.Length)); Emit(new DownloadUpdate { Kind = "title", Title = Title, Message = "正在下载…" }); return;
                    }
                    if (line.StartsWith(FilePrefix, StringComparison.Ordinal))
                    {
                        string path = DecodeJsonString(line.Substring(FilePrefix.Length));
                        if (!String.IsNullOrWhiteSpace(path) && path != "NA")
                        {
                            try { path = Path.GetFullPath(path); } catch (ArgumentException) { return; } catch (NotSupportedException) { return; }
                            if (!Files.Contains(path)) Files.Add(path); Emit(new DownloadUpdate { Kind = "file", FilePath = path, Title = Title, Percent = 100, Message = "文件已保存" });
                        }
                        return;
                    }
                    if (line.StartsWith(ProgressPrefix, StringComparison.Ordinal))
                    {
                        string[] values = line.Substring(ProgressPrefix.Length).Split('\t'); if (values.Length < 6) return;
                        double downloaded = Number(values[1]), total = Number(values[2]); if (total <= 0) total = Number(values[3]);
                        double percent = total > 0 && downloaded >= 0 ? Math.Max(0, Math.Min(100, downloaded * 100.0 / total)) : -1;
                        double speed = Number(values[4]), eta = Number(values[5]);
                        Emit(new DownloadUpdate { Kind = "progress", Message = values[0] == "finished" ? "正在处理媒体…" : "正在下载…", Percent = percent,
                            Speed = speed >= 0 ? FormatSpeed(speed) : "—", Eta = eta >= 0 ? FormatEta(eta) : "—" }); return;
                    }
                    if (line.StartsWith("__LUMA_POST__", StringComparison.Ordinal) || line.StartsWith("[Merger]", StringComparison.Ordinal) || line.StartsWith("[ExtractAudio]", StringComparison.Ordinal) || line.StartsWith("[Fixup", StringComparison.Ordinal))
                    { Emit(new DownloadUpdate { Kind = "status", Message = "正在合并与整理媒体…" }); return; }
                    string safe = SafeLine(line); LastLine = safe;
                    if (line.IndexOf("ERROR:", StringComparison.OrdinalIgnoreCase) >= 0) LastError = safe;
                    // No command line, cookie contents, or verbose traffic is written to disk.
                    if (line.IndexOf("ERROR:", StringComparison.OrdinalIgnoreCase) >= 0 || line.StartsWith("WARNING:", StringComparison.OrdinalIgnoreCase)) Emit(new DownloadUpdate { Kind = "log", Message = safe });
                }
            }
            private static string DecodeJsonString(string value)
            {
                try { using (MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(value))) return (string)new DataContractJsonSerializer(typeof(string)).ReadObject(stream); }
                catch (SerializationException) { return value; }
            }
            private static double Number(string value)
            { double result; return Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) && !Double.IsNaN(result) && !Double.IsInfinity(result) ? result : -1; }
            private static string FormatSpeed(double value)
            {
                string[] units = { "B/s", "KB/s", "MB/s", "GB/s" }; int i = 0; while (value >= 1024 && i < units.Length - 1) { value /= 1024; i++; }
                return value.ToString(i == 0 ? "0" : "0.0", CultureInfo.InvariantCulture) + " " + units[i];
            }
            private static string FormatEta(double seconds)
            {
                TimeSpan duration = TimeSpan.FromSeconds(Math.Min(seconds, 31536000));
                return duration.TotalHours >= 1 ? ((int)duration.TotalHours).ToString(CultureInfo.InvariantCulture) + ":" + duration.ToString(@"mm\:ss") : duration.ToString(@"mm\:ss");
            }
        }
        // KILL_ON_JOB_CLOSE includes yt-dlp, FFmpeg and JavaScript child processes.
        private sealed class ProcessJob : IDisposable
        {
            private IntPtr handle; private bool assigned; private readonly object gate = new object();
            public ProcessJob()
            {
                handle = CreateJobObject(IntPtr.Zero, null); if (handle == IntPtr.Zero) return;
                JOBOBJECT_EXTENDED_LIMIT_INFORMATION info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION(); info.BasicLimitInformation.LimitFlags = 0x00002000;
                int size = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION)); IntPtr memory = Marshal.AllocHGlobal(size);
                try { Marshal.StructureToPtr(info, memory, false); if (!SetInformationJobObject(handle, 9, memory, (uint)size)) { CloseHandle(handle); handle = IntPtr.Zero; } }
                finally { Marshal.FreeHGlobal(memory); }
            }
            public void TryAssign(Process process) { lock (gate) { if (handle != IntPtr.Zero) assigned = AssignProcessToJobObject(handle, process.Handle); } }
            public bool Terminate() { lock (gate) { return handle != IntPtr.Zero && assigned && TerminateJobObject(handle, 1); } }
            public void Dispose() { lock (gate) { if (handle != IntPtr.Zero) { CloseHandle(handle); handle = IntPtr.Zero; } } }
            [StructLayout(LayoutKind.Sequential)] private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
            {
                public long PerProcessUserTimeLimit; public long PerJobUserTimeLimit; public uint LimitFlags;
                public UIntPtr MinimumWorkingSetSize; public UIntPtr MaximumWorkingSetSize; public uint ActiveProcessLimit;
                public UIntPtr Affinity; public uint PriorityClass; public uint SchedulingClass;
            }
            [StructLayout(LayoutKind.Sequential)] private struct IO_COUNTERS
            {
                public ulong ReadOperationCount; public ulong WriteOperationCount; public ulong OtherOperationCount;
                public ulong ReadTransferCount; public ulong WriteTransferCount; public ulong OtherTransferCount;
            }
            [StructLayout(LayoutKind.Sequential)] private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
            {
                public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation; public IO_COUNTERS IoInfo;
                public UIntPtr ProcessMemoryLimit; public UIntPtr JobMemoryLimit; public UIntPtr PeakProcessMemoryUsed; public UIntPtr PeakJobMemoryUsed;
            }
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateJobObject(IntPtr attributes, string name);
            [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);
            [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
            [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateJobObject(IntPtr job, uint exitCode);
            [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
        }
    }
}
