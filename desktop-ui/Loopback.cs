using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace QingYi {
    // Call on a dedicated MTA thread. Only the default render endpoint is opened.
    // The sink should enqueue each 20 ms block without waiting for inference.
    internal sealed class Loopback {
        const int Render=0, Multimedia=1, Shared=0, ClsctxAll=23;
        const uint StreamLoopback=0x20000, BufferSilent=2;
        const int Rate=16000, Block=320;

        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumerator {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator {
            void EnumAudioEndpoints();
            void GetDefaultAudioEndpoint(int flow,int role,out IMMDevice device);
        }
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice {
            void Activate(ref Guid iid,int clsctx,IntPtr options,out IAudioClient client);
            void OpenPropertyStore();
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport,Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient {
            void Initialize(int mode,uint flags,long duration,long period,IntPtr format,IntPtr session);
            void GetBufferSize();
            void GetStreamLatency();
            void GetCurrentPadding();
            void IsFormatSupported();
            void GetMixFormat(out IntPtr format);
            void GetDevicePeriod();
            void Start();
            void Stop();
            void Reset();
            void SetEventHandle();
            void GetService(ref Guid iid,out IAudioCaptureClient capture);
        }
        [ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient {
            void GetBuffer(out IntPtr data,out int frames,out uint flags,IntPtr position,IntPtr time);
            void ReleaseBuffer(int frames);
            void GetNextPacketSize(out int frames);
        }

        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
        static void Release(object obj) { if(obj!=null)Marshal.ReleaseComObject(obj); }
        static string DefaultId(IMMDeviceEnumerator devices) {
            IMMDevice device=null;
            try {
                devices.GetDefaultAudioEndpoint(Render,Multimedia,out device);
                string id;device.GetId(out id);return id;
            }finally{Release(device);}
        }
        internal static void Run(Action<float[]> samples,CancellationToken stop) {
            var devices=(IMMDeviceEnumerator)new MMDeviceEnumerator();
            try {
                int retries=0;
                while(!stop.IsCancellationRequested) {
                    try {
                        Capture(devices,samples,stop);
                        retries=0;
                    }catch(COMException e) {
                        if(stop.IsCancellationRequested)return;
                        // Endpoint removal can precede the new default device becoming ready.
                        if((e.ErrorCode==unchecked((int)0x88890004) || e.ErrorCode==unchecked((int)0x80070490)) && retries++<3) {
                            stop.WaitHandle.WaitOne(250);continue;
                        }
                        throw new InvalidOperationException("无法读取系统播放声音。请检查默认扬声器或耳机，关闭独占音频后重试。错误码 0x"+e.ErrorCode.ToString("X8"),e);
                    }
                }
            }finally{Release(devices);}
        }

        static void Capture(IMMDeviceEnumerator devices,Action<float[]> samples,CancellationToken stop) {
            IMMDevice device=null;IAudioClient audio=null;IAudioCaptureClient capture=null;
            IntPtr format=IntPtr.Zero;
            bool started=false;
            bool timerSet=false;
            try {
                timeBeginPeriod(1);timerSet=true;
                devices.GetDefaultAudioEndpoint(Render,Multimedia,out device);
                string id;device.GetId(out id);
                Guid iid=typeof(IAudioClient).GUID;
                device.Activate(ref iid,ClsctxAll,IntPtr.Zero,out audio);
                audio.GetMixFormat(out format);
                var converter=new Converter(format,samples);
                audio.Initialize(Shared,StreamLoopback,1500000,0,format,IntPtr.Zero);
                iid=typeof(IAudioCaptureClient).GUID;
                audio.GetService(ref iid,out capture);
                audio.Start();started=true;
                var clock=Stopwatch.StartNew();
                long last=0,nextCheck=1500;
                while(!stop.IsCancellationRequested) {
                    int frames;
                    capture.GetNextPacketSize(out frames);
                    if(frames>0) {
                        IntPtr data;uint flags;
                        capture.GetBuffer(out data,out frames,out flags,IntPtr.Zero,IntPtr.Zero);
                        if(frames>0) {
                            try{converter.Copy(data,frames,(flags&BufferSilent)!=0);}
                            finally{capture.ReleaseBuffer(frames);}
                            converter.Feed(frames);
                            last=clock.ElapsedMilliseconds;
                            continue;
                        }
                    }
                    long now=clock.ElapsedMilliseconds;
                    // Some devices send no packets at all when playback stops. Keep
                    // the recognizer clock moving so the last utterance can finish.
                    if(now-last>=40) {
                        converter.Silence();
                        last=Math.Max(last+20,now-20);
                    }
                    if(now>=nextCheck) {
                        if(DefaultId(devices)!=id)return;
                        nextCheck=now+1500;
                    }
                    stop.WaitHandle.WaitOne(4);
                }
            }finally{
                if(timerSet)try{timeEndPeriod(1);}catch{}
                if(started)try{audio.Stop();}catch(COMException){}
                Release(capture);Release(audio);Release(device);
                Marshal.FreeCoTaskMem(format);
            }
        }

        // Windows normally mixes float32 at 44.1 or 48 kHz. Preserve timing and
        // filter above the speech band before downsampling, including at packet edges.
        sealed class Converter {
            const int Taps=64, Phases=64;
            readonly int channels,rate,bytes;
            readonly bool floating;
            readonly float[] weights,history=new float[Taps],filter=new float[Taps*Phases];
            readonly Action<float[]> sink;
            float[] floats=new float[0],output=new float[Block];
            byte[] pcm=new byte[0];
            int head,phase,filled;
            internal Converter(IntPtr fmt,Action<float[]> target) {
                sink=target;
                int tag=(ushort)Marshal.ReadInt16(fmt),mask=0;
                channels=Marshal.ReadInt16(fmt,2);
                rate=Marshal.ReadInt32(fmt,4);
                bytes=Marshal.ReadInt16(fmt,14)/8;
                if(tag==65534 && Marshal.ReadInt16(fmt,16)>=22) {
                    mask=Marshal.ReadInt32(fmt,20);
                    tag=Marshal.ReadInt32(fmt,24);
                }
                floating=tag==3 && bytes==4;
                if((!floating && (tag!=1 || bytes<1 || bytes>4)) || channels<1 || channels>32 ||
                   rate<8000 || rate>384000 || channels*bytes!=Marshal.ReadInt16(fmt,12))
                    throw new InvalidOperationException("暂不支持当前音频格式，请将播放设备设为 44.1 或 48 kHz 立体声。");
                weights=new float[channels];
                float total=0;
                for(int i=0;i<channels;i++) {
                    int speaker=mask&-mask;mask&=mask-1;
                    // Keep center dialog strong in surround mixes, ignore subwoofer.
                    weights[i]=speaker==4 ? 2f : speaker==8 && channels>1 ? 0f : 1f;
                    total+=weights[i];
                }
                for(int i=0;i<channels;i++)weights[i]/=total;
                double cutoff=0.46*Math.Min(1.0,(double)Rate/rate);
                for(int p=0;p<Phases;p++) {
                    double sum=0;
                    for(int k=0;k<Taps;k++) {
                        double x=k-(Taps/2-1)-(double)p/Phases;
                        double sinc=x==0 ? 2*cutoff : Math.Sin(2*Math.PI*cutoff*x)/(Math.PI*x);
                        double value=sinc*(0.5+0.5*Math.Cos(Math.PI*x/(Taps/2)));
                        filter[p*Taps+k]=(float)value;sum+=value;
                    }
                    for(int k=0;k<Taps;k++)filter[p*Taps+k]/=(float)sum;
                }
            }
            bool silent;
            internal void Copy(IntPtr data,int frames,bool silence) {
                silent=silence;
                if(silent)return;
                int count=frames*channels;
                if(floating) {
                    if(floats.Length<count)floats=new float[count];
                    Marshal.Copy(data,floats,0,count);
                }else{
                    if(pcm.Length<count*bytes)pcm=new byte[count*bytes];
                    Marshal.Copy(data,pcm,0,count*bytes);
                }
            }
            float Pcm(int sample) {
                int i=sample*bytes;
                if(bytes==1)return (pcm[i]-128)/128f;
                int value=(sbyte)pcm[i+bytes-1];
                for(int j=bytes-2;j>=0;j--)value=(value<<8)|pcm[i+j];
                return (value<<((4-bytes)*8))/2147483648f;
            }
            internal void Feed(int frames) {
                int offset=0;
                for(int i=0;i<frames;i++) {
                    float mono=0;
                    if(!silent)for(int c=0;c<channels;c++,offset++)
                        mono+=weights[c]*(floating?floats[offset]:Pcm(offset));
                    head=(head-1)&(Taps-1);
                    history[head]=mono;
                    phase+=Rate;
                    while(phase>=rate) {
                        phase-=rate;
                        int f=phase*Phases/Rate*Taps;
                        float value=0;
                        for(int k=0;k<Taps;k++)value+=history[(head+k)&(Taps-1)]*filter[f+k];
                        output[filled++]=value;
                        if(filled==Block){sink(output);output=new float[Block];filled=0;}
                    }
                }
            }
            internal void Silence() {
                Array.Clear(history,0,Taps);
                sink(output);output=new float[Block];filled=0;
            }
        }
    }
}
