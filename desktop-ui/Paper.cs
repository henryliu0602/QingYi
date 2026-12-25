using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bounds=System.Drawing.Rectangle;

namespace QingYi {
    internal sealed partial class Desktop {
        // Transparent window surface. Only recognised paragraphs and their
        // small control bar paint pixels. Paper gutters and figures stay live.
        sealed class PageInk : FrameworkElement {
            TextPlace[] blocks;
            Rect crop;
            BitmapSource duplicate;
            Brush[] backgrounds;
            internal int Drawn;
            internal double BodySize;
            internal void Bind(TextPlace[] map,Rect bounds,BitmapSource bitmap,Int32Rect source,bool parallel){
                duplicate=parallel&&bitmap!=null?new CroppedBitmap(bitmap,source):null;
                if(blocks!=map){
                    blocks=map;
                    backgrounds=new Brush[map.Length];
                    BitmapSource rgb=null;
                    if(bitmap!=null)rgb=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
                    for(int i=0;i<map.Length;i++)backgrounds[i]=BackgroundAt(map[i],rgb,source);
                }
                crop=bounds;InvalidateVisual();
            }
            static Brush BackgroundAt(TextPlace item,BitmapSource source,Int32Rect crop){
                if(source==null||crop.IsEmpty)return Brushes.White;
                int x=Math.Max(0,crop.X+(int)(item.x*crop.Width));
                int w=Math.Min((int)Math.Ceiling(item.w*crop.Width),source.PixelWidth-x);
                if(w<=0)return Brushes.White;
                int topY=crop.Y+(int)(item.y*crop.Height);
                int botY=crop.Y+(int)((item.y+item.h)*crop.Height);
                var rows=new[]{
                    Math.Max(crop.Y,topY-2),
                    Math.Max(crop.Y,topY-1),
                    crop.Y+(int)((item.y+item.h*0.1)*crop.Height),
                    crop.Y+(int)((item.y+item.h*0.3)*crop.Height),
                    crop.Y+(int)((item.y+item.h*0.5)*crop.Height),
                    crop.Y+(int)((item.y+item.h*0.7)*crop.Height),
                    crop.Y+(int)((item.y+item.h*0.9)*crop.Height),
                    Math.Min(crop.Y+crop.Height-1,botY),
                    Math.Min(crop.Y+crop.Height-1,botY+1)
                };
                var strip=new byte[4*w];
                var bins=new System.Collections.Generic.Dictionary<int,int>();
                int most=0;
                Color bg=Colors.White;
                for(int r=0;r<rows.Length;r++){
                    int y=rows[r];
                    if(y<0||y>=source.PixelHeight)continue;
                    int weight=(r<2||r>=rows.Length-2)?2:1;
                    source.CopyPixels(new Int32Rect(x,y,w,1),strip,w*4,0);
                    for(int col=0;col<w;col+=Math.Max(1,w/64)){
                        int p=col*4;
                        var color=Color.FromRgb(strip[p+2],strip[p+1],strip[p]);
                        int key=(color.R>>3)*1024+(color.G>>3)*32+(color.B>>3);
                        int count;bins.TryGetValue(key,out count);count+=weight;bins[key]=count;
                        if(count>most){most=count;bg=color;}
                    }
                }
                var fill=new SolidColorBrush(bg);fill.Freeze();return fill;
            }
            protected override void OnRender(DrawingContext dc){
                Drawn=0;BodySize=0;
                if(blocks==null||crop.Width<1||crop.Height<1)return;
                dc.PushClip(new RectangleGeometry(crop));
                if(duplicate!=null)dc.DrawImage(duplicate,crop);
                for(int i=0;i<blocks.Length;i++){
                    var a=blocks[i];
                    var area=new Rect(crop.X+a.x*crop.Width,crop.Y+a.y*crop.Height,a.w*crop.Width,a.h*crop.Height);
                    if(area.Width<4||area.Height<3||string.IsNullOrWhiteSpace(a.text))continue;
                    var color=((SolidColorBrush)backgrounds[i]).Color;
                    var fg=color.R*299+color.G*587+color.B*114>140000?Color.FromRgb(27,31,36):Color.FromRgb(240,244,249);
                    var face=new Typeface(new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI"),FontStyles.Normal,
                        a.heading?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal);
                    double size=Math.Max(3,a.size*crop.Height);
                    double pitch=a.step*crop.Height;
                    var text=new FormattedText(a.text,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,
                        face,size,new SolidColorBrush(fg),VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    text.MaxTextWidth=area.Width;
                    text.Trimming=TextTrimming.None;
                    if(a.lines==1){
                        // Prefer keeping single-line UI labels on one line, shrinking
                        // gently down to 9 px before allowing wrap.
                        text.MaxLineCount=1;
                        text.MaxTextWidth=Math.Max(area.Width,1);
                        double fitSize=size;
                        for(int k=0;k<20;k++){
                            text.SetFontSize(fitSize);
                            text.LineHeight=Math.Max(1,fitSize*1.2);
                            if(text.WidthIncludingTrailingWhitespace<=area.Width+.5&&text.Height<=area.Height+1)break;
                            if(fitSize<=9)break;
                            fitSize=Math.Max(9,fitSize*.93);
                        }
                        if(text.WidthIncludingTrailingWhitespace>area.Width+.5&&fitSize<=9){
                            text.MaxLineCount=int.MaxValue;
                            text.MaxTextWidth=area.Width;
                            for(int k=0;k<12;k++){
                                text.SetFontSize(fitSize);
                                text.LineHeight=Math.Max(1,fitSize*1.12);
                                if(text.Height<=area.Height+.5)break;
                                fitSize=Math.Max(6,fitSize*.93);
                            }
                        }
                    }else{
                        // Keep the original line pitch whenever possible, then reduce
                        // spacing and finally font size inside this paragraph only.
                        double leading=a.lines>2?1.48:Math.Min(1.53,Math.Max(1.08,pitch/size));
                        for(int k=0;k<24;k++){
                            text.SetFontSize(size);
                            text.LineHeight=Math.Max(1,leading*size);
                            if(text.Height<=area.Height+.2&&text.Width<=area.Width+.2)break;
                            if(leading>1.12)leading=Math.Max(1.12,leading-.075);
                            else size*=.95;
                        }
                    }
                    double pad=a.lines==1?1:0;
                    double tx0=Math.Max(crop.X,Math.Floor(area.X)-pad);
                    double ty0=Math.Max(crop.Y,Math.Floor(area.Y)-pad);
                    double tx1=Math.Min(crop.Right,Math.Ceiling(area.Right)+pad);
                    double ty1=Math.Min(crop.Bottom,Math.Ceiling(area.Bottom)+pad);
                    var target=new Rect(tx0,ty0,Math.Max(0,tx1-tx0),Math.Max(0,ty1-ty0));
                    dc.DrawRectangle(backgrounds[i],null,target);
                    dc.PushClip(new RectangleGeometry(target));
                    double drawY=a.lines==1?area.Y+Math.Max(-1,(area.Height-text.Height)*.5):
                        area.Y+Math.Max(0,Math.Min(1.5,(area.Height-text.Height)*.5));
                    dc.DrawText(text,new Point(area.X,drawY));
                    dc.Pop();
                    if(a.lines>=3&&!a.heading)BodySize=Math.Max(BodySize,size);
                    Drawn++;
                }
                dc.Pop();
            }
        }
        sealed partial class Comparison {
            internal readonly PageInk ink=new PageInk{Visibility=Visibility.Collapsed,ClipToBounds=true};
            internal bool inPlace;
            bool plainView;
            internal Bounds bar,placedPaper;
            internal bool parallel;
            void InstallPaper(){
                ((Grid)window.Content).Children.Insert(0,ink);
                ink.Cursor=Cursors.Hand;
                ink.MouseLeftButtonUp+=delegate{if(inPlace)Peek();};
            }
            bool CanPlace(){
                bool mapped=app.places!=null&&app.places.Length>0;
                bool small=anchor.Width<work.Width*0.72&&anchor.Height<work.Height*0.62;
                return !file&&!app.busy&&result.Text.Length>0&&app.entry==null&&anchor.Width>=64&&anchor.Height>=15&&
                    (mapped || textOnly || wpsSelection || small);
            }
            Placement CompactPlacement(){
                var placement=FitBeside(work,anchor,dpi,HeightFor,forceOverlay);
                // Keep a loading indicator or long plain-text fallback local.
                // No screen-wide opaque panel while recognising a full page.
                int cap=Math.Min(work.Width-6,(int)(dpi*(app.busy?490:740)));
                if(placement.Outer.Width<=cap||!app.busy&&!plainView&&placement.Side!="overlay"&&placement.Outer.Width<=work.Width*.72)return placement;
                int high=Math.Min((int)(work.Height*.74),(int)Math.Ceiling((HeightFor(cap/dpi)+60)*dpi));
                int x=Within(anchor.Left,work.Left,work.Right-cap);
                int y=Within(anchor.Bottom+4,work.Top,work.Bottom-high);
                if(anchor.Bottom+high>work.Bottom)y=Within(anchor.Top,work.Top,work.Bottom-high);
                placement.Outer=new Bounds(x,y,cap,high);
                placement.Side="compact";
                return placement;
            }
            internal bool ArrangePaper(){
                var paper=Find<Grid>("Paper");
                var body=Find<Grid>("TextRow");
                bool mapped=app.places!=null&&app.places.Length>0;
                bool fullScreenMapped=mapped&&anchor.Width>=work.Width*0.72&&anchor.Height>=work.Height*0.62;
                bool paragraph=(textOnly||wpsSelection)&&anchor.Height>50*dpi&&result.Text.Length>=35;
                bool use=CanPlace()&&!plainView&&(forceOverlay||(mapped&&(app.autoPlace||fullScreenMapped))||paragraph);
                if(!use){
                    if(inPlace){
                        Reveal();inPlace=false;
                        ink.Visibility=Visibility.Collapsed;
                        paper.Width=paper.Height=double.NaN;
                        paper.Margin=new Thickness(0);
                        paper.HorizontalAlignment=HorizontalAlignment.Stretch;
                        paper.VerticalAlignment=VerticalAlignment.Stretch;
                        body.Visibility=Visibility.Visible;
                        Btn("Parallel").Visibility=Visibility.Collapsed;
                        Btn("Dock").Content="贴边";
                        Find<Border>("Handle").Cursor=Cursors.SizeAll;
                    }
                    return false;
                }
                if(!inPlace){Reveal();HideOutline();}
                inPlace=true;
                int gutter=(int)Math.Ceiling(12*dpi);
                bool right=anchor.Right+gutter+anchor.Width<=work.Right;
                bool leftRoom=anchor.Left-gutter-anchor.Width>=work.Left;
                bool room=mapped&&!textOnly&&app.view.Image!=null&&(right||leftRoom)&&work.Contains(anchor)&&work.Width>=520*dpi;
                if(!room)parallel=false;
                placedPaper=anchor;
                if(parallel)placedPaper.Offset((right?1:-1)*(anchor.Width+gutter),0);
                Btn("Parallel").Visibility=Visible(room);
                Btn("Parallel").Content=parallel?"原位":"并排";
                Btn("Parallel").ToolTip=parallel?"将译文移回原文位置":"在空余一侧按原始比例并排显示";
                var visible=Bounds.Intersect(work,placedPaper);
                if(visible.Width<2||visible.Height<2)visible=work;
                int barW=Math.Min(work.Width,Math.Max((int)Math.Ceiling((textOnly?286:room?496:396)*dpi),
                    Math.Min(visible.Width,(int)Math.Ceiling((textOnly?385:476)*dpi))));
                int barH=Math.Min(work.Height,(int)Math.Ceiling(56*dpi));
                int left=Within(visible.Right-barW,work.Left,work.Right-barW);
                int top=visible.Bottom+barH<=work.Bottom?visible.Bottom:
                    visible.Top-barH>=work.Top?visible.Top-barH:work.Bottom-barH;
                bar=new Bounds(left,top,barW,barH);
                var outer=Bounds.Union(visible,bar);
                layout=new Placement{Outer=outer,Side="paper",Footer=42};
                window.Width=outer.Width/dpi;window.Height=outer.Height/dpi;
                paper.HorizontalAlignment=HorizontalAlignment.Left;paper.VerticalAlignment=VerticalAlignment.Top;
                paper.Margin=new Thickness((bar.Left-outer.Left)/dpi,(bar.Top-outer.Top)/dpi,0,0);
                paper.Width=barW/dpi;paper.Height=barH/dpi;
                var handleBar=Find<Border>("Handle");
                handleBar.Cursor=Cursors.Arrow;handleBar.ToolTip="点击译文可暂时显示原文";
                body.Visibility=Visibility.Collapsed;
                Find<RowDefinition>("FootRow").Height=new GridLength(42);
                Find<StackPanel>("Grip").Visibility=Visibility.Collapsed;
                Btn("Dock").Visibility=Visibility.Visible;
                Btn("Dock").Content="译文框";Btn("Dock").ToolTip="改用独立译文框";
                Btn("Overlay").Visibility=Visibility.Visible;
                Btn("Overlay").Content="看原文";Btn("Overlay").ToolTip="暂时显示原文，再点一次恢复译文";
                Btn("Subselect").Visibility=Visible(!textOnly);
                Btn("All").Visibility=Visible(!textOnly&&Btn("All").IsEnabled);
                Btn("Language").Visibility=Visible(barW/dpi>418||textOnly&&barW/dpi>354);
                Btn("Language").Content=LanguageText();
                Find<TextBlock>("CopyLabel").Visibility=Visible(barW/dpi>450);
                foreach(string id in new[]{"Copy","Language","All","Subselect"})Btn(id).Padding=new Thickness(5,4,5,4);
                var bounds=new Rect((placedPaper.Left-outer.Left)/dpi,(placedPaper.Top-outer.Top)/dpi,anchor.Width/dpi,anchor.Height/dpi);
                var regions=app.places;
                if(!mapped){
                    double estimated=app.selectionPitch>0&&textOnly?app.selectionPitch/dpi:
                        Math.Min(20,Math.Max(10,bounds.Height/Math.Max(1,Math.Round(bounds.Height/17))));
                    regions=new[]{new TextPlace{x=0,y=0,w=1,h=1,size=.79*estimated/bounds.Height,step=estimated/bounds.Height,text=result.Text}};
                }
                var bitmap=textOnly?null:app.view.Image;
                ink.Bind(regions,bounds,bitmap,bitmap==null?Int32Rect.Empty:app.view.Current,parallel);
                ink.Visibility=Visible(!peeking);
                return true;
            }
        }
    }
}
