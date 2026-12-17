using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text;
using System.IO;

namespace QingYi {
    internal sealed class Picture : FrameworkElement {
        internal BitmapSource Image;
        internal Int32Rect Area;
        internal event Action Changed, Selected;
        internal double Scale=1;
        internal bool Compact;
        internal double FitLimit=3;
        internal bool HasArea {get {return Area.Width>0&&Area.Height>0;}}
        internal bool IsFull {get{return !HasArea|| (Area.Width==Image.PixelWidth&&Area.Height==Image.PixelHeight);}}
        internal Int32Rect Current {get{return HasArea?Area:new Int32Rect(0,0,Image.PixelWidth,Image.PixelHeight);}}
        double x,y;
        int drag;
        Point anchor, start, origin;
        Int32Rect last;
        bool fit=true;
        int hovered=-1;
        static readonly SolidColorBrush ink=Outline.Brush(Outline.Frame);
        static readonly SolidColorBrush tip=Outline.Brush(Outline.Tip);
        static readonly SolidColorBrush tint=Outline.Brush(Outline.MistBlue,Outline.SelectedAlpha);
        static readonly SolidColorBrush picking=Outline.Brush(Outline.MistBlue,Outline.DragAlpha);
        static readonly SolidColorBrush veil=new SolidColorBrush(Color.FromArgb(51,28,44,69));
        static readonly Pen edge=new Pen(ink,1.25);
        static readonly Pen ring=new Pen(Brushes.White,1.5);
        static readonly Pen border=new Pen(Brushes.White,2.5);
        internal Picture() {
            Focusable=true;
            Cursor=Cursors.Cross;
            SizeChanged+=delegate {if (Image!=null) {if(fit) Fit(); else Update();}};
        }
        internal void Load(BitmapSource b) {
            Cancel();
            hovered=-1;
            Image=b;
            Area=Int32Rect.Empty;
            Visibility=b==null?Visibility.Collapsed:Visibility.Visible;
            Fit();
        }
        internal void Fit() {
            if(Image==null) return;
            fit=true;
            Scale=Fitted();
            x=(ActualWidth-Scale*Image.PixelWidth)/2;
            y=(ActualHeight-Scale*Image.PixelHeight)/2;
            Update();
        }
        double Fitted() {
            double padding=Compact?12:42;
            // Tolerate fractional layout rounding so a native-sized capture stays pixel aligned.
            double fitW=(ActualWidth-padding)/Image.PixelWidth,fitH=(ActualHeight-padding)/Image.PixelHeight;
            if(Compact&&ActualWidth+1>=padding+Image.PixelWidth*FitLimit&&
               ActualHeight+1>=padding+Image.PixelHeight*FitLimit)return FitLimit;
            return Math.Max(.001,Math.Min(FitLimit,Math.Min(fitW,fitH)));
        }
        internal Point Project(Point p) {return new Point(x+p.X*Scale,y+p.Y*Scale);}
        internal void Zoom(double factor) {ZoomAt(factor,new Point(ActualWidth/2,ActualHeight/2));}
        void ZoomAt(double factor,Point p) {
            if(Image==null||drag!=0) return;
            fit=false;
            double next=Clamp(Scale*factor,Math.Min(.1,Fitted()),12);
            x=p.X-(p.X-x)*next/Scale;y=p.Y-(p.Y-y)*next/Scale;Scale=next;
            Update();
        }
        static double Clamp(double val,double min,double max){return Math.Max(min,Math.Min(val,max));}
        void Update() {
            double w=Image.PixelWidth*Scale,h=Image.PixelHeight*Scale;
            x=w<=ActualWidth?(ActualWidth-w)/2:Clamp(x,ActualWidth-w-15,15);
            y=h<=ActualHeight?(ActualHeight-h)/2:Clamp(y,ActualHeight-h-15,15);
            InvalidateVisual(); if(Changed!=null)Changed();
        }
        protected override void OnRender(DrawingContext d) {
            if(Image==null) return;
            d.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
            Rect r=new Rect(x,y,Image.PixelWidth*Scale,Image.PixelHeight*Scale);
            d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(20,32,51,77)),null,new Rect(r.X-1,r.Y+2,r.Width+2,r.Height+2),3,3);
            d.DrawRectangle(Brushes.White,null,r);
            d.DrawImage(Image,r);
            if(Compact&&!HasArea) {
                var outline=r;outline.Inflate(1,1);
                d.DrawRectangle(null,new Pen(ink,1),outline);
            }
            if(!HasArea) return;
            Rect a=SelectedRect();
            d.DrawGeometry(veil,null,new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(r),new RectangleGeometry(a)));
            // The wash is visual only. Encoding reads the original Image and Area.
            d.DrawRectangle(drag==1?picking:tint,border,a);
            d.DrawRectangle(null,edge,a);
            var corners=Corners(a);
            for(int i=0;i<corners.Length;i++){
                double radius=hovered==i?5:4;
                d.DrawEllipse(hovered==i?tip:ink,ring,corners[i],radius,radius);
            }
        }
        Point[] Corners(Rect a){return new Point[]{a.TopLeft,a.TopRight,a.BottomRight,a.BottomLeft};}
        Rect SelectedRect() { return new Rect(x+Area.X*Scale,y+Area.Y*Scale,Area.Width*Scale,Area.Height*Scale); }
        int Handle(Point p) {
            if(HasArea){
                var cs=Corners(SelectedRect());
                for(int i=0;i<4;i++)if((cs[i]-p).Length<=10)return i;
            }
            return -1;
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e) {
            ZoomAt(e.Delta>0?1.2:1/1.2,e.GetPosition(this));e.Handled=true;
        }
        protected override void OnMouseDown(MouseButtonEventArgs e) {
            if(Image==null||drag!=0)return;
            if(e.ChangedButton!=MouseButton.Left&&e.ChangedButton!=MouseButton.Middle)return;
            Focus(); var p=e.GetPosition(this); int grip=Handle(p);
            var pan=e.ChangedButton==MouseButton.Middle||Keyboard.IsKeyDown(Key.Space);
            if(!pan && grip<0 && !new Rect(x,y,Image.PixelWidth*Scale,Image.PixelHeight*Scale).Contains(p))return;
            if(!CaptureMouse())return;
            start=p; origin=new Point(x,y); last=Area;
            hovered=-1;
            if(pan){fit=false; drag=2; Cursor=Cursors.SizeAll;}
            else if(grip>=0){anchor=Corners(SelectedRect())[(grip+2)%4];drag=1;}
            else {anchor=p;drag=1;}
            InvalidateVisual();
            e.Handled=true;
        }
        internal Int32Rect Between(Point p,Point q) {
            int l=(int)Clamp(Math.Floor((Math.Min(p.X,q.X)-x)/Scale+1e-6),0,Image.PixelWidth);
            int t=(int)Clamp(Math.Floor((Math.Min(p.Y,q.Y)-y)/Scale+1e-6),0,Image.PixelHeight);
            int r=(int)Clamp(Math.Ceiling((Math.Max(p.X,q.X)-x)/Scale-1e-6),l,Image.PixelWidth);
            int b=(int)Clamp(Math.Ceiling((Math.Max(p.Y,q.Y)-y)/Scale-1e-6),t,Image.PixelHeight);
            return new Int32Rect(l,t,r-l,b-t);
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            if(Image==null)return;
            var p=e.GetPosition(this);
            if(drag==0){
                int grip=Handle(p);
                bool pan=Keyboard.IsKeyDown(Key.Space);
                Cursor=pan?Cursors.SizeAll:grip<0?Cursors.Cross:grip%2==0?Cursors.SizeNWSE:Cursors.SizeNESW;
                int next=pan?-1:grip;
                if(next!=hovered){hovered=next;InvalidateVisual();}
                return;
            }
            if(drag==1) Area=Between(anchor,p);
            else {x=origin.X+p.X-start.X;y=origin.Y+p.Y-start.Y;}
            Update();
        }
        protected override void OnMouseUp(MouseButtonEventArgs e) {
            if(drag==0)return;
            bool pick=drag==1; drag=0;
            ReleaseMouseCapture(); Cursor=Cursors.Cross;
            if(!pick)return;
            Point p=e.GetPosition(this);
            var target=Between(anchor,p);
            if(target.Width<5||target.Height<5||(p-start).Length<3){Area=last;Update();return;}
            Commit(target);
        }
        internal void Commit(Int32Rect region){
            hovered=-1;Area=region;Update();if(Selected!=null)Selected();
        }
        protected override void OnMouseLeave(MouseEventArgs e){
            base.OnMouseLeave(e);
            if(hovered>=0){hovered=-1;InvalidateVisual();}
        }
        protected override void OnLostMouseCapture(MouseEventArgs e){Cancel();}
        internal bool Cancel(){
            if(drag==0)return false;
            drag=0; Area=last;ReleaseMouseCapture();Cursor=Cursors.Cross;Update();return true;
        }
        // P5 grayscale. Treat transparent pixels like the white preview background.
        internal static string Encode(BitmapSource source,Int32Rect crop) {
            BitmapSource part=new CroppedBitmap(source,crop);
            double scale=Math.Min(1,Math.Min(4800.0/Math.Max(crop.Width,crop.Height),Math.Sqrt(11900000.0/crop.Width/crop.Height)));
            if(scale<1)part=new TransformedBitmap(part,new ScaleTransform(scale,scale));
            var pixel=new FormatConvertedBitmap(part,PixelFormats.Pbgra32,null,0);
            int w=pixel.PixelWidth,h=pixel.PixelHeight;
            byte[] line=new byte[w*4*Math.Min(h,64)], header=Encoding.ASCII.GetBytes("P5\n"+w+" "+h+"\n255\n");
            byte[] result=new byte[w*h+header.Length]; header.CopyTo(result,0);
            int offset=header.Length;
            for(int y=0;y<h;y+=64) {
                int n=Math.Min(h-y,64);
                pixel.CopyPixels(new Int32Rect(0,y,w,n),line,w*4,0);
                for(int i=0;i<n*w*4;i+=4){
                    int gray=(line[i]*29+line[i+1]*150+line[i+2]*77+128)>>8;
                    result[offset++]=(byte)Math.Min(255,255-line[i+3]+gray);
                }
            }
            return Convert.ToBase64String(result);
        }
    }
}
