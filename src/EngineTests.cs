using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Luma;

public static class EngineTests
{
    static int checks;
    static void Check(bool value, string name)
    { checks++; if (!value) throw new Exception("FAIL: " + name); }
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--preservation") return PreservationTests();
        if (args.Length > 0 && args[0] == "--cancel-real")
        {
            Stopwatch timer = Stopwatch.StartNew(); int progress = 0;
            using (CancellationTokenSource cancellation = new CancellationTokenSource())
            {
                cancellation.CancelAfter(45000);
                DownloadResult cancelled = new DownloadEngine().RunAsync("https://www.youtube.com/watch?v=aqz-KE-bpKQ", new AppSettings { OutputFolder = Path.Combine(Path.GetTempPath(), "LumaDownloader", "cancelled-media") }, delegate(DownloadUpdate update)
                { if (update.Kind == "progress") { Interlocked.Increment(ref progress); cancellation.Cancel(); } }, cancellation.Token).Result;
                Console.WriteLine("Real cancellation: Cancelled=" + cancelled.Cancelled + ", ProgressEvents=" + progress + ", Seconds=" + timer.Elapsed.TotalSeconds.ToString("0.0") + ", Success=" + cancelled.Success);
                if (!cancelled.Cancelled) Console.WriteLine("Error=" + cancelled.Error);
                return cancelled.Cancelled && progress > 0 && timer.Elapsed.TotalSeconds < 45 ? 0 : 1;
            }
        }
        if (args.Length > 0 && args[0] == "child") { Thread.Sleep(120000); return 0; }
        if (args.Length > 1 && args[0] == "parent")
        {
            using (Process child = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "child") { UseShellExecute = false, CreateNoWindow = true }))
            { File.WriteAllText(args[1] + ".tmp", child.Id.ToString()); File.Move(args[1] + ".tmp", args[1]); child.WaitForExit(); }
            return 0;
        }
        string temp = Path.Combine(AppPaths.Temp, "engine-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            foreach (string url in new[] { "https://www.youtube.com/watch?v=abc", "https://youtu.be/abc?t=2", "http://m.youtube.com/shorts/a", "https://music.youtube.com/watch?v=a" }) Check(DownloadEngine.ValidateUrl(url), "valid URL");
            foreach (string url in new[] { "file:///C:/test", "https://youtube.com.evil.com/watch?v=a", "https://evilyoutube.com/", "https://youtube.com/watch?v=a\r\n--exec evil", "--version", "https://user:password@youtube.com/watch?v=a", "ftp://youtube.com/a", "javascript:alert(1)", "" }) Check(!DownloadEngine.ValidateUrl(url), "reject URL");
            string[] originals = { "", @"C:\folder with spaces\", "a\"b", "斜杠\\\"引号", "&echo should-not-execute", "$(test)", "https://youtu.be/a?a=1&b=2", "%HOME%", @"C:\a\\" };
            List<string> quoted = new List<string>(); foreach (string item in originals) quoted.Add(DownloadEngine.QuoteArgument(item));
            string[] roundTrip = Split("app.exe " + String.Join(" ", quoted.ToArray()));
            for (int i = 0; i < originals.Length; i++) Check(roundTrip[i + 1] == originals[i], "Windows argument round trip");
            AppSettings settings = new AppSettings { OutputFolder = @"C:\测试输出 & quote", UseProxy = false, Quality = "1080" };
            string[] built = Split("app.exe " + DownloadEngine.BuildArguments("https://youtu.be/abc?x=1&y=2", settings));
            Check(built[built.Length - 2] == "--" && built[built.Length - 1] == "https://youtu.be/abc?x=1&y=2", "URL argument isolated");
            Check(Array.IndexOf(built, "--ignore-config") > 0 && Array.IndexOf(built, "--no-playlist") > 0, "configuration and playlist guard");
            int proxyIndex = Array.IndexOf(built, "--proxy"); Check(built[proxyIndex + 1] == "", "disabled proxy is explicit direct connection");
            Check(Array.IndexOf(built, "home:" + settings.OutputFolder) > 0, "output argument preserved");
            Check(Array.IndexOf(built, "bv*[height<=1080]+ba/b[height<=1080]") > 0, "resolution cap applies to fallbacks");
            List<DownloadUpdate> updates = new List<DownloadUpdate>();
            Type stateType = typeof(DownloadEngine).GetNestedType("RunState", BindingFlags.NonPublic);
            object state = Activator.CreateInstance(stateType, new object[] { new Action<DownloadUpdate>(updates.Add) });
            MethodInfo parse = stateType.GetMethod("Parse");
            parse.Invoke(state, new object[] { "__LUMA_TITLE__\"中文标题 \\\"测试\\\"\"" });
            parse.Invoke(state, new object[] { "__LUMA_PROGRESS__downloading\t512\t1024\tNA\t2048\t61" });
            parse.Invoke(state, new object[] { "__LUMA_PROGRESS__downloading\t1024\tNA\t2048\tNA\tNA" });
            parse.Invoke(state, new object[] { "__LUMA_PROGRESS__downloading\tNA\tNA\tNA\tNA\tNA" });
            Check(updates[0].Title == "中文标题 \"测试\"", "JSON title decode");
            Check(updates[1].Percent == 50 && updates[1].Speed == "2.0 KB/s" && updates[1].Eta == "01:01", "known progress parse");
            Check(updates[2].Percent == 50 && updates[2].Speed == "—", "estimated size parse");
            Check(updates[3].Percent == -1, "unknown size parse");
            string store = Path.Combine(temp, "settings.json");
            MethodInfo write = typeof(SettingsStore).GetMethod("Write", BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(typeof(AppSettings));
            MethodInfo read = typeof(SettingsStore).GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(typeof(AppSettings));
            write.Invoke(null, new object[] { store, settings });
            AppSettings loaded = (AppSettings)read.Invoke(null, new object[] { store });
            Check(loaded.OutputFolder == settings.OutputFolder && loaded.Quality == "1080" && !loaded.UseProxy, "settings JSON round trip");
            settings.Quality = "audio"; write.Invoke(null, new object[] { store, settings });
            Check(((AppSettings)read.Invoke(null, new object[] { store + ".bak" })).Quality == "1080", "atomic save preserves backup");
            File.WriteAllText(store, "{incomplete"); Check(read.Invoke(null, new object[] { store }) == null, "corrupt JSON is recoverable");
            Check(new AppSettings().Proxy == "" && !new AppSettings().UseProxy, "proxy disabled by default");
            Check(!new AppSettings().UseCookies && !new AppSettings().LiveFromStart && new AppSettings().WindowsFilenames, "portable option defaults");
            DownloadEngine engine = new DownloadEngine();
            DownloadResult result = engine.RunAsync("https://youtu.be/abc", new AppSettings { OutputFolder = "relative-path" }, null, CancellationToken.None).Result;
            Check(!result.Success && !String.IsNullOrEmpty(result.Error), "invalid path returns result");
            result = engine.RunAsync("https://youtu.be/abc", new AppSettings { UseProxy = true, Proxy = "--exec evil" }, null, CancellationToken.None).Result;
            Check(!result.Success && result.Error.Contains("代理"), "invalid proxy rejected before launch");
            result = engine.RunAsync("https://youtu.be/abc", new AppSettings { UseCookies = true, CookiesPath = Path.Combine(temp, "missing.txt") }, null, CancellationToken.None).Result;
            Check(!result.Success && result.Error.Contains("Cookies"), "missing cookies rejected before launch");
            result = engine.RunAsync("https://www.youtube.com/playlist?list=abc", new AppSettings(), null, CancellationToken.None).Result;
            Check(!result.Success && result.Error.Contains("播放列表"), "collection requires opt in");
            using (CancellationTokenSource cancellation = new CancellationTokenSource())
            { cancellation.Cancel(); result = engine.RunAsync("https://youtu.be/abc", new AppSettings(), null, cancellation.Token).Result; Check(result.Cancelled && !result.Success, "pre-cancellation returns result"); }
            TestJob(temp);
            Console.WriteLine("PASS " + checks + " backend checks (URL, quoting, progress, storage, validation, process tree). No cookies or private logs were read.");
            return 0;
        }
        catch (Exception exception) { Console.WriteLine(exception.ToString()); return 1; }
        finally { try { Directory.Delete(temp, true); } catch { } }
    }
    private static int PreservationTests()
    {
        string directory = Path.Combine(AppPaths.Temp, "preservation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            AppSettings defaults = new AppSettings();
            Check(defaults.WindowsFilenames && !defaults.LiveFromStart, "safe defaults preserved");
            Check(!defaults.UseCookies, "cookies opt-in by default");
            AppSettings off = defaults.Copy(); off.WindowsFilenames = false; off.LiveFromStart = false; off.UseCookies = false;
            AppSettings on = defaults.Copy(); on.WindowsFilenames = true; on.LiveFromStart = true;
            string[] enabled = Split("app.exe " + DownloadEngine.BuildArguments("https://youtu.be/test", on));
            string[] disabled = Split("app.exe " + DownloadEngine.BuildArguments("https://youtu.be/test", off));
            Check(Array.IndexOf(enabled, "--windows-filenames") >= 0 && Array.IndexOf(disabled, "--windows-filenames") < 0, "filename toggle controls argument");
            Check(Array.IndexOf(enabled, "--live-from-start") >= 0 && Array.IndexOf(disabled, "--no-live-from-start") >= 0, "live toggle preserved");
            Check(!off.Copy().WindowsFilenames && !off.Copy().LiveFromStart && !off.Copy().UseCookies, "snapshot preserves options");
            MethodInfo read = typeof(SettingsStore).GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(typeof(AppSettings));
            MethodInfo write = typeof(SettingsStore).GetMethod("Write", BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(typeof(AppSettings));
            string old = Path.Combine(directory, "old.json"); File.WriteAllText(old, "{\"Quality\":\"720\",\"UseCookies\":false,\"LiveFromStart\":false}");
            AppSettings oldSettings = (AppSettings)read.Invoke(null, new object[] { old });
            Check(oldSettings.WindowsFilenames && oldSettings.Quality == "720" && !oldSettings.UseCookies && !oldSettings.LiveFromStart, "old JSON defaults new field and keeps stored preferences");
            string current = Path.Combine(directory, "current.json"); write.Invoke(null, new object[] { current, off });
            AppSettings saved = (AppSettings)read.Invoke(null, new object[] { current });
            Check(!saved.WindowsFilenames && !saved.LiveFromStart && !saved.UseCookies, "new options JSON round trip");
            Console.WriteLine("PASS " + checks + " preservation checks (filename toggle, live toggle, cookie default, copy, legacy JSON, JSON round trip).");
            return 0;
        }
        catch (Exception exception) { Console.WriteLine(exception); return 1; }
        finally { try { Directory.Delete(directory, true); } catch { } }
    }
    private static void TestJob(string temp)
    {
        string pidFile = Path.Combine(temp, "child-pid.txt");
        Type jobType = typeof(DownloadEngine).GetNestedType("ProcessJob", BindingFlags.NonPublic);
        IDisposable job = (IDisposable)Activator.CreateInstance(jobType);
        try
        {
            using (Process parent = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "parent " + DownloadEngine.QuoteArgument(pidFile)) { UseShellExecute = false, CreateNoWindow = true }))
            {
                jobType.GetMethod("TryAssign").Invoke(job, new object[] { parent });
                Stopwatch timer = Stopwatch.StartNew(); while (!File.Exists(pidFile) && timer.ElapsedMilliseconds < 6000) Thread.Sleep(40);
                Check(File.Exists(pidFile), "process fixture child started");
                int childPid = Int32.Parse(File.ReadAllText(pidFile));
                using (Process child = Process.GetProcessById(childPid))
                {
                    Check((bool)jobType.GetMethod("Terminate").Invoke(job, new object[0]), "job terminates successfully");
                    Check(parent.WaitForExit(5000), "parent terminated"); Check(child.WaitForExit(5000), "descendant terminated");
                }
            }
        }
        finally { job.Dispose(); }
    }
    private static string[] Split(string command)
    {
        int count; IntPtr array = CommandLineToArgvW(command, out count); if (array == IntPtr.Zero) throw new Exception("argument parse failed");
        try { string[] result = new string[count]; for (int i = 0; i < count; i++) result[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(array, i * IntPtr.Size)); return result; }
        finally { LocalFree(array); }
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CommandLineToArgvW(string commandLine, out int argc);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr handle);
}
