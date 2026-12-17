using System;
using System.IO;
using System.Media;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QingYi {
    internal sealed partial class Desktop {
        WordEntry entry;
        readonly Engine voiceEngine=new Engine();
        SoundPlayer playing;
        string speaking,failedAccent;
        int soundJob;
        bool loading;
        void BindSound(Window host){
            ((Button)host.FindName("UK")).Click+=delegate{Speak("uk");};
            ((Button)host.FindName("US")).Click+=delegate{Speak("us");};
        }
        void PaintSound(Window host){
            var container=(FrameworkElement)host.FindName("Voices");
            container.Visibility=Visible(entry!=null&&!busy);
            if(entry==null||busy)return;
            var label=host.FindName("Headword") as TextBlock;
            if(label!=null){label.Text=entry.word;label.ToolTip=entry.word;}
            foreach(string accent in new[]{"uk","us"}){
                string id=accent.ToUpperInvariant();
                var sound=(Button)host.FindName(id);
                string ipa=accent=="uk"?entry.uk:entry.us;
                sound.IsEnabled=!String.IsNullOrEmpty(ipa);
                string text=String.IsNullOrEmpty(ipa)?"暂无音标":"/"+ipa+"/";
                string status=failedAccent==accent?"重试":speaking==accent?(loading?"正在合成…":"播放中") : text;
                var details=(TextBlock)host.FindName(id+"IPA");
                details.Text=status;
                sound.ToolTip=(accent=="uk"?"英式发音   ":"美式发音   ")+text;
                sound.Background=new SolidColorBrush(host==win?(speaking==accent?Color.FromRgb(174,235,216):Color.FromRgb(226,246,240)):
                    (speaking==accent?Color.FromRgb(196,218,255):Color.FromRgb(232,241,255)));
            }
        }
        void RefreshSound(){
            PaintSound(win);if(panel!=null)PaintSound(panel.window);
        }
        void StopSpeech(){
            ++soundJob;
            if(loading)voiceEngine.Stop();
            if(playing!=null){try{playing.Stop();}catch{} playing=null;}
            speaking=null;loading=false;failedAccent=null;
        }
        async void Speak(string accent){
            if(entry==null||closing)return;
            bool stop=speaking==accent;
            StopSpeech();
            if(stop){RefreshSound();return;}
            int id=soundJob;
            speaking=accent;loading=true;RefreshSound();
            try{
                var task=voiceEngine.Submit(id,"en",entry.word,null,Int32Rect.Empty,accent);
                var first=await Task.WhenAny(task,Task.Delay(30000));
                if(id!=soundJob){if(task.IsFaulted)GC.KeepAlive(task.Exception);return;}
                if(first!=task)throw new TimeoutException();
                var r=await task;
                if(r.entry==null||String.IsNullOrEmpty(r.entry.wav))throw new InvalidDataException();
                byte[] audio=Convert.FromBase64String(r.entry.wav);
                loading=false;RefreshSound();
                using(var stream=new MemoryStream(audio,false))
                using(var sound=new SoundPlayer(stream)){
                    playing=sound;
                    await Task.Run(delegate{
                        sound.Load();
#if !QA
                        if(id==soundJob)sound.PlaySync();
#endif
                    });
                }
            }catch{
                if(id==soundJob){voiceEngine.Stop();failedAccent=accent;Tell("未能播放，请检查音频设备或重试。",true);}
            }finally{
                if(id==soundJob&&!closing){
                    playing=null;speaking=null;loading=false;RefreshSound();idle.Stop();idle.Start();
                }
            }
        }
    }
}
