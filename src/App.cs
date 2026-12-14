using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Luma
{
 public class DownloadItem : INotifyPropertyChanged
 {
  public string Id {get;set;} public string Url {get;set;} public AppSettings Options {get;set;}
  public string FilePath {get;set;} public CancellationTokenSource Cancellation {get;set;}
  bool cancelling=false; public bool IsCancelling {get{return cancelling;}set{cancelling=value;Change("CanAct");}} public bool CanAct {get{return !cancelling;}}
  public string State="waiting";
  string title="等待解析视频标题", status="等待下载", detail="", error=""; double percent=0;
  public string Title {get{return title;}set{title=value;Change("Title");}}
  public string Status {get{return status;}set{status=value;Change("Status");Change("StatusBrush");Change("ActionLabel");}}
  public string Detail {get{return detail;}set{detail=value;Change("Detail");}}
  public string Error {get{return error;}set{error=value;Change("Error");}}
  public double Percent {get{return percent;}set{percent=value;Change("Percent");Change("IsIndeterminate");}}
  public bool IsIndeterminate {get{return percent<0 && State=="running";}}
  public string StatusBrush {get{return State=="done"?"#5D9A86":State=="failed"?"#B56D66":State=="running"?"#6982CE":"#9AA5BC";}}
  public string ActionLabel {get{return State=="running"?"取消":State=="waiting"?"移除":State=="done"?"显示文件":"重试";}}
  public event PropertyChangedEventHandler PropertyChanged;
  public void Change(string prop){if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(prop));}
  public void SetState(string state,string label){State=state;Status=label;Change("IsIndeterminate");}
 }
 public static class Program
 {
  static Mutex instance;
  [STAThread] public static int Main(string[] args)
  {
   try {
    AppPaths.EnsureDirectories();
    Environment.SetEnvironmentVariable("TEMP",AppPaths.Temp); Environment.SetEnvironmentVariable("TMP",AppPaths.Temp);
    bool integration=args.Contains("--download-test");bool test=args.Contains("--ui-test")||integration; bool capture=args.Contains("--screenshot");
    bool created; instance=new Mutex(true,"Local\\LumaDownloader.Desktop.v1",out created);
    if(!created && !test && !capture){ActivateExisting();return 0;}
    var app=new Application(); app.ShutdownMode=ShutdownMode.OnMainWindowClose;
    app.DispatcherUnhandledException+=(s,e)=>{try{File.AppendAllText(Path.Combine(AppPaths.Data,"last-error.txt"),DateTime.Now+" "+e.Exception+Environment.NewLine);}catch{} MessageBox.Show("出现了一个问题："+e.Exception.Message,"Luma",MessageBoxButton.OK,MessageBoxImage.Information);e.Handled=true;};
    Window win; using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml")){win=(Window)XamlReader.Load(stream);}
    app.MainWindow=win; var controller=new MainController(win,test);
    if(args.Contains("--compact")){win.Width=860;win.Height=620;}
    if(capture||test){win.ShowInTaskbar=false;win.ContentRendered+=(s,e)=>win.Dispatcher.BeginInvoke(new Action(async()=>{
     try{
      if(test)controller.TestUi();
      if(integration)await controller.TestDownload();
      int pageIndex=Array.IndexOf(args,"--page");if(pageIndex>=0&&pageIndex+1<args.Length){var nav=win.FindName(args[pageIndex+1]=="settings"?"NavSettings":args[pageIndex+1]=="history"?"NavHistory":"NavDownload") as RadioButton;nav.IsChecked=true;await Task.Delay(200);}
      string dest=Path.Combine(AppPaths.Data,test?"ui-test.png":"preview.png");
      int flag=Array.IndexOf(args,"--screenshot"); if(flag>=0 && flag+1<args.Length)dest=args[flag+1];
      win.UpdateLayout(); var bmp=new RenderTargetBitmap((int)win.ActualWidth,(int)win.ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(win);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var file=File.Create(dest))enc.Save(file);
      if(test)File.WriteAllText(Path.Combine(AppPaths.Data,integration?"download-test-result.txt":"ui-test-result.txt"),"PASS: "+(integration?"actual UI queue -> YouTube download -> final file -> history; ":"XAML loaded; input/quality/navigation/settings bindings/validation/queue/history views; ")+DateTime.Now.ToString("O"),Encoding.UTF8);
     }catch(Exception ex){File.WriteAllText(Path.Combine(AppPaths.Data,integration?"download-test-result.txt":"ui-test-result.txt"),"FAIL: "+ex,Encoding.UTF8);Environment.ExitCode=1;}
     win.Close();
    }),DispatcherPriority.ContextIdle);}
    app.Run(win);if(created)instance.ReleaseMutex();instance.Dispose();return Environment.ExitCode;
   }catch(Exception ex){try{File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"startup-error.txt"),ex.ToString());}catch{}if(!args.Contains("--ui-test"))MessageBox.Show("Luma 无法启动："+ex.Message,"Luma");return 1;}
  }
  [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int command);
  static void ActivateExisting(){try{foreach(var p in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName)){if(p.Id==Process.GetCurrentProcess().Id)continue;if(p.MainWindowHandle!=IntPtr.Zero){ShowWindow(p.MainWindowHandle,9);SetForegroundWindow(p.MainWindowHandle);break;}}}catch{}}
 }
 public class MainController
 {
  readonly Window win; readonly bool testing; AppSettings settings; readonly DownloadEngine engine=new DownloadEngine();
  readonly ObservableCollection<DownloadItem> queue=new ObservableCollection<DownloadItem>();
  ObservableCollection<HistoryEntry> history; bool pumping=false,closing=false,adding=false,allowClose=false; int logLines=0;
  T Get<T>(string name) where T:class{return win.FindName(name) as T;}
  void On(string name,RoutedEventHandler fn){Get<Button>(name).Click+=fn;}
  public MainController(Window window,bool test)
  {
   win=window;testing=test;settings=SettingsStore.Load();history=new ObservableCollection<HistoryEntry>(SettingsStore.LoadHistory().OrderByDescending(x=>x.CompletedAt));
   Get<ItemsControl>("QueueList").ItemsSource=queue;Get<ItemsControl>("HistoryList").ItemsSource=history;
   try{Get<Image>("BrandIcon").Source=new BitmapImage(new Uri(Path.Combine(AppPaths.Root,"assets","luma-icon.png")));win.Icon=BitmapFrame.Create(new Uri(Path.Combine(AppPaths.Root,"assets","luma.ico")));}catch{}
   BindSettings();
   On("MinimizeButton",(s,e)=>win.WindowState=WindowState.Minimized);On("MaximizeButton",(s,e)=>win.WindowState=win.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);On("CloseButton",(s,e)=>win.Close());
   Get<RadioButton>("NavDownload").Checked+=(s,e)=>Navigate("Download");Get<RadioButton>("NavHistory").Checked+=(s,e)=>Navigate("History");Get<RadioButton>("NavSettings").Checked+=(s,e)=>Navigate("Settings");
   On("AdvancedButton",(s,e)=>{Get<RadioButton>("NavSettings").IsChecked=true;});
   On("PasteButton",(s,e)=>{try{if(Clipboard.ContainsText()){string t=Clipboard.GetText().Trim();var input=Get<TextBox>("UrlInput");input.Text=String.IsNullOrWhiteSpace(input.Text)?t:input.Text.Trim()+Environment.NewLine+t;input.Focus();input.CaretIndex=input.Text.Length;}else Notice("剪贴板里还没有链接。复制一个 YouTube 视频链接后再试。",false);}catch{Notice("暂时无法读取剪贴板，请直接粘贴到链接框。",false);}});
   On("ClearInputButton",(s,e)=>{Get<TextBox>("UrlInput").Clear();Get<TextBox>("UrlInput").Focus();});
   Get<TextBox>("UrlInput").TextChanged+=(s,e)=>UpdateLinkCount();
   Get<TextBox>("UrlInput").PreviewDragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.UnicodeText)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
   Get<TextBox>("UrlInput").PreviewDrop+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.UnicodeText)){Get<TextBox>("UrlInput").Text=Convert.ToString(e.Data.GetData(DataFormats.UnicodeText));e.Handled=true;}};
   On("StartButton",async(s,e)=>await AddDownloads());
   On("BrowseOutputButton",(s,e)=>{using(var d=new System.Windows.Forms.FolderBrowserDialog()){d.Description="选择视频保存位置";d.SelectedPath=Get<TextBox>("OutputInput").Text;if(d.ShowDialog()==System.Windows.Forms.DialogResult.OK)Get<TextBox>("OutputInput").Text=d.SelectedPath;}});
   On("BrowseCookiesButton",(s,e)=>{var d=new OpenFileDialog{Title="选择 Netscape Cookies 文件",Filter="Cookies 文件 (*.txt)|*.txt|所有文件 (*.*)|*.*",CheckFileExists=true};if(d.ShowDialog(win)==true){Get<TextBox>("CookiesInput").Text=d.FileName;Get<CheckBox>("UseCookiesCheck").IsChecked=true;}});
   On("CookiesHelpButton",(s,e)=>MessageBox.Show(win,"需要使用 Chrome/Edge 扩展导出 cookies.txt，推荐 Get cookies.txt LOCALLY。Luma 不会自动登录，也不会读取或上传你的 Cookie。\n\n1. 在 Chrome 或 Edge 安装 Get cookies.txt LOCALLY。\n2. 登录 YouTube 并打开 youtube.com。\n3. 点击扩展，导出 Netscape 格式的 cookies.txt。\n4. 在 Luma 的“偏好设置”中选择该文件，开启“使用 Cookies”，保存后重新下载。\n5. Cookie 过期或遇到登录验证时，用同一扩展重新导出并覆盖原文件，再回到 Luma 重试。\n\ncookies.txt 等同于登录凭据，只保存在本机。请勿分享、提交到 GitHub 或上传到网盘。","Cookies 使用与更新说明",MessageBoxButton.OK,MessageBoxImage.Information));
   On("ClearLogButton",(s,e)=>{Get<TextBox>("LogBox").Clear();logLines=0;});
   On("SaveSettingsButton",(s,e)=>{try{var next=ReadSettings();ValidateOptions(next);settings=next;if(!testing)SettingsStore.Save(settings);Get<TextBlock>("SettingsMessage").Text="已保存 · 之后添加的任务会使用这些设置";UpdateSummary();}catch(Exception ex){Get<TextBlock>("SettingsMessage").Text=ex.Message;}});
   On("OpenFolderButton",(s,e)=>OpenFolder(Get<TextBox>("OutputInput").Text));
   On("OpenOutputMain",(s,e)=>OpenFolder(Get<TextBox>("OutputInput").Text));
   On("ClearQueueButton",(s,e)=>{foreach(var item in queue.Where(x=>x.State!="running"&&x.State!="waiting").ToList())queue.Remove(item);UpdateQueue();});
   win.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler(HandleItemButton));
   win.PreviewKeyDown+=async(s,e)=>{if(e.Key==Key.Enter&&(Keyboard.Modifiers&ModifierKeys.Control)!=0){e.Handled=true;Get<RadioButton>("NavDownload").IsChecked=true;await AddDownloads();}};
   win.Closing+=Closing;
   win.SourceInitialized+=(s,e)=>RoundWindow();
   win.Loaded+=(s,e)=>{Get<TextBox>("UrlInput").Focus();CheckDependencies();};
   foreach(string name in new[]{"UseProxyCheck","UseCookiesCheck","LiveCheck","WindowsCheck"}){Get<CheckBox>(name).Checked+=(s,e)=>UpdateSummary();Get<CheckBox>(name).Unchecked+=(s,e)=>UpdateSummary();}
   UpdateLinkCount();UpdateQueue();UpdateHistory();UpdateSummary();
  }
  void RoundWindow(){try{var handle=new System.Windows.Interop.WindowInteropHelper(win).Handle;int pref=2;DwmSetWindowAttribute(handle,33,ref pref,4);var source=System.Windows.Interop.HwndSource.FromHwnd(handle);var physical=System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;var topLeft=source.CompositionTarget.TransformFromDevice.Transform(new Point(physical.Left,physical.Top));var bottomRight=source.CompositionTarget.TransformFromDevice.Transform(new Point(physical.Right,physical.Bottom));double width=bottomRight.X-topLeft.X-16,height=bottomRight.Y-topLeft.Y-16;win.MinWidth=Math.Min(860,width);win.MinHeight=Math.Min(560,height);win.Width=Math.Min(win.Width,width);win.Height=Math.Min(win.Height,height);win.Left=topLeft.X+(width+16-win.Width)/2;win.Top=topLeft.Y+(height+16-win.Height)/2;}catch{}}
  [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
  void BindSettings(){Get<TextBox>("OutputInput").Text=settings.OutputFolder;Get<TextBox>("ProxyInput").Text=settings.Proxy;Get<TextBox>("CookiesInput").Text=settings.CookiesPath;Get<CheckBox>("UseProxyCheck").IsChecked=settings.UseProxy;Get<CheckBox>("UseCookiesCheck").IsChecked=settings.UseCookies;Get<CheckBox>("LiveCheck").IsChecked=settings.LiveFromStart;Get<CheckBox>("PlaylistCheck").IsChecked=settings.Playlist;Get<CheckBox>("WindowsCheck").IsChecked=settings.WindowsFilenames;Get<RadioButton>(settings.Quality=="1080"?"Quality1080":settings.Quality=="720"?"Quality720":settings.Quality=="audio"?"QualityAudio":"QualityBest").IsChecked=true;}
  AppSettings ReadSettings(){return new AppSettings{OutputFolder=Get<TextBox>("OutputInput").Text.Trim(),Proxy=Get<TextBox>("ProxyInput").Text.Trim(),CookiesPath=Get<TextBox>("CookiesInput").Text.Trim(),UseProxy=Get<CheckBox>("UseProxyCheck").IsChecked==true,UseCookies=Get<CheckBox>("UseCookiesCheck").IsChecked==true,LiveFromStart=Get<CheckBox>("LiveCheck").IsChecked==true,Playlist=Get<CheckBox>("PlaylistCheck").IsChecked==true,WindowsFilenames=Get<CheckBox>("WindowsCheck").IsChecked==true,Quality=Get<RadioButton>("Quality1080").IsChecked==true?"1080":Get<RadioButton>("Quality720").IsChecked==true?"720":Get<RadioButton>("QualityAudio").IsChecked==true?"audio":"best"};}
  void ValidateOptions(AppSettings options){if(String.IsNullOrWhiteSpace(options.OutputFolder)||!Path.IsPathRooted(options.OutputFolder))throw new Exception("请选择一个有效的完整保存路径。");if(options.UseCookies&&!File.Exists(options.CookiesPath))throw new Exception("找不到 Cookies 文件，请重新选择或关闭 Cookies。");Uri proxy;if(options.UseProxy&&(!Uri.TryCreate(options.Proxy,UriKind.Absolute,out proxy)||!(new[]{"http","https","socks4","socks5","socks5h"}).Contains(proxy.Scheme)))throw new Exception("代理地址格式无效，请填写 http:// 或 socks5:// 开头的地址。");}
  string[] InputUrls(){return Get<TextBox>("UrlInput").Text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).Where(x=>x.Length>0&&!x.StartsWith("#")).Distinct().ToArray();}
  void UpdateLinkCount(){var input=Get<TextBox>("UrlInput");Get<TextBlock>("UrlPlaceholder").Visibility=String.IsNullOrWhiteSpace(input.Text)?Visibility.Visible:Visibility.Collapsed;int count=InputUrls().Length;Get<TextBlock>("LinkCount").Text=count==0?"等待添加链接":count+" 条链接 · 将依次下载";}
  void Navigate(string page){foreach(string p in new[]{"Download","History","Settings"})Get<StackPanel>(p+"Page").Visibility=p==page?Visibility.Visible:Visibility.Collapsed;Get<TextBlock>("PageCaption").Text=page=="Download"?"下载中心":page=="History"?"下载记录":"偏好设置";var view=Get<StackPanel>(page+"Page");if(SystemParameters.ClientAreaAnimation){view.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(180)));}if(page=="History")UpdateHistory();}
  void Notice(string message,bool error){Get<Border>("NoticeBar").Visibility=Visibility.Visible;Get<Border>("NoticeBar").Background=(Brush)new BrushConverter().ConvertFromString(error?"#FCF1ED":"#EEF2FF");Get<TextBlock>("NoticeText").Foreground=(Brush)new BrushConverter().ConvertFromString(error?"#AF7364":"#5B6CA3");Get<TextBlock>("NoticeText").Text=message;Get<TextBlock>("FooterStatus").Text=message;Get<TextBlock>("FooterStatus").ToolTip=message;}
  void UpdateSummary(){var current=ReadSettings();Get<TextBlock>("ConfigSummary").Text=(current.UseProxy?"代理已开启":"直接连接")+" · "+(current.UseCookies?"Cookies 已开启":"可断点续传");}
  void CheckDependencies(){var missing=new[]{"yt-dlp.exe","ffmpeg.exe","ffprobe.exe","node.exe"}.Where(x=>!File.Exists(Path.Combine(AppPaths.Root,"tools",x))).ToArray();if(missing.Length>0){Get<TextBlock>("EngineStatus").Text="运行组件缺失";Notice("运行组件缺失："+String.Join("、",missing)+"。请检查程序 tools 文件夹。",true);}}
  async Task AddDownloads()
  {
   if(adding)return;adding=true;bool queued=false;string submitted=Get<TextBox>("UrlInput").Text;
   try{
    var urls=InputUrls();if(urls.Length==0){Notice("先粘贴一个 YouTube 视频链接吧。",false);Get<TextBox>("UrlInput").Focus();return;}
    foreach(string url in urls){if(!DownloadEngine.ValidateUrl(url)){Notice("链接格式不正确。请填写以 https:// 开头的 YouTube 或 youtu.be 链接，每行一个。",true);return;}}
    var next=ReadSettings();ValidateOptions(next);Directory.CreateDirectory(next.OutputFolder);
    if(next.UseProxy&&!await ProxyAvailable(next.Proxy)){Notice("代理暂时无法连接。请在偏好设置中检查端口，或关闭代理后重试。",true);return;}
    settings=next;if(!testing)SettingsStore.Save(settings);UpdateSummary();int count=0;
    foreach(string url in urls){if(queue.Any(x=>x.Url==url&&(x.State=="running"||x.State=="waiting")))continue;queue.Add(new DownloadItem{Id=Guid.NewGuid().ToString("N"),Url=url,Options=next.Copy(),Title=InitialTitle(url)});count++;}
    if(Get<TextBox>("UrlInput").Text==submitted)Get<TextBox>("UrlInput").Clear();Notice(count>0?"已添加 "+count+" 个任务。下载按顺序进行，可随时取消；重新添加可继续未完成的文件。":"这些链接已在下载队列里。",false);UpdateQueue();queued=count>0;
   }catch(Exception ex){Notice("无法开始下载："+ex.Message,true);}finally{adding=false;}
   if(queued)try{await PumpQueue();}catch(Exception ex){Notice("下载遇到问题："+ex.Message,true);}
  }
  string InitialTitle(string url){try{var uri=new Uri(url);string path=uri.AbsolutePath;if(uri.Host.EndsWith("youtu.be"))return "YouTube · "+path.Trim('/');var id=System.Web.HttpUtility.ParseQueryString(uri.Query)["v"];return String.IsNullOrEmpty(id)?"YouTube · 等待解析视频": "YouTube · "+id;}catch{return "YouTube 视频";}}
  async Task<bool> ProxyAvailable(string value){try{Uri uri=new Uri(value);using(var client=new System.Net.Sockets.TcpClient()){var connect=client.ConnectAsync(uri.Host,uri.Port>0?uri.Port:1080);var winner=await Task.WhenAny(connect,Task.Delay(1800));if(winner!=connect)return false;await connect;return client.Connected;}}catch{return false;}}
  async Task PumpQueue()
  {
   if(pumping)return;pumping=true;
   try{while(!closing){var item=queue.FirstOrDefault(x=>x.State=="waiting");if(item==null)break;item.Cancellation=new CancellationTokenSource();item.SetState("running","正在解析");item.Percent=-1;Get<TextBlock>("FooterStatus").Text="正在下载 · "+queue.Count(x=>x.State=="waiting")+" 个任务等待中";
     DownloadResult result;
     try{result=await engine.RunAsync(item.Url,item.Options,u=>win.Dispatcher.BeginInvoke(new Action(()=>ApplyUpdate(item,u))),item.Cancellation.Token);}catch(Exception ex){result=new DownloadResult{Success=false,Error=ex.Message};}
     item.Cancellation.Dispose();item.Cancellation=null;item.IsCancelling=false;
     if(closing)break;
     if(result.Cancelled){item.SetState("cancelled","已取消");item.Percent=0;item.Detail="未完成的文件可续传";}
     else if(result.Success){item.SetState("done","下载完成");item.Percent=100;item.Detail=item.Options.Quality=="audio"?"音频已保存":"已保存至本地";item.FilePath=result.FilePath;if(!String.IsNullOrWhiteSpace(result.Title))item.Title=result.Title;
       var paths=result.FilePaths!=null&&result.FilePaths.Count>0?result.FilePaths:new List<string>{item.FilePath??""};foreach(string path in paths){var entry=new HistoryEntry{Id=Guid.NewGuid().ToString("N"),Title=paths.Count>1?Path.GetFileNameWithoutExtension(path):item.Title,Url=item.Url,FilePath=path,Quality=item.Options.Quality,CompletedAt=DateTime.Now};history.Insert(0,entry);}if(paths.Count>1)item.Detail="已保存 "+paths.Count+" 个文件";while(history.Count>500)history.RemoveAt(history.Count-1);try{if(!testing)SettingsStore.SaveHistory(history.ToList());}catch(Exception ex){Log("保存记录失败："+ex.Message);}UpdateHistory();}
     else{item.SetState("failed","下载失败");item.Percent=0;item.Error=FriendlyError(result.Error);item.Detail="点击重试可继续";Log("下载失败："+(result.Error??"未知错误"));}
     UpdateQueue();
   }}finally{pumping=false;if(!closing)Get<TextBlock>("FooterStatus").Text="已完成 "+queue.Count(x=>x.State=="done")+" 个任务 · 你的收藏已就位。";}
  }
  void ApplyUpdate(DownloadItem item,DownloadUpdate u)
  {
   if(closing||item.State!="running"||item.IsCancelling)return;
   if(!String.IsNullOrWhiteSpace(u.Title))item.Title=u.Title;
   if(!String.IsNullOrWhiteSpace(u.FilePath))item.FilePath=u.FilePath;
   if(u.Kind=="progress"){item.Status="正在下载";item.Percent=u.Percent;item.Detail=(u.Percent>=0?u.Percent.ToString("0.0")+"%  ·  ":"")+(u.Speed??"")+(String.IsNullOrWhiteSpace(u.Eta)?"":"  ·  剩余 "+u.Eta);}
   else if(!String.IsNullOrWhiteSpace(u.Message)){string msg=u.Message;if(msg.Contains("合并")||msg.Contains("整理")||msg.Contains("[Merger]")||msg.Contains("[ExtractAudio]")||msg.Contains("[VideoRemuxer]")||msg.Contains("[Fixup")){item.Status="正在整理文件";item.Percent=-1;item.Detail="即将完成，请稍候";}else if(msg.IndexOf("already been downloaded",StringComparison.OrdinalIgnoreCase)>=0)item.Status="文件已存在";Log(msg);}
  }
  string FriendlyError(string error){string s=error??"下载未完成，请查看运行详情。";if(s.IndexOf("cookies",StringComparison.OrdinalIgnoreCase)>=0&&s.IndexOf("expired",StringComparison.OrdinalIgnoreCase)>=0)return "Cookies 已过期。请重新导出 cookies.txt，或在设置中关闭 Cookies。";if(s.IndexOf("Sign in",StringComparison.OrdinalIgnoreCase)>=0||s.IndexOf("login",StringComparison.OrdinalIgnoreCase)>=0)return "这个视频需要验证登录。请在偏好设置中启用有效的 Cookies 文件。";if(s.IndexOf("403",StringComparison.OrdinalIgnoreCase)>=0)return "平台拒绝了请求（403）。请检查代理、Cookies 或稍后重试。";if(s.IndexOf("timed out",StringComparison.OrdinalIgnoreCase)>=0||s.IndexOf("Unable to connect",StringComparison.OrdinalIgnoreCase)>=0)return "连接超时。请确认网络和代理端口后重试。";if(s.Length>220)s=s.Substring(0,220)+"…";return s;}
  void Log(string msg){var box=Get<TextBox>("LogBox");if(logLines++>450){box.Clear();logLines=0;}box.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+msg+Environment.NewLine);box.ScrollToEnd();}
  async void HandleItemButton(object sender,RoutedEventArgs e)
  {
   var button=e.OriginalSource as Button;if(button==null){var dep=e.OriginalSource as DependencyObject;while(dep!=null&&!(dep is Button))dep=VisualTreeHelper.GetParent(dep);button=dep as Button;}if(button==null)return;
   if(button.Name=="HistoryOpen"){var entry=button.Tag as HistoryEntry;if(entry!=null)Reveal(entry.FilePath);return;}
   if(button.Name!="ItemAction")return;var item=button.Tag as DownloadItem;if(item==null)return;
   if(item.State=="running"){if(item.IsCancelling)return;item.IsCancelling=true;item.Status="正在取消";item.Detail="正在结束下载与合并进程";item.Cancellation.Cancel();}
   else if(item.State=="waiting"){queue.Remove(item);UpdateQueue();}
   else if(item.State=="done")Reveal(item.FilePath);
   else{try{var next=ReadSettings();ValidateOptions(next);item.Options=next;item.Error="";item.Detail="";item.SetState("waiting","等待重试");item.Percent=0;await PumpQueue();}catch(Exception ex){Notice(ex.Message,true);}}
  }
  void Reveal(string path){try{if(!String.IsNullOrWhiteSpace(path)&&File.Exists(path))Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+path+"\""){UseShellExecute=true});else{Notice("文件已移动或暂时找不到，将打开保存文件夹。",false);string folder=String.IsNullOrWhiteSpace(path)?null:Path.GetDirectoryName(path);OpenFolder(!String.IsNullOrWhiteSpace(folder)&&Directory.Exists(folder)?folder:Get<TextBox>("OutputInput").Text);}}catch(Exception ex){Notice("无法显示文件："+ex.Message,true);}}
  void OpenFolder(string path){try{Directory.CreateDirectory(path);Process.Start(new ProcessStartInfo("explorer.exe","\""+path+"\""){UseShellExecute=true});}catch(Exception ex){Notice("无法打开文件夹："+ex.Message,true);}}
  void UpdateQueue(){Get<TextBlock>("QueueCount").Text=queue.Count.ToString();Get<Border>("EmptyQueue").Visibility=queue.Count==0?Visibility.Visible:Visibility.Collapsed;Get<Button>("StartButton").ToolTip=pumping?"继续添加到队列（Ctrl+Enter）":"开始下载（Ctrl+Enter）";}
  void UpdateHistory(){Get<Border>("EmptyHistory").Visibility=history.Count==0?Visibility.Visible:Visibility.Collapsed;}
  async void Closing(object sender,CancelEventArgs e){if(closing&&!allowClose){e.Cancel=true;return;}if(queue.Any(x=>x.State=="running")&&!allowClose){if(!testing&&MessageBox.Show(win,"还有下载正在进行。关闭后会停止任务，未完成的文件下次可继续。","结束下载并退出？",MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK){e.Cancel=true;return;}e.Cancel=true;closing=true;Get<Button>("StartButton").IsEnabled=false;Get<TextBlock>("FooterStatus").Text="正在停止下载，稍后退出…";foreach(var item in queue)if(item.Cancellation!=null){item.IsCancelling=true;item.Cancellation.Cancel();}DateTime until=DateTime.UtcNow.AddSeconds(12);while(pumping&&DateTime.UtcNow<until)await Task.Delay(100);allowClose=true;win.Close();return;}closing=true;try{if(!testing)SettingsStore.Save(ReadSettings());}catch{}}
  public void TestUi()
  {
   Get<TextBox>("UrlInput").Text="https://youtu.be/BaW_jenozKc\nhttps://www.youtube.com/watch?v=BaW_jenozKc";if(InputUrls().Length!=2)throw new Exception("Multi-link input failed");
   if(DownloadEngine.ValidateUrl("--exec=evil")||DownloadEngine.ValidateUrl("https://youtube.com.evil.example/a")||!DownloadEngine.ValidateUrl("https://youtu.be/BaW_jenozKc"))throw new Exception("URL validation failed");
   Get<RadioButton>("Quality1080").IsChecked=true;if(ReadSettings().Quality!="1080")throw new Exception("Quality binding failed");Get<RadioButton>("QualityBest").IsChecked=true;
   Get<RadioButton>("NavHistory").IsChecked=true;if(Get<StackPanel>("HistoryPage").Visibility!=Visibility.Visible)throw new Exception("History navigation failed");
   Get<RadioButton>("NavSettings").IsChecked=true;if(Get<StackPanel>("SettingsPage").Visibility!=Visibility.Visible)throw new Exception("Settings navigation failed");
   ValidateOptions(ReadSettings());Get<RadioButton>("NavDownload").IsChecked=true;Get<TextBox>("UrlInput").Clear();
   bool cookies=ReadSettings().UseCookies;Get<CheckBox>("QuickCookies").IsChecked=!cookies;if(ReadSettings().UseCookies==cookies)throw new Exception("Quick Cookies toggle did not update settings");Get<CheckBox>("QuickCookies").IsChecked=cookies;
   Get<CheckBox>("QuickWindows").IsChecked=false;if(ReadSettings().WindowsFilenames)throw new Exception("Filename toggle did not update settings");Get<CheckBox>("QuickWindows").IsChecked=true;
   var cancelItem=new DownloadItem{State="running"};cancelItem.IsCancelling=true;if(cancelItem.CanAct)throw new Exception("Cancel button stays active");
   win.UpdateLayout();if(Get<Button>("StartButton").ActualWidth<100||Get<TextBox>("UrlInput").ActualHeight<80)throw new Exception("Layout sizing failed");
  }
  public async Task TestDownload()
  {
    string folder=Path.Combine(Path.GetTempPath(),"LumaDownloader","ui-integration");Get<TextBox>("OutputInput").Text=folder;Get<CheckBox>("UseCookiesCheck").IsChecked=false;Get<RadioButton>("Quality720").IsChecked=true;Get<TextBox>("UrlInput").Text="https://www.youtube.com/watch?v=jNQXAC9IVRw";
   await AddDownloads();var item=queue.LastOrDefault();if(item==null||item.State!="done"||!File.Exists(item.FilePath))throw new Exception("Real download failed: "+(item==null?"not queued":item.Status+" "+item.Error));if(!history.Any(x=>x.FilePath==item.FilePath))throw new Exception("History missing final file");
   Get<Border>("NoticeBar").Visibility=Visibility.Collapsed;Get<Expander>("LogExpander").IsExpanded=false;Get<TextBox>("OutputInput").Text=settings.OutputFolder;
  }
 }
}
