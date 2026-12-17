using System;
using System.IO;
using System.Diagnostics;
using System.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace QingYi {
    internal sealed partial class Desktop {
        bool directAudio;
        Action<string,string> captionProbe;

        // Only run with a folder of generated mono PCM16/16k speech fixtures.
        // Probe the real handler, WPF rendering, ASR and translation together.
        async Task TestCaptions(string folder,bool direct) {
            directAudio=direct;
            new WindowInteropHelper(win).EnsureHandle();
            Register();
            Console.WriteLine("Registered: "+CaptionHotText);
            Shot("live-off");
            var warm=Stopwatch.StartNew();
            SyncCaptionModel();await GetCaptionModel().Loading;
            Console.WriteLine("Warmup "+warm.ElapsedMilliseconds+"ms");
            B("Captions").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            StopCaptions();
            var load=Stopwatch.StartNew();
            int key=0;
            foreach(var pair in bindings)if(pair.Value==2)key=pair.Key;
            bool routed=false;
            if(key!=0)HotkeyProc(hwnd,0x0312,(IntPtr)key,IntPtr.Zero,ref routed);
            else ToggleCaptions();
            await Task.Delay(60);
            while(captions!=null&&!captions.Ready&&load.ElapsedMilliseconds<22000)await Task.Delay(20);
            Check(captions!=null&&captions.Ready,"ready in "+load.ElapsedMilliseconds+"ms");
            Shot("live-on");
            await Task.Delay(330);
            int matched=0;
            string[] terms={"technology","weather","solution","forest","problem"};
            for(int i=0;i<(direct?5:3);i++){
                var wave=File.ReadAllBytes(Path.Combine(folder,"voice"+(i+1)+".wav"));
                int pos=Array.IndexOf(wave,(byte)'d',36);
                while(pos>=0&&System.Text.Encoding.ASCII.GetString(wave,pos,4)!="data")pos=Array.IndexOf(wave,(byte)'d',pos+1);
                if(pos<0)throw new InvalidDataException();
                pos+=8;
                int count=(wave.Length-pos)/2;
                int start=count,end=0;
                for(int j=0;j<count;j++){
                    short v=BitConverter.ToInt16(wave,pos+2*j);
                    if(Math.Abs((int)v)>400){start=Math.Min(start,j);end=j;}
                    if(!direct)BitConverter.GetBytes((short)(v*.16)).CopyTo(wave,pos+2*j);
                }
                Console.WriteLine("Sample {0} voiced {1}..{2}ms",i+1,start/16,end/16);
                var t=new Stopwatch();
                bool hit=false;
                captionProbe=delegate(string en,string zh){
                    bool ok=en.IndexOf(terms[i],StringComparison.OrdinalIgnoreCase)>=0;
                    if(ok&&zh.Length>0)hit=true;
                    if(direct)Console.WriteLine("{0,5} {1} | {2}",t.ElapsedMilliseconds,en,zh);
                    else Console.WriteLine("{0,5} chars={1}/{2} keyword={3}",t.ElapsedMilliseconds,en.Length,zh.Length,ok);
                };
                if(direct){
                    t.Start();
                    for(int j=0;j<count+24000;j+=320){
                        var f=new float[320];
                        for(int k=0;k<320 && j+k<count;k++)f[k]=BitConverter.ToInt16(wave,pos+(j+k)*2)/32768f;
                        int wait=(j+320)/16-(int)t.ElapsedMilliseconds;
                        if(wait>0)await Task.Delay(wait);
                        captions.Feed(f);
                    }
                }else{
                    using(var player=new SoundPlayer(new MemoryStream(wave))){
                        player.Load();t.Start();
                        await Task.Run(()=>player.PlaySync());
                        await Task.Delay(1550);
                    }
                }
                if(hit)matched++;
                if(direct&&(i==1||i==3)){
                    var plate=subtitle.PanelForTest;
                    plate.UpdateLayout();
                    var bitmap=new RenderTargetBitmap((int)Math.Ceiling(plate.ActualWidth*2),(int)Math.Ceiling(plate.ActualHeight*2),192,192,PixelFormats.Pbgra32);
                    bitmap.Render(plate);Save("caption-"+(i+1),bitmap);
                }
            }
            bool cleared=false;
            captionProbe=delegate(string en,string zh){cleared=en==""&&zh=="";};
            await Task.Delay(3900);
            if(key!=0)HotkeyProc(hwnd,0x0312,(IntPtr)key,IntPtr.Zero,ref routed);
            else StopCaptions();
            await Task.Delay(120);
            Check(captions==null&&subtitle==null,"toggle off");
            Check(cleared,"cleared on silence");
            if(direct){
                ToggleCaptions();
                await Task.Delay(1800);
                Check(captions!=null&&captions.Ready&&cleared,"re-enable without previous text");
                StopCaptions();
            }
            Check(matched>=(direct?4:3),"bilingual keyword count "+matched);
        }
    }
}
