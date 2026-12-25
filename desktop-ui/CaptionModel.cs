using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace QingYi {
    // The warm recognizer owns no audio endpoint. The writer checks the session
    // number under the same lock as a reset. The reader checks it again at paint.
    internal sealed class CaptionModel : IDisposable {
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        readonly Process worker=new Process();
        readonly TaskCompletionSource<bool> loaded=new TaskCompletionSource<bool>();
        readonly object gate=new object();
        volatile int active;
        int serial;
        bool started;
        volatile bool closed;
        Action<CaptionLine> receiver;
        Action<string> failed;
        Stream input;
        internal Task Loading {get{return loaded.Task;}}
        internal bool Closed {get{return closed;}}
        internal CaptionModel(){
            var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"runtime","live");
            var pi=new ProcessStartInfo(Path.Combine(dir,"..","node.exe"),"--no-warnings listen.cjs"){
                WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=new UTF8Encoding(false),StandardErrorEncoding=new UTF8Encoding(false)
            };
            pi.EnvironmentVariables.Remove("NODE_OPTIONS");pi.EnvironmentVariables.Remove("NODE_PATH");
            try{
                foreach(var file in new[]{"listen.cjs","encoder.onnx","decoder.onnx","joiner.onnx","tokens.txt",
                    "node_modules/sherpa-onnx-win-x64/sherpa-onnx.node"}){
                    if(!File.Exists(Path.Combine(dir,file)))throw new FileNotFoundException();
                }
                worker.StartInfo=pi;
                worker.ErrorDataReceived+=delegate{};
                worker.Start();started=true;worker.BeginErrorReadLine();
                input=worker.StandardInput.BaseStream;
                Task.Factory.StartNew(Read,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            }catch{Dispose();throw;}
        }
        void Read(){
            try{
                var json=new JavaScriptSerializer();
                var output=worker.StandardOutput;
                if(!json.Deserialize<CaptionLine>(output.ReadLine()).ready)throw new InvalidDataException();
                loaded.TrySetResult(true);
                string line;
                while(!closed && (line=output.ReadLine())!=null){
                    var spot=json.Deserialize<CaptionLine>(line);
                    if(spot==null||String.IsNullOrWhiteSpace(spot.text))continue;
                    ui.BeginInvoke(new Action(delegate{
                        if(!closed&&receiver!=null&&spot.session==active)receiver(spot);
                    }));
                }
            }catch(Exception){}
            if(!closed)ui.BeginInvoke(new Action(delegate{
                if(closed)return;
                var alert=failed;
                Dispose();
                if(alert!=null)alert("本地听译进程已停止，请重新开启。");
            }));
        }
        internal int Connect(Action<CaptionLine> render,Action<string> fail){
            if(closed)throw new InvalidOperationException();
            receiver=render;failed=fail;
            active=++serial;return active;
        }
        internal void Write(int session,byte[] packet){
            lock(gate){
                if(!closed&&active==session){input.Write(packet,0,packet.Length);input.Flush();}
            }
        }
        internal void Disconnect(int session){
            if(closed||session==0||session!=active)return;
            active=0;receiver=null;failed=null;
            Task.Run(delegate{
                try{Write(0,new byte[1284]);}catch{}
            });
        }
        public void Dispose(){
            if(closed)return;
            closed=true;receiver=null;failed=null;
            if(started)try{if(!worker.HasExited)worker.Kill();}catch{}
            worker.Dispose();loaded.TrySetCanceled();
        }
    }
}
