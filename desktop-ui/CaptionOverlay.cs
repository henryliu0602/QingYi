using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using GPoint = System.Drawing.Point;
using Bounds = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;
using Cursor = System.Windows.Forms.Cursor;

namespace QingYi {
    // Two independent, non-activating windows keep video clicks working even
    // while the controls are visible. Do not attach them to the minimizable UI.
    internal sealed class CaptionOverlay {
        const int ExStyle=-20, NoActivate=0x08000000, ToolWindow=0x80, ClickThrough=0x20;
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(GPoint point,uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);

        readonly Window text, tools;
        readonly Border plate;
        readonly TextBlock en, zh, idle;
        readonly DispatcherTimer hover=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(100) };
        readonly string[] modes={"双语","中文","英文"};
        readonly Button mode;
        int display, scaleStep, grace;
        bool shown, closed, listening;
        GPoint anchor, offset;
        Bounds textBounds, toolBounds;

        static SolidColorBrush Ink(byte a,byte r,byte g,byte b){
            return new SolidColorBrush(Color.FromArgb(a,r,g,b));
        }
        static Window Layer(string title,Border content,bool pass){
            var w=new Window {
                Title=title, WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
                AllowsTransparency=true, Background=Brushes.Transparent, Topmost=true,
                ShowActivated=false, ShowInTaskbar=false, Focusable=false, UseLayoutRounding=true,
                WindowStartupLocation=WindowStartupLocation.Manual, Width=1, Height=1, Content=content,
                FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI")
            };
            w.SourceInitialized+=delegate {
                var h=new WindowInteropHelper(w).Handle;
                SetWindowLong(h,ExStyle,GetWindowLong(h,ExStyle)|NoActivate|ToolWindow|(pass?ClickThrough:0));
            };
            return w;
        }
        static TextBlock Line(Brush foreground){
            return new TextBlock {
                Foreground=foreground, FontWeight=FontWeights.SemiBold, TextAlignment=TextAlignment.Center,
                TextWrapping=TextWrapping.Wrap, Effect=new DropShadowEffect {
                    BlurRadius=3, ShadowDepth=1, Direction=270, Color=Colors.Black, Opacity=.98
                }
            };
        }
        static Button Tool(string name,string hint,Action action){
            var shape=new FrameworkElementFactory(typeof(Border));
            shape.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));
            shape.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            var label=new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            label.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            shape.AppendChild(label);
            var button=new Button {
                Content=name, ToolTip=hint, Focusable=false, Cursor=Cursors.Hand, FontSize=14,
                Width=44, Height=29, Foreground=Brushes.White, Background=Brushes.Transparent,
                Template=new ControlTemplate(typeof(Button)){ VisualTree=shape }
            };
            button.MouseEnter+=delegate {button.Background=Ink(48,220,237,255);};
            button.MouseLeave+=delegate {button.Background=Brushes.Transparent;};
            button.Click+=delegate {action();};
            return button;
        }
        internal CaptionOverlay(Action stop){
            var lines=new StackPanel();
            en=Line(Brushes.White);
            zh=Line(Ink(255,255,229,145));
            zh.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            idle=new TextBlock {Text="●  听译中",FontSize=12,Foreground=Ink(255,166,246,225)};
            lines.Children.Add(en);
            lines.Children.Add(zh);
            lines.Children.Add(idle);
            plate=new Border {CornerRadius=new CornerRadius(9),Child=lines};
            text=Layer("轻译 · 双语字幕",plate,true);

            var bar=new StackPanel {Orientation=Orientation.Horizontal};
            var grip=new TextBlock {
                Text="⠿  移动",FontSize=13,Padding=new Thickness(9,5,10,5),Cursor=Cursors.SizeAll,
                Foreground=Ink(255,181,207,221),Background=Brushes.Transparent,ToolTip="拖动调整字幕位置"
            };
            grip.MouseLeftButtonDown+=delegate {
                var p=Cursor.Position;
                offset=new GPoint(anchor.X-p.X,anchor.Y-p.Y);
                grip.CaptureMouse();
            };
            grip.MouseMove+=delegate {
                if(!grip.IsMouseCaptured)return;
                var p=Cursor.Position;
                anchor=new GPoint(p.X+offset.X,p.Y+offset.Y);
                Layout();
            };
            grip.MouseLeftButtonUp+=delegate {grip.ReleaseMouseCapture();};
            bar.Children.Add(grip);
            mode=Tool(modes[0],"切换双语、中文或英文字幕",delegate{
                display=(display+1)%modes.Length;mode.Content=modes[display];Layout();
            });
            mode.Foreground=Ink(255,156,241,219);
            bar.Children.Add(mode);
            bar.Children.Add(Tool("A−","缩小字幕",delegate {scaleStep=Math.Max(-4,scaleStep-1);Layout();}));
            bar.Children.Add(Tool("A+","放大字幕",delegate {scaleStep=Math.Min(8,scaleStep+1);Layout();}));
            var end=Tool("停止","关闭听译并停止声音采集",stop);
            end.Foreground=Ink(255,255,185,172);
            bar.Children.Add(end);
            tools=Layer("轻译 · 字幕控制",new Border {
                Background=Ink(242,18,30,42),Padding=new Thickness(4),CornerRadius=new CornerRadius(10),Child=bar
            },false);
            hover.Tick+=delegate {
                var p=Cursor.Position;
                if(textBounds.Contains(p)||grip.IsMouseCaptured||(tools.IsVisible&&toolBounds.Contains(p))){
                    grace=5;
                    if(!tools.IsVisible)Place(tools,toolBounds);
                }else if(tools.IsVisible&&--grace<=0)tools.Hide();
            };
        }
        internal void Listening(){listening=true;Layout();}
        internal void Show(){
            if(closed||shown)return;
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            anchor=new GPoint(area.Left+area.Width/2,area.Bottom-area.Height/10);
            shown=true;
            Layout();
            hover.Start();
        }
        internal void Set(string english,string chinese){
            if(closed)return;
            en.Text=(english??"").Trim();
            zh.Text=(chinese??"").Trim();
            if(shown)Layout();
        }
#if QA
        internal FrameworkElement PanelForTest {get{return plate;}}
#endif
        internal void Close(){
            if(closed)return;
            closed=true;
            hover.Stop();
            tools.Close();
            text.Close();
        }
        static void Place(Window w,Bounds b){
            var h=new WindowInteropHelper(w).EnsureHandle();
            // Set physical screen coordinates before first paint (including negative origins).
            SetWindowPos(h,new IntPtr(-1),b.X,b.Y,b.Width,b.Height,0x10);
            if(!w.IsVisible)w.Show();
        }
        static int Clamp(int n,int min,int max){return Math.Max(min,Math.Min(max,n));}
        void Layout(){
            var area=Screen.FromPoint(anchor).WorkingArea;
            uint x,y;
            double dpi=GetDpiForMonitor(MonitorFromPoint(anchor,2),0,out x,out y)==0?Math.Max(1,x/96.0):1;
            double size=Math.Max(21,Math.Min(30,area.Height/dpi*.026))+scaleStep*2;
            en.FontSize=size*.88;
            zh.FontSize=size;
            zh.LineHeight=Math.Ceiling(size*1.36);
            bool english=display!=1&&en.Text.Length!=0;
            bool chinese=display!=2&&zh.Text.Length!=0;
            bool waiting=!english&&!chinese;
            bool pending=en.Text.Length!=0&&zh.Text.Length==0;
            idle.Text=!listening?"正在加载听译模型…":display==1&&pending?"正在翻译…":"●  听译中";
            en.Visibility=english?Visibility.Visible:Visibility.Collapsed;
            zh.Visibility=chinese?Visibility.Visible:Visibility.Collapsed;
            idle.Visibility=waiting?Visibility.Visible:Visibility.Collapsed;
            plate.Background=Ink((byte)(waiting?193:142),7,14,21);
            plate.Padding=waiting?new Thickness(10,4,10,4):new Thickness(15,6,15,7);
            plate.Measure(new Size(area.Width*.86/dpi,double.PositiveInfinity));
            int width=(int)Math.Ceiling(plate.DesiredSize.Width*dpi)+2;
            int height=(int)Math.Ceiling(plate.DesiredSize.Height*dpi)+2;
            // Reserve the translated line outside the tinted plate. The English
            // baseline stays in place when the first Chinese result arrives.
            int reserve=display==0&&pending?(int)Math.Round(zh.LineHeight*dpi):0;
            int tw=(int)Math.Ceiling(252*dpi), th=(int)Math.Ceiling(38*dpi), gap=(int)(5*dpi);
            anchor.Y=Clamp(anchor.Y,area.Top+height+reserve,area.Bottom-th-gap);
            anchor.X=Clamp(anchor.X,area.Left+tw/2,area.Right-tw/2);
            textBounds=new Bounds(Clamp(anchor.X-width/2,area.Left,area.Right-width),anchor.Y-height-reserve,width,height);
            toolBounds=new Bounds(anchor.X-tw/2,anchor.Y+gap,tw,th);
            Place(text,textBounds);
            if(tools.IsVisible)Place(tools,toolBounds);
        }
    }
}
