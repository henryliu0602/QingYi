using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Collections.Generic;
using System.Windows.Threading;
using System.Web.Script.Serialization;

namespace QingYi {
    internal sealed partial class Desktop {
        internal sealed class Prefs {
            public int Capture {get;set;}
            public int Select {get;set;}
            public bool Prewarm {get;set;}
            public int Caption {get;set;}
            // Keep the original on-disk property name for existing installations.
            public bool Hold {get;set;}
            public int Delay {get;set;}
            public int Schema {get;set;}
            public Prefs(){Capture=0x351;Select=0x353;Caption=0x356;Prewarm=true;}
        }
        // Low byte is a virtual key, next byte uses the Windows MOD_* bitmask.
        static bool Valid(int chord){
            int key=chord&255, mod=chord>>8;
            if(mod<0||mod>7||chord==0x173)return false;
            if(key>=112&&key<=122)return true;
            if((mod&3)==0)return false;
            if(mod==2&&"ACVXZOSW".IndexOf((char)key)>=0)return false;
            return (key>=65&&key<=90)||(key>=48&&key<=57);
        }
        static string Describe(int chord){
            if(!Valid(chord))return "未启用";
            int key=chord&255;
            return ((chord&512)>0?"Ctrl + ":"")+((chord&256)>0?"Alt + ":"")+((chord&1024)>0?"Shift + ":"")+
                (key>=112?"F"+(key-111):((char)key).ToString());
        }
        static string SettingsPath {
            get {
#if QA
                return null;
#else
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QingYi","desktop.json");
#endif
            }
        }
        static Prefs ReadPrefs(string path){
            try{
                if(path!=null&&File.Exists(path)&&new FileInfo(path).Length<2048){
                    var p=new JavaScriptSerializer().Deserialize<Prefs>(File.ReadAllText(path));
                    if(p!=null&&Valid(p.Capture)&&Valid(p.Select)&&p.Capture!=p.Select){
                        // v1.3.0 measured how long the mouse was pressed. A delay in
                        // the new format starts after release and defaults to zero.
                        if(p.Schema<2||p.Delay<0||p.Delay>1500)p.Delay=0;
                        // An earlier install may already use Ctrl+Alt+V for another action.
                        if(!Valid(p.Caption)||p.Caption==p.Capture||p.Caption==p.Select){
                            foreach(int key in new[]{0x356,0x377,0x378})
                                if(key!=p.Capture&&key!=p.Select){p.Caption=key;break;}
                        }
                        return p;
                    }
                }
            }catch{}
            return new Prefs();
        }
        static void WritePrefs(Prefs prefs,string path){
            if(path==null)return;
            prefs.Schema=2;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(prefs));
                if(File.Exists(path))File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        bool configuring;
        Action<int> captureKey;
        Prefs prefs=new Prefs();
        readonly Dictionary<int,int> bindings=new Dictionary<int,int>();
        readonly int[] current={0,0,0};
        string CaptionHotText {get{return current[2]==0?"":Describe(current[2]);}}
        readonly DispatcherTimer holdTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(15)};
        int NextId(){int k=0x3F2C;while(bindings.ContainsKey(k))k++;return k;}
        void InstallShortcuts(){
            prefs=ReadPrefs(SettingsPath);
            int[] wanted={prefs.Capture,prefs.Select,prefs.Caption};
            int[] fallback={0x375,0x376,0x377};
            for(int i=0;i<wanted.Length;i++){
                foreach(int chord in new[]{wanted[i],fallback[i]}){
                    if(chord!=wanted[i]&&Array.IndexOf(wanted,chord)>=0)continue;
                    int id=NextId();
                    if(RegisterHotKey(hwnd,id,(uint)(0x4000|(chord>>8)),(uint)(chord&255))){
                        bindings.Add(id,i);current[i]=chord;break;
                    }
                }
            }
            holdTimer.Tick+=PollHold;
            UpdateKeys();
            if(current[0]!=prefs.Capture||current[1]!=prefs.Select||current[2]!=prefs.Caption)
                Tell("热键冲突，可在「快捷键」中修改。截图 "+Describe(current[0])+" · 划词 "+Describe(current[1])+" · 听译 "+Describe(current[2]),true);
        }
        void UpdateKeys(){
            hotText=current[0]==0?"":Describe(current[0]);
            UpdateCaptionButton();
            L("Keys").Text=hotText;L("Keys").Visibility=Visible(current[0]!=0&&(win.ActualWidth<=0||win.ActualWidth>=876));
            var switchButton=B("SelectionKey");
            switchButton.Content=(prefs.Hold?"●  划词已开":"○  划词已关")+(current[1]==0?"":"    "+Describe(current[1]));
            switchButton.ToolTip=prefs.Hold?"点击关闭自动划词，截图翻译仍可用。":"点击开启自动划词。在其他应用中拖选或双击单词，松开鼠标后自动翻译。";
            switchButton.Foreground=new System.Windows.Media.SolidColorBrush(prefs.Hold?
                System.Windows.Media.Color.FromRgb(39,86,153):System.Windows.Media.Color.FromRgb(73,96,113));
            switchButton.Background=prefs.Hold?new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(225,237,255)):System.Windows.Media.Brushes.Transparent;
            holdTimer.Stop();gesture.Reset();++selectionJob;
            if(!prefs.Hold&&panel!=null&&panel.IsTextSelection){
                if(busy)InvalidateJob();
                panel.Close();
            }
#if !QA
            if(prefs.Hold)holdTimer.Start();
#endif
        }
        void ReleaseShortcuts(){
            holdTimer.Stop();holdTimer.Tick-=PollHold;
            ++selectionJob;gesture.Reset();HideSelectionHint();
            foreach(int id in bindings.Keys)UnregisterHotKey(hwnd,id);
            bindings.Clear();
        }
        string Change(Prefs requested){
            int[] next={requested.Capture,requested.Select,requested.Caption};
            foreach(int key in next)if(!Valid(key))return "请选择有效的快捷键。";
            if(new HashSet<int>(next).Count!=next.Length)return "截图、划词和听译需要不同的快捷键。";
            var plan=new Dictionary<int,int>();
            var added=new List<int>();
            try{
                for(int i=0;i<next.Length;i++){
                    int reuse=-1;
                    foreach(var pair in bindings)if(current[pair.Value]==next[i])reuse=pair.Key;
                    if(reuse>=0){plan[reuse]=i;continue;}
                    int id=NextId();while(plan.ContainsKey(id))id++;
                    if(!RegisterHotKey(hwnd,id,(uint)(0x4000|(next[i]>>8)),(uint)(next[i]&255)))
                        return Describe(next[i])+" 已被占用，请换一个组合。原设置仍然有效。";
                    added.Add(id);plan[id]=i;
                }
                try{WritePrefs(requested,SettingsPath);}
                catch{return "保存设置失败，请检查本机用户目录是否可写。";}
                foreach(int id in bindings.Keys)if(!plan.ContainsKey(id))UnregisterHotKey(hwnd,id);
                bindings.Clear();
                foreach(var item in plan)bindings[item.Key]=item.Value;
                added.Clear();
                next.CopyTo(current,0);prefs=requested;UpdateKeys();
                return null;
            }finally{foreach(int id in added)UnregisterHotKey(hwnd,id);}
        }
        Window MakeSettings(bool web){
            Window dialog;
            using(var f=Embedded("Preferences.xaml")) dialog=(Window)XamlReader.Load(f);
            dialog.Icon=win.Icon;
            dialog.MaxHeight=Math.Max(250,SystemParameters.WorkArea.Height-16);
            dialog.MaxWidth=Math.Max(360,SystemParameters.WorkArea.Width-16);
            dialog.Resources.MergedDictionaries.Add(win.Resources);
            Func<string,Button> btn=k=>(Button)dialog.FindName(k);
            var note=(TextBlock)dialog.FindName("Feedback");
            var prewarm=(CheckBox)dialog.FindName("Prewarm");
            var check=(CheckBox)dialog.FindName("AutoHold");
            var delay=(ComboBox)dialog.FindName("Delay");
            var times=new[]{0,200,400,600,900,1200};
            delay.ItemsSource=new[]{"松手即译","延迟 200 毫秒","延迟 400 毫秒","延迟 600 毫秒","延迟 900 毫秒","延迟 1200 毫秒"};
            var fields=new[]{btn("CapKey"),btn("TextKey"),btn("CaptionKey")};
            var keys=new[]{prefs.Capture,prefs.Select,prefs.Caption};
            for(int i=0;i<keys.Length;i++)if(current[i]!=0)keys[i]=current[i];
            int focus=-1;
            Action<int> show=delegate(int index){
                focus=index;
                for(int i=0;i<fields.Length;i++){
                    fields[i].Content=focus==i?"按下新的组合键":Describe(keys[i]);
                    fields[i].Background=new System.Windows.Media.SolidColorBrush(focus==i?
                        System.Windows.Media.Color.FromRgb(202,248,230):System.Windows.Media.Color.FromRgb(242,248,246));
                }
            };
            Action<Prefs> fill=delegate(Prefs value){
                check.IsChecked=value.Hold;prewarm.IsChecked=value.Prewarm;
                delay.SelectedIndex=Math.Max(0,Array.IndexOf(times,value.Delay));
                show(-1);
            };
            fill(prefs);
            foreach(var field in fields)field.Click+=delegate(object sender,RoutedEventArgs e){
                show(Array.IndexOf(fields,(Button)sender));note.Text="可按 Esc 取消录入。";
            };
            captureKey=delegate(int chord){
                if(focus<0)return;
                if(!Valid(chord)){note.Text="请用 Ctrl 或 Alt 搭配字母或数字，也可用 F1 至 F11。";return;}
                keys[focus]=chord;show(-1);
                note.Text=new HashSet<int>(keys).Count!=keys.Length?"三组快捷键不能重复。":"点击「保存并启用」后生效。";
            };
            dialog.Closed+=delegate{captureKey=null;};
            dialog.Deactivated+=delegate{if(focus>=0)show(-1);};
            dialog.PreviewKeyDown+=delegate(object o,KeyEventArgs e){
                if(focus<0)return;
                var k=e.Key==Key.System?e.SystemKey:e.Key;
                e.Handled=true;
                if(k==Key.Escape){show(-1);note.Text="";return;}
                if(k==Key.LeftCtrl||k==Key.RightCtrl||k==Key.LeftShift||k==Key.RightShift||k==Key.LeftAlt||k==Key.RightAlt)return;
                int chord=((int)Keyboard.Modifiers<<8)|KeyInterop.VirtualKeyFromKey(k);
                captureKey(chord);
            };
            btn("Reset").Click+=delegate{var defaults=new Prefs();keys[0]=defaults.Capture;keys[1]=defaults.Select;keys[2]=defaults.Caption;fill(defaults);note.Text="已填入默认设置，保存后生效。";};
            btn("Save").Click+=delegate{
                if(focus>=0){note.Text="请先录入按键或按 Esc 取消录入。";return;}
                var next=new Prefs{Capture=keys[0],Select=keys[1],Caption=keys[2],Prewarm=prewarm.IsChecked==true,Hold=check.IsChecked==true,Delay=times[Math.Max(0,delay.SelectedIndex)]};
                string error=Change(next);
                if(error!=null){note.Text=error;return;}
                SyncCaptionModel();
                Tell("快捷键已生效。截图 "+hotText+" · 划词 "+Describe(current[1])+(prefs.Hold?"（已开）":"（已关）")+" · 听译 "+CaptionHotText);
                dialog.Close();
            };
            btn("Cancel").Click+=delegate {dialog.Close();};
            string extension=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"runtime","src");
            ((TextBlock)dialog.FindName("Location")).Text=extension;
            btn("CopyPath").Click+=delegate{
                try{Clipboard.SetText(extension);btn("CopyPath").Content="已复制路径";}
                catch{btn("CopyPath").Content="请重试";}
            };
            btn("OpenWeb").Click+=delegate{
                try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(extension){UseShellExecute=true});}
                catch{btn("OpenWeb").Content="请复制路径";}
            };
            Action<bool> toggle=delegate(bool usingWeb){
                ((FrameworkElement)dialog.FindName("Hotkeys")).Visibility=Visible(!usingWeb);
                ((FrameworkElement)dialog.FindName("Browser")).Visibility=Visible(usingWeb);
                ((FrameworkElement)dialog.FindName("Actions")).Visibility=Visible(!usingWeb);
                foreach(string name in new[]{"DesktopTab","BrowserTab"}){
                    bool active=(name=="BrowserTab")==usingWeb;
                    btn(name).Style=(Style)win.Resources[active?"go":"small"];
                }
                show(-1);
            };
            btn("DesktopTab").Click+=delegate{toggle(false);};
            btn("BrowserTab").Click+=delegate{toggle(true);};
            toggle(web);
            return dialog;
        }
        void Settings(bool web){
            if(configuring||snipping||closing)return;
            configuring=true;gesture.Reset();++selectionJob;HideSelectionHint();
            try{
                var dialog=MakeSettings(web);dialog.Owner=win;dialog.ShowDialog();
            }finally{configuring=false;captureKey=null;}
        }
    }
}
