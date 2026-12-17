using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Bounds=System.Drawing.Rectangle;
using GPoint=System.Drawing.Point;

namespace QingYi {
    internal sealed partial class Desktop {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out GPoint point);
        readonly SelectionGesture gesture=new SelectionGesture();
        Popup selectionHint;
        DispatcherTimer hintTimer;
        int selectionJob;
        double selectionPitch;
        Task<Picked> reading;
        sealed class Picked { internal double Pitch;internal string Text;internal Bounds Area; }

        void ToggleSelection(){
            if(closing||configuring||snipping)return;
            prefs.Hold=!prefs.Hold;
            bool saved=true;
            try{WritePrefs(prefs,SettingsPath);}catch{saved=false;}
            UpdateKeys();
            var label=prefs.Hold?"自动划词已开启":"自动划词已关闭";
            Tell(label+(saved?(prefs.Hold?"，拖选文字或双击单词即可翻译。":"。"):"。暂时无法保存设置，本次运行有效。"),!saved);
            HideSelectionHint();
#if !QA
            // A passive popup does not steal focus from the source application.
            var tip=new Border{
                Padding=new Thickness(15,9,15,9),CornerRadius=new CornerRadius(11),
                Background=new SolidColorBrush(Color.FromRgb(33,58,90)),
                IsHitTestVisible=false,
                Child=new TextBlock{
                    FontFamily=new FontFamily("Microsoft YaHei UI"),Foreground=Brushes.White,FontSize=14,
                    Text=(prefs.Hold?"●   ":"○   ")+label+(saved?"":"  ·  仅本次")
                }
            };
            selectionHint=new Popup{
                AllowsTransparency=true,StaysOpen=true,Focusable=false,IsHitTestVisible=false,
                Placement=PlacementMode.MousePoint,HorizontalOffset=16,VerticalOffset=18,Child=tip
            };
            selectionHint.IsOpen=true;
            hintTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1250)};
            hintTimer.Tick+=delegate{HideSelectionHint();};
            hintTimer.Start();
#endif
        }
        void HideSelectionHint(){
            if(hintTimer!=null){hintTimer.Stop();hintTimer=null;}
            if(selectionHint!=null){selectionHint.IsOpen=false;selectionHint=null;}
        }
        // Recognize a drag or a double click from primary-button transitions only.
        // An ordinary click does not request any text from UI Automation.
        internal sealed class SelectionGesture {
            internal bool Pressed {get;private set;}
            GPoint origin,lastClick;
            internal GPoint Start {get{return origin;}}
            IntPtr pressedWindow,lastWindow;
            long pressTime,lastTime;
            internal void Reset(){Pressed=false;lastWindow=pressedWindow=IntPtr.Zero;}
            internal bool Sample(bool down,GPoint point,IntPtr owner,long ms,int clickTime,int radiusX,int radiusY){
                if(down==Pressed)return false;
                Pressed=down;
                if(down){
                    origin=point;pressedWindow=owner;pressTime=ms;
                    return false;
                }
                if(owner==IntPtr.Zero||owner!=pressedWindow){Reset();return false;}
                bool drag=Math.Abs(origin.X-point.X)>=3||Math.Abs(origin.Y-point.Y)>=3;
                bool twice=lastWindow==owner&&pressTime-lastTime<=clickTime&&
                    Math.Abs(lastClick.X-origin.X)<=radiusX&&Math.Abs(lastClick.Y-origin.Y)<=radiusY;
                if(drag||twice){Reset();return true;}
                lastWindow=owner;lastTime=pressTime;lastClick=point;
                return false;
            }
        }
        void PollHold(object sender,EventArgs args){
            if(closing||configuring||snipping||!prefs.Hold||win.IsActive||(panel!=null&&panel.window.IsActive)){
                gesture.Reset();return;
            }
            int primary=System.Windows.Forms.SystemInformation.MouseButtonsSwapped?2:1;
            bool down=(GetAsyncKeyState(primary)&0x8000)!=0;
            if(down==gesture.Pressed)return;
            if(down){++selectionJob;HideSelectionHint();}
            GPoint point;
            if(!GetCursorPos(out point)){gesture.Reset();return;}
            var owner=GetForegroundWindow();
            var size=System.Windows.Forms.SystemInformation.DoubleClickSize;
            long ms=(long)(Stopwatch.GetTimestamp()*(1000.0/Stopwatch.Frequency));
            if(gesture.Sample(down,point,owner,ms,System.Windows.Forms.SystemInformation.DoubleClickTime,
                Math.Max(1,size.Width/2),Math.Max(1,size.Height/2)))TranslateSelection(owner,point,gesture.Start);
        }
        // UI Automation runs away from WPF. Ask only for a non-empty text selection
        // of the current application. No simulated Ctrl+C or clipboard polling.
        static Picked ReadSelection(IntPtr owner,GPoint cursor,bool automatic,GPoint? start=null,Action ready=null){
            bool safeWps=false;
            try {
                uint pid;
                GetWindowThreadProcessId(owner,out pid);
                if(pid==0||owner!=GetForegroundWindow())return null;
                using(var me=System.Diagnostics.Process.GetCurrentProcess())if(pid==(uint)me.Id)return null;
                bool wps=false;
                if(automatic){
                    using(var p=System.Diagnostics.Process.GetProcessById((int)pid)){
                        string name=p.ProcessName.ToLowerInvariant();
                        if(name=="chrome"||name=="msedge")return null;
                        wps=name=="wps"||name=="wpspdf"||name=="wpspdfview"||name=="wpp"||name=="et";
                    }
                }
                var limits=GetBounds(owner);
                // WPS hosts its PDF surface in a separate wpspdf.exe process.
                // Only the foreground WPS window and its own viewer subtree qualify.
                Func<int,bool> sameApp=id=>{
                    if(id==pid)return true;
                    if(!wps||id<=0)return false;
                    try{using(var child=System.Diagnostics.Process.GetProcessById(id)){
                        var kind=child.ProcessName.ToLowerInvariant();
                        return kind=="wps"||kind=="wpspdf"||kind=="wpspdfview";
                    }}catch{return false;}
                };
                var focus=AutomationElement.FocusedElement;
                if(focus!=null&&focus.Current.IsPassword)return null;
                var point=wps?AutomationElement.FromPoint(new Point(cursor.X,cursor.Y)):null;
                if(point!=null&&(point.Current.IsPassword||!sameApp(point.Current.ProcessId)))return null;
                if(wps&&start.HasValue&&limits.Contains(cursor)&&limits.Contains(start.Value)&&owner==GetForegroundWindow()){
                    if(point!=null){
                        var type=point.Current.ControlType;
                        if(type==ControlType.Button||type==ControlType.MenuItem||type==ControlType.ScrollBar||
                           type==ControlType.ToolBar||type==ControlType.TitleBar)return null;
                    }
                    safeWps=true;
                    if(ready!=null)ready();
                }
                foreach(var root in new[]{point,focus}){
                    var el=root;
                    for(int i=0;i<7&&el!=null;i++,el=TreeWalker.RawViewWalker.GetParent(el)){
                        if(!sameApp(el.Current.ProcessId))break;
                        if(el.Current.IsPassword||owner!=GetForegroundWindow())return null;
                        object pattern;
                        if(!el.TryGetCurrentPattern(TextPattern.Pattern,out pattern))continue;
                        try{
                            var ranges=((TextPattern)pattern).GetSelection();
                            if(ranges==null||ranges.Length!=1)continue;
                            var line=ranges[0].GetText(12001);
                            if(string.IsNullOrWhiteSpace(line))continue;
                            if(line.Length>12000)return null;
                            Bounds area=Bounds.Empty;double pitch=0;
                            try{
                                foreach(Rect box in ranges[0].GetBoundingRectangles()){
                                    if(box.IsEmpty||box.Width<1||box.Height<1)continue;
                                    if(box.Height<120)pitch=Math.Max(pitch,box.Height);
                                    var part=Bounds.Intersect(limits,Bounds.FromLTRB((int)Math.Floor(box.X),(int)Math.Floor(box.Y),
                                        (int)Math.Ceiling(box.Right),(int)Math.Ceiling(box.Bottom)));
                                    if(part.Width>0&&part.Height>0)area=area.IsEmpty?part:Bounds.Union(area,part);
                                }
                            }catch(NotSupportedException){}
                            if(automatic){
                                if(area.IsEmpty&&wps&&start.HasValue&&limits.Contains(cursor)){
                                    var first=start.Value;
                                    area=Bounds.Intersect(limits,Bounds.FromLTRB(Math.Min(first.X,cursor.X)-6,
                                        Math.Min(first.Y,cursor.Y)-12,Math.Max(first.X,cursor.X)+6,Math.Max(first.Y,cursor.Y)+12));
                                }
                                if(area.IsEmpty||!Bounds.Inflate(area,wps?52:28,wps?46:28).Contains(cursor))continue;
                            }
                            return new Picked{Text=line.Trim(),Area=area,Pitch=pitch};
                        }catch(InvalidOperationException){}
                         catch(NotSupportedException){}
                    }
                }
            }catch{}
            // Some WPS versions throw instead of returning an empty TextPattern.
            return safeWps&&owner==GetForegroundWindow()?new Picked():null;
        }
        async void TranslateSelection(IntPtr owner,GPoint cursor,GPoint start){
            int id=++selectionJob;
            Func<bool> active=()=>prefs.Hold&&id==selectionJob&&!closing&&!configuring&&!snipping&&
                !win.IsActive&&(panel==null||!panel.window.IsActive)&&owner==GetForegroundWindow();
            // Let the source application finish its own mouse-up event before
            // requesting its selection. The user never needs to hold the button.
            await Task.Delay(Math.Max(35,prefs.Delay));
            if(!active())return;
            var previous=reading;
            if(previous!=null&&!previous.IsCompleted){
                if(await Task.WhenAny(previous,Task.Delay(600))!=previous||!active())return;
            }
            var wpsReady=new TaskCompletionSource<bool>();
            var job=reading=Task.Run(()=>ReadSelection(owner,cursor,true,start,()=>wpsReady.TrySetResult(true)));
            var first=await Task.WhenAny(job,wpsReady.Task,Task.Delay(1600));
            if(!active())return;
            if(first==wpsReady.Task&&!job.IsCompleted)await Task.WhenAny(job,Task.Delay(350));
            if(!active())return;
            var hit=job.IsCompleted?await job:wpsReady.Task.IsCompleted?new Picked():null;
            if(hit==null)return;
            if(hit.Text!=null){DisplaySelection(hit.Text,hit.Area,hit.Pitch);return;}
            // Wait for WPS to paint its PDF selection after the pointer is released.
            await Task.Delay(75);
            if(!active())return;
            var mark=WpsHighlight.Capture(owner,start,cursor);
            if(mark==null&&active()){
                await Task.Delay(135);
                if(active())mark=WpsHighlight.Capture(owner,start,cursor);
            }
            if(mark==null||!active())return;
            SaveMain();Discard();Clear();
            win.Hide();restoreActive=false;
            Load(mark.Image);
            ShowComparison(mark.Area,false,true);
        }
        void DisplaySelection(string text,Bounds area,double pitch=0){
            selectionPitch=pitch;
            SaveMain();Discard();Clear();
            win.Hide();restoreActive=false;Mode(true);
            src.Text=text;
            StartText();
            ShowComparison(area,true);
        }
    }
}
