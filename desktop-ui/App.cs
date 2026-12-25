using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Reflection;
using Microsoft.Win32;

[assembly: AssemblyTitle("轻译 · 离线翻译")]
[assembly: AssemblyProduct("轻译桌面版")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.5.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
namespace QingYi {
    internal sealed partial class Desktop {
        [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
        bool closing,snipping,busy,editing,setting,warning;
        string hotText;
        int version;
        IntPtr hwnd;
        HwndSource hook;
        Window win;
        Picture view;
        readonly Engine engine=new Engine();
        TextBox src,dst;
        TextBlock status,region,detected;
        ComboBox lang;
        DispatcherTimer idle;
        static readonly string[] codes={"auto","en","ja","ko","fr","de","es","ru","it","pt","ar","vi","zh"};
        static readonly string[] names={"自动识别","英语","日语","韩语","法语","德语","西班牙语","俄语","意大利语","葡萄牙语","阿拉伯语","越南语","简体中文"};
        T Find<T>(string n) where T:class {return (T)win.FindName(n);}
        Button B(string n){return Find<Button>(n);}
        TextBlock L(string n){return Find<TextBlock>(n);}
        string Code {get{return codes[Math.Max(0,lang.SelectedIndex)];}}
        static Stream Embedded(string name){return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);}
        static Visibility Visible(bool v){return v?Visibility.Visible:Visibility.Collapsed;}
        [STAThread] static int Main(string[] args) {
            try{
                var app=new Application();
                var ui=new Desktop();
                app.DispatcherUnhandledException+=delegate(object s,DispatcherUnhandledExceptionEventArgs e){
                    ui.InvalidateJob();ui.Tell("操作未完成，请重新选择图片或缩小选区。",true);e.Handled=true;
                };
#if QA
                return ui.Test(args);
#else
                ui.win.SourceInitialized+=delegate {ui.Register();ui.SyncCaptionModel();};
                bool first=true;
                ui.win.Loaded+=delegate {if(first&&args.Length>0)ui.OpenPath(args[0]);first=false;};
                return app.Run(ui.win);
#endif
            }catch(Exception e){
#if QA
                Console.Error.WriteLine(e);
#else
                MessageBox.Show("轻译无法启动。请将压缩包完整解压后再试。\n"+e.GetBaseException().Message,"轻译");
#endif
                return 1;
            }
        }
        internal Desktop() {
            using(var stream=Embedded("Main.xaml"))win=(Window)XamlReader.Load(stream);
            var area=SystemParameters.WorkArea;
            win.MinWidth=Math.Min(win.MinWidth,area.Width);
            win.MinHeight=Math.Min(win.MinHeight,area.Height);
            win.Width=Math.Min(win.Width,area.Width-16);
            win.Height=Math.Min(win.Height,area.Height-12);
            using(var icon=Embedded("Logo.png")){
                var bmp=BitmapFrame.Create(icon,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                Find<Image>("Logo").Source=bmp;win.Icon=bmp;
            }
            status=L("Status");region=L("Region");detected=L("Detected");
            src=Find<TextBox>("Source");dst=Find<TextBox>("Result");
            lang=Find<ComboBox>("Language");lang.ItemsSource=names;lang.SelectedIndex=0;
            idle=new DispatcherTimer(){Interval=TimeSpan.FromMinutes(2)};
            idle.Tick+=delegate {idle.Stop();if(!busy)engine.FreeIfIdle();if(speaking==null)voiceEngine.FreeIfIdle();};
            view=new Picture();view.Visibility=Visibility.Collapsed;
            Find<Grid>("Preview").Children.Add(view);
            view.Changed+=UpdateView;
            view.Selected+=delegate{StartImage();};
            src.TextChanged+=delegate{
                if(!setting){
                    StopSpeech();entry=null;
                    if(busy)InvalidateJob();
                    editing=true;dst.Clear();detected.Text="";
                    Tell("按 Ctrl + Enter 翻译校对后的文字。");
                }
                Refresh();
            };
            lang.SelectionChanged+=delegate{
                if(view.Image!=null&&!editing)StartImage();
                else if(src.Text.Trim().Length>0)StartText();
            };
            B("Open").Click+=delegate {OpenFile();};
            B("Paste").Click+=delegate {Paste();};
            B("Snip").Click+=delegate {Take();};
            B("Preferences").Click+=delegate {Settings(false);};
            B("Captions").Click+=delegate {ToggleCaptions();};
            B("Web").Click+=delegate {Settings(true);};
            B("Images").Click+=delegate {Mode(false);};
            B("TextMode").Click+=delegate {Mode(true);src.Focus();};
            B("Erase").Click+=delegate {Clear();src.Focus();};
            win.SizeChanged+=delegate {L("Keys").Visibility=Visible(win.ActualWidth>=876&&current[0]!=0);};
            Mode(false);
            B("SelectionKey").Click+=delegate {ToggleSelection();};
            BindSound(win);
            B("Compare").Click+=delegate {ShowComparison(System.Drawing.Rectangle.Empty);};
            B("Minus").Click+=delegate {view.Zoom(.8);};
            B("Plus").Click+=delegate {view.Zoom(1.25);};
            B("Scale").Click+=delegate {view.Zoom(1/view.Scale);};
            B("Fit").Click+=delegate {view.Fit();};
            B("Clear").Click+=delegate {Clear();};
            B("All").Click+=delegate {if(view.Image!=null)view.Commit(Int32Rect.Empty);};
            B("Translate").Click+=delegate {StartText();};
            B("CopySource").Click+=delegate {Copy(src);};
            B("CopyResult").Click+=delegate {Copy(dst);};
            B("Demo").Click+=delegate {Load(Example());};
            win.PreviewDragOver+=delegate(object s,DragEventArgs e){
                e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
            };
            win.PreviewDrop+=delegate(object s,DragEventArgs e){
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths!=null&&paths.Length>0)OpenPath(paths[0]);
                e.Handled=true;
            };
            win.PreviewKeyDown+=Keys;
            win.Closed+=delegate{
                closing=true;StopCaptions();SyncCaptionModel();++version;Discard();idle.Stop();engine.Dispose();
                ReleaseShortcuts();StopSpeech();voiceEngine.Dispose();
                if(hook!=null)hook.RemoveHook(HotkeyProc);
            };
            Refresh();
        }
        void Register() {
            hwnd=new WindowInteropHelper(win).Handle;
            hook=HwndSource.FromHwnd(hwnd);hook.AddHook(HotkeyProc);
            InstallShortcuts();
        }
        IntPtr HotkeyProc(IntPtr w,int msg,IntPtr wp,IntPtr lp,ref bool handled){
            if(msg==0x0312&&bindings.ContainsKey(wp.ToInt32())) {
                handled=true;
                int action=bindings[wp.ToInt32()];
                if(configuring&&captureKey!=null){captureKey(current[action]);return IntPtr.Zero;}
                if(!snipping&&!closing&&win.IsEnabled&&!configuring)
                    win.Dispatcher.BeginInvoke(new Action(delegate{if(action==0)Take();else if(action==1)ToggleSelection();else ToggleCaptions();}));
            }
            return IntPtr.Zero;
        }
        async void Take(){
            if(snipping||closing)return;
            ++selectionJob;HideSelectionHint();
            snipping=true;
            SaveMain();
            var box=System.Drawing.Rectangle.Empty;
            BitmapSource grabbed=null;
            try{
                if(panel!=null)panel.Hide();
                else win.Hide();
                await Task.Delay(180);
                using(var bitmap=Snip.Capture(out box)){
                    if(bitmap!=null){
                        using(var stream=new MemoryStream()){
                            bitmap.Save(stream,System.Drawing.Imaging.ImageFormat.Bmp);
                            stream.Position=0;grabbed=Decode(stream);
                        }
                    }
                }
            }catch{Tell("屏幕截图不可用，可改用打开图片或粘贴。",true);}
            finally{
                snipping=false;
                if(!closing){
                    if(grabbed!=null){
                        Discard();
                        Load(grabbed);
                        restoreActive=false;
                        ShowComparison(box);
                    }else if(panel!=null)panel.Show();
                    else RestoreMain(false);
                }
            }
        }
        void Keys(object sender,KeyEventArgs e) {
            if(Keyboard.Modifiers==ModifierKeys.Control){
                switch(e.Key){
                    case Key.O: OpenFile();break;
                    case Key.D: ShowComparison(System.Drawing.Rectangle.Empty);break;
                    case Key.V:
                        if(src.IsKeyboardFocusWithin&&!Clipboard.ContainsImage()&&!Clipboard.ContainsFileDropList())return;
                        Paste();break;
                    case Key.D0: case Key.NumPad0:view.Fit();break;
                    case Key.Enter:StartText();break;
                    default:return;
                }
            }else if(e.Key==Key.Escape){
                if(lang.IsDropDownOpen)return;
                if(!view.Cancel()){
                    if(busy){InvalidateJob();Tell("已停止。可以重新框选或翻译整图。");}
                    else if(view.HasArea)view.Commit(Int32Rect.Empty);
                }
            }else return;
            e.Handled=true;
        }
        void OpenFile(){
            var dialog=new OpenFileDialog{Title="打开图片",CheckFileExists=true,Filter="图片|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tiff;*.tif;*.webp|所有文件|*.*"};
            if(dialog.ShowDialog(win)==true)OpenPath(dialog.FileName);
        }
        void OpenPath(string file){
            try{
                var info=new FileInfo(file);
                if(!info.Exists||info.Length>100*1024*1024){Tell("请选择小于 100 MB 的本机图片。",true);return;}
                using(var stream=File.OpenRead(file))Load(Decode(stream));
            }catch{Tell("无法打开这张图。请尝试 PNG 或 JPG，或在原软件中截图。",true);}
        }
        internal static BitmapSource Decode(Stream stream){
            var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
            var frame=decoder.Frames[0];
            if((long)frame.PixelWidth*frame.PixelHeight>75000000||frame.PixelWidth>32000||frame.PixelHeight>32000)throw new InvalidDataException();
            ushort orientation=1;
            try{
                var meta=frame.Metadata as BitmapMetadata;
                if(meta!=null)orientation=Convert.ToUInt16(meta.GetQuery("/app1/ifd/{ushort=274}"));
            }catch{}
            BitmapSource result=new CachedBitmap(frame,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            if(orientation==2||orientation==4||orientation==5||orientation==7)
                result=new TransformedBitmap(result,new ScaleTransform(-1,1));
            int angle=orientation==3||orientation==4?180:orientation==6||orientation==7?90:orientation==5||orientation==8?270:0;
            if(angle!=0)result=new TransformedBitmap(result,new RotateTransform(angle));
            result.Freeze();return result;
        }
        void Paste(){
            try{
                if(Clipboard.ContainsImage()){
                    var raw=Clipboard.GetImage();
                    if(raw!=null){
                        BitmapSource bm=new FormatConvertedBitmap(raw,PixelFormats.Bgr32,null,0);
                        bm.Freeze();Load(bm);return;
                    }
                }
                if(Clipboard.ContainsFileDropList()){
                    var items=Clipboard.GetFileDropList();
                    if(items.Count>0){OpenPath(items[0]);return;}
                }
                if(Clipboard.ContainsText()){
                    string t=Clipboard.GetText().Trim();
                    if(t.Length>12000){Tell("文字超过 12,000 个字符，请分段翻译。",true);return;}
                    if(t.Length>0){Clear();Mode(true);src.Text=t;StartText();return;}
                }
                Tell("剪贴板里没有可用的图片或文字。",true);
            }catch{Tell("无法读取剪贴板，请重新复制后再试。",true);}
        }
        void Copy(TextBox t){
            try{if(!String.IsNullOrEmpty(t.Text)){Clipboard.SetText(t.Text);Tell(t==src?"原文已复制。":"译文已复制。");}}
            catch{Tell("剪贴板正忙，请稍后再试。",true);}
        }
        void Load(BitmapSource b){
            if((long)b.PixelWidth*b.PixelHeight>75000000){Tell("图片过大，请先截取局部。",true);return;}
            if(!b.IsFrozen)b.Freeze();
            Mode(false);view.Load(b);Refresh();StartImage();
        }
        bool textMode;
        void Mode(bool text){
            textMode=text;
            foreach(var key in new[]{"Images","TextMode"}){
                bool on=text==(key=="TextMode");
                B(key).Background=on?new SolidColorBrush(Color.FromRgb(7,118,102)):Brushes.Transparent;
                B(key).Foreground=on?Brushes.White:new SolidColorBrush(Color.FromRgb(57,94,86));
            }
            Find<Border>("PictureBox").Visibility=Visible(!text);
            var body=Find<Border>("Translator");
            Grid.SetColumn(body,text?0:2);Grid.SetColumnSpan(body,text?3:1);
            Find<ColumnDefinition>("TextColumn").Width=text?new GridLength(1,GridUnitType.Star):new GridLength(0);
            var right=Find<Border>("ResultSide");
            Grid.SetRow(right,text?1:2);Grid.SetColumn(right,text?1:0);
            Grid.SetRowSpan(right,text?2:1);Grid.SetRowSpan(Find<Border>("SourceSide"),text?2:1);
            right.CornerRadius=new CornerRadius(0,0,14,text?0:14);
            right.BorderThickness=new Thickness(text?1:0,1,0,0);
            B("Erase").Visibility=Visible(text);
            L("EditTip").Text=text?"Ctrl + Enter 翻译":"可直接修改原文";
            L("SourceHint").Text=text?"输入或粘贴文字，也可以在其他应用中划词。":"识别结果会显示在这里，也可以输入文字。";
            src.FontSize=text?19:17;
        }
        void Clear(){
            InvalidateJob();view.Load(null);SetSource("");
            editing=false;dst.Clear();detected.Text="";Refresh();
            Tell("已清空本次内容。");
        }
        void Tell(string message,bool warning=false){
            this.warning=warning;
            status.Text=message;status.ToolTip=message;
            status.Foreground=warning?Brushes.SaddleBrown:new SolidColorBrush(Color.FromRgb(70,99,102));
        }
        void SetSource(string t){setting=true;src.Text=t??"";src.ScrollToHome();setting=false;}
        void Refresh(){
            bool has=view.Image!=null;
            Find<StackPanel>("Empty").Visibility=Visible(!has);
            Find<Border>("ScaleRule").Visibility=Visible(has);
            foreach(var key in new[]{"Minus","Scale","Plus","Fit","All"})B(key).Visibility=Visible(has);
            B("Compare").Visibility=Visible(has);
            B("Clear").Visibility=Visible(has||src.Text.Length>0||dst.Text.Length>0||busy);
            bool can=src.Text.Trim().Length>0;
            B("Translate").IsEnabled=can&&!busy;
            B("CopySource").IsEnabled=can;
            B("CopyResult").IsEnabled=dst.Text.Length>0;
            L("SourceHint").Visibility=Visible(src.Text.Length==0);
            L("SourceHint").Text=busy?"正在识别图片中的文字…":textMode?"输入或粘贴文字，也可以在其他应用中划词。":"识别结果会显示在这里，也可以输入文字。";
            L("ResultHint").Visibility=Visible(dst.Text.Length==0);
            L("ResultHint").Text=busy?"正在本机处理…":editing?"点击「翻译文字」更新译文。":"这里会显示简体中文译文。";
            Find<ProgressBar>("Busy").Visibility=Visible(busy);
            UpdateView();
            PaintSound(win);
            if(panel!=null)panel.Sync();
        }
        void UpdateView() {
            if(view.Image==null){region.Text="支持 PNG、JPG、BMP、GIF 和 TIFF";return;}
            var r=view.Current;
            string area=view.IsFull?"整图":"选区";
            region.Text=area+"  "+r.Width+" × "+r.Height+" 像素    ·    "+(view.IsFull?"拖框翻译局部":"可重新框选或拖动四角");
            region.ToolTip="滚轮缩放，按住空格拖动图片。按 Esc 恢复整图。";
            B("Scale").Content=Math.Round(view.Scale*100).ToString(CultureInfo.InvariantCulture)+"%";
        }
        TextPlace[] places;
        bool autoPlace;
        void InvalidateJob(){
            places=null;
            autoPlace=false;
            StopSpeech();
            entry=null;
            ++version;
            if(busy)engine.Stop();
            busy=false;Refresh();
        }
        void StartImage(){
            if(view.Image==null)return;
            editing=false;Process(true);
        }
        void StartText(){
            if(string.IsNullOrWhiteSpace(src.Text))return;
            Process(false);
        }
        Task lastRequest;
        void Process(bool image){lastRequest=Perform(image);}
        async Task Perform(bool image) {
            InvalidateJob();
            int id=version;
            var pixels=image?view.Image:null;
            var selected=image?view.Current:Int32Rect.Empty;
            string code=Code,input=image?"":src.Text;
            idle.Stop();busy=true;
            if(image)SetSource("");
            dst.Clear();detected.Text="";
                Tell(image?"正在本机识别并翻译，可随时重新框选。":"正在翻译文字…");Refresh();
            try{
                await Task.Delay(110);
                if(id!=version)return;
                var task=engine.Submit(id,code,input,pixels,selected);
                var winner=await Task.WhenAny(task,Task.Delay(90000));
                if(id!=version){if(task.IsFaulted)GC.KeepAlive(task.Exception);return;}
                if(winner!=task){engine.Stop();Tell("处理时间较长，请缩小范围或手选原文语言。",true);return;}
                var r=await task;
                if(r.error!=null){Tell(r.error,true);return;}
                if(image)SetSource(r.source);
                places=image?r.blocks:null;
                autoPlace=image&&r.autoPlace;
                entry=r.entry;
                dst.Text=r.translation;dst.ScrollToHome();
                int i=Array.IndexOf(codes,r.code);
                detected.Text=i>0?names[i]:"";
                if(image&&r.confidence<65)Tell("识别把握较低。请检查原文，或手动选择图片语言。",true);
                else Tell(image?"已完成。滚轮缩放，按住空格拖动，可再次框选。":"已翻译。可修改原文后按 Ctrl + Enter 重新翻译。");
            }catch{
                if(id==version){engine.Stop();Tell("本机引擎无法启动，请确认已完整解压并保留 runtime 目录。",true);}
            }finally{
                if(id==version&&!closing){busy=false;Refresh();idle.Start();}
            }
        }
        static BitmapSource Example(){
            int w=1120,h=630;
            var visual=new DrawingVisual();
            using(var d=visual.RenderOpen()){
                d.DrawRectangle(Brushes.White,null,new Rect(0,0,w,h));
                var teal=new SolidColorBrush(Color.FromRgb(8,119,106));
                var black=new SolidColorBrush(Color.FromRgb(26,49,58));
                d.DrawRectangle(teal,null,new Rect(0,0,14,h));
                var lines=new[]{"Where is the nearest train station?","Please show me the map.","How much is a ticket?"};
                for(int i=0;i<lines.Length;i++){
                    var ft=new FormattedText(lines[i],CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),52,black,1.0);
                    d.DrawText(ft,new Point(88,70+i*193));
                    if(i!=2)d.DrawRectangle(new SolidColorBrush(Color.FromRgb(215,229,225)),null,new Rect(88,209+i*193,w-176,2));
                }
            }
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(visual);bmp.Freeze();return bmp;
        }
    }
}
