using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class CaptureTray : Form {
    readonly NotifyIcon tray=new NotifyIcon();
    readonly Shortcut shortcut;
    int alternative=SettingsWindow.Read("Screenshot","Alternative",0,3);
    bool replace=SettingsWindow.Read("Screenshot","ReplaceShortcut",1,1)==1;
    SettingsWindow settings;
    bool busy;
    internal CaptureTray(bool preview=false) {
        var menu=new ContextMenuStrip();
        menu.Items.Add(Ui.Label("Capture"),null,(s,e)=>TakeCapture());
        menu.Items.Add(Ui.Label("Edit clipboard image"),null,(s,e)=>{
            try {using(var bitmap=ClipImage.Read(Clipboard.GetDataObject()))if(bitmap!=null)new Editor(new Bitmap(bitmap)).Show();}
            catch(Exception ex){MessageBox.Show(ex.Message,"Better Screenshot");}
        });
        menu.Items.Add(Ui.Label("Open image…"),null,(s,e)=>{
            using(var dialog=new OpenFileDialog{Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tiff;*.tif"}){
                if(dialog.ShowDialog()!=DialogResult.OK)return;
                try{using(var bitmap=new Bitmap(dialog.FileName))new Editor(new Bitmap(bitmap)).Show();}
                catch(Exception ex){MessageBox.Show(ex.Message,"Better Screenshot");}
            }
        });
        menu.Items.Add(Ui.Label("Settings…"),null,(s,e)=>OpenSettings());
        menu.Items.Add(Ui.Label("Exit"),null,(s,e)=>Application.ExitThread());
        if(preview)return;
        tray.Text="Better Screenshot";tray.Icon=Native.AppIcon;tray.ContextMenuStrip=menu;tray.Visible=true;
        tray.DoubleClick+=(s,e)=>TakeCapture();
        var handle=Handle;
        shortcut=new Shortcut(this,(key,win)=>{
            if(key!='S')return false;
            bool shift=Native.Down(0x10),ctrl=Native.Down(0x11),alt=Native.Down(0x12);
            return (replace && win && shift && !ctrl && !alt)||(!win && SettingsWindow.MatchesAlternative(alternative,ctrl,alt,shift));
        },key=>TakeCapture());
        if(!shortcut.Installed)tray.ShowBalloonTip(5000,"Better Screenshot",Ui.Label("Hotkeys unavailable. Capture from the tray."),ToolTipIcon.Warning);
    }
    void OpenSettings() {
        if(settings!=null && !settings.IsDisposed){settings.Activate();return;}
        settings=new SettingsWindow(Ui.Label("Better Screenshot Settings"),321,SettingsWindow.Read("Screenshot","Dark",0,1)==1);
        settings.Info(Ui.Label("Windows shortcut"),"Win + Shift + S");
        settings.Choice(Ui.Label("Alternative shortcut"),SettingsWindow.AlternativeShortcuts("S"),alternative,v=>{
            alternative=v;SettingsWindow.Write("Screenshot","Alternative",v);
        });
        settings.Choice(Ui.Label("Thumbnail position"),new[]{Ui.Label("Bottom left"),Ui.Label("Bottom right"),Ui.Label("Top left"),Ui.Label("Top right")},
            SettingsWindow.Read("Screenshot","Corner",1,3),v=>SettingsWindow.Write("Screenshot","Corner",v));
        settings.Choice(Ui.Label("Show thumbnail for"),new[]{Ui.Label("3 seconds"),Ui.Label("6 seconds"),Ui.Label("10 seconds"),Ui.Label("15 seconds")},
            SettingsWindow.Read("Screenshot","Duration",1,3),v=>SettingsWindow.Write("Screenshot","Duration",v));
        settings.Choice(Ui.Label("Appearance"),new[]{Ui.Label("Light"),Ui.Label("Dark")},
            SettingsWindow.Read("Screenshot","Dark",0,1),v=>SettingsWindow.Write("Screenshot","Dark",v));
        settings.Choice(Ui.Label("Text recognition"),new[]{Ui.Label("Windows language"),Ui.Label("English"),Ui.Label("Russian")},
            SettingsWindow.Read("Screenshot","OcrLanguage",0,2),v=>SettingsWindow.Write("Screenshot","OcrLanguage",v));
        settings.Toggle(Ui.Label("Replace Windows shortcut"),replace,v=>{
            replace=v;SettingsWindow.Write("Screenshot","ReplaceShortcut",v?1:0);
        });
        settings.Choice(Ui.Label("Interface language (restart)"),new[]{"English","Русский"},Ui.Russian?1:0,
            v=>SettingsWindow.Write("Screenshot","UiLanguage",v));
        settings.StartAtLogin("Better Screenshot");
        settings.Icon=Native.AppIcon;
        settings.Show();
    }
    async void TakeCapture() {
        if(busy)return;
        busy=true;
        try {
            var screen=SystemInformation.VirtualScreen;
            using(var desktop=new Bitmap(screen.Width,screen.Height,PixelFormat.Format32bppArgb)) {
                using(var g=Graphics.FromImage(desktop))g.CopyFromScreen(screen.Location,Point.Empty,screen.Size,CopyPixelOperation.SourceCopy);
                using(var picker=new Picker(desktop,screen)) {
                    if(picker.ShowDialog()!=DialogResult.OK || picker.Selection.Width<2 || picker.Selection.Height<2)return;
                    if(picker.Purpose==2){
                        var area=picker.Selection;area.Offset(screen.Location);
                        await Task.Delay(150);
                        using(var recording=new RecordingWindow(area,picker.Microphone))recording.ShowDialog();
                        return;
                    }
                    using(var image=desktop.Clone(picker.Selection,PixelFormat.Format32bppArgb)) {
                        if(picker.Purpose==1){
                            int language=SettingsWindow.Read("Screenshot","OcrLanguage",0,2);
                            string text=await Task.Run(()=>ScreenText.Read(image,language));
                            if(String.IsNullOrWhiteSpace(text))MessageBox.Show(Ui.Label("No text found."),"Better Screenshot");
                            else Clipboard.SetText(text);
                            return;
                        }
                        ClipImage.Write(image);
                        new Preview(new Bitmap(image)).Show();
                    }
                }
            }
        } catch(Exception e){MessageBox.Show(e.Message,"Better Screenshot");}
        finally {busy=false;}
    }
    protected override void Dispose(bool disposing) {
        if(disposing){if(shortcut!=null)shortcut.Dispose();tray.Dispose();}
        base.Dispose(disposing);
    }
}

internal static class ScreenText {
    const string Script=@"
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTask=[System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Length -eq 1
} | Select-Object -First 1
function Wait-Result($operation,[type]$type) {
    $task=$asTask.MakeGenericMethod($type).Invoke($null,@($operation))
    $task.GetAwaiter().GetResult()
}
$fileType=[Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
$streamType=[Windows.Storage.Streams.IRandomAccessStreamWithContentType,Windows.Storage.Streams,ContentType=WindowsRuntime]
$decoderType=[Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
$bitmapType=[Windows.Graphics.Imaging.SoftwareBitmap,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
$ocrType=[Windows.Media.Ocr.OcrEngine,Windows.Foundation,ContentType=WindowsRuntime]
$resultType=[Windows.Media.Ocr.OcrResult,Windows.Foundation,ContentType=WindowsRuntime]
if($env:BETTER_SCREENSHOT_OCR_LANGUAGE){
    $languageType=[Windows.Globalization.Language,Windows.Globalization,ContentType=WindowsRuntime]
    $language=$languageType::new($env:BETTER_SCREENSHOT_OCR_LANGUAGE)
    $engine=$ocrType::TryCreateFromLanguage($language)
}else{
    $engine=$ocrType::TryCreateFromUserProfileLanguages()
}
if(!$engine){throw 'No Windows OCR language is installed for your profile.'}
$file=Wait-Result ($fileType::GetFileFromPathAsync($env:BETTER_SCREENSHOT_OCR_INPUT)) $fileType
$stream=Wait-Result ($file.OpenReadAsync()) $streamType
try {
    $decoder=Wait-Result ($decoderType::CreateAsync($stream)) $decoderType
    $bitmap=Wait-Result ($decoder.GetSoftwareBitmapAsync()) $bitmapType
    try {
        $result=Wait-Result ($engine.RecognizeAsync($bitmap)) $resultType
        [Console]::Write(($result.Lines | ForEach-Object Text) -join [Environment]::NewLine)
    } finally {$bitmap.Dispose()}
} finally {$stream.Dispose()}
";
    internal static string Read(Bitmap image,int language) {
        string path=Path.Combine(Path.GetTempPath(),"BetterScreenshot-"+Guid.NewGuid().ToString("N")+".png");
        try {
            double scale=Math.Min(1,2400.0/Math.Max(image.Width,image.Height));
            using(var bitmap=new Bitmap(image,Math.Max(1,(int)(image.Width*scale)),Math.Max(1,(int)(image.Height*scale))))
                bitmap.Save(path,ImageFormat.Png);
            var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -EncodedCommand "+Convert.ToBase64String(Encoding.Unicode.GetBytes(Script))){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
            };
            info.EnvironmentVariables["BETTER_SCREENSHOT_OCR_INPUT"]=path;
            info.EnvironmentVariables["BETTER_SCREENSHOT_OCR_LANGUAGE"]=new[]{"","en-US","ru"}[language];
            using(var process=Process.Start(info)){
                var output=process.StandardOutput.ReadToEndAsync();
                var error=process.StandardError.ReadToEndAsync();
                if(!process.WaitForExit(30000)){process.Kill();throw new TimeoutException("Windows OCR timed out.");}
                if(process.ExitCode!=0)throw new InvalidOperationException(error.Result.Trim());
                return output.Result.Trim();
            }
        }finally{if(File.Exists(path))File.Delete(path);}
    }
}

internal sealed class RecordingWindow : Form {
    readonly Label status=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(8,0,0,0)};
    readonly Button stop=new Button{Text=Ui.Label("Stop"),Dock=DockStyle.Right,Width=76};
    readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=250};
    readonly Stopwatch elapsed=new Stopwatch();
    readonly Rectangle area;
    readonly bool microphone;
    Process process;
    Task<string> errors;
    string video;
    bool stopping,quitting;
    internal RecordingWindow(Rectangle area,bool microphone) {
        this.area=area;this.microphone=microphone;
        status.Text=Ui.Label("Starting…");
        Text=Ui.Label("Screen Recording");ClientSize=new Size(255,42);StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.FixedToolWindow;TopMost=true;ShowInTaskbar=false;
        var work=Screen.FromRectangle(area).WorkingArea;
        Location=new Point(work.Right-Width-10,work.Bottom-Height-10);
        // Keep the floating control outside the recording even for full-screen captures.
        if(OperatingSystemBuild()>=19041)SetWindowDisplayAffinity(Handle,0x11);
        Controls.Add(status);Controls.Add(stop);
        stop.Click+=(s,e)=>StopRecording();
        Shown+=(s,e)=>StartRecording();
        clock.Tick+=(s,e)=>{
            status.Text=Ui.Label("● Recording   ")+elapsed.Elapsed.ToString(@"mm\:ss");
            if(process!=null && process.HasExited)StopRecording();
        };
    }
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
    static int OperatingSystemBuild(){
        using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")){
            int number;
            return key!=null && Int32.TryParse(key.GetValue("CurrentBuildNumber") as string,out number)?number:0;
        }
    }
    static string EncoderFolder{get{return Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Better Screenshot","encoder-9.1");}}
    static string LocateFfmpeg(){
        string bundled=Path.Combine(EncoderFolder,"ffmpeg.exe");
        if(File.Exists(bundled))return bundled;
        var dirs=new[]{AppDomain.CurrentDomain.BaseDirectory}
            .Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator));
        foreach(var dir in dirs){
            string path=dir.Trim().Trim('"');
            if(path.Length==0 || !Path.IsPathRooted(path))continue;
            string candidate=Path.Combine(path,"ffmpeg.exe");
            if(File.Exists(candidate))return candidate;
        }
        return null;
    }
    const string EncoderUrl="https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip";
    const string EncoderSha256="b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd";
    internal static void InstallEncoder(string package,string destination){
        using(var file=File.OpenRead(package))
        using(var sha=SHA256.Create()){
            string hash=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
            if(!String.Equals(hash,EncoderSha256,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The FFmpeg archive did not match its published checksum.");
        }
        string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var zip=ZipFile.OpenRead(package)){
                var entry=zip.GetEntry("ffmpeg-9.1-essentials_build/bin/ffmpeg.exe");
                if(entry==null)throw new InvalidDataException("The FFmpeg archive has no Windows encoder.");
                entry.ExtractToFile(temp);
            }
            if(!File.Exists(destination))File.Move(temp,destination);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static async Task PrepareEncoder(){
        Directory.CreateDirectory(EncoderFolder);
        string package=Path.Combine(EncoderFolder,Guid.NewGuid().ToString("N")+".zip");
        try{
            using(var client=new WebClient()){
                await client.DownloadFileTaskAsync(new Uri(EncoderUrl),package);
            }
            await Task.Run(()=>InstallEncoder(package,Path.Combine(EncoderFolder,"ffmpeg.exe")));
        }finally{if(File.Exists(package))File.Delete(package);}
    }
    static string Quote(string path){return "\""+path+"\"";}
    static Process Run(string args,bool input){
        string encoder=LocateFfmpeg();
        if(encoder==null)throw new FileNotFoundException("FFmpeg is missing.");
        return Process.Start(new ProcessStartInfo(encoder,args){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=input,RedirectStandardError=true
        });
    }
    internal static string InputArguments(Rectangle area,Point origin){
        return String.Format(System.Globalization.CultureInfo.InvariantCulture,
            "-f gdigrab -framerate 30 -offset_x {0} -offset_y {1} -video_size {2}x{3} -i desktop",
            area.X-origin.X,area.Y-origin.Y,area.Width,area.Height);
    }
    static string LocateMicrophone(){
        using(var probe=Run("-hide_banner -list_devices true -f dshow -i dummy",false)){
            var output=probe.StandardError.ReadToEndAsync();
            if(!probe.WaitForExit(5000)){probe.Kill();throw new TimeoutException("Microphone detection timed out.");}
            var audio=System.Text.RegularExpressions.Regex.Match(output.Result,"\"([^\"\\r\\n]+)\" \\(audio\\)");
            if(!audio.Success)throw new InvalidOperationException("FFmpeg did not find a DirectShow audio input.");
            return audio.Groups[1].Value;
        }
    }
    async void StartRecording(){
        try{
            if(LocateFfmpeg()==null){
                status.Text=Ui.Label("Downloading FFmpeg…");
                stop.Enabled=false;
                await PrepareEncoder();
                if(IsDisposed)return;
                stop.Enabled=true;
            }
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Better Screenshot","Recordings");
            Directory.CreateDirectory(folder);
            video=Path.Combine(folder,"Recording-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".mp4");
            var arguments=InputArguments(area,Screen.PrimaryScreen.Bounds.Location);
            if(microphone){
                string device=await Task.Run(()=>LocateMicrophone());
                if(IsDisposed)return;
                arguments+=" -thread_queue_size 512 -f dshow -i "+Quote("audio="+device)+" -c:a aac";
            }
            process=Run("-hide_banner -loglevel error "+arguments+
                " -vf pad=ceil(iw/2)*2:ceil(ih/2)*2 -c:v libx264 -preset ultrafast -pix_fmt yuv420p -movflags +faststart "+Quote(video),true);
            errors=process.StandardError.ReadToEndAsync();
            elapsed.Start();
            clock.Start();
        }catch(Exception ex){
            if(IsDisposed)return;
            MessageBox.Show(this,ex.Message,Text);
            quitting=true;
            Close();
        }
    }
    async void StopRecording(){
        if(stopping || process==null)return;
        stopping=true;
        clock.Stop();
        stop.Enabled=false;
        status.Text=Ui.Label("Finishing…");
        try{
            if(!process.HasExited){
                try{process.StandardInput.WriteLine("q");process.StandardInput.Flush();}
                catch(IOException){}
            }
            if(!await Task.Run(()=>process.WaitForExit(12000))){
                if(!process.HasExited)process.Kill();
                throw new TimeoutException("The recording did not finish in time.");
            }
            string error=await errors;
            if(process.ExitCode!=0 || !File.Exists(video) || new FileInfo(video).Length==0)
                throw new InvalidOperationException(String.IsNullOrWhiteSpace(error)?"No video was recorded.":error.Trim());
            bool copied;
            try{CopyFile(video);copied=true;}catch(ExternalException){copied=false;}
            Hide();
            using(var result=new Form{Text=Ui.Label("Recording complete"),Width=470,Height=136,
                FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterScreen,MaximizeBox=false,MinimizeBox=false}){
                var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=42,Padding=new Padding(8)};
                var play=new Button{Text=Ui.Label("Play"),AutoSize=true};
                var copy=new Button{Text=Ui.Label("Copy file"),AutoSize=true};
                var gif=new Button{Text=Ui.Label("Save GIF…"),AutoSize=true};
                play.Click+=(s,e)=>TryAction(result,()=>Process.Start(new ProcessStartInfo(video){UseShellExecute=true}));
                copy.Click+=(s,e)=>TryAction(result,()=>CopyFile(video));
                gif.Click+=async(s,e)=>{
                    using(var dialog=new SaveFileDialog{Filter="GIF image|*.gif",FileName="Recording.gif"}){
                        if(dialog.ShowDialog(result)!=DialogResult.OK)return;
                        gif.Enabled=false;
                        try{await Task.Run(()=>ExportGif(video,dialog.FileName));}
                        catch(Exception ex){MessageBox.Show(result,ex.Message,result.Text);}
                        finally{gif.Enabled=true;}
                    }
                };
                actions.Controls.AddRange(new Control[]{play,copy,gif});
                result.Controls.Add(new Label{Dock=DockStyle.Fill,Text=copied?Ui.Label("MP4 saved and copied as a file."):Ui.Label("MP4 saved. Click Copy file to put it on the clipboard."),Padding=new Padding(12)});
                result.Controls.Add(actions);
                result.ShowDialog();
            }
        }catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
        finally{
            quitting=true;
            Close();
        }
    }
    static void CopyFile(string path){
        var paths=new System.Collections.Specialized.StringCollection();
        paths.Add(path);Clipboard.SetFileDropList(paths);
    }
    static void TryAction(Form owner,Action action){
        try{action();}catch(Exception ex){MessageBox.Show(owner,ex.Message,owner.Text);}
    }
    static void ExportGif(string source,string output){
        string temp=Path.Combine(Path.GetDirectoryName(output),Guid.NewGuid().ToString("N")+".gif");
        try{
            using(var child=Run("-hide_banner -loglevel error -i "+Quote(source)+
                " -vf fps=10,scale=640:-1:flags=lanczos -loop 0 "+Quote(temp),false)){
                var error=child.StandardError.ReadToEnd();
                child.WaitForExit();
                if(child.ExitCode!=0)throw new InvalidOperationException(error.Trim());
            }
            if(File.Exists(output))File.Replace(temp,output,null);
            else File.Move(temp,output);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        if(!quitting && process!=null && e.CloseReason==CloseReason.UserClosing){
            e.Cancel=true;BeginInvoke((Action)StopRecording);
        }
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing){
        if(disposing){
            clock.Dispose();
            if(process!=null){
                try{if(!process.HasExited)process.Kill();}
                catch(InvalidOperationException){}
                finally{process.Dispose();}
            }
        }
        base.Dispose(disposing);
    }
}

internal sealed class Picker : Form {
    [StructLayout(LayoutKind.Sequential)] struct RECT {internal int left,top,right,bottom;}
    delegate bool EnumProc(IntPtr hwnd,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out RECT rect);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out RECT rect,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int GetCloaked(IntPtr hwnd,int attr,out int value,int size);
    readonly Bitmap desktop,dimmed;
    readonly Rectangle screen;
    readonly List<Rectangle> windows=new List<Rectangle>();
    Point start;
    bool drag;
    int mode;
    internal int Purpose{get;private set;}
    internal bool Microphone{get;private set;}
    readonly bool dark=SettingsWindow.Read("Screenshot","Dark",0,1)==1;
    internal Rectangle Selection{get;private set;}
    static readonly Lazy<Cursor> captureCrosshair=new Lazy<Cursor>(() => {
        using(var resource=typeof(Picker).Assembly.GetManifestResourceStream("CaptureCrosshair.cur"))
            return new Cursor(resource);
    });
    internal static Cursor CaptureCrosshair { get { return captureCrosshair.Value; } }

    internal Picker(Bitmap desktop,Rectangle screen) {
        this.desktop=desktop;this.screen=screen;
        dimmed=new Bitmap(desktop);
        using(var g=Graphics.FromImage(dimmed))
        using(var brush=new SolidBrush(Color.FromArgb(115,0,0,0)))
            g.FillRectangle(brush,0,0,dimmed.Width,dimmed.Height);
        EnumWindows((hwnd,data)=>{
            if(!IsWindowVisible(hwnd)||GetWindowTextLength(hwnd)==0)return true;
            int cloaked; if(GetCloaked(hwnd,14,out cloaked,4)==0 && cloaked!=0)return true;
            RECT r;
            if(DwmGetWindowAttribute(hwnd,9,out r,16)!=0 && !GetWindowRect(hwnd,out r))return true;
            var bounds=Rectangle.Intersect(screen,Rectangle.FromLTRB(r.left,r.top,r.right,r.bottom));
            if(bounds.Width>20 && bounds.Height>20)windows.Add(bounds);
            return true;
        },IntPtr.Zero);
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;TopMost=true;Bounds=screen;KeyPreview=true;DoubleBuffered=true;Cursor=CaptureCrosshair;
    }
    Rectangle Local(Rectangle rect) {rect.Offset(-screen.X,-screen.Y);return Rectangle.Intersect(ClientRectangle,rect);}
    static Rectangle Between(Point a,Point b){return Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));}
    Rectangle previousToolbar;
    Rectangle SelectionPaintBounds(Rectangle selection){
        if(selection.Width<2||selection.Height<2)return Rectangle.Empty;
        var bounds=Rectangle.Inflate(selection,3,3);
        if(mode==0){
            var badge=new Rectangle(selection.X,Math.Max(0,selection.Y-24),96,20);
            bounds=Rectangle.Union(bounds,badge);
        }
        return bounds;
    }
    void UpdateSelection(Point p){
        var old=Selection;
        var toolbar=drag?Rectangle.Empty:ToolbarBounds(p);
        if(mode==0){if(drag)Selection=Rectangle.Intersect(ClientRectangle,Between(start,p));}
        else {
            var global=new Point(p.X+screen.X,p.Y+screen.Y);
            if(mode==1)Selection=Local(windows.FirstOrDefault(x=>x.Contains(global)));
            else Selection=Local(Screen.FromPoint(global).Bounds);
        }
        if(old!=Selection){
            if(!old.IsEmpty)Invalidate(SelectionPaintBounds(old));
            if(!Selection.IsEmpty)Invalidate(SelectionPaintBounds(Selection));
        }
        if(toolbar!=previousToolbar){
            if(!previousToolbar.IsEmpty)Invalidate(previousToolbar);
            if(!toolbar.IsEmpty)Invalidate(toolbar);
        }
        previousToolbar=toolbar;
    }
    static readonly string[] PurposeLabels={"Screenshot","Text","Record"};
    const int PurposeWidth=72;
    static readonly string[] ModeLabels={"Area","Window","Screen"};
    static readonly int[] ModeWidths={56,49,50};

    Rectangle ToolbarBounds(Point pointer) {
        var monitor=Local(Screen.FromPoint(new Point(pointer.X+screen.X,pointer.Y+screen.Y)).Bounds);
        if(monitor.IsEmpty)monitor=ClientRectangle;
        int width=Purpose==2?558:500;
        return new Rectangle(monitor.X+(monitor.Width-width)/2,monitor.Y+68,width,40);
    }

    static void FillRounded(Graphics graphics, Rectangle bounds, int radius, Color color) {
        int diameter=radius*2;
        using(var path=new System.Drawing.Drawing2D.GraphicsPath())
        using(var brush=new SolidBrush(color)) {
            path.AddArc(bounds.Left,bounds.Top,diameter,diameter,180,90);
            path.AddArc(bounds.Right-diameter,bounds.Top,diameter,diameter,270,90);
            path.AddArc(bounds.Right-diameter,bounds.Bottom-diameter,diameter,diameter,0,90);
            path.AddArc(bounds.Left,bounds.Bottom-diameter,diameter,diameter,90,90);
            path.CloseFigure();
            graphics.FillPath(brush,path);
        }
    }

    Rectangle ModeBounds(Rectangle toolbar, int index) {
        int left=toolbar.X+240;
        for(int i=0;i<index;i++)left+=ModeWidths[i];
        return new Rectangle(left,toolbar.Y+10,ModeWidths[index],20);
    }

    static Rectangle PurposeBounds(Rectangle toolbar,int index) {
        return new Rectangle(toolbar.X+12+PurposeWidth*index,toolbar.Y+10,PurposeWidth,20);
    }
    static Rectangle MicBounds(Rectangle toolbar){
        return new Rectangle(toolbar.X+407,toolbar.Y+10,47,20);
    }
    void ChangeMode(int value, Point pointer) {
        mode=value;
        Selection=Rectangle.Empty;
        UpdateSelection(pointer);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) {
        var graphics=e.Graphics;
        var dirty=Rectangle.Intersect(e.ClipRectangle,new Rectangle(Point.Empty,dimmed.Size));
        graphics.DrawImage(dimmed,dirty,dirty,GraphicsUnit.Pixel);
        graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if(Selection.Width>1 && Selection.Height>1){
            var clear=Rectangle.Intersect(dirty,Selection);
            if(!clear.IsEmpty)graphics.DrawImage(desktop,clear,clear,GraphicsUnit.Pixel);
            using(var pen=new Pen(Purpose==1?Color.LimeGreen:Purpose==2?Color.Tomato:Color.FromArgb(0,122,255),2))
                graphics.DrawRectangle(pen,Selection.X+1,Selection.Y+1,Selection.Width-2,Selection.Height-2);
            if(mode==0){
                string size=String.Format("{0} × {1}",Selection.Width,Selection.Height);
                var badge=new Rectangle(Selection.X,Math.Max(0,Selection.Y-24),size.Length*7+12,18);
                FillRounded(graphics,badge,5,Color.FromArgb(179,0,0,0));
                using(var digits=new Font("Consolas",11,FontStyle.Regular,GraphicsUnit.Pixel))
                    TextRenderer.DrawText(graphics,size,digits,badge,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
        }
        if(drag)return;
        var toolbar=ToolbarBounds(PointToClient(Cursor.Position));
        previousToolbar=toolbar;
        FillRounded(graphics,toolbar,12,dark?Color.FromArgb(239,33,36,37):Color.FromArgb(210,172,198,211));
        FillRounded(graphics,new Rectangle(toolbar.X+240,toolbar.Y+10,155,20),5,dark?Color.FromArgb(58,62,65):Color.FromArgb(34,70,119,145));
        FillRounded(graphics,new Rectangle(toolbar.X+12,toolbar.Y+10,PurposeWidth*3,20),5,
            dark?Color.FromArgb(58,62,65):Color.FromArgb(34,70,119,145));
        using(var modeFont=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var hintFont=new Font("Segoe UI",11,FontStyle.Regular,GraphicsUnit.Pixel)){
            var alignment=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding;
            for(int i=0;i<PurposeLabels.Length;i++){
                var button=PurposeBounds(toolbar,i);
                if(i==Purpose)FillRounded(graphics,button,5,dark?Color.FromArgb(110,115,121):Color.FromArgb(39,81,101));
                TextRenderer.DrawText(graphics,Ui.Label(PurposeLabels[i]),modeFont,button,
                    i==Purpose||dark?Color.White:Color.FromArgb(15,35,47),alignment);
            }
            for(int i=0;i<ModeLabels.Length;i++){
                var button=ModeBounds(toolbar,i);
                if(i==mode)FillRounded(graphics,button,5,dark?Color.FromArgb(110,115,121):Color.FromArgb(39,81,101));
                TextRenderer.DrawText(graphics,Ui.Label(ModeLabels[i]),modeFont,button,i==mode||dark?Color.White:Color.FromArgb(15,35,47),alignment);
            }
            if(Purpose==2){
                var mic=MicBounds(toolbar);
                FillRounded(graphics,mic,5,Microphone?(dark?Color.DimGray:Color.FromArgb(39,81,101)):
                    (dark?Color.FromArgb(58,62,65):Color.FromArgb(34,70,119,145)));
                TextRenderer.DrawText(graphics,Microphone?Ui.Label("Mic on"):Ui.Label("Mic off"),hintFont,mic,
                    Microphone||dark?Color.White:Color.FromArgb(15,35,47),alignment);
            }
            var hint=new Rectangle(toolbar.Right-91,toolbar.Y,82,toolbar.Height);
            TextRenderer.DrawText(graphics,Ui.Label("Esc — cancel"),hintFont,hint,dark?Color.Silver:Color.FromArgb(26,45,56),alignment);
        }
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left)return;
        var toolbar=ToolbarBounds(e.Location);
        if(toolbar.Contains(e.Location)){
            if(Purpose==2 && MicBounds(toolbar).Contains(e.Location)){
                Microphone=!Microphone;Invalidate();return;
            }
            for(int i=0;i<PurposeLabels.Length;i++){
                if(PurposeBounds(toolbar,i).Contains(e.Location)){
                    Purpose=i;Invalidate();return;
                }
            }
            for(int i=0;i<ModeLabels.Length;i++){
                if(ModeBounds(toolbar,i).Contains(e.Location)){
                    ChangeMode(i,e.Location);
                    break;
                }
            }
            return;
        }
        if(mode!=0){UpdateSelection(e.Location);if(Selection.Width>1){DialogResult=DialogResult.OK;Close();}return;}
        start=e.Location;drag=true;Capture=true;UpdateSelection(e.Location);
    }
    protected override void OnMouseMove(MouseEventArgs e){
        Cursor=!drag && ToolbarBounds(e.Location).Contains(e.Location)?Cursors.Default:CaptureCrosshair;
        UpdateSelection(e.Location);
    }
    protected override void OnMouseUp(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left||!drag)return;
        UpdateSelection(e.Location);drag=false;Capture=false;
        if(Selection.Width>1&&Selection.Height>1){DialogResult=DialogResult.OK;Close();}
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.Escape){DialogResult=DialogResult.Cancel;Close();return true;}
        if(key==Keys.T||key==Keys.R||key==Keys.S){
            if(!drag){Purpose=key==Keys.T?1:key==Keys.R?2:0;Invalidate();}
            return true;
        }
        if(key==Keys.D1||key==Keys.D2||key==Keys.D3||key==Keys.A||key==Keys.W){
            if(!drag)ChangeMode(key==Keys.A||key==Keys.D1?0:key==Keys.W||key==Keys.D2?1:2,PointToClient(Cursor.Position));
            return true;
        }
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void Dispose(bool disposing){
        if(disposing)dimmed.Dispose();
        base.Dispose(disposing);
    }

}

internal sealed class Preview : Form {
    readonly Bitmap image;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    bool hover;
    internal Preview(Bitmap image){
        this.image=image;
        Text="Better Screenshot";FormBorderStyle=FormBorderStyle.None;TopMost=true;ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;DoubleBuffered=true;Cursor=Cursors.Hand;
        Width=240;Height=150;BackColor=Color.FromArgb(33,33,33);
        using(var path=Editor.Round(ClientRectangle,8))Region=new Region(path);
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        int corner=SettingsWindow.Read("Screenshot","Corner",1,3);
        Location=new Point(corner%2==0?area.Left+12:area.Right-Width-12,corner<2?area.Bottom-Height-12:area.Top+12);
        timer.Interval=new[]{3000,6000,10000,15000}[SettingsWindow.Read("Screenshot","Duration",1,3)];
        timer.Tick+=(s,e)=>Close();
        Shown+=(s,e)=>{if(!hover)timer.Start();};
        MouseEnter+=(s,e)=>{hover=true;timer.Stop();Invalidate();};
        MouseLeave+=(s,e)=>{hover=false;timer.Start();Invalidate();};
        MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left){new Editor(new Bitmap(image)).Show();Close();}};
    }
    protected override void OnPaint(PaintEventArgs e) {
        float scale=Math.Max((float)Width/image.Width,(float)Height/image.Height);
        float width=image.Width*scale,height=image.Height*scale;
        e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
        e.Graphics.DrawImage(image,(Width-width)/2,(Height-height)/2,width,height);
        var footer=new Rectangle(0,Height-21,Width,21);
        using(var fill=new SolidBrush(Color.FromArgb(150,0,0,0)))e.Graphics.FillRectangle(fill,footer);
        TextRenderer.DrawText(e.Graphics,hover?Ui.Label("Click to edit"):Ui.Label("✓ Copied"),Font,footer,Color.White,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override void Dispose(bool disposing){if(disposing){timer.Dispose();image.Dispose();}base.Dispose(disposing);}
}

internal sealed class Annotation {
    internal string Tool,Text;
    internal Color Ink=Color.OrangeRed;
    internal float Stroke=5;
    internal float TextSize=18;
    internal int Number;
    internal Annotation Original;
    internal Rectangle Region(Bitmap image){
        var a=Points[0];var b=Points[Points.Count-1];
        return Rectangle.Intersect(new Rectangle(Point.Empty,image.Size),
            Rectangle.FromLTRB((int)Math.Floor(Math.Min(a.X,b.X)),(int)Math.Floor(Math.Min(a.Y,b.Y)),
                (int)Math.Ceiling(Math.Max(a.X,b.X)),(int)Math.Ceiling(Math.Max(a.Y,b.Y))));
    }
    internal readonly List<PointF> Points=new List<PointF>();
    internal Annotation Shift(PointF delta){
        var shifted=new Annotation{Tool=Tool,Text=Text,Ink=Ink,Stroke=Stroke,TextSize=TextSize,Number=Number};
        foreach(var point in Points)shifted.Points.Add(new PointF(point.X+delta.X,point.Y+delta.Y));
        return shifted;
    }
    internal Font TextFont(float scale){
        return new Font("Segoe UI", Math.Max(1, TextSize * scale), FontStyle.Bold, GraphicsUnit.Pixel);
    }
    static StringFormat TextFormat(){
        var format = StringFormat.GenericTypographic;
        format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
        return format;
    }
    internal static SizeF MeasureText(Graphics graphics, string text, Font font){
        using(var format = TextFormat())
            return graphics.MeasureString(text, font, PointF.Empty, format);
    }
    internal RectangleF Bounds(Graphics graphics){
        var point=Points[0];
        if(Tool=="Step")return new RectangleF(point.X-13,point.Y-13,26,26);
        if(Tool=="Text"){
            using(var font=TextFont(1))
                return new RectangleF(point, MeasureText(graphics, Text, font));
        }
        var bounds=RectangleF.FromLTRB(Points.Min(p=>p.X),Points.Min(p=>p.Y),Points.Max(p=>p.X),Points.Max(p=>p.Y));
        bounds.Inflate(Math.Max(4,Stroke),Math.Max(4,Stroke));
        return bounds;
    }
    internal bool Hit(PointF point,Graphics graphics){
        if(!Bounds(graphics).Contains(point))return false;
        if(Tool!="Pen" && Tool!="Highlighter" && Tool!="Line" && Tool!="Arrow")return true;
        float tolerance=Math.Max(6,Tool=="Highlighter"?Stroke*1.5f:Stroke);
        for(int i=1;i<Points.Count;i++){
            var a=Points[i-1];var b=Points[i];
            float dx=b.X-a.X,dy=b.Y-a.Y,length=dx*dx+dy*dy;
            float t=length==0?0:Math.Max(0,Math.Min(1,((point.X-a.X)*dx+(point.Y-a.Y)*dy)/length));
            float x=point.X-a.X-t*dx,y=point.Y-a.Y-t*dy;
            if(x*x+y*y<=tolerance*tolerance)return true;
        }
        return false;
    }
    internal void Draw(Graphics g,Bitmap source){
        if(Points.Count==0)return;
        var a=Points[0];var b=Points[Points.Count-1];
        if(Tool=="Crop")return;
        if(Tool=="Text"){
            using(var font = TextFont(1))
            using(var brush = new SolidBrush(Ink))
            using(var format = TextFormat())
                g.DrawString(Text, font, brush, a, format);
            return;
        }
        if(Tool=="Mosaic"){
            var box=Region(source);
            if(box.Width<2||box.Height<2)return;
            const int block=9;
            int width=(box.Width+block-1)/block,height=(box.Height+block-1)/block;
            using(var tiny=new Bitmap(width,height,PixelFormat.Format32bppPArgb))
            using(var sampler=Graphics.FromImage(tiny))
            using(var edges=new ImageAttributes()){
                edges.SetWrapMode(WrapMode.TileFlipXY);
                sampler.InterpolationMode=InterpolationMode.HighQualityBicubic;
                sampler.PixelOffsetMode=PixelOffsetMode.Half;
                sampler.DrawImage(source,new Rectangle(0,0,width,height),box.X,box.Y,box.Width,box.Height,GraphicsUnit.Pixel,edges);
                var state=g.Save();
                g.SetClip(box,CombineMode.Intersect);
                g.InterpolationMode=InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.DrawImage(tiny,box,new Rectangle(0,0,width,height),GraphicsUnit.Pixel);
                g.Restore(state);
            }
            return;
        }
        using(var pen=new Pen(Ink,Stroke){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
            if((Tool=="Pen" || Tool=="Highlighter") && Points.Count>1){
                if(Tool=="Highlighter"){pen.Color=Color.FromArgb(115,Ink);pen.Width=Stroke*3;}
                if(Points.Count==2)g.DrawLine(pen,Points[0],Points[1]);
                else g.DrawCurve(pen,Points.ToArray(),0.35f);
            }
            if(Tool=="Line" && a!=b)g.DrawLine(pen,a,b);
            if(Tool=="Oval")g.DrawEllipse(pen,Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
            if(Tool=="Step"){
                using(var brush=new SolidBrush(Ink))g.FillEllipse(brush,a.X-13,a.Y-13,26,26);
                using(var font=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
                using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                    g.DrawString(Number.ToString(),font,Brushes.White,new RectangleF(a.X-13,a.Y-13,26,26),format);
            }
            if(Tool=="Rectangle")g.DrawRectangle(pen,Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
            if(Tool=="Arrow" && a!=b){using(var cap=new AdjustableArrowCap(4,5)){pen.CustomEndCap=cap;g.DrawLine(pen,a,b);}}
        }
    }
}

internal sealed class Editor : Form {
    readonly Bitmap image;
    readonly bool dark=SettingsWindow.Read("Screenshot","Dark",0,1)==1;
    Color ToolbarSurface{get{return dark?Color.FromArgb(44,48,50):Color.FromArgb(237,238,240);}}
    Color ToolbarInk{get{return dark?Color.Gainsboro:Color.FromArgb(61,62,65);}}
    Color ButtonSurface{get{return dark?Color.FromArgb(72,75,78):Color.FromArgb(227,228,231);}}
    readonly List<Annotation> annotations=new List<Annotation>();
    sealed class Edit {
        internal readonly Action Apply,Revert;
        internal Edit(Action apply,Action revert){Apply=apply;Revert=revert;}
    }
    readonly Stack<Edit> undo=new Stack<Edit>(),redo=new Stack<Edit>();
    readonly ToolTip tips=new ToolTip();
    readonly Panel canvas=new CanvasPanel();
    string tool="Pen";
    bool straighten=true;
    Color ink=Color.OrangeRed;
    float stroke=5;
    InlineTextBox textInput;
    Annotation textDraft, editedText;
    readonly List<Button> toolButtons=new List<Button>();
    Annotation active,selected,moveStart;
    Bitmap canvasBase;
    Rectangle cachedViewport;
    Size cachedSize;
    PointF mouseStart;
    internal Editor(Bitmap image){
        this.image=image;Icon=Native.AppIcon;Text=Ui.Label("Screenshot Editor");Width=986;Height=900;KeyPreview=true;
        FormBorderStyle=FormBorderStyle.Sizable;
        BackColor=Color.FromArgb(33,33,33);
        StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",9);MinimumSize=new Size(650,390);
        var header=new Panel{Dock=DockStyle.Top,Height=70,BackColor=ToolbarSurface};
        var tools=new FlowLayoutPanel{Dock=DockStyle.Fill,Height=31,Padding=new Padding(10,3,0,0),WrapContents=false};
        var actions=new FlowLayoutPanel{Dock=DockStyle.Right,Width=Ui.Russian?240:208,Height=34,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,3,6,0),WrapContents=false};
        actions.Controls.Add(ToolButton(Ui.Label("Copy"),Copy,true));
        actions.Controls.Add(ToolButton(Ui.Label("Save…"),Save,false));
        actions.Controls.Add(IconButton("↪","Redo",Redo));
        actions.Controls.Add(IconButton("↶","Undo",Undo));
        foreach(var entry in new[]{"↖|Pointer","✎|Pen","▱|Highlighter","╱|Line","↗|Arrow","□|Rectangle","○|Oval","Aa|Text","①|Step","▦|Mosaic","⌗|Crop"}){
            var parts=entry.Split('|');
            string current=parts[1];
            var button=IconButton(parts[0],current,()=>{
                EndText();
                tool=current;
                canvas.Cursor=tool=="Text"?Cursors.IBeam:Cursors.Default;
                UpdateToolButtons();
            });
            button.Tag=current;
            toolButtons.Add(button);tools.Controls.Add(button);
        }
        UpdateToolButtons();
        var palette=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=34,Padding=new Padding(15,5,0,0),WrapContents=false};
        foreach(var color in new[]{Color.FromArgb(255,59,48),Color.DarkOrange,Color.Gold,Color.LimeGreen,
                                  Color.FromArgb(0,122,255),Color.Black,Color.White}){
            Color current=color;
            palette.Controls.Add(ColorButton(color,color.Name,()=>{ink=current;palette.Invalidate(true);},16,14));
        }
        Button custom=null;
        custom=ToolButton(" ",()=>{
            using(var dialog=new ColorDialog{Color=ink,FullOpen=true})
                if(dialog.ShowDialog(this)==DialogResult.OK){ink=dialog.Color;custom.Invalidate();}
        },false);
        custom.Width=31;custom.Margin=new Padding(0,0,13,0);custom.AccessibleName="Custom color";
        custom.Paint+=(sender,e)=>{
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var shapePath=Round(new Rectangle(2,2,26,17),5))
                using(var brush=new SolidBrush(ink))e.Graphics.FillPath(brush,shapePath);
        };
        palette.Controls.Add(custom);
        foreach(var width in new[]{2,5,9}){
            int selectedWidth=width;
            var weight=ToolButton(width==2?Ui.Label("Thin"):width==5?Ui.Label("Medium"):Ui.Label("Thick"),()=>{
                stroke=selectedWidth;
                foreach(var c in palette.Controls.OfType<Button>()) if(c.Tag is int)c.Invalidate();
            },false);
            weight.Margin=new Padding(0);weight.Tag=selectedWidth;
            weight.Paint+=(sender,e)=>PaintPill(weight,e.Graphics,stroke==selectedWidth?(dark?Color.DimGray:Color.White):ButtonSurface);
            palette.Controls.Add(weight);
        }
        var shape=new CheckBox{Text=Ui.Label("Straighten shapes"),AutoSize=true,Checked=true,Margin=new Padding(14,3,7,0),
            ForeColor=ToolbarInk};
        shape.CheckedChanged+=(sender,e)=>straighten=shape.Checked;
        palette.Controls.Add(shape);
        palette.Controls.Add(new Label{Text=Ui.Label("Shift — straight angles / square"),AutoSize=true,ForeColor=dark?Color.Silver:Color.DimGray,Margin=new Padding(4,5,0,0)});
        var topRow=new Panel{Dock=DockStyle.Fill};topRow.Controls.Add(tools);topRow.Controls.Add(actions);
        header.Controls.Add(topRow);header.Controls.Add(palette);
        canvas.Dock=DockStyle.Fill;canvas.BackColor=Color.FromArgb(32,32,32);
        canvas.Paint+=(s,e)=>{
            var rect=ImageRect();
            var viewport=Viewport(image,annotations);
            if(rect.Width<=0 || rect.Height<=0)return;
            PaintImageBase(e.Graphics,rect,viewport);
            var state=e.Graphics.Save();
            e.Graphics.SetClip(rect);
            e.Graphics.TranslateTransform(rect.X,rect.Y);
            e.Graphics.ScaleTransform(rect.Width/viewport.Width,rect.Height/viewport.Height);
            e.Graphics.TranslateTransform(-viewport.X,-viewport.Y);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            foreach(var op in annotations)if(op!=editedText)op.Draw(e.Graphics,image);
            if(selected!=null){
                var outline=selected.Bounds(e.Graphics);
                using(var pen=new Pen(Color.DeepSkyBlue,1.5f){DashStyle=DashStyle.Dash})
                    e.Graphics.DrawRectangle(pen,outline.X,outline.Y,outline.Width,outline.Height);
            }
            if(active!=null){
                if(active.Tool=="Crop"){
                    using(var outline=new Pen(Color.DeepSkyBlue,2){DashStyle=DashStyle.Dash})
                        e.Graphics.DrawRectangle(outline,active.Region(image));
                }else active.Draw(e.Graphics,image);
            }
            e.Graphics.Restore(state);
        };
        canvas.Resize+=(s,e)=>{LayoutText();canvas.Invalidate();};
        canvas.MouseDown+=(s,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            EndText();
            canvas.Focus();
            if(!ImageRect().Contains(e.Location))return;
            mouseStart=ImagePoint(e.Location);
            if(tool=="Pointer"){
                selected=HitAnnotation(mouseStart, false);
                if(e.Clicks==2 && selected!=null && selected.Tool=="Text"){
                    BeginText(mouseStart, selected);
                    return;
                }
                moveStart=selected;
                canvas.Capture=selected!=null;
                canvas.Invalidate();
                return;
            }
            selected=null;
            if(tool=="Step"){
                var op=new Annotation{Tool=tool,Ink=ink,Number=annotations.Count(x=>x.Tool=="Step")+1};
                op.Points.Add(ImagePoint(e.Location));AddAnnotation(op);return;
            }
            if(tool=="Text"){
                BeginText(mouseStart, HitAnnotation(mouseStart, true));
                return;
            }
            active=new Annotation{Tool=tool,Ink=ink,Stroke=stroke};active.Points.Add(ImagePoint(e.Location));canvas.Capture=true;
        };
        canvas.MouseMove+=(s,e)=>{
            if(moveStart!=null){
                var point=ImagePoint(e.Location);
                int index=annotations.IndexOf(selected);
                var delta=new PointF(point.X-mouseStart.X,point.Y-mouseStart.Y);
                selected=delta.IsEmpty?moveStart:moveStart.Shift(delta);
                annotations[index]=selected;
                canvas.Invalidate();
                return;
            }
            if(active==null)return;
            var p=Constrain(active,ImagePoint(e.Location));
            var last=active.Points[active.Points.Count-1];
            if(p==last)return;
            bool freehand=active.Tool=="Pen"||active.Tool=="Highlighter";
            if(freehand){
                // Moving the curve's last point affects the last two segments.
                var tail=active.Points.Skip(Math.Max(0,active.Points.Count-3)).Concat(new[]{p});
                InvalidateStrokeTail(tail,active.Stroke*(active.Tool=="Highlighter"?3:1));
                active.Points.Add(p);
            }else{
                if(active.Points.Count>1)active.Points[1]=p;
                else active.Points.Add(p);
                canvas.Invalidate();
            }
        };
        canvas.MouseUp+=(s,e)=>{
            if(moveStart!=null){
                var before=moveStart;var after=selected;
                moveStart=null;
                canvas.Capture=false;
                if(before!=after){
                    int index=annotations.IndexOf(after);
                    Commit(new Edit(()=>annotations[index]=after,()=>annotations[index]=before));
                }
                return;
            }
            if(active==null)return;
            active.Points.Add(Constrain(active,ImagePoint(e.Location)));
            if((active.Tool!="Crop" && active.Tool!="Mosaic") || (active.Region(image).Width>1 && active.Region(image).Height>1)){
                var snapped=straighten&&active.Tool=="Pen"?Straighten(active):null;
                AddAnnotation(snapped??active);
            }
            active=null;canvas.Capture=false;canvas.Invalidate();
        };
        Controls.Add(canvas);Controls.Add(header);
    }
    internal static GraphicsPath Round(Rectangle r,int radius) {
        var path=new GraphicsPath();
        int d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
        if(d<=1){path.AddRectangle(r);return path;}
        path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    Button ColorButton(Color color,string label,Action action,int size,int gap){
        var b=new Button{Width=size,Height=size,BackColor=ToolbarSurface,FlatStyle=FlatStyle.Flat,
            Margin=new Padding(0,0,gap,0),AccessibleName=label};
        b.FlatAppearance.BorderSize=0;
        b.Paint+=(sender,e)=>{e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var fill=new SolidBrush(color))e.Graphics.FillEllipse(fill,1,1,size-2,size-2);if(color==Color.White)e.Graphics.DrawEllipse(Pens.LightGray,1,1,size-2,size-2);};
        b.Click+=(sender,e)=>action();tips.SetToolTip(b,label);return b;
    }
    Button IconButton(string glyph,string label,Action action){
        var button=ToolButton(glyph,action,false);button.Width=25;
        button.AccessibleName=label;tips.SetToolTip(button,label);
        button.Paint+=(sender,e)=>PaintIcon(button,e.Graphics,label,glyph);
        return button;
    }
    void PaintIcon(Button button,Graphics g,string label,string glyph){
        var bounds=button.ClientRectangle;
        g.Clear(ToolbarSurface);g.SmoothingMode=SmoothingMode.AntiAlias;
        bool selected=(string)button.Tag==tool;
        bool hover=bounds.Contains(button.PointToClient(Cursor.Position));
        using(var path=Round(Rectangle.Inflate(bounds,-1,-1),6))
            using(var brush=new SolidBrush(dark?(selected||hover?ButtonSurface:ToolbarSurface):(selected?Color.FromArgb(215,218,222):hover?Color.FromArgb(224,226,229):Color.FromArgb(233,234,236))))
                g.FillPath(brush,path);
        var state=g.Save();
        g.TranslateTransform((bounds.Width-16)/2f,(bounds.Height-16)/2f);
        using(var pen=new Pen(ToolbarInk,1.25f)){
            switch(label){
                case "Pointer":g.DrawLines(pen,new[]{new Point(4,2),new Point(4,13),new Point(7,10),new Point(10,14),new Point(12,13),new Point(9,9),new Point(13,9),new Point(4,2)});break;
                case "Pen":g.DrawLines(pen,new[]{new Point(3,13),new Point(4,9),new Point(11,2),new Point(14,5),new Point(7,12),new Point(3,13)});break;
                case "Highlighter":g.DrawLines(pen,new[]{new Point(2,13),new Point(5,9),new Point(11,3),new Point(14,6),new Point(8,12),new Point(2,13)});break;
                case "Line":g.DrawLine(pen,3,13,13,3);break;
                case "Arrow":g.DrawLine(pen,3,13,13,3);g.DrawLines(pen,new[]{new Point(7,3),new Point(13,3),new Point(13,9)});break;
                case "Rectangle":g.DrawRectangle(pen,2,3,12,10);break;
                case "Oval":g.DrawEllipse(pen,2,2,12,12);break;
                case "Step":
                    g.DrawEllipse(pen,2,2,12,12);
                    g.DrawLines(pen,new[]{new Point(6,7),new Point(8,5),new Point(8,11)});
                    g.DrawLine(pen,6,11,10,11);
                    break;
                case "Mosaic":
                    g.DrawRectangle(pen,2,2,12,12);for(int i=6;i<14;i+=4){g.DrawLine(pen,i,2,i,14);g.DrawLine(pen,2,i,14,i);}break;
                case "Crop":
                    g.DrawLines(pen,new[]{new Point(5,1),new Point(5,11),new Point(15,11)});
                    g.DrawLines(pen,new[]{new Point(1,5),new Point(11,5),new Point(11,15)});break;
                case "Undo":
                case "Redo":
                    if(label=="Redo"){g.TranslateTransform(16,0);g.ScaleTransform(-1,1);}
                    g.DrawArc(pen,4,4,9,8,220,220);g.DrawLines(pen,new[]{new Point(6,2),new Point(3,5),new Point(7,6)});break;
                default:TextRenderer.DrawText(g,glyph,Font,new Rectangle(0,0,16,16),ToolbarInk,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);break;
            }
        }
        g.Restore(state);
    }
    void PaintPill(Button button,Graphics g,Color surface){
        g.Clear(ToolbarSurface);g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Round(Rectangle.Inflate(button.ClientRectangle,-1,-1),7))
            using(var fill=new SolidBrush(surface))g.FillPath(fill,path);
        TextRenderer.DrawText(g,button.Text,Font,button.ClientRectangle,button.ForeColor,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
    }
    void Commit(Edit edit){
        edit.Apply();undo.Push(edit);redo.Clear();canvas.Invalidate();
    }
    void AddAnnotation(Annotation annotation){
        int index=annotations.Count;
        var raw=annotation.Original??annotation;
        Commit(new Edit(()=>annotations.Insert(index,raw),()=>annotations.RemoveAt(index)));
        if(raw!=annotation)Commit(new Edit(()=>annotations[index]=annotation,()=>annotations[index]=raw));
    }
    void DeleteSelection(){
        if(selected==null || moveStart!=null)return;
        var annotation=selected;
        int index=annotations.IndexOf(annotation);
        selected=null;
        Commit(new Edit(()=>annotations.RemoveAt(index),()=>annotations.Insert(index,annotation)));
    }
    Button ToolButton(string label,Action action,bool primary){
        var b=new Button{Text=label,Height=23,Width=Math.Max(48,TextRenderer.MeasureText(label,Font).Width+14),AutoSize=false,FlatStyle=FlatStyle.Flat,Margin=new Padding(3,1,0,0),
            BackColor=primary?Color.FromArgb(0,113,237):ButtonSurface,
            ForeColor=primary?Color.White:ToolbarInk};
        b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>action();
        b.Paint+=(sender,e)=>PaintPill(b,e.Graphics,primary?Color.FromArgb(0,113,237):(dark?ButtonSurface:Color.White));
        return b;
    }
    void UpdateToolButtons(){
        foreach(var button in toolButtons)button.Invalidate();
    }
    sealed class CanvasPanel:Panel{
        internal CanvasPanel(){
            DoubleBuffered=true;
            SetStyle(ControlStyles.Selectable, true);
            TabStop=false;
        }
    }
    void InvalidateStrokeTail(IEnumerable<PointF> tail,float width){
        var points=tail.ToArray();
        var viewport=Viewport(image,annotations);
        var rect=ImageRect();
        float scale=rect.Width/viewport.Width;
        var bounds=RectangleF.FromLTRB(points.Min(p=>p.X),points.Min(p=>p.Y),
            points.Max(p=>p.X),points.Max(p=>p.Y));
        bounds.Offset(-viewport.X,-viewport.Y);
        bounds=new RectangleF(rect.X+bounds.X*scale,rect.Y+bounds.Y*scale,bounds.Width*scale,bounds.Height*scale);
        bounds.Inflate(4+width*scale,4+width*scale);
        canvas.Invalidate(Rectangle.Ceiling(bounds));
    }
    void PaintImageBase(Graphics graphics,RectangleF rect,Rectangle viewport){
        var size=Size.Round(rect.Size);
        if(size.Width<1||size.Height<1)return;
        if(canvasBase==null||cachedViewport!=viewport||cachedSize!=size){
            if(canvasBase!=null)canvasBase.Dispose();
            canvasBase=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
            cachedViewport=viewport;cachedSize=size;
            using(var scaled=Graphics.FromImage(canvasBase)){
                scaled.InterpolationMode=InterpolationMode.HighQualityBilinear;
                scaled.DrawImage(image,new Rectangle(Point.Empty,size),viewport,GraphicsUnit.Pixel);
            }
        }
        graphics.DrawImageUnscaled(canvasBase,(int)Math.Round(rect.X),(int)Math.Round(rect.Y));
    }
    RectangleF ImageRect(){
        var view=Viewport(image,annotations);
        float scale=Math.Max(0,Math.Min((canvas.ClientSize.Width-46f)/view.Width,(canvas.ClientSize.Height-52f)/view.Height));
        float w=view.Width*scale,h=view.Height*scale;
        return new RectangleF((canvas.ClientSize.Width-w)/2,(canvas.ClientSize.Height-h)/2,w,h);
    }
    PointF ImagePoint(Point p){
        var r=ImageRect();
        var view=Viewport(image,annotations);
        return new PointF(view.X+Math.Max(0,Math.Min(view.Width,(p.X-r.X)*view.Width/r.Width)),
                          view.Y+Math.Max(0,Math.Min(view.Height,(p.Y-r.Y)*view.Height/r.Height)));
    }
    PointF Constrain(Annotation op,PointF p){
        if((ModifierKeys&Keys.Shift)==0)return p;
        var a=op.Points[0];float dx=p.X-a.X,dy=p.Y-a.Y;
        var view=Viewport(image,annotations);
        if(op.Tool=="Rectangle"||op.Tool=="Oval"||op.Tool=="Crop"){
            float side=Math.Max(Math.Abs(dx),Math.Abs(dy));
            int sx=dx<0?-1:1,sy=dy<0?-1:1;
            side=Math.Min(side,Math.Min(sx<0?a.X-view.Left:view.Right-a.X,sy<0?a.Y-view.Top:view.Bottom-a.Y));
            return new PointF(a.X+sx*side,a.Y+sy*side);
        }
        if(op.Tool=="Line"||op.Tool=="Arrow"){
            double angle=Math.Round(Math.Atan2(dy,dx)/(Math.PI/4))*Math.PI/4;
            double length=Math.Sqrt(dx*dx+dy*dy);
            return new PointF((float)(a.X+Math.Cos(angle)*length),(float)(a.Y+Math.Sin(angle)*length));
        }
        return p;
    }
    static double Distance(PointF a,PointF b){
        double x=a.X-b.X,y=a.Y-b.Y;return Math.Sqrt(x*x+y*y);
    }
    static double Variation(double[] values){
        double mean=values.Average();
        return mean<=0?1:Math.Sqrt(values.Average(x=>(x-mean)*(x-mean)))/mean;
    }
    static Annotation Straighten(Annotation raw){
        var pts=raw.Points;if(pts.Count<4)return null;
        var first=pts[0];var last=pts[pts.Count-1];
        double length=0;for(int i=1;i<pts.Count;i++)length+=Distance(pts[i-1],pts[i]);
        if(length<24)return null;
        double chord=Distance(first,last);
        string tool=null;
        if(chord>0.65*length){
            double deviation=pts.Max(p=>Math.Abs((p.X-first.X)*(last.Y-first.Y)-(p.Y-first.Y)*(last.X-first.X))/chord);
            if(deviation<0.08*chord)tool="Line";
        }else if(chord<0.22*length){
            float left=pts.Min(p=>p.X),top=pts.Min(p=>p.Y),right=pts.Max(p=>p.X),bottom=pts.Max(p=>p.Y);
            double rx=(right-left)/2.0,ry=(bottom-top)/2.0;
            if(Math.Min(rx,ry)>8){
                double cx=left+rx,cy=top+ry;
                var shape=pts.Select(p=>new{X=Math.Abs((p.X-cx)/rx),Y=Math.Abs((p.Y-cy)/ry)}).ToArray();
                double box=Variation(shape.Select(p=>Math.Max(p.X,p.Y)).ToArray());
                double oval=Variation(shape.Select(p=>Math.Sqrt(p.X*p.X+p.Y*p.Y)).ToArray());
                if(box<0.10 && box<oval*0.78)tool="Rectangle";else if(oval<0.12)tool="Oval";
                first=new PointF(left,top);last=new PointF(right,bottom);
            }
        }
        if(tool==null)return null;
        var op=new Annotation{Tool=tool,Ink=raw.Ink,Stroke=raw.Stroke,Original=raw};
        op.Points.Add(first);op.Points.Add(last);return op;
    }
    static Rectangle Viewport(Bitmap source,IEnumerable<Annotation> ops){
        var result=new Rectangle(Point.Empty,source.Size);
        foreach(var op in ops)if(op.Tool=="Crop"){
            var clipped=Rectangle.Intersect(result,op.Region(source));
            if(clipped.Width>1&&clipped.Height>1)result=clipped;
        }
        return result;
    }
    Annotation HitAnnotation(PointF point, bool textOnly){
        var view = Viewport(image, annotations);
        float tolerance = 6 / (ImageRect().Width / view.Width);
        using(var graphics = canvas.CreateGraphics()){
            return annotations.LastOrDefault(op=>{
                if(op.Tool=="Text"){
                    var bounds = op.Bounds(graphics);
                    bounds.Inflate(tolerance, tolerance);
                    return bounds.Contains(point);
                }
                return !textOnly && op.Tool!="Crop" && op.Hit(point, graphics);
            });
        }
    }

    void BeginText(PointF point, Annotation existing){
        selected = null;
        editedText = existing;
        textDraft = existing ?? new Annotation{
            Tool = "Text", Ink = ink, TextSize = stroke==2 ? 14 : stroke==5 ? 18 : 26
        };
        if(existing==null)textDraft.Points.Add(point);

        var input = new InlineTextBox{
            Text = textDraft.Text ?? String.Empty,
            ForeColor = textDraft.Ink,
            BackColor = textDraft.Ink.GetBrightness() < 0.5f ? Color.White : Color.FromArgb(32,32,32),
            AccessibleName = Ui.Label("Annotation")
        };
        textInput = input;
        input.Finish = commit=>{
            canvas.Focus();
            EndText(commit);
        };
        input.TextChanged += (s,e)=>LayoutText();
        input.LostFocus += (s,e)=>{
            if(textInput!=input || !IsHandleCreated || Disposing)return;
            BeginInvoke((Action)(()=>{
                if(textInput==input && !input.Focused)EndText();
            }));
        };
        canvas.Controls.Add(input);
        LayoutText();
        input.Focus();
        input.Select(input.TextLength, 0);
        input.ScrollToCaret();
        canvas.Invalidate();
    }

    void LayoutText(){
        var input = textInput;
        if(input==null)return;
        var viewport = Viewport(image, annotations);
        var rect = ImageRect();
        float scale = rect.Width / viewport.Width;
        if(scale<=0)return;
        var origin = textDraft.Points[0];
        int x = (int)Math.Round(rect.X + (origin.X - viewport.X) * scale);
        int y = (int)Math.Round(rect.Y + (origin.Y - viewport.Y) * scale);
        float fontSize = Math.Max(1, textDraft.TextSize * scale);
        if(input.OwnedFont==null || input.OwnedFont.Size!=fontSize){
            var previous = input.OwnedFont;
            input.OwnedFont = textDraft.TextFont(scale);
            input.Font = input.OwnedFont;
            if(previous!=null)previous.Dispose();
        }
        using(var graphics = input.CreateGraphics()){
            var size = Annotation.MeasureText(graphics, input.Text, input.Font);
            int width = Math.Max(140, (int)Math.Ceiling(size.Width) + 24);
            int height = Math.Max(1, input.GetLineFromCharIndex(input.TextLength)+1) * input.Font.Height + 4;
            input.SetBounds(x, y, Math.Min(width, Math.Max(1, canvas.ClientSize.Width-x)),
                Math.Min(height, Math.Max(1, canvas.ClientSize.Height-y)));
        }
    }

    void EndText(bool commit = true){
        var input = textInput;
        if(input==null)return;
        var value = input.Text;
        var existing = editedText;
        var draft = textDraft;
        textInput = null;
        editedText = textDraft = null;
        input.Dispose();
        canvas.Invalidate();
        if(!commit)return;
        if(existing==null){
            if(value.Length==0)return;
            draft.Text = value;
            AddAnnotation(draft);
            return;
        }
        if(value==existing.Text)return;
        int index = annotations.IndexOf(existing);
        if(value.Length==0){
            Commit(new Edit(()=>annotations.RemoveAt(index), ()=>annotations.Insert(index, existing)));
        }else{
            var updated = existing.Shift(PointF.Empty);
            updated.Text = value;
            Commit(new Edit(()=>annotations[index]=updated, ()=>annotations[index]=existing));
        }
    }

    sealed class InlineTextBox : TextBox {
        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, string text);
        const int ReplaceSelection = 0x00C2;
        internal Action<bool> Finish;
        internal Font OwnedFont;
        bool composing;

        internal InlineTextBox(){
            Multiline = true;
            WordWrap = false;
            AcceptsReturn = true;
            BorderStyle = BorderStyle.None;
        }

        protected override bool ProcessCmdKey(ref Message message, Keys key){
            var code = key & Keys.KeyCode;
            if(!composing && code==Keys.Enter){
                if((key & Keys.Modifiers)==Keys.None)Finish(true);
                else SendMessage(Handle, ReplaceSelection, new IntPtr(1), Environment.NewLine);
                return true;
            }
            if(!composing && key==Keys.Escape){
                Finish(false);
                return true;
            }
            return base.ProcessCmdKey(ref message, key);
        }

        protected override void WndProc(ref Message message){
            const int startComposition = 0x010D, endComposition = 0x010E;
            if(message.Msg==startComposition)composing = true;
            if(message.Msg==endComposition)composing = false;
            base.WndProc(ref message);
        }

        protected override void Dispose(bool disposing){
            base.Dispose(disposing);
            if(disposing && OwnedFont!=null)OwnedFont.Dispose();
        }
    }
    internal static Bitmap Render(Bitmap source,IEnumerable<Annotation> ops){
        var result=new Bitmap(source);
        var list=ops.ToList();
        using(var g=Graphics.FromImage(result)){g.SmoothingMode=SmoothingMode.AntiAlias;foreach(var op in list)op.Draw(g,source);}
        var view=Viewport(source,list);
        if(view.Size==source.Size)return result;
        using(result)return result.Clone(view,PixelFormat.Format32bppArgb);
    }
    void Undo(){
        EndText();
        if(undo.Count==0 || moveStart!=null)return;
        selected=null;
        var edit=undo.Pop();edit.Revert();redo.Push(edit);
        canvas.Invalidate();
    }
    void Redo(){
        EndText();
        if(redo.Count==0 || moveStart!=null)return;
        selected=null;
        var edit=redo.Pop();edit.Apply();undo.Push(edit);
        canvas.Invalidate();
    }
    void Copy(){
        EndText();
        try{using(var bitmap=Render(image,annotations))ClipImage.Write(bitmap);Close();}catch(Exception e){MessageBox.Show(this,e.Message,Text);}
    }
    void Save(){
        EndText();
        using(var dialog=new SaveFileDialog{Filter="PNG image|*.png",DefaultExt="png",FileName="Screenshot.png"})
            if(dialog.ShowDialog(this)==DialogResult.OK)try{using(var bitmap=Render(image,annotations))bitmap.Save(dialog.FileName,ImageFormat.Png);}catch(Exception e){MessageBox.Show(this,e.Message,Text);}
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(textInput!=null && textInput.Focused && key!=(Keys.Control|Keys.S))
            return base.ProcessCmdKey(ref msg,key);
        if(key==Keys.Delete && selected!=null){DeleteSelection();return true;}
        if(key==Keys.Escape){
            if(moveStart!=null){
                annotations[annotations.IndexOf(selected)]=moveStart;
                selected=moveStart;moveStart=null;canvas.Capture=false;canvas.Invalidate();
            }else if(active!=null){active=null;canvas.Capture=false;canvas.Invalidate();}
            else if(selected!=null){selected=null;canvas.Invalidate();}
            else Close();
            return true;
        }
        if(key==(Keys.Control|Keys.Z)){Undo();return true;}
        if(key==(Keys.Control|Keys.Y)||key==(Keys.Control|Keys.Shift|Keys.Z)){Redo();return true;}
        if(key==(Keys.Control|Keys.C)){Copy();return true;}
        if(key==(Keys.Control|Keys.S)){Save();return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void Dispose(bool disposing){if(disposing){if(canvasBase!=null)canvasBase.Dispose();tips.Dispose();image.Dispose();}base.Dispose(disposing);}
}

internal static class Program {
    [STAThread] static void Main(string[] args){
        Native.EnableDpi();Application.EnableVisualStyles();
        if(args.Length==1 && args[0]=="--self-test"){
            if(Picker.CaptureCrosshair.HotSpot!=new Point(15,15))Environment.Exit(1);
            using(var source=new Bitmap(24,24)){
                var op=new Annotation{Tool="Pen"};op.Points.Add(new PointF(3,3));op.Points.Add(new PointF(20,20));
                using(var edited=Editor.Render(source,new[]{op}))
                using(var decoded=ClipImage.Decode(ClipImage.Encode(edited)))if(decoded.GetPixel(10,10).A==0)Environment.Exit(1);
            }
            if(!MultilineTextSelfTest())Environment.Exit(1);
            return;
        }
        if(args.Length>0){
            bool temp=args.Length==2&&args[0]=="--edit-temp";
            var file=temp?args[1]:args[0];
            try {
                var png=File.ReadAllBytes(file);
                using(var image=ClipImage.Decode(png)){
                    if(temp) {
                        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Better Clipboard","edit");
                        var full=Path.GetFullPath(file);
                        Guid guid;
                        if(String.Equals(Path.GetDirectoryName(full),root,StringComparison.OrdinalIgnoreCase) && Path.GetExtension(full)==".png" && Guid.TryParseExact(Path.GetFileNameWithoutExtension(full),"N",out guid))File.Delete(full);
                    }
                    using(var editor=new Editor(new Bitmap(image)))Application.Run(editor);
                }
            }catch(Exception e){MessageBox.Show(e.Message,"Better Screenshot");Environment.ExitCode=1;}
            return;
        }
        bool first;
        using(var mutex=new Mutex(true,@"Local\BetterScreenshot.Windows",out first)) {
            if(first)using(var tray=new CaptureTray())Application.Run();
        }
    }

    static bool MultilineTextSelfTest(){
        var text = new Annotation{Tool="Text", Text="Строка\r\nSecond", TextSize=26};
        text.Points.Add(new PointF(10, 4));
        var moved = text.Shift(new PointF(4, 6));
        using(var source = new Bitmap(160, 100))
        using(var font = moved.TextFont(1)){
            RectangleF bounds;
            using(var graphics = Graphics.FromImage(source))bounds = moved.Bounds(graphics);
            if(bounds.Location!=new PointF(14, 10) || bounds.Height<=font.Height || font.Size!=26)return false;
            using(var rendered = Editor.Render(source, new[]{moved})){
                for(int y = (int)bounds.Top + font.Height; y < (int)bounds.Bottom; y++)
                    for(int x = (int)bounds.Left; x < (int)bounds.Right; x++)
                        if(rendered.GetPixel(x, y).A!=0)return true;
            }
        }
        return false;
    }
}
