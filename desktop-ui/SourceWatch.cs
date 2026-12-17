using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using GPoint=System.Drawing.Point;

namespace QingYi {
    internal sealed partial class Desktop {
        sealed partial class Comparison {
            [DllImport("user32.dll",CharSet=CharSet.Unicode)]
            static extern int GetWindowText(IntPtr h,StringBuilder text,int limit);
            // The title itself is discarded. Compare it only while this card is alive.
            static int CaptionStamp(IntPtr h){
                var name=new StringBuilder(1024);
                return GetWindowText(h,name,name.Capacity)>0?name.ToString().GetHashCode():0;
            }
            int caption=0;
            IntPtr initialForeground;
            internal static bool SourceLeft(IntPtr active,IntPtr source,IntPtr start,IntPtr popup,int original,int current){
                return (active!=IntPtr.Zero&&active!=source&&active!=start&&active!=popup)||
                       (original!=0&&current!=0&&original!=current);
            }
            bool SourceChanged(){
#if QA
                return SourceLeft(sourceHandle,sourceHandle,initialForeground,handle,caption,CaptionStamp(sourceHandle));
#else
                var active=GetForegroundWindow();
                if(active==sourceHandle)initialForeground=sourceHandle;
                if(SourceLeft(active,sourceHandle,initialForeground,handle,caption,CaptionStamp(sourceHandle)))return true;
                if(active!=sourceHandle)return false;
                // Query page navigation only. No text or keyboard hook.
                return Down(0x21)||Down(0x22)||Down(0x74)||Down(0x1B)||
                    (Down(0x11)&&Down(0x09))||(Down(0x12)&&(Down(0x25)||Down(0x27)));
#endif
            }
            static bool Down(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}

            [StructLayout(LayoutKind.Sequential)]
            struct MouseDevice {public ushort Page,Usage;public uint Flags;public IntPtr Target;}
            [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(ref MouseDevice device,uint count,uint size);
            [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr input,uint command,IntPtr data,ref uint size,uint header);
            bool watchingMouse,scheduledClose;
            // A mouse-only sink exists for the lifetime of a visible translation.
            // Source programs keep their normal input. Ignore movement, coordinates
            // in the raw event, the translation itself and its open menus.
            void WatchNavigation(bool start){
                if(!start&&!watchingMouse)return;
                var d=new MouseDevice{Page=1,Usage=2,Flags=start?0x100u:1u,Target=start?handle:IntPtr.Zero};
                watchingMouse=RegisterRawInputDevices(ref d,1,(uint)Marshal.SizeOf(d))&&start;
            }
            internal static bool DismissMouse(int flags,bool onCard,bool menu,bool moving){
                return !onCard&&!menu&&!moving&&(flags&0x0F55)!=0;
            }
            void OnMouseInput(IntPtr message){
                if(closed||scheduledClose||dragging||picking||languages.IsOpen||!window.IsVisible)return;
                uint header=(uint)(8+2*IntPtr.Size), size=header+24;
                var data=Marshal.AllocHGlobal((int)size);
                try{
                    uint bytes=GetRawInputData(message,0x10000003,data,ref size,header);
                    if(bytes==uint.MaxValue||bytes<header+6||Marshal.ReadInt32(data)!=0)return;
                    int flags=Marshal.ReadInt16(data,(int)header+4);
                    if(!DismissMouse(flags,false,false,false))return;
                    GPoint cursor;
                    if(!GetCursorPos(out cursor))return;
                    if(inPlace){
                        if(bar.Contains(cursor))return;
                        if((flags&0xc00)==0&&!peeking&&placedPaper.Contains(cursor))return;
                    }else if(GetBounds(handle).Contains(cursor))return;
                    // Keep following the source when it is dragged by its title bar.
                    if((flags&1)!=0&&sourceBox.Contains(cursor)&&cursor.Y-sourceBox.Top<30*dpi)return;
                    scheduledClose=true;
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{
                        scheduledClose=false;
                        if(!closed&&watch!=null&&!picking&&!dragging&&!languages.IsOpen)Close();
                    }));
                }finally{Marshal.FreeHGlobal(data);}
            }
        }
    }
}
