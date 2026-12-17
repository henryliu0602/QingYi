using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Threading.Tasks;
using Bounds=System.Drawing.Rectangle;
using Screen=System.Windows.Forms.Screen;
using GPoint=System.Drawing.Point;

namespace QingYi {
    internal sealed partial class Desktop {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(GPoint point,uint flag);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr screen,int type,out uint x,out uint y);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle,out NativeRect box);
        [StructLayout(LayoutKind.Sequential)]struct NativeRect { public int Left,Top,Right,Bottom; }
        static Bounds GetBounds(IntPtr handle){
            NativeRect r;
            return GetWindowRect(handle,out r)?Bounds.FromLTRB(r.Left,r.Top,r.Right,r.Bottom):Bounds.Empty;
        }
        static double MonitorScale(Bounds work){
            uint x,y;
            var p=new GPoint(work.Left+work.Width/2,work.Top+work.Height/2);
            return GetDpiForMonitor(MonitorFromPoint(p,2),0,out x,out y)==0?Math.Max(1,x/96.0):1;
        }
        static int Within(int n,int min,int max){return Math.Max(min,Math.Min(n,max));}
        // Physical pixels, including negative desktop coordinates. Only the WPF controls use DIPs.
        internal sealed class Placement {
            internal Bounds Outer;
            internal string Side="picture";
            internal double Photo,Zoom,Footer;
            internal static Placement For(Bounds work,Bounds anchor,int iw,int ih,double dpi,double requested, bool fromFile){
                if(!fromFile)return Beside(work,anchor,dpi,requested);
                int margin=Math.Max(1,(int)Math.Ceiling(4*dpi));
                int availW=work.Width-2*margin,availH=work.Height-2*margin;
                int border=(int)Math.Ceiling(14*dpi);
                int inset=(int)Math.Ceiling(16*dpi);
                int toolbar=(int)Math.Ceiling((availH/dpi<310?37:45)*dpi);
                int innerH=availH-border-toolbar;
                // Allocate space once for the photo, independent of recognition time and text length.
                int reserve=(int)Math.Min(Math.Round(160*dpi),Math.Max(Math.Min(82*dpi,innerH*.5),innerH*.29));
                int maxPhotoH=Math.Max(1,innerH-reserve-inset);
                int maxPhotoW=Math.Max(1,availW-border-inset);
                double limit=Math.Min(1.7*dpi,Math.Min(availW*.86/iw,availH*.62/ih));
                double scale=Math.Min(limit,Math.Min(maxPhotoW/(double)iw,maxPhotoH/(double)ih));
                int photoWidth=(int)Math.Ceiling(iw*scale),photoHeight=(int)Math.Ceiling(ih*scale);
                int boxW=Math.Min(availW,Math.Max((int)Math.Ceiling(434*dpi),photoWidth+inset+border));
                int photoRow=Math.Min(innerH-reserve,Math.Max((int)Math.Round(40*dpi),photoHeight+inset));
                int lower=Math.Min(innerH-photoRow,(int)Math.Ceiling(Math.Max(61*dpi,requested*dpi)));
                if(requested*dpi>lower+1){
                    photoRow=Math.Min(photoRow,Math.Max((int)Math.Ceiling(42*dpi),innerH-(int)Math.Ceiling(requested*dpi)));
                    scale=Math.Min(scale,Math.Max(1,photoRow-inset)/(double)ih);
                    lower=innerH-photoRow;
                }
                int boxH=Math.Min(availH,border+toolbar+photoRow+lower);
                int x=anchor.Left+(anchor.Width-boxW)/2;
                int y=anchor.Top+(anchor.Height-boxH)/2;
                return new Placement{
                    Outer=new Bounds(Within(x,work.Left+margin,work.Right-margin-boxW),
                        Within(y,work.Top+margin,work.Bottom-margin-boxH),boxW,boxH),
                    Photo=photoRow/dpi,Zoom=scale/dpi,Footer=toolbar/dpi
                };
            }
        }

        Comparison panel;
        WindowState savedState=WindowState.Normal;
        bool restoreActive;
        void SaveMain(){
            if(panel!=null)return;
            savedState=win.WindowState;
            restoreActive=win.IsVisible&&win.IsActive&&savedState!=WindowState.Minimized;
        }
        void ShowComparison(Bounds selection,bool selectedText=false,bool wps=false){
            if(closing||snipping||view.Image==null&&!selectedText)return;
            if(panel!=null){panel.Show();return;}
            bool file=selection.IsEmpty;
            if(win.IsVisible)SaveMain();
            if(file)selection=GetBounds(hwnd);
            if(selection.IsEmpty)selection=Screen.PrimaryScreen.WorkingArea;
            try {
                var item=new Comparison(this,selection,file,selectedText);
                item.wpsSelection=wps;
                panel=item;
                win.Hide();
                item.Show();
            }catch{
                Discard();
                RestoreMain(true);
                Tell("无法显示对照浮窗，已在主窗口保留截图和译文。",true);
            }
        }
        void Discard(){
            var old=panel;panel=null;
            if(old!=null)old.Close();
        }
        void RestoreMain(bool focus){
            if(closing)return;
            bool active=focus||restoreActive;
#if QA
            win.Opacity=0;
            win.ShowInTaskbar=false;
#endif
            win.WindowState=active?(savedState==WindowState.Minimized?WindowState.Normal:savedState):WindowState.Minimized;
#if QA
            win.ShowActivated=false;
            win.Show();
#else
            win.ShowActivated=active;
            win.Show();
            win.ShowActivated=true;
            if(active){win.Activate();SetForegroundWindow(hwnd);}
#endif
        }
        void EndComparison(Comparison item,bool focus){
            if(panel!=item)return;
            panel=null;
            if(!closing)RestoreMain(focus);
        }

        sealed partial class Comparison {
            readonly Desktop app;
            internal readonly Window window;
            internal readonly Picture photo;
            internal readonly TextBox result;
            readonly TextBlock pending;
            readonly ContextMenu languages;
            Bounds anchor,work,manual;
            IntPtr handle;
            HwndSource sink;
            bool file,closed,dragging,reflow,textOnly;
            bool wasBusy;
            double dpi;
            internal bool wpsSelection;
            internal bool IsTextSelection {get{return textOnly||wpsSelection;}}
            internal bool peeking,forceOverlay;
            double lastPeekWidth,lastPeekHeight;
            readonly System.Collections.Generic.Dictionary<double,double> heights=new System.Collections.Generic.Dictionary<double,double>();
            TextBlock probe;
            string measured;
            bool withWord,checkingFit;
            int corrections;
            double extraHeight;
            int copyVersion;
            string previous=null;
            internal Placement layout;
            T Find<T>(string name) where T:class{return (T)window.FindName(name);}
            internal Button Btn(string name){return Find<Button>(name);}
            internal Comparison(Desktop parent,Bounds frame,bool centered,bool selectedText=false){
                app=parent;original=full=anchor=frame;file=centered;textOnly=selectedText;
                using(var f=Embedded("Compare.xaml"))window=(Window)XamlReader.Load(f);
                InstallPaper();
                app.BindSound(window);
                window.Icon=parent.win.Icon;
                Find<Image>("Logo").Source=parent.win.Icon;
                result=Find<TextBox>("Answer");
                pending=Find<TextBlock>("Pending");
                Btn("Overlay").Click+=delegate{
                    if(inPlace||layout.Side=="overlay"&&!CanPlace()){Peek();return;}
                    plainView=false;forceOverlay=true;manual=Bounds.Empty;Reposition();ShowOutline();
                };
                Btn("Parallel").Click+=delegate{parallel=!parallel;manual=Bounds.Empty;Reveal();Reposition();};
                Btn("Dock").Click+=delegate{parallel=false;plainView=inPlace;forceOverlay=false;manual=Bounds.Empty;Reposition();ShowOutline();};
                Btn("Reveal").Click+=delegate{Reveal();};
                Btn("Prev").Click+=delegate{PageBy(-1);};
                Btn("Next").Click+=delegate{PageBy(1);};
                result.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(delegate{UpdatePages();}));
                result.SizeChanged+=delegate{UpdatePages();};
                if(file){
                    photo=new Picture{Compact=true};
                    RenderOptions.SetBitmapScalingMode(photo,BitmapScalingMode.HighQuality);
                    Find<Grid>("Preview").Children.Add(photo);
                    photo.Load(app.view.Image);photo.Area=app.view.Area;
                    photo.Selected+=delegate{
                        ++copyVersion;
                        Find<TextBlock>("CopyLabel").Text="复制译文";
                        app.view.Commit(photo.Area);
                    };
                    photo.Changed+=delegate {Btn("All").IsEnabled=photo.HasArea;};
                    Btn("All").IsEnabled=photo.HasArea;
                    Btn("All").Click+=delegate{photo.Fit();photo.Commit(Int32Rect.Empty);};
                    Btn("Fit").Click+=delegate{photo.Fit();};
                }else{
                    SetupStrip();
                    RememberSource();
                }
                Btn("Copy").Click+=delegate{Copy();};
                Btn("Close").Click+=delegate{Close();};
                Btn("Main").Click+=delegate{app.restoreActive=true; Close();};
                languages=new ContextMenu();
                for(int i=0;i<names.Length;i++){
                    int idx=i;
                    var item=new MenuItem{Header=names[i]};
                    item.Click+=delegate{
                        if(app.lang.SelectedIndex==idx){if(textOnly)app.StartText();else if(!app.editing)app.StartImage();}
                        else app.lang.SelectedIndex=idx;
                    };
                    languages.Items.Add(item);
                }
                Btn("Language").Click+=delegate{
                    for(int n=0;n<names.Length;n++)((MenuItem)languages.Items[n]).IsChecked=n==app.lang.SelectedIndex;
                    languages.PlacementTarget=Btn("Language");
                    languages.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
                    languages.IsOpen=true;
                };
                window.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                    if(e.Key==Key.Escape){
                        if(languages.IsOpen)languages.IsOpen=false;
                        else if(!file||!photo.Cancel())Close();
                        e.Handled=true;
                    }else if(Keyboard.Modifiers==ModifierKeys.Control){
                        if(e.Key==Key.D){app.restoreActive=true;Close();e.Handled=true;}
                        else if(file&&(e.Key==Key.D0||e.Key==Key.NumPad0)){photo.Fit();e.Handled=true;}
                        else if(e.Key==Key.C && result.SelectionLength==0 && Btn("Copy").IsEnabled){Copy();e.Handled=true;}
                    }
                };
                Find<Border>("Handle").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                    if(e.ButtonState!=MouseButtonState.Pressed||closed||inPlace)return;
                    dragging=true;
                    try{window.DragMove();}
                    finally{
                        dragging=false;
                        if(!closed){manual=GetBounds(handle);Reposition();}
                    }
                };
                window.Closed+=delegate{
                    closed=true;languages.IsOpen=false;
                    app.StopSpeech();app.PaintSound(app.win);
                    DisposeOutline();
                    if(sink!=null)sink.RemoveHook(WindowMessage);
                    app.EndComparison(this,false);
                };
            }
            internal void Show(){
                if(closed)return;
                if(handle==IntPtr.Zero){
                    handle=new WindowInteropHelper(window).EnsureHandle();
                    sink=HwndSource.FromHwnd(handle);sink.AddHook(WindowMessage);
                }
                Reposition();
                Sync();
#if QA
                window.Opacity=0;window.ShowInTaskbar=false;window.ShowActivated=false;window.Topmost=false;window.Show();
#else
                window.Show();if(file)window.Activate();
#endif
                Reposition();
                ShowOutline();
                StartTracking();
                window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
                    if(!closed&&window.IsVisible){Reposition();if(file)photo.Focus();}
                }));
            }
            internal void Hide(){languages.IsOpen=false;StopTracking();HideOutline();window.Hide();}
            internal void Close(){if(!closed)window.Close();}
            async void Copy(){
                if(!Btn("Copy").IsEnabled)return;
                int stamp=++copyVersion;
                try{Clipboard.SetText(result.Text);Find<TextBlock>("CopyLabel").Text="已复制";}
                catch{Find<TextBlock>("CopyLabel").Text="请重试";}
                await Task.Delay(1450);
                if(!closed&&copyVersion==stamp)Find<TextBlock>("CopyLabel").Text="复制译文";
            }
            IntPtr WindowMessage(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
                if(msg==0x00ff&&watch!=null)OnMouseInput(lp);
                if(!closed&&!reflow&&!dragging&&(msg==0x2E0||msg==0x7E||msg==0x1A)){
                    reflow=true;
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                        try{if(!closed&&!dragging&&window.IsVisible)Reposition();}
                        finally{reflow=false;}
                    }));
                }
                return IntPtr.Zero;
            }
            internal void Peek(){
                if(file||peeking||layout==null||(!inPlace&&layout.Side!="overlay"))return;
                var surface=(FrameworkElement)window.Content;
                var button=Btn("Overlay");
                Point at=button.TranslatePoint(new Point(0,0),surface);
                var back=Btn("Reveal");
                back.Margin=new Thickness(Math.Max(0,at.X),Math.Max(0,at.Y),0,0);
                back.Width=button.ActualWidth;back.Height=button.ActualHeight;
                lastPeekWidth=window.Width;lastPeekHeight=window.Height;peeking=true;
                HideOutline();
                // Opacity on an alpha-layered WPF window leaves just the return
                // button visible. The application underneath stays interactive.
                Find<Grid>("Paper").Opacity=0;
                Find<Grid>("Paper").IsHitTestVisible=false;
                ink.Visibility=Visibility.Collapsed;
                back.Visibility=Visibility.Visible;
            }
            internal void Reveal(){
                if(!peeking)return;
                ink.Visibility=Visible(inPlace);
                peeking=false;Btn("Reveal").Visibility=Visibility.Collapsed;
                Find<Grid>("Paper").Opacity=1;Find<Grid>("Paper").IsHitTestVisible=true;
                ShowOutline();
            }
            double PageStep(){
                return Math.Max(29,Math.Floor((result.ViewportHeight-2)/29)*29);
            }
            // TextBox wraps through TextBoxView, which can need an extra line
            // compared with the off-screen TextBlock, especially on fractional DPI.
            // Re-run the placement search after WPF publishes its real viewport.
            internal bool CorrectHeight(){
                if(inPlace||closed||peeking||dragging||layout==null||layout.Side=="compact"&&layout.Outer.Height>=(int)(work.Height*.74)||result.Text!=measured||
                   result.ViewportHeight<=0||corrections>=5)return false;
                double missing=result.ExtentHeight-result.ViewportHeight;
                if(missing<=1)return false;
                var r=layout.Outer;
                int margin=2*(int)Math.Ceiling((file?4:3)*dpi);
                if(r.Width>=work.Width-margin && r.Height>=work.Height-margin)return false;
                double width=r.Width/dpi;
                double needed=r.Height/dpi-layout.Footer-layout.Photo-14+missing+4;
                if(needed<=HeightFor(width))return false;
                // Correct the measured width precisely. Nearby widths also need
                // the observed wrapping allowance when a different side is tried.
                extraHeight+=needed-HeightFor(width);
                heights.Clear();
                corrections++;
                return true;
            }
            void CheckRenderedFit(){
                checkingFit=false;
                if(closed||!window.IsVisible||app.busy||!CorrectHeight())return;
                Reposition();
                result.UpdateLayout();
                UpdatePages();
            }
            internal void UpdatePages(){
                bool show=result.Visibility==Visibility.Visible&&result.ViewportHeight>0&&result.ExtentHeight-result.ViewportHeight>1;
                if(show&&!checkingFit&&window.IsVisible&&!app.busy&&corrections<5){
                    checkingFit=true;
                    window.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(CheckRenderedFit));
                }
                Find<StackPanel>("Pager").Visibility=Visible(show);
                Find<System.Windows.Shapes.Path>("Quote").Visibility=Visible(!show);
                if(!show)return;
                double end=result.ExtentHeight-result.ViewportHeight;
                Btn("Prev").IsEnabled=result.VerticalOffset>0.5;
                Btn("Next").IsEnabled=result.VerticalOffset<end-.5;
                int pages=1+(int)Math.Ceiling(end/PageStep());
                int page=result.VerticalOffset>=end-.5?pages:1+(int)Math.Floor((result.VerticalOffset+.5)/PageStep());
                Find<TextBlock>("Progress").Text=page+"/"+pages;
            }
            void PageBy(int direction){
                double step=PageStep();
                double offset=direction>0?result.VerticalOffset+step:Math.Floor((result.VerticalOffset-1)/step)*step;
                result.ScrollToVerticalOffset(Math.Max(0,offset));
                result.UpdateLayout();UpdatePages();
            }
            double HeightFor(double width){
                double h;
                if(heights.TryGetValue(width,out h))return h;
                if(probe==null){
                    probe=new TextBlock{FontSize=result.FontSize,FontFamily=result.FontFamily,Padding=result.Padding,
                        TextWrapping=TextWrapping.Wrap,LineHeight=29,LineStackingStrategy=LineStackingStrategy.BlockLineHeight};
                    TextOptions.SetTextFormattingMode(probe,TextFormattingMode.Display);
                }
                // Match the live typography in a non-virtualized control, including mixed CJK,
                // Latin punctuation, line breaks and long unbroken identifiers.
                probe.Text=measured;
                probe.Measure(new Size(Math.Max(40,Math.Floor(width)-79),double.PositiveInfinity));
                h=Math.Max(60,Math.Ceiling(probe.DesiredSize.Height)+17)+(withWord?35:0)+extraHeight;
                heights[width]=h;
                return h;
            }
            internal void ArrangeCard(Bounds screen,double ratio){
                work=screen;
                string value=result.Text.Length>0?result.Text:pending.Text;
                bool word=app.entry!=null&&!app.busy;
                if(value!=measured||withWord!=word||dpi!=ratio){heights.Clear();extraHeight=0;corrections=0;measured=value;withWord=word;}
                dpi=ratio;
                if(ArrangePaper())return;
                if(file){
                    int iw=app.view.Image.PixelWidth,ih=app.view.Image.PixelHeight;
                    var first=Placement.For(work,anchor,iw,ih,dpi,60,true);
                    double target=HeightFor(first.Outer.Width/dpi);
                    layout=Placement.For(work,anchor,iw,ih,dpi,target,true);
                    if(target>layout.Outer.Height/dpi-layout.Photo-layout.Footer-14){
                        int w=work.Width-2*(int)Math.Ceiling(4*dpi);
                        layout=Placement.For(work,anchor,iw,ih,dpi,HeightFor(w/dpi),true);
                        var r=layout.Outer;r.X=work.Left+(work.Width-w)/2;r.Width=w;layout.Outer=r;
                    }
                }else{
                    layout=CompactPlacement();
                }
                double width=layout.Outer.Width/dpi;
                var outer=layout.Outer;
                if(!manual.IsEmpty){
                    outer.X=Within(manual.X,work.Left,work.Right-outer.Width);
                    outer.Y=Within(manual.Y,work.Top,work.Bottom-outer.Height);
                    layout.Outer=outer;
                }
                window.Width=width;window.Height=outer.Height/dpi;
                Find<RowDefinition>("PhotoRow").Height=new GridLength(layout.Photo);
                Find<RowDefinition>("FootRow").Height=new GridLength(layout.Footer);
                if(file)photo.FitLimit=layout.Zoom;
                bool overlay=layout.Side=="overlay";
                if(peeking&&(!overlay||window.Width!=lastPeekWidth||window.Height!=lastPeekHeight))Reveal();
                Btn("Overlay").Visibility=Visible(!file);
                Btn("Overlay").Content=CanPlace()?"原位":overlay?"看原文":"叠放";
                Btn("Overlay").ToolTip=CanPlace()?"按原文位置和字号显示译文":overlay?"隐藏译文，在同一位置再点一下恢复":"将译文叠在原文上";
                Btn("Dock").Visibility=Visible(forceOverlay&&!file);
                Btn("Dock").ToolTip="自动放到选区旁边";
                Find<TextBlock>("Signature").Visibility=Visible(!forceOverlay&&(width>=533||textOnly&&width>=440));
                Find<TextBlock>("LanguageNote").Visibility=Visible(!forceOverlay&&(width>=676||textOnly&&width>=554));
                Find<StackPanel>("Grip").Visibility=Visible(!forceOverlay&&(width>=469||textOnly&&width>=412));
                Btn("Fit").Visibility=Visible(file&&width>=386);
                Btn("Subselect").Visibility=Visible(!textOnly&&!file);
                Btn("All").Visibility=Visible(!textOnly&&(Btn("All").IsEnabled||file));
                Btn("Language").Visibility=Visible(width>=410||textOnly||file);
                Btn("Language").Content=width<450?"语言 ▾":LanguageText();
                foreach(string id in new[]{"Copy","Language","All","Subselect"})
                    Btn(id).Padding=width<470?new Thickness(4,5,4,5):new Thickness(8,6,8,6);
                Find<TextBlock>("CopyLabel").Visibility=Visible(width>=440);
                double free=outer.Height/dpi-layout.Footer-layout.Photo-14;
                Find<DockPanel>("WordRow").Visibility=Visible(word&&free>=80);
                Find<TextBlock>("Headword").Visibility=Visible(width>=426);
                Find<TextBlock>("Headword").MaxWidth=Math.Min(152,Math.Max(58,width*.18));
                foreach(string id in new[]{"UK","US"})
                    Find<TextBlock>(id+"IPA").MaxWidth=Math.Max(32,Math.Min(126,(width-222-(width>=426?width*.18+12:0))/2));
                if(word&&free<80)Find<StackPanel>("Grip").Visibility=Visibility.Collapsed;
                if(word&&free<80){
                    Btn("Main").ToolTip="打开主窗口查看音标和播放读音";
                }
            }
            string LanguageText(){
                return (app.lang.SelectedIndex==0&&app.detected.Text.Length>0?app.detected.Text:names[Math.Max(0,app.lang.SelectedIndex)])+" ▾";
            }
            void Reposition(){
                if(closed)return;
                Bounds screen=Screen.FromRectangle(manual.IsEmpty?anchor:manual).WorkingArea;
                var old=layout;
                ArrangeCard(screen,MonitorScale(screen));
                var outer=layout.Outer;
                if(handle!=IntPtr.Zero){
                    if(!SetWindowPos(handle,IntPtr.Zero,outer.X,outer.Y,outer.Width,outer.Height,0x14))
                        throw new InvalidOperationException("无法定位对照窗口");
                }
                if(file&&(old==null||old.Zoom!=layout.Zoom||old.Photo!=layout.Photo))photo.Fit();
            }
            internal void Sync(){
                if(closed)return;
                string text=app.dst.Text;
                app.PaintSound(window);
                Find<ProgressBar>("Running").Visibility=Visible(app.busy);
                Btn("Language").Content=window.Width<390?"语言 ▾":LanguageText();
                Btn("Copy").IsEnabled=text.Length>0&&!app.busy;
                var badge=Find<TextBlock>("LanguageNote");
                string detected=app.detected.Text;
                bool warn=app.warning&&text.Length>0;
                Btn("Language").ToolTip=warn?"识别把握较低，请核对原文或选择正确的原文语言。":"选择原文语言，重新识别当前选区";
                Btn("Language").Foreground=warn?Brushes.SaddleBrown:new SolidColorBrush(Color.FromRgb(60,80,111));
                badge.Text=warn?"请核对原文":detected.Length==0?"":detected=="简体中文"?"中文提取":detected+" → 简体中文";
                badge.Foreground=warn?Brushes.SaddleBrown:new SolidColorBrush(Color.FromRgb(93,125,121));
                if(app.busy&&!wasBusy){Reveal();++copyVersion;Find<TextBlock>("CopyLabel").Text="复制译文";}
                if(previous==text&&wasBusy==app.busy&&text.Length>0)return;
                previous=text;wasBusy=app.busy;
                result.Text=text;result.ScrollToHome();
                pending.Visibility=Visible(text.Length==0);
                result.Visibility=Visible(text.Length>0);
                pending.Text=app.busy?(textOnly?"正在翻译选中文字…":"正在识别并翻译…"):app.status.Text;
                pending.Foreground=app.warning?Brushes.SaddleBrown:new SolidColorBrush(Color.FromRgb(61,110,103));
                if(handle!=IntPtr.Zero&&!dragging&&window.IsVisible){Reposition();ShowOutline();}
            }
        }
    }
}
