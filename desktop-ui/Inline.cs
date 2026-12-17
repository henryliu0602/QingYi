using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Bounds=System.Drawing.Rectangle;
using GPoint=System.Drawing.Point;
using Screen=System.Windows.Forms.Screen;

namespace QingYi {
    internal sealed partial class Desktop {
        // A screenshot is located in physical desktop coordinates. Its pixels never
        // become a second picture surface in the screen translation window.
        internal static Placement Beside(Bounds work, Bounds anchor, double dpi, double lines) {
            return FitBeside(work,anchor,dpi,delegate {return lines;},false);
        }

        // A candidate is usable only when the complete translation, controls and
        // pronunciation row fit. Remeasure after every change of available width.
        internal static Placement FitBeside(Bounds work,Bounds anchor,double dpi,Func<double,double> measure,bool force){
            Func<double,int> px=n=>(int)Math.Ceiling(dpi*n);
            int gap=px(3), shadow=px(6), safe=px(3), foot=px(46), trim=px(14);
            var room=Bounds.Inflate(work,-safe,-safe);
            int minW=Math.Min(room.Width,px(350));
            int normal=Math.Min(room.Width,Math.Max(px(484),anchor.Width+shadow*2));
            int below=room.Bottom-anchor.Bottom-gap,above=anchor.Top-room.Top-gap;
            int left=anchor.Left-room.Left-gap,right=room.Right-anchor.Right-gap;
            Func<int,int> height=w=>foot+trim+px(Math.Max(58,measure(w/dpi)));
            Func<string,int,int,int,int,Placement> create=(side,x,y,w,h)=>new Placement{
                Side=side,Footer=foot/dpi,
                Outer=new Bounds(Within(x,room.Left,room.Right-w),Within(y,room.Top,room.Bottom-h),w,h)};
            if(!force){
                foreach(string side in new[]{"below","above",right>=left?"right":"left",right>=left?"left":"right"}){
                    bool vertical=side=="below"||side=="above";
                    int maxW=vertical?room.Width:Math.Min(room.Width,side=="left"?left:right);
                    int maxH=vertical?Math.Min(room.Height,side=="below"?below:above):room.Height;
                    if(maxW<minW||maxH<foot+trim+px(58))continue;
                    int w=Math.Min(maxW,normal);
                    int h=height(w);
                    if(h>maxH&&w<maxW&&height(maxW)<=maxH){
                        // Select a width close to the original instead of stretching
                        // a short paragraph across an entire wide monitor.
                        int lo=w,hi=maxW;
                        while(hi-lo>px(24)){
                            int mid=(hi+lo)/2;
                            if(height(mid)<=maxH)hi=mid;else lo=mid;
                        }
                        w=hi;h=height(w);
                    }
                    if(h>maxH)continue;
                    int x=vertical?anchor.Left-shadow:side=="left"?anchor.Left-gap-w:anchor.Right+gap;
                    int y=vertical?(side=="below"?anchor.Bottom+gap:anchor.Top-gap-h):anchor.Top-shadow;
                    return create(side,x,y,w,h);
                }
            }
            // Use the actual source location when no neighbouring rectangle fits.
            // Expand toward free space and paginate only after using the whole screen.
            int width=normal, tall=height(width);
            if(tall>room.Height&&width<room.Width){
                width=room.Width;tall=height(width);
            }
            // When possible keep the switch below the last line of the original.
            int size=Math.Min(room.Height,Math.Max(tall,anchor.Height+shadow*2+foot));
            return create("overlay",anchor.Left-shadow,anchor.Top-shadow,width,size);
        }

        sealed partial class Comparison {
            readonly Bounds original;
            Bounds full;
            Outline outline;
            bool picking;
            internal Bounds ActiveArea { get{return anchor;} }

            void SetupStrip(){
                window.Title="轻译 · 选区译文";
                window.ShowActivated=false;
                Find<Border>("ImagePanel").Visibility=Visibility.Collapsed;
                Find<RowDefinition>("PhotoRow").Height=new GridLength(0);
                Btn("Fit").Visibility=Visibility.Collapsed;
                Btn("Subselect").Click+=delegate{PickInside();};
                Btn("All").Click+=delegate{UseRegion(Bounds.Empty);};
                Btn("All").ToolTip="恢复第一次截图的整个选区";
                Btn("All").Content="全选";
                Btn("All").IsEnabled=false;
                Find<Border>("Handle").ToolTip="拖动底栏可以移动译文条";
                window.StateChanged+=delegate{
                    if(window.WindowState==WindowState.Minimized){StopTracking();HideOutline();}
                    else if(window.IsVisible&&!closed&&!picking){StartTracking();Reposition();ShowOutline();}
                };
            }
            internal void UseRegion(Bounds relative){
                if(closed||file)return;
                var chosen=Bounds.Intersect(relative,new Bounds(0,0,original.Width,original.Height));
                bool all=chosen.IsEmpty||chosen.Size==original.Size;
                anchor=all?full:new Bounds(full.Left+chosen.X,full.Top+chosen.Y,chosen.Width,chosen.Height);
                Btn("All").IsEnabled=!all;
                manual=Bounds.Empty;forceOverlay=false;plainView=false;parallel=false;Reveal();
                ++copyVersion;Find<TextBlock>("CopyLabel").Text="复制译文";
                app.view.Commit(all?Int32Rect.Empty:new Int32Rect(chosen.X,chosen.Y,chosen.Width,chosen.Height));
                if(window.IsVisible){Reposition();ShowOutline();}
            }
            void PickInside(){
                if(closed||file||picking||app.snipping)return;
                app.snipping=true;picking=true;
                try {
                    Hide();
                    var next=Subselect.Pick(full);
                    if(!next.IsEmpty)UseRegion(next);
                }finally{
                    picking=false;app.snipping=false;
                    if(!closed&&!app.closing)Show();
                }
            }
            void ShowOutline(){
                if(!inPlace&&!file&&!closed&&!peeking&&anchor.Width>1&&anchor.Height>1&&window.IsVisible&&window.WindowState!=WindowState.Minimized&&!picking){
                    if(outline==null)outline=new Outline();
                    outline.Place(anchor,handle);
                }
            }
            void HideOutline(){if(outline!=null)outline.Hide();}
            void DisposeOutline(){
                StopTracking();
                if(outline!=null){outline.Dispose();outline=null;}
            }

            // Track only the lifetime of the selected surface. No screen polling.
            [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(GPoint screenPoint);
            [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint mode);
            [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
            [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
            [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
            [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
            IntPtr sourceHandle=IntPtr.Zero;
            Bounds sourceBox;
            DispatcherTimer watch;
            void RememberSource(){
#if !QA
                var at=new GPoint(full.Left+full.Width/2,full.Top+full.Height/2);
                IntPtr handleAt=GetAncestor(WindowFromPoint(at),2);
                var active=GetForegroundWindow();
                if(handleAt==IntPtr.Zero||handleAt==GetDesktopWindow()||handleAt==GetShellWindow()||handleAt==app.hwnd)handleAt=active;
                if(handleAt==IntPtr.Zero||handleAt==app.hwnd)return;
                var initial=GetBounds(handleAt);
                if(!initial.Contains(at)||initial.Width<10||!IsWindowVisible(handleAt)||IsIconic(handleAt)){
                    handleAt=active;initial=GetBounds(active);
                    if(handleAt==IntPtr.Zero||handleAt==app.hwnd||initial.IsEmpty)return;
                }
                initialForeground=active;
                caption=CaptionStamp(handleAt);
                sourceHandle=handleAt;sourceBox=initial;
#endif
            }
            void StartTracking(){
                if(file||closed||sourceHandle==IntPtr.Zero||watch!=null)return;
                watch=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(160)};
                watch.Tick+=Follow;
                watch.Start();
#if !QA
                WatchNavigation(true);
#endif
            }
            void StopTracking(){
                if(watch==null)return;
                WatchNavigation(false);
                watch.Stop();watch.Tick-=Follow;watch=null;
            }
            void Follow(object sender,EventArgs args){
                if(dragging||picking||closed||!window.IsVisible||sourceHandle==IntPtr.Zero||languages.IsOpen)return;
                if(!IsWindowVisible(sourceHandle)||IsIconic(sourceHandle)||SourceChanged()){
                    Close();return;
                }
                var next=GetBounds(sourceHandle);
                if(next.IsEmpty||next==sourceBox)return;
                int dx=next.X-sourceBox.X,dy=next.Y-sourceBox.Y;
                sourceBox=next;
                if(dx==0&&dy==0)return;
                full.Offset(dx,dy);anchor.Offset(dx,dy);
                if(!manual.IsEmpty)manual.Offset(dx,dy);
                Reposition();ShowOutline();
            }
        }
    }
}
