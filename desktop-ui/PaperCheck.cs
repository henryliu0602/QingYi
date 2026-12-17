using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Threading.Tasks;
using Bounds=System.Drawing.Rectangle;
using Pt=System.Drawing.Point;
namespace QingYi {
    internal sealed partial class Desktop {
        async Task PaperTest(string[] args){
            new System.Windows.Interop.WindowInteropHelper(win).EnsureHandle();
            lang.SelectedIndex=0;
            var dp=1.5;
            var screen=new Bounds(0,0,3840,2070);
            var pick=new Bounds(21,6,1191,1518);
            BitmapSource doc;
            using(var stream=File.OpenRead(args[1]))doc=new CroppedBitmap(Decode(stream),new Int32Rect(pick.X,pick.Y,pick.Width,pick.Height));
            Load(doc);await lastRequest;
            Check(places!=null&&places.Length>7,"original page only, independently positioned regions");
            bool title=false,summary=false,left=false,right=false;
            foreach(var block in places){
                if(block.y<.2&&block.w>.74&&block.heading&&block.text.Contains("机器人"))title=true;
                if(block.x>.32&&block.y>.3&&block.y<.36&&block.lines>=12)summary=true;
                if(block.x<.1&&block.y>.6&&block.lines>=10)left=true;
                if(block.x>.45&&block.y>.6&&block.lines>=10)right=true;
                if(block.x<0||block.y<0||block.x+block.w>1.0001||block.y+block.h>1.0001)
                    throw new Exception("block outside source");
            }
            Check(title&&summary&&left&&right,"heading, abstract and both columns retained");
            panel=new Comparison(this,pick,false);
            panel.Sync();panel.ArrangeCard(screen,dp);
            Check(panel.inPlace&&panel.layout.Outer.Width==pick.Width&&panel.bar.Width<pick.Width,"transparent page footprint and compact toolbar");
            RenderPage(doc,pick,dp,"paper");
            Check(panel.ink.Drawn==places.Length&&panel.ink.BodySize*dp>14&&panel.ink.BodySize*dp<26,"rendered "+panel.ink.Drawn+" blocks with body font "+panel.ink.BodySize*dp+" px");
            Check(panel.Btn("Close").ActualWidth>15&&panel.Btn("Overlay").ActualWidth>30,"paper controls laid out");
            Check(panel.Btn("Parallel").Visibility==Visibility.Visible,"side comparison available on wide screen");
            panel.parallel=true;
            panel.ArrangeCard(screen,dp);
            RenderPage(doc,pick,dp,"side");
            Check(panel.placedPaper.Left>pick.Right&&panel.placedPaper.Size==pick.Size,"parallel page keeps original size");
            panel.ArrangeCard(new Bounds(0,0,1800,2020),dp);
            Check(panel.placedPaper==pick&&!panel.parallel&&panel.Btn("Parallel").Visibility==Visibility.Collapsed,"narrow monitor keeps original position");
            panel.ArrangeCard(screen,dp);RenderPage(doc,pick,dp,"paper");
            panel.Btn("Overlay").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(panel.peeking&&panel.ink.Visibility==Visibility.Collapsed,"reveal paper without overlay");
            panel.Btn("Reveal").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!panel.peeking&&panel.ink.Visibility==Visibility.Visible,"return to mapped paragraphs");
            panel.Btn("Dock").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            panel.ArrangeCard(screen,dp);
            Check(!panel.inPlace&&panel.layout.Outer.Width<1600,"switch to constrained text panel");
            panel.Btn("Overlay").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            panel.ArrangeCard(screen,dp);
            Check(panel.inPlace,"return to original layout");
            Discard();Clear();
            using(var frame=new System.Drawing.Bitmap(args[2])){
                var start=new Pt(71,757);var stop=new Pt(527,1026);
                var region=WpsHighlight.Limit(new Bounds(0,0,frame.Width,frame.Height),start,stop);
                WpsHighlight selected;
                using(var local=frame.Clone(region,System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
                    selected=WpsHighlight.Find(local,region.Location,start,stop);
                    var other=WpsHighlight.Find(local,region.Location,stop,start);
                    Check(selected!=null&&other!=null&&selected.Area==other.Area,"multi-line drag in either direction");
                }
                Check(Math.Abs(selected.Area.Left-68)<5&&Math.Abs(selected.Area.Top-746)<5&&Math.Abs(selected.Area.Right-612)<6&&Math.Abs(selected.Area.Bottom-1036)<6,"WPS 11 lines "+selected.Area);
                Load(selected.Image);await lastRequest;
                Check(src.Text.Contains("global coordinate")&&src.Text.Contains("has been completed")&&!src.Text.Contains("equipped with lidar")&&dst.Text.Contains("障碍"),"OCR selected text only, no following paragraph");
                panel=new Comparison(this,selected.Area,false);
                panel.wpsSelection=true;panel.Sync();panel.ArrangeCard(screen,dp);
                Check(panel.inPlace,"WPS selection aligned to original region");
                RenderPage(selected.Image,selected.Area,dp,"wps-selection");
                Discard();Clear();
            }
            using(var stream=File.OpenRead(args[2]))doc=new CroppedBitmap(Decode(stream),new Int32Rect(15,1,620,1429));
            Load(doc);await lastRequest;
            Check(places!=null&&Array.TrueForAll(places,b=>b.y*1429>716||(b.y+b.h)*1429<675),"formula (4) remains visible through overlay");
            panel=new Comparison(this,new Bounds(15,1,620,1429),false);
            panel.Sync();panel.ArrangeCard(screen,dp);
            RenderPage(doc,panel.ActiveArea,dp,"wps-paper");
            Discard();Clear();
        }
        void RenderPage(BitmapSource source,Bounds pick,double scale,string name){
            var outer=panel.layout.Outer;
            var root=(FrameworkElement)panel.window.Content;
            var size=new Size(outer.Width/scale,outer.Height/scale);
            root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            var visual=new DrawingVisual();
            using(var g=visual.RenderOpen()){
                g.DrawRectangle(Brushes.White,null,new Rect(0,0,outer.Width,outer.Height));
                g.DrawImage(source,new Rect(pick.Left-outer.Left,pick.Top-outer.Top,pick.Width,pick.Height));
                var layer=new RenderTargetBitmap(outer.Width,outer.Height,96*scale,96*scale,PixelFormats.Pbgra32);
                layer.Render(root);
                g.DrawImage(layer,new Rect(0,0,outer.Width,outer.Height));
            }
            var screen=new RenderTargetBitmap(outer.Width,outer.Height,96,96,PixelFormats.Pbgra32);
            screen.Render(visual);Save(name,screen);
            if(name=="side"){
                var proof=new DrawingVisual();
                int width=outer.Right-pick.Left;
                using(var g=proof.RenderOpen()){
                    g.DrawRectangle(new SolidColorBrush(Color.FromRgb(232,235,239)),null,new Rect(0,0,width,outer.Height));
                    g.DrawImage(source,new Rect(0,0,pick.Width,pick.Height));
                    g.DrawImage(screen,new Rect(outer.Left-pick.Left,0,outer.Width,outer.Height));
                }
                var pair=new RenderTargetBitmap(width,outer.Height,96,96,PixelFormats.Pbgra32);
                pair.Render(proof);Save("side-by-side",pair);
            }
        }
    }
}
