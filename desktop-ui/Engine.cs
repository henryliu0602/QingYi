using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;

namespace QingYi {
    internal sealed class WordEntry {
        public string word {get;set;}
        public string uk {get;set;}
        public string us {get;set;}
        public string wav {get;set;}
    }
    internal sealed class TextPlace {
        public double x {get;set;}
        public double y {get;set;}
        public double w {get;set;}
        public double h {get;set;}
        public double size {get;set;}
        public double step {get;set;}
        public int lines {get;set;}
        public bool heading {get;set;}
        public string text {get;set;}
    }
    internal sealed class Response {
        public TextPlace[] blocks {get;set;}
        public bool autoPlace {get;set;}
        public WordEntry entry {get;set;}
        public int id {get;set;}
        public string error {get;set;}
        public string source {get;set;}
        public string translation {get;set;}
        public string code {get;set;}
        public double confidence {get;set;}
    }
    internal sealed class Engine : IDisposable {
        readonly object guard=new object();
        readonly string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"runtime");
        Process process;
        bool closed;
        int generation;
        internal void Stop(){
            lock(guard){
                ++generation;
                var p=process; process=null;
                if(p!=null){
                    try{if(!p.HasExited)p.Kill();}catch{}
                    try{p.Dispose();}catch{}
                }
            }
        }
        internal void FreeIfIdle(){Stop();}
        public void Dispose(){lock(guard){closed=true;Stop();}}
        Process Start() {
            var pi=new ProcessStartInfo(Path.Combine(dir,"node.exe"),"--no-warnings service.cjs");
            pi.CreateNoWindow=true;
            pi.WindowStyle=ProcessWindowStyle.Hidden;
            pi.UseShellExecute=false;
            pi.RedirectStandardInput=pi.RedirectStandardOutput=pi.RedirectStandardError=true;
            pi.StandardOutputEncoding=pi.StandardErrorEncoding=new UTF8Encoding(false);
            pi.WorkingDirectory=dir;
            pi.EnvironmentVariables.Remove("NODE_OPTIONS");
            pi.EnvironmentVariables.Remove("NODE_PATH");
            var p=new Process(){StartInfo=pi};
            p.ErrorDataReceived+=delegate{};
            p.Start();p.BeginErrorReadLine();
            return p;
        }
        internal Task<Response> Submit(int id,string code,string text,BitmapSource image,Int32Rect crop,string accent=null,bool caption=false) {
            int g;lock(guard){g=++generation;}
            return Task.Run(delegate{
                var json=new JavaScriptSerializer(){MaxJsonLength=24500000};
                var data=new Dictionary<string,object>{{"id",id},{"code",code}};
                if(accent!=null)data["accent"]=accent;
                if(caption)data["caption"]=true;
                if(image!=null)data["image"]=Picture.Encode(image,crop);
                else data["text"]=text;
                var msg=Encoding.UTF8.GetBytes(json.Serialize(data)+"\n");
                Process p;
                lock(guard){
                    if(closed||generation!=g) throw new OperationCanceledException();
                    if(process==null||process.HasExited){
                        if(process!=null)process.Dispose();
                        process=Start();
                    }
                    p=process;
                }
                var input=p.StandardInput.BaseStream;
                input.Write(msg,0,msg.Length);input.Flush();
                var line=p.StandardOutput.ReadLine();
                if(string.IsNullOrEmpty(line))throw new IOException();
                var r=json.Deserialize<Response>(line);
                if(r==null||r.id!=id)throw new InvalidDataException();
                return r;
            });
        }
    }
}
