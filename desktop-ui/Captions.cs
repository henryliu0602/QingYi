using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace QingYi {
    internal sealed class CaptionLine {
        public int session {get;set;}
        public bool ready {get;set;}
        public int seq {get;set;}
        public string text {get;set;}
        public bool final {get;set;}
    }

    // One input stream and one dedicated translator per active session.
    // Keep capture, recognition and translation off the WPF dispatcher.
    internal sealed class CaptionSession : IDisposable {
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly BlockingCollection<float[]> frames=new BlockingCollection<float[]>(30);
        readonly Engine translator=new Engine();
        readonly CaptionModel model;
        int session;
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer clear=new DispatcherTimer {Interval=TimeSpan.FromSeconds(3.6)};
        readonly Action<string> failed;
        readonly Action<string,string> show;
        readonly Stopwatch clock=Stopwatch.StartNew();
        CaptionLine latest;
        string translated="", prior="";
        long lastTranslation=-1000, changed, holdUntil;
        CaptionLine following;
        readonly DispatcherTimer release=new DispatcherTimer();
        int serial;
        bool busy;
        public bool Ready {get;private set;}
        internal CaptionSession(CaptionModel engine,Action<string,string> render,Action<string> fail) {
            model=engine;show=render;failed=fail;
            release.Tick+=delegate{
                release.Stop();
                var next=following;following=null;
                if(next!=null)Receive(next);
            };
            clear.Tick+=delegate {
                clear.Stop();latest=null;prior=translated="";show("","");
            };
        }
        static Task Background(Action run){
            return Task.Factory.StartNew(run,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
        }
        void Report(string reason){
            ui.BeginInvoke(new Action(delegate{if(!stop.IsCancellationRequested)failed(reason);}));
        }
        internal void Feed(float[] block){
            if(stop.IsCancellationRequested)return;
            if(!frames.TryAdd(block)){
                float[] stale;
                while(frames.Count>5)frames.TryTake(out stale);
                frames.TryAdd(block);
            }
        }
        internal async void Start(bool useDevice,Action ready){
            try{
                var warm=translator.Submit(0,"en","Hello there.",null,Int32Rect.Empty);
                var init=Task.WhenAll(model.Loading,warm);
                if(await Task.WhenAny(init,Task.Delay(45000,stop.Token))!=init)throw new TimeoutException();
                await init;
                if(stop.IsCancellationRequested)return;
                if(String.IsNullOrWhiteSpace(warm.Result.translation))
                    throw new InvalidDataException();
                session=model.Connect(Receive,failed);
                var token=stop.Token;
                var writer=Background(delegate{
                    try{
                        var bytes=new byte[4+320*sizeof(float)];
                        BitConverter.GetBytes(session).CopyTo(bytes,0);
                        foreach(var block in frames.GetConsumingEnumerable(token)){
                            Buffer.BlockCopy(block,0,bytes,4,bytes.Length-4);
                            model.Write(session,bytes);
                        }
                    }catch(Exception){Report("听译音频流中断，请重新开启。");}
                });
                var deviceReady=new TaskCompletionSource<bool>();
                var capture=Background(delegate{
                    if(!useDevice)return;
                    try{
                        Loopback.Run(delegate(float[] block){
                            Feed(block);
                            if(!deviceReady.Task.IsCompleted)deviceReady.TrySetResult(true);
                        },token);
                    }
                    catch(Exception ex){Report(ex is InvalidOperationException ? ex.Message : "无法访问默认播放设备，请检查耳机或扬声器。");}
                });
                if(useDevice && await Task.WhenAny(deviceReady.Task,Task.Delay(10000,token))!=deviceReady.Task){
                    Report("等待系统音频超时，请检查播放设备。");return;
                }
                if(token.IsCancellationRequested)return;
                Ready=true;ready();
                await Task.WhenAll(capture,writer);
            }catch(Exception e){
                if(!stop.IsCancellationRequested&&e is TimeoutException)model.Dispose();
                if(!stop.IsCancellationRequested)failed(e is FileNotFoundException ?
                    "缺少听译组件。请完整解压包含 runtime/live 的桌面版。" :
                    "听译启动失败。请检查本地模型和运行库，或关闭后重试。");
            }
        }
        void Receive(CaptionLine next){
            if(stop.IsCancellationRequested)return;
            long now=clock.ElapsedMilliseconds;
            if(latest!=null && next.seq!=latest.seq && now<holdUntil){
                following=next;
                release.Interval=TimeSpan.FromMilliseconds(holdUntil-now);
                release.Start();
                return;
            }
            release.Stop();following=null;
            clear.Stop();clear.Start();
            if(next.final && latest!=null && latest.seq==next.seq)
                holdUntil=Math.Max(holdUntil,now+390);
            if(latest==null||next.text!=latest.text)changed=now;
            if(latest==null||next.seq!=latest.seq){
                translated=prior="";lastTranslation=-1000;
            }
            latest=next;
            show(next.text,translated);
            if(!busy)Translate();
        }
        // A single pending slot coalesces hypotheses. Never queue all earlier drafts
        // behind a slow translation or show the previous sentence after a seek/pause.
        async void Translate(){
            busy=true;
            try{
                while(!stop.IsCancellationRequested && latest!=null){
                    var item=latest;
                    string input=item.text.Trim();
                    bool complete=item.final||".?!".IndexOf(input[input.Length-1])>=0;
                    if(!complete){
                        // Wait for either a word boundary or a stable draft. Recheck
                        // the latest value rather than translating partial syllables.
                        long now=clock.ElapsedMilliseconds;
                        long wait=Math.Max(410-(now-lastTranslation),250-(now-changed));
                        if(wait>0 && now-lastTranslation<600){
                            await Task.Delay((int)Math.Min(90,wait),stop.Token);continue;
                        }
                        if(now-changed<250){
                            int space=input.LastIndexOf(' ');
                            if(space<2){
                                await Task.Delay(90,stop.Token);continue;
                            }
                            input=input.Substring(0,space).TrimEnd();
                        }
                        if(input.Length<5 && !input.Contains(" "))break;
                        // Avoid translating orphaned articles and prepositions into
                        // misleading modifiers while the following noun arrives.
                        string fragment=System.Text.RegularExpressions.Regex.Replace(input,
                            @"(?i)\s+(?:(?:to|of|at|in|for|with|without|from|on|before|after|through|and|or|but|is|are|was|were|a|an|the)\b\s*)+$","").TrimEnd();
                        if(fragment.Length>4)input=fragment;
                        if(input==prior && now-changed<250){
                            await Task.Delay(90,stop.Token);continue;
                        }
                    }
                    if(input==prior || input.Length==0)break;
                    lastTranslation=clock.ElapsedMilliseconds;
                    var task=translator.Submit(++serial,"en",input,null,Int32Rect.Empty);
                    if(await Task.WhenAny(task,Task.Delay(5000,stop.Token))!=task)throw new TimeoutException();
                    var result=await task;
                    if(stop.IsCancellationRequested||latest==null)break;
                    if(item.seq!=latest.seq)continue;
                    if(String.IsNullOrWhiteSpace(result.translation))throw new InvalidDataException();
                    if(item!=latest&&!latest.text.StartsWith(input,StringComparison.Ordinal))continue;
                    prior=input;
                    translated=System.Text.RegularExpressions.Regex.Replace(
                        result.translation.Trim(),@"(?<=[\u3400-\u9fff]),\s*(?=[\u3400-\u9fff])","，");
                    if(complete)holdUntil=Math.Max(holdUntil,clock.ElapsedMilliseconds+850);
                    show(latest.text,translated);
                    if(item==latest)break;
                }
            }catch(Exception){
                if(!stop.IsCancellationRequested)failed("字幕翻译中断，请检查本地英中语言包并重新开启。");
            }finally{busy=false;}
        }
        public void Dispose(){
            if(stop.IsCancellationRequested)return;
            stop.Cancel();clear.Stop();release.Stop();
            model.Disconnect(session);translator.Dispose();
        }
    }
    internal sealed partial class Desktop {
        CaptionModel speechModel;
        CaptionModel GetCaptionModel(){
            if(speechModel==null||speechModel.Closed)speechModel=new CaptionModel();
            return speechModel;
        }
        void SyncCaptionModel(){
            if(closing||!prefs.Prewarm){
                if(captions==null&&speechModel!=null){speechModel.Dispose();speechModel=null;}
            }else if(captions==null){
                try{GetCaptionModel();}catch{} // report missing files on explicit activation
            }
        }
        CaptionSession captions;
        CaptionOverlay subtitle;
        void UpdateCaptionButton(){
            bool on=captions!=null;
            var b=B("Captions");
            L("CaptionLabel").Text=on?"停止听译":"实时听译";
            b.ToolTip=(on?"停止采集电脑声音":"将默认播放设备的英文语音显示为双语字幕，不使用麦克风")+"   "+CaptionHotText;
            b.Background=new SolidColorBrush(on?Color.FromRgb(8,118,106):Color.FromRgb(222,243,238));
            b.Foreground=on?Brushes.White:new SolidColorBrush(Color.FromRgb(6,106,96));
        }
        void StopCaptions(){
            if(captions==null)return;
            captions.Dispose();captions=null;
            if(!prefs.Prewarm||closing)SyncCaptionModel();
            if(subtitle!=null){subtitle.Close();subtitle=null;}
            if(!closing){UpdateCaptionButton();Tell("听译已关闭，已停止采集系统声音。");}
        }
        void ToggleCaptions(){
            if(closing)return;
            if(captions!=null){StopCaptions();return;}
            CaptionModel model;
            try{model=GetCaptionModel();}
            catch(Exception){
                Tell("缺少语音运行库，请完整解压带听译模型的轻译桌面版。",true);
                if(!win.IsVisible||win.WindowState==WindowState.Minimized)MessageBox.Show(status.Text,"轻译 · 实时听译");
                return;
            }
            subtitle=new CaptionOverlay(StopCaptions);
            captions=new CaptionSession(model,RenderCaption,delegate(string reason){
                StopCaptions();Tell(reason,true);
#if QA
                Console.Error.WriteLine(reason);
#else
                MessageBox.Show(win,reason,"轻译 · 实时听译",MessageBoxButton.OK,MessageBoxImage.Information);
#endif
            });
            UpdateCaptionButton();Tell("正在加载本地听译模型…");
            subtitle.Show();
            bool device=true;
#if QA
            device=!directAudio;
#endif
            captions.Start(device,delegate{
                subtitle.Listening();Tell("听译中 · 默认播放设备的全部声音 · 不使用麦克风。悬停字幕可调位置和字号。");
            });
        }
        void RenderCaption(string en,string zh){
            if(subtitle==null)return;
            subtitle.Set(en,zh);
#if QA
            if(captionProbe!=null)captionProbe(en,zh);
#endif
        }
    }
}
