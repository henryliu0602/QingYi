using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Interop;
using Bounds=System.Drawing.Rectangle;
namespace QingYi {
    internal sealed partial class Desktop {
        string dump;
        void Check(bool ok,string text){if(!ok)throw new Exception(text+" | "+status.Text+" | "+src.Text+" | "+dst.Text);Console.WriteLine("PASS "+text);}
        void Redraw(double w=1116,double h=700) {
            var page=(FrameworkElement)win.Content;
            page.Measure(new Size(w,h));page.Arrange(new Rect(0,0,w,h)); page.UpdateLayout();
        }
        void Save(string name,BitmapSource bmp) {
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using(var f=File.Create(Path.Combine(dump,name+".png")))png.Save(f);
        }
        void Shot(string name,int w=1116,int h=700){
            Redraw(w,h);
            var r=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            r.Render((FrameworkElement)win.Content);
            Save(name,r);
        }
        public int Test(string[] args){
            Console.OutputEncoding=new System.Text.UTF8Encoding(false);
            dump=args[0];
            Directory.CreateDirectory(dump);
            var check=new DispatcherFrame();
            int outcome=1;
            win.Dispatcher.BeginInvoke(new Action(async delegate{
                try{if(args.Length==3&&(args[1]=="--direct"||args[1]=="--loop"))await TestCaptions(args[2],args[1]=="--direct");else if(args.Length==3)await PaperTest(args);else if(args.Length==4)await ReportedCases(args);else await Scenario();outcome=0;}
                catch(Exception error){Console.WriteLine(error);}
                finally{closing=true;StopCaptions();SyncCaptionModel();ReleaseShortcuts();voiceEngine.Dispose();engine.Dispose();idle.Stop();check.Continue=false;}
            }));
            Dispatcher.PushFrame(check);return outcome;
        }
        sealed partial class Comparison {
            internal void WatchFixture(Window fixture){
                sourceHandle=initialForeground=new WindowInteropHelper(fixture).Handle;
                sourceBox=GetBounds(sourceHandle);
                caption=CaptionStamp(sourceHandle);
                StartTracking();
            }
            internal void SimulateLateWrap(){
                // Deliberately make the probe a line too short without changing
                // the rendered text or the available monitor area.
                double width=layout.Outer.Width/dpi;
                heights[width]=HeightFor(width)-29;
            }
        }
        async Task ReportedCases(string[] args){
            new WindowInteropHelper(win).EnsureHandle();
            // Input fixtures are not saved or packaged. Only render the new translation.
            var a=new System.Drawing.Point(605,424);
            var b=new System.Drawing.Point(1128,424);
            WpsHighlight hit;
            using(var frame=new System.Drawing.Bitmap(args[3])){
                var box=WpsHighlight.Limit(new Bounds(0,0,frame.Width,frame.Height),a,b);
                using(var crop=frame.Clone(box,System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
                    hit=WpsHighlight.Find(crop,box.Location,b,a);
                    Check(hit!=null&&Math.Abs(hit.Area.Left-602)<5&&hit.Area.Height<28&&Math.Abs(hit.Area.Right-1129)<5,
                        "WPS actual blue line and reverse drag "+(hit==null?"missing":hit.Area.ToString()));
                }
                box.Offset(0,-73);a.Offset(0,-73);b.Offset(0,-73);
                using(var crop=frame.Clone(box,System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                    Check(WpsHighlight.Find(crop,box.Location,a,b)==null,"unselected paper ignored");
            }
            lang.SelectedIndex=0;
            Load(hit.Image);await lastRequest;
            Check(src.Text.Contains("ground obstacles")&&src.Text.Contains("flexible")&&!src.Text.Contains("fragile")&&dst.Text.Contains("障碍"),
                "WPS OCR and translation isolate highlighted text");
            using(var stream=File.OpenRead(args[3]))Load(new CroppedBitmap(Decode(stream),new Int32Rect(10,322,1135,475)));
            await lastRequest;
            Check(src.Text.IndexOf("highly risky")>=0&&src.Text.IndexOf("capabilities, but")>src.Text.IndexOf("overturning. Legged")&&
                src.Text.Contains("According to different")&&src.Text.Contains("amphibiously")&&dst.Text.Contains("机器人"),"paper ordered by column and dehyphenated");
            Clear();
            using(var stream=File.OpenRead(args[1]))Load(new CroppedBitmap(Decode(stream),new Int32Rect(65,71,1451,1539)));
            await lastRequest;
            Check(src.Text.Contains("writing, and everyday tasks.")&&src.Text.Contains("developer tools, and managing agents.")&&
                src.Text.IndexOf("everyday tasks.")<src.Text.IndexOf("Software Engineering")&&dst.Text.Contains("界面布局"),"settings sidebar, cards and controls kept separate");
            using(var stream=File.OpenRead(args[2])){
                var next=Decode(stream);
                var screen=new Bounds(0,0,next.PixelWidth,next.PixelHeight);
                var r=new Bounds(139,95,1465,1386);
                foreach(double dpi in new[]{1.25,1.5,1.75}){
                    var card=new Comparison(this,r,false);
                    card.Sync();
                    var control=(FrameworkElement)card.window.Content;
                    int passes=0;
                    do{
                        card.ArrangeCard(screen,dpi);
                        var size=new Size(card.window.Width,card.window.Height);
                        control.Measure(size);control.Arrange(new Rect(size));control.UpdateLayout();
                        card.UpdatePages();
                        passes++;
                    }while(card.CorrectHeight()&&passes<7);
                    Check(card.result.ExtentHeight<=card.result.ViewportHeight+1&&
                        ((StackPanel)card.window.FindName("Pager")).Visibility!=Visibility.Visible&&screen.Contains(card.layout.Outer),
                        "settings fit at "+dpi+" x "+card.layout.Outer+" "+card.layout.Side+" passes="+passes);
                    if(dpi==1.5){
                        var render=new RenderTargetBitmap((int)Math.Ceiling(card.window.Width),(int)Math.Ceiling(card.window.Height),96,96,PixelFormats.Pbgra32);
                        render.Render(control);Save("settings-result",render);
                        card.SimulateLateWrap();card.ArrangeCard(screen,dpi);
                        var small=new Size(card.window.Width,card.window.Height);
                        control.Measure(small);control.Arrange(new Rect(small));control.UpdateLayout();
                        Check(card.result.ExtentHeight>card.result.ViewportHeight+1&&card.CorrectHeight(),"late line wrap requests extra height");
                        card.ArrangeCard(screen,dpi);
                        var fixedSize=new Size(card.window.Width,card.window.Height);
                        control.Measure(fixedSize);control.Arrange(new Rect(fixedSize));control.UpdateLayout();
                        card.UpdatePages();
                        Check(fixedSize.Height>small.Height&&card.result.ExtentHeight<=card.result.ViewportHeight+1&&
                            ((StackPanel)card.window.FindName("Pager")).Visibility!=Visibility.Visible,"real WPF viewport grows and removes false pager");
                    }
                    card.Close();
                }
            }
            Clear();
        }
        async Task Scenario(){
            var h=new IntPtr(1);var own=new IntPtr(2);
            Check(!Comparison.SourceLeft(own,h,h,own,1,1)&&Comparison.SourceLeft(new IntPtr(3),h,h,own,1,1)
                &&Comparison.SourceLeft(h,h,h,own,1,2),"source app and document change dismiss but own controls stay");
            Check(!Comparison.DismissMouse(0x400,true,false,false)&&Comparison.DismissMouse(0x400,false,false,false)
                &&!Comparison.DismissMouse(1,false,true,false)&&Comparison.DismissMouse(1,false,false,false),"wheel and click outside dismiss only");
            new System.Windows.Interop.WindowInteropHelper(win).EnsureHandle();
            Register();
            Console.WriteLine("Selection binding: "+Describe(current[1]));
            Check(!Valid(0x243)&&!Valid(0x173)&&!Valid(0x41)&&Valid(0x353)&&Valid(0x75)&&Describe(0x651)=="Ctrl + Shift + Q","shortcut validation and display");
            Check(Change(new Prefs{Capture=0x351,Select=0x351})!=null,"duplicate shortcut rejection");
            if(current[0]!=0&&current[1]!=0&&current[2]!=0){
                int capture=current[0],select=current[1];
                Check(Change(new Prefs{Capture=select,Select=capture,Caption=current[2]})==null&&current[0]==select&&current[1]==capture,"swap two active shortcuts");
                if(RegisterHotKey(hwnd,0x3FFA,0x4007,0x78)){
                    try{
                        Check(Change(new Prefs{Capture=0x778,Select=capture,Caption=current[2]})!=null&&current[0]==select&&current[1]==capture,"shortcut conflict keeps working pair");
                    }finally{UnregisterHotKey(hwnd,0x3FFA);}
                }
                Check(Change(new Prefs{Capture=capture,Select=select,Caption=current[2]})==null,"restore active pair");
            }
            var saved=Path.Combine(dump,"shortcuts.test.json");
            WritePrefs(new Prefs{Capture=0x75,Select=0x653,Hold=true,Delay=900},saved);
            var parsed=ReadPrefs(saved);
            Check(parsed.Capture==0x75&&parsed.Select==0x653&&parsed.Hold&&parsed.Delay==900,"custom shortcut and hold settings persist");
            WritePrefs(new Prefs(),saved);
            Check(ReadPrefs(saved).Select==0x353,"restore shortcut defaults");
            Check(!prefs.Hold&&prefs.Delay==0,"new installs default to off and immediate translation on mouse release");
            if(current[1]!=0){
                int switchId=0;
                foreach(var pair in bindings)if(pair.Value==1)switchId=pair.Key;
                bool routed=false;
                HotkeyProc(hwnd,0x0312,(IntPtr)switchId,IntPtr.Zero,ref routed);
                await Task.Delay(60);
                Check(routed&&prefs.Hold&&panel==null,"registered hotkey enables mode before selection");
                Shot("auto-on");
                HotkeyProc(hwnd,0x0312,(IntPtr)switchId,IntPtr.Zero,ref routed);
                await Task.Delay(60);
                Check(!prefs.Hold,"repeated registered hotkey disables mode");
            }
            B("SelectionKey").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(prefs.Hold&&B("SelectionKey").Content.ToString().Contains("已开"),"one-click enable automatic selection");
            ToggleSelection();
            Check(!prefs.Hold,"one-key disable automatic selection");
            var gestureTest=new SelectionGesture();
            Func<bool,int,long,bool> sampleMouse=(down,x,ms)=>gestureTest.Sample(down,new System.Drawing.Point(x,77),hwnd,ms,500,3,3);
            Check(!sampleMouse(true,60,0)&&sampleMouse(false,154,70)&&!sampleMouse(false,154,80),"quick drag translates exactly once on mouse-up");
            Check(!sampleMouse(true,88,100)&&!sampleMouse(false,88,150)&&!sampleMouse(true,88,220)&&sampleMouse(false,88,259),"double click translates once on second release");
            Check(!sampleMouse(true,88,350)&&!sampleMouse(false,88,400),"ordinary clicks do not translate");
            ReleaseShortcuts();
            if(hook!=null){hook.RemoveHook(HotkeyProc);hook=null;}
            Console.WriteLine("Windows hotkey check: "+(hotText==""?"unavailable, use button":hotText));
            DialogShot(false);DialogShot(true);
            Shot("empty");
            var demo=Example();Save("sample",demo);
            B("Demo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Redraw();await lastRequest;
            Shot("whole");
            Console.WriteLine("OCR "+src.Text+" => "+dst.Text);
            Check(src.Text.Contains("train station")&&src.Text.Contains("ticket")&&dst.Text.Contains("火车站"),"all three lines in preview");
            view.Zoom(1.35);
            var a=view.Between(view.Project(new Point(841,350)),view.Project(new Point(49,235)));
            Check(a.X==49&&a.Y==235&&a.Width==792&&a.Height==115,"reverse selection on zoomed picture");
            view.Fit();
            view.Commit(new Int32Rect(40,42,1040,114));await lastRequest;
            Shot("first");
            Check(src.Text.Contains("train station")&&!src.Text.Contains("ticket")&&dst.Text.Contains("火车站"),"first crop");
            view.Commit(a);await lastRequest;
            Console.WriteLine("OCR "+src.Text+" => "+dst.Text);
            Check(src.Text.Contains("map")&&!src.Text.Contains("station")&&dst.Text.Contains("地图"),"only second crop");
            var ticket=new Int32Rect(40,405,1000,182);
            view.Commit(ticket);await Task.Delay(160);
            view.Commit(new Int32Rect(40,42,1040,114));await lastRequest;
            Check(dst.Text.Contains("火车站")&&!src.Text.Contains("ticket"),"concurrent crop change");
            Shot("compact",828,488);
            B("All").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await lastRequest;Check(view.IsFull&&src.Text.Contains("ticket"),"restore whole image");
            src.Text="今日はとてもいい天気です。";lang.SelectedIndex=2;await lastRequest;
            Check(dst.Text.Contains("天气"),"manual Japanese text");
            Clear();lang.SelectedIndex=0;
            OpenPath(Path.Combine(dump,"sample.png"));
            await lastRequest;
            Check(src.Text.Contains("ticket"),"local PNG");
            view.Commit(new Int32Rect(120,150,300,45));await lastRequest;
            Check(dst.Text.Length==0&&!busy,"blank crop clears old result");
            Clear();Check(src.Text.Length==0&&view.Image==null&&dst.Text.Length==0,"clear state");
            using(var frame=new System.Drawing.Bitmap(Path.Combine(dump,"sample.png"))){
                var pixels=Snip.RegionBetween(new System.Drawing.Point(1099,389),new System.Drawing.Point(20,20),frame.Size);
                Check(pixels.Width==1080&&pixels.Height==370,"reverse drag on synthetic screen");
                using(var selection=frame.Clone(pixels,System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                using(var memory=new MemoryStream()){
                    selection.Save(memory,System.Drawing.Imaging.ImageFormat.Bmp);memory.Position=0;
                    Load(Decode(memory));
                }
            }
            await lastRequest;
            Check(src.Text.Contains("station")&&src.Text.Contains("map")&&!src.Text.Contains("ticket"),"first screen capture from bitmap");
            Redraw();view.Zoom(1.4);
            view.Commit(view.Between(view.Project(new Point(1050,330)),view.Project(new Point(15,205))));
            await lastRequest;
            Check(src.Text.Contains("map")&&!src.Text.Contains("station")&&dst.Text.Contains("地图"),"second region within capture");
            lang.SelectedIndex=1;await lastRequest;
            Check(view.HasArea&&dst.Text.Contains("地图"),"language change respects crop");
            await ComparisonTests();
            lang.SelectedIndex=0;
            DisplaySelection("water",new Bounds(145,100,95,31));
            await lastRequest;
            Check(entry!=null&&entry.word=="water"&&entry.uk!=entry.us&&dst.Text.Contains("水"),"desktop English lookup with both IPA spellings");
            Check(view.Image==null&&panel!=null&&!win.IsVisible,"text selection without image");
            CardShot("word",panel,new Bounds(0,0,850,630),1);
            Check(panel.Btn("UK").IsEnabled&&panel.Btn("US").IsEnabled&&panel.Btn("Subselect").Visibility==Visibility.Collapsed,"voice buttons enabled, image actions hidden");
            foreach(var accent in new[]{"UK","US"}){
                panel.Btn(accent).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int i=0;i<300&&speaking!=null;i++)await Task.Delay(100);
                Check(speaking==null&&failedAccent==null,accent+" WAV loaded by SoundPlayer without playback");
            }
            panel.Btn("Main").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Shot("desktop-word");
            src.Text="new phrase";
            Check(entry==null&&Find<StackPanel>("Voices").Visibility==Visibility.Collapsed,"typing clears previous word pronunciation");
        }
        void DialogShot(bool browser){
            Window dialog=MakeSettings(browser);
            var content=(FrameworkElement)dialog.Content;
            content.Measure(new Size(564,800));
            int height=(int)Math.Ceiling(content.DesiredSize.Height);
            content.Arrange(new Rect(0,0,564,height));content.UpdateLayout();
            var img=new RenderTargetBitmap(564,height,96,96,PixelFormats.Pbgra32);
            img.Render(content);Save(browser?"browser":"preferences",img);
            Check(height>240&&height<760,"settings layout "+browser);
            if(!browser){
                var key=(Button)dialog.FindName("CapKey");
                key.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check((string)key.Content=="按下新的组合键","enter key recording mode");
                captureKey(0x653);
                Check((string)key.Content=="Ctrl + Shift + S","recorded shortcut displayed");
                ((Button)dialog.FindName("Reset")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check((string)key.Content=="Ctrl + Alt + Q","restore defaults in dialog");
            }
            dialog.Close();
        }
        void CardShot(string name,Comparison card,System.Drawing.Rectangle screen,double dpi){
            card.Sync();
            card.ArrangeCard(screen,dpi);
            int w=(int)Math.Ceiling(card.window.Width),h=(int)Math.Ceiling(card.window.Height);
            var content=(FrameworkElement)card.window.Content;
            content.Measure(new Size(w,h));content.Arrange(new Rect(0,0,w,h)); content.UpdateLayout();
            if(card.photo!=null)card.photo.Fit();
            var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            bmp.Render(content);Save(name,bmp);
            Console.WriteLine(name+" "+card.layout.Outer+" "+card.layout.Side+" textHeight="+card.result.ActualHeight);
        }
        // Draw our test document and the real strip at the same desktop coordinates.
        // The document is a test fixture, separate from the window's visual tree.
        void Scene(string name,Comparison strip,Bounds selected,BitmapSource original) {
            var visual=new DrawingVisual();
            using(var g=visual.RenderOpen()){
                g.DrawRectangle(new SolidColorBrush(Color.FromRgb(236,241,245)),null,new Rect(0,0,780,490));
                g.DrawRoundedRectangle(Brushes.White,null,new Rect(29,24,722,442),11,11);
                var pen=new Pen(new SolidColorBrush(Color.FromRgb(219,226,230)),1);
                g.DrawLine(pen,new Point(30,78),new Point(749,78));
                var type=new Typeface("Microsoft YaHei UI");
                g.DrawText(new FormattedText("阅读示例     /     旅行英语",System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,type,15,Brushes.SlateGray,1.0),new Point(60,41));
                g.DrawImage(original,new Rect(110,112,original.PixelWidth,original.PixelHeight));
                if(!strip.peeking)Outline.DrawPreview(g,selected,1);
                var w=strip.layout.Outer;
                var area=new Rect(w.X,w.Y,w.Width,w.Height);
                var layer=new RenderTargetBitmap(w.Width,w.Height,96,96,PixelFormats.Pbgra32);
                layer.Render((Visual)strip.window.Content);
                g.DrawImage(layer,area);
            }
            var bmp=new RenderTargetBitmap(780,490,96,96,PixelFormats.Pbgra32);
            bmp.Render(visual);Save(name,bmp);
        }
        async Task ComparisonTests(){
            var desktop=new System.Drawing.Rectangle(0,0,1920,1040);
            int count=0;
            foreach(var work in new[]{desktop,new System.Drawing.Rectangle(0,0,800,560),new System.Drawing.Rectangle(-2560,-300,2560,1400),new System.Drawing.Rectangle(10,35,1280,660),new System.Drawing.Rectangle(1920,0,3840,2080)})
            foreach(double dpi in new double[]{1,1.25,1.5,1.75,2}){
                foreach(var origin in new[]{work.Location,new System.Drawing.Point(work.Right-31,work.Bottom-45),new System.Drawing.Point(work.Left-350,work.Top-100),new System.Drawing.Point(work.Left+200,work.Top+150)})
                foreach(var shot in new[]{new System.Drawing.Size(24,18),new System.Drawing.Size(650,220),new System.Drawing.Size(370,3200),new System.Drawing.Size(4600,390),work.Size}){
                    var box=new System.Drawing.Rectangle(origin,shot);
                    foreach(int text in new[]{61,157,5000}){
                        var p=Placement.For(work,box,box.Width,box.Height,dpi,text,true);
                        if(!work.Contains(p.Outer)||p.Zoom<=0||p.Photo<20||p.Photo+p.Footer+14+45>p.Outer.Height/dpi)throw new Exception("layout "+p.Outer);
                        var s=Beside(work,box,dpi,text);
                        if(!work.Contains(s.Outer)||s.Photo!=0||s.Outer.Height/dpi<96)throw new Exception("strip outside work area "+s.Outer);
                        if(s.Side!="overlay"&&s.Outer.IntersectsWith(box))throw new Exception("strip occludes original "+s.Outer);
                        if(text==61&&work.Bottom-box.Bottom>130*dpi&&s.Side!="below")throw new Exception("unexpected side "+s.Side);
                        if(s.Side!="overlay"&&s.Outer.Height/dpi+1<text+59)throw new Exception("clipped translation despite space");
                        ++count;
                    }
                }
            }
            Check(count==1500,"1500 desktop overlay and 1500 file preview layouts");
            Check(Beside(desktop,new Bounds(50,60,680,100),1,61).Side=="below","below is preferred");
            Check(Beside(desktop,new Bounds(50,850,680,150),1,61).Side=="above","above when insufficient room below");
            Check(Beside(desktop,new Bounds(50,5,400,1030),1,61).Side=="right","right for tall region");
            Check(Beside(desktop,new Bounds(1450,5,400,1030),1,61).Side=="left","left for tall region");
            Check(Beside(desktop,desktop,1,5000).Side=="overlay","overlay at original area for full-screen selection");
            Check(Beside(desktop,new Bounds(50,720,680,140),1,311).Side=="above","use space above before clipping");
            Check(Beside(desktop,new Bounds(50,48,880,80),1,688).Outer.Height>700,"use more than half the screen when available");
            var bounds=new System.Drawing.Rectangle(130,160,1080,370);
            panel=new Comparison(this,bounds,true);
            var page=panel.photo;
            CardShot("region",panel,desktop,1);
            Check(panel.result.Text.Contains("地图")&&page.Area==view.Area,"selected region shared between windows");
            Check(panel.layout.Photo>0,"picture reserved only for file preview");
            panel.Btn("All").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await lastRequest;
            CardShot("pair",panel,desktop,1);
            Check(page.IsFull&&view.IsFull&&panel.result.Text.Contains("火车站")&&panel.result.Text.Contains("地图"),"restore initial full screenshot in popup");
            page.Commit(new Int32Rect(36,24,986,136));await lastRequest;
            Check(panel.result.Text.Contains("火车站")&&!panel.result.Text.Contains("地图")&&view.Area==page.Area,"second crop from popup reaches both views");
            dst.Text=String.Concat(System.Linq.Enumerable.Repeat("下一班列车即将到站，请先下后上。请提前准备好车票。",25));
            CardShot("overflow",panel,new System.Drawing.Rectangle(-800,-90,800,550),1.5);
            Check(panel.result.ExtentHeight>panel.result.ViewportHeight&&panel.result.ActualHeight>50,"scrollable long translation in limited space");
            panel.result.ScrollToEnd();
            panel.result.UpdateLayout();
            Check(panel.result.VerticalOffset>0,"can scroll to final line of translation");
            Discard();
            var focusRect=Snip.RegionBetween(new System.Drawing.Point(25,18),new System.Drawing.Point(1040,155),new System.Drawing.Size(1080,370));
            Load(new CroppedBitmap(view.Image,new Int32Rect(focusRect.X,focusRect.Y,focusRect.Width,focusRect.Height)));
            await lastRequest;
            panel=new Comparison(this,new System.Drawing.Rectangle(580,920,1016,138),false);
            CardShot("nearbottom",panel,desktop,1);
            Check(panel.layout.Outer.Bottom<=920&&panel.photo==null,"near bottom, translation above, no duplicate image");
            Discard();
            panel=new Comparison(this,bounds,false);
            panel.Show();
            await Task.Delay(130);
            var actual=GetBounds(new WindowInteropHelper(panel.window).Handle);
            Console.WriteLine("WPF window: "+actual+" expected "+panel.layout.Outer);
            Check(Math.Abs(actual.Width-panel.layout.Outer.Width)<=2&&Math.Abs(actual.Y-panel.layout.Outer.Y)<=2,"native window size and position");
            panel.Hide();panel.Show();
            Check(panel.result.Text==dst.Text&&panel.result.Text.Length>0,"cancel recapture restores popup");
            panel.Btn("Main").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(panel==null&&win.IsVisible&&dst.Text.Contains("火车站"),"return to main window with captured result");
            B("Compare").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(panel!=null&&panel.result.Text==dst.Text&&!win.IsVisible,"open floating comparison from main window");
            panel.Btn("Close").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(panel==null&&win.IsVisible,"show main after closing floating comparison");
            win.Hide();
            lang.SelectedIndex=0;
            Load(new TransformedBitmap(new CroppedBitmap(Example(),new Int32Rect(36,32,982,314)),new ScaleTransform(.56,.56)));
            await lastRequest;
            var testScreen=new Bounds(0,0,780,490);
            var testRect=new Bounds(110,112,view.Image.PixelWidth,view.Image.PixelHeight);
            panel=new Comparison(this,testRect,false);
            CardShot("strip-only",panel,testScreen,1);
            Check(panel.result.Text.Contains("火车站")&&panel.result.Text.Contains("地图")&&panel.photo==null&&panel.layout.Photo==0,"two lines translated with no image in strip");
            Check(panel.layout.Outer.Top>testRect.Bottom&&panel.layout.Outer.Top<=testRect.Bottom+6,"translated directly under original application");
            Scene("in-place",panel,testRect,view.Image);
            panel.UseRegion(new Bounds(16,121,349,48));await lastRequest;
            CardShot("strip-crop",panel,testScreen,1);
            Check(panel.result.Text.Contains("地图")&&!panel.result.Text.Contains("火车站")&&panel.ActiveArea==new Bounds(126,233,349,48),"new region anchored to absolute desktop pixels");
            Scene("in-place-crop",panel,panel.ActiveArea,view.Image);
            panel.Btn("All").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await lastRequest;
            Check(panel.ActiveArea==testRect&&panel.result.Text.Contains("火车站"),"restore original desktop bounds and translation");
            panel.Btn("Overlay").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CardShot("manual-overlay",panel,testScreen,1);
            Check(panel.inPlace&&panel.layout.Outer.Contains(testRect),"manual overlay aligned to source");
            Scene("overlay",panel,testRect,view.Image);
            panel.Btn("Overlay").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var control=(FrameworkElement)panel.window.Content;
            control.UpdateLayout();
            Check(panel.peeking&&panel.Btn("Reveal").Visibility==Visibility.Visible,"show original from overlay");
            var before=panel.Btn("Overlay").TranslatePoint(new Point(10,10),control);
            var after=panel.Btn("Reveal").TranslatePoint(new Point(10,10),control);
            Check((before-after).Length<2,"mouse toggle stays in one location");
            Scene("original",panel,testRect,view.Image);
            panel.Btn("Reveal").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!panel.peeking&&panel.result.Text.Contains("火车站"),"restore translation without retranslating");
            panel.Btn("Dock").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            dst.Text=new string('译',112);
            CardShot("expanded",panel,testScreen,1);
            Check(panel.layout.Side=="below"&&panel.layout.Outer.Width>testRect.Width+12&&panel.result.ExtentHeight<=panel.result.ViewportHeight+1,"expand to fit the complete text without scrolling");
            dst.Text=new string('译',225);
            CardShot("auto-overlay",panel,testScreen,1);
            Check(panel.layout.Side=="overlay"&&panel.result.ExtentHeight<=panel.result.ViewportHeight+1,"use source area when no side fits");
            dst.Text=new string('译',1350);
            CardShot("strip-scroll",panel,testScreen,1);
            panel.UpdatePages();
            Check(panel.layout.Side=="compact"&&panel.layout.Outer.Width<testScreen.Width&&panel.result.ExtentHeight>panel.result.ViewportHeight&&panel.Btn("Next").IsEnabled,"page controls when text exceeds the whole screen");
            for(int i=0;i<20&&panel.Btn("Next").IsEnabled;i++)panel.Btn("Next").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(panel.result.VerticalOffset>0&&!panel.Btn("Next").IsEnabled,"reach last page with mouse clicks");
            panel.Btn("Prev").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(panel.Btn("Next").IsEnabled,"mouse moves one page back");
            Discard();
            // Exercise the production handoff while the OCR is still pending.
            var sample=view.Image;
            win.Hide();restoreActive=false;
            Load(sample);
            ShowComparison(testRect);
            Check(panel!=null&&panel.window.IsVisible&&!win.IsVisible&&panel.photo==null,"snip shows translation only, main window remains hidden");
            Check(!panel.window.ShowActivated,"translation window has no focus request");
            await lastRequest;
            Check(panel.result.Text.Contains("地图")&&panel.layout.Side=="below","asynchronous completion updates strip below original");
            panel.Btn("Overlay").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            Check(panel.inPlace&&panel.layout.Outer.IntersectsWith(testRect),"live window overlays the source");
            panel.Btn("Overlay").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            Check(panel.peeking&&panel.Btn("Reveal").IsVisible,"live original-only view has a working return button");
            panel.Btn("Reveal").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            panel.Btn("Dock").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            Check(!panel.peeking&&panel.layout.Side=="below","live overlay returns to original side");
            panel.UseRegion(new Bounds(16,121,349,48));
            await lastRequest;
            Check(panel.result.Text.Contains("地图")&&!panel.result.Text.Contains("火车站")&&panel.layout.Outer.Top>=panel.ActiveArea.Bottom,"secondary selection updates live native position");
            var sourceFixture=new Window{Title="Document A",Width=600,Height=480,Opacity=0,ShowActivated=false,ShowInTaskbar=false};
            sourceFixture.Show();
            panel.WatchFixture(sourceFixture);
            await Task.Delay(240);
            Check(panel!=null&&panel.window.IsVisible,"source remains open on unchanged document");
            sourceFixture.Title="Document B";
            await Task.Delay(420);
            sourceFixture.Close();
            Check(panel==null,"same-window document switch closes active WPF comparison");
            Check(win.WindowState==WindowState.Minimized&&panel==null,"close returns to original program without bringing main window forward");
        }
    }
}
