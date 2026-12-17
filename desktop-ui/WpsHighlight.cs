using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace QingYi {
    internal sealed partial class Desktop {
        internal sealed class WpsHighlight {
            internal Rectangle Area;
            internal BitmapSource Image;
            [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
            [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint kind);
            internal static Rectangle Limit(Rectangle bounds,Point a,Point b){
                // Allow for whole-word snapping and wrapped selections. Never
                // request a desktop screenshot or examine other monitors.
                int dx=Math.Abs(a.X-b.X),dy=Math.Abs(a.Y-b.Y);
                int side=dy>14?Math.Max(520,900-dx/2):dx<5?210:46;
                var box=Rectangle.FromLTRB(Math.Min(a.X,b.X)-side,Math.Min(a.Y,b.Y)-44,
                    Math.Max(a.X,b.X)+side+1,Math.Max(a.Y,b.Y)+45);
                if(box.Width>3200||box.Height>1400||box.Width*box.Height>3000000)return Rectangle.Empty;
                return Rectangle.Intersect(bounds,box);
            }
            static bool InDocument(IntPtr owner,Point p){
                var window=WindowFromPoint(p);
                var root=GetAncestor(window,2);
                if(root==owner)return true;
                if(root==IntPtr.Zero||!GetBounds(owner).Contains(p))return false;
                uint pid;
                GetWindowThreadProcessId(window,out pid);
                if(pid==0)return false;
                using(var proc=System.Diagnostics.Process.GetProcessById((int)pid)){
                    var name=proc.ProcessName.ToLowerInvariant();
                    return name=="wpspdf"||name=="wps"||name=="wpspdfview";
                }
            }
            internal static WpsHighlight Capture(IntPtr owner,Point a,Point b){
                try{
                    if(owner!=GetForegroundWindow()||!InDocument(owner,b)||!InDocument(owner,a))return null;
                    var screen=System.Windows.Forms.Screen.FromPoint(b).Bounds;
                    var box=Limit(Rectangle.Intersect(screen,GetBounds(owner)),a,b);
                    if(box.Width<5||box.Height<5)return null;
                    using(var frame=new Bitmap(box.Width,box.Height,PixelFormat.Format32bppRgb)){
                        if(!Snip.ReadPixels(frame,box)||owner!=GetForegroundWindow())return null;
                        var hit=Find(frame,box.Location,a,b);
                        if(hit==null)return null;
                        var r=hit.Area;
                        foreach(var p in new[]{r.Location,new Point(r.Right-1,r.Bottom-1),new Point(r.Left+r.Width/2,r.Top+r.Height/2)})
                            if(!InDocument(owner,p))return null;
                        return hit;
                    }
                }catch{return null;}
            }
            static int Distance(Rectangle r,Point p){
                int dx=Math.Max(0,Math.Max(p.X-r.Right,r.Left-p.X));
                int dy=Math.Max(0,Math.Max(p.Y-r.Bottom,r.Top-p.Y));
                return Math.Max(dx,dy);
            }
            internal static WpsHighlight Find(Bitmap frame,Point offset,Point a,Point b){
                int w=frame.Width,h=frame.Height;
                a.Offset(-offset.X,-offset.Y);b.Offset(-offset.X,-offset.Y);
                var buf=new byte[4*w*h];
                var pixels=frame.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                try{
                    for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(pixels.Scan0,y*pixels.Stride),buf,4*w*y,4*w);
                }finally{frame.UnlockBits(pixels);}
                // A highlight has a substantial blue background both between and
                // around glyphs. Ignore individual blue links, rules and the caret.
                var blue=new bool[w*h];
                var row=new int[h];
                for(int k=0;k<blue.Length;k++){
                    int i=4*k,r=buf[i+2],g=buf[i+1],v=buf[i];
                    if(v>=174&&v-r>=23&&v-g>=9&&g-r>=3&&g>=110){
                        blue[k]=true;row[k/w]++;
                    }
                }
                var bands=new List<Rectangle>();
                for(int y=0;y<h;){
                    if(row[y]<4){y++;continue;}
                    int top=y;
                    while(y<h&&row[y]>=4)y++;
                    int height=y-top;
                    if(height<7||height>Math.Max(90,Math.Abs(a.Y-b.Y)+76))continue;
                    int begin=-1,end=0,ink=0;
                    for(int x=0;x<=w;x++){
                        int count=0;
                        if(x<w)for(int j=top;j<y;j++)if(blue[j*w+x])count++;
                        if(count>=Math.Max(2,height/3)){
                            if(begin<0)begin=x;
                            end=x+1;ink+=count;
                        }else if(begin>=0&&(x==w||x-end>5)){
                            var rect=Rectangle.FromLTRB(begin,top,end,y);
                            if(rect.Width>=5&&ink>=rect.Width*height*.28&&
                               rect.Bottom>=Math.Min(a.Y,b.Y)-11&&rect.Top<=Math.Max(a.Y,b.Y)+11)bands.Add(rect);
                            begin=-1;ink=0;
                        }
                    }
                }
                if(!bands.Exists(r=>Distance(r,a)<=30)||!bands.Exists(r=>Distance(r,b)<=30))return null;
                var area=Rectangle.Empty;
                var spans=new List<Rectangle>();
                int textPixels=0;
                foreach(var r in bands){
                    if(r.Left==0||r.Right==w||r.Top==0||r.Bottom==h)continue;
                    if(Distance(r,a)>30&&Distance(r,b)>30&&
                       (r.Top<=Math.Min(a.Y,b.Y)||r.Bottom>=Math.Max(a.Y,b.Y)))continue;
                    // Reject solid toolbar buttons with no dark text.
                    int dark=0;
                    for(int j=r.Top;j<r.Bottom;j++)for(int x=r.Left;x<r.Right;x++)
                        if(buf[(j*w+x)*4+1]<115)dark++;
                    if(dark<4)continue;
                    textPixels+=dark;
                    spans.Add(r);
                    area=area.IsEmpty?r:Rectangle.Union(area,r);
                }
                if(textPixels<6||!spans.Exists(r=>Distance(r,a)<=30)||!spans.Exists(r=>Distance(r,b)<=30))return null;
                if(Math.Abs(a.Y-b.Y)<5&&Math.Abs(a.X-b.X)<5&&area.Width>390)return null;
                // For wrapped text, leave everything outside the highlights blank,
                // including neighbours on the first and last lines.
                int stride=area.Width*4;
                var data=new byte[stride*area.Height];
                for(int i=0;i<data.Length;i++)data[i]=255;
                foreach(var r in spans){
                    for(int j=r.Top;j<r.Bottom;j++)for(int x=r.Left;x<r.Right;x++){
                        int i=4*(j*w+x),outPos=4*(x-area.X)+stride*(j-area.Y);
                        int lum=(buf[i]*29+buf[i+1]*150+buf[i+2]*77+128)>>8;
                        byte value=(byte)Math.Min(255,lum*255/213);
                        data[outPos]=data[outPos+1]=data[outPos+2]=value;
                    }
                }
                var source=BitmapSource.Create(area.Width,area.Height,96,96,System.Windows.Media.PixelFormats.Bgr32,null,data,stride);
                source.Freeze();
                area.Offset(offset);
                return new WpsHighlight{Area=area,Image=source};
            }
        }
    }
}
