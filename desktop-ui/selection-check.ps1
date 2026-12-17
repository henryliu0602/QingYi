# ReadSelection smoke test for .NET Framework 4.8. No keystrokes, clipboard,
# screen captures or focus changes. Only a private fixture HWND is queried.
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$production = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Selection.cs') -Raw -Encoding UTF8
$start = $production.IndexOf('static Picked ReadSelection(')
$stop = $production.IndexOf('async void TranslateSelection(')
if ($start -lt 0 -or $stop -lt $start) { throw 'ReadSelection source boundaries changed' }
$body = $production.Substring($start, $stop - $start)
if (-not $body.Contains('AutomationElement.FocusedElement') -or -not $body.Contains('GetForegroundWindow()')) {
    throw 'Selection entry points changed. Verify the fixture before running.'
}
# Substitute both global lookups. The UIA provider, range, password guard,
# selection filtering, PID and geometry all run through the production reader.
$body = $body.Replace('AutomationElement.FocusedElement','fixtureControl').Replace('GetForegroundWindow()','fixtureOwner')
$body=$body.Replace('AutomationElement.FromPoint(new Point(cursor.X,cursor.Y))','fixturePoint').Replace('wps=name=="wps"','wps=simulateWps||name=="wps"').Replace('foreach(Rect box in ranges[0].GetBoundingRectangles())','foreach(Rect box in (omitBounds ? new Rect[0] : ranges[0].GetBoundingRectangles()))')
# Supply the simulated PDF role only for a second private fixture. Production
# ProcessId comparison, password checks and UI Automation providers remain live.
$body=$body.Replace('var kind=child.ProcessName.ToLowerInvariant();','var kind=id==pdfProcessId?"wpspdf":child.ProcessName.ToLowerInvariant();')
$source = @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Bounds = System.Drawing.Rectangle;
using GPoint = System.Drawing.Point;

namespace QingYi {
    internal static class SelectionProbe {
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out NativeRect r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int field);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int field,int bits);
        [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left,Top,Right,Bottom; }
        static Bounds GetBounds(IntPtr h){
            NativeRect r;
            return GetWindowRect(h,out r)?Bounds.FromLTRB(r.Left,r.Top,r.Right,r.Bottom):Bounds.Empty;
        }
        static IntPtr fixtureOwner;
        static AutomationElement fixtureControl,fixturePoint;
        static bool simulateWps,omitBounds;
        static int pdfProcessId;
        sealed class Picked {internal double Pitch; internal string Text; internal Bounds Area;}
        // READER

        const string Sentence = "Please show me the map.";
        static int Fixture(){
            var app = new Application();
            var stack = new StackPanel();
            var sentence = new TextBox { Text=Sentence, FontSize=19, Height=52 };
            var password = new PasswordBox { Password="dummy", Height=52 };
            var empty = new TextBox { Text=Sentence, Height=52 };
            AutomationProperties.SetAutomationId(sentence, "sentence");
            AutomationProperties.SetAutomationId(password, "password");
            AutomationProperties.SetAutomationId(empty, "empty");
            stack.Children.Add(sentence);
            stack.Children.Add(password);
            stack.Children.Add(empty);
            var win = new Window {
                Content=stack, Left=-16000, Top=-16000, Width=520, Height=170,
                WindowStartupLocation=WindowStartupLocation.Manual,
                ResizeMode=ResizeMode.NoResize, WindowStyle=WindowStyle.None,
                AllowsTransparency=true, Opacity=0, ShowActivated=false, ShowInTaskbar=false
            };
            var h = new WindowInteropHelper(win).EnsureHandle();
            // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT.
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x080000A0);
            win.Loaded += delegate {
                win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                    sentence.Select(Sentence.IndexOf("show", StringComparison.Ordinal), "show me".Length);
                    password.SelectAll();
                    empty.Select(4, 0);
                    win.UpdateLayout();
                    Console.WriteLine(h.ToInt64());
                    Console.Out.Flush();
                    ThreadPool.QueueUserWorkItem(delegate {
                        Console.ReadLine();
                        win.Dispatcher.BeginInvoke(new Action(win.Close));
                    });
                }));
            };
            var timeout = new DispatcherTimer { Interval=TimeSpan.FromSeconds(20) };
            timeout.Tick += delegate { timeout.Stop(); win.Close(); };
            timeout.Start();
            return app.Run(win);
        }
        static void Check(bool value,string message){
            if (!value) throw new Exception(message);
            Console.WriteLine("PASS " + message);
        }
        static AutomationElement Control(AutomationElement window, string id, int pid){
            var child = window.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty,id));
            if (child==null || child.Current.ProcessId!=pid) throw new Exception("Missing fixture control " + id);
            if (id!="password" && !(bool)child.GetCurrentPropertyValue(AutomationElement.IsTextPatternAvailableProperty))
                throw new Exception("No UIA TextPattern for " + id);
            return child;
        }
        static int Run(){
            var start = new ProcessStartInfo {
                FileName=System.Reflection.Assembly.GetExecutingAssembly().Location,
                Arguments="fixture", UseShellExecute=false, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden,
                RedirectStandardInput=true, RedirectStandardOutput=true
            };
            using (var child = Process.Start(start)) {
                try {
                    var ready = child.StandardOutput.ReadLineAsync();
                    long hwnd;
                    if (!ready.Wait(8000) || !Int64.TryParse(ready.Result, out hwnd))
                        throw new Exception("Fixture did not initialize");
                    fixtureOwner = new IntPtr(hwnd);
                    uint pid;
                    GetWindowThreadProcessId(fixtureOwner, out pid);
                    if (pid!=child.Id) throw new Exception("Fixture owner mismatch");
                    var root = AutomationElement.FromHandle(fixtureOwner);
                    fixtureControl = Control(root,"sentence",child.Id);
                    var hit = ReadSelection(fixtureOwner,GPoint.Empty,false);
                    Check(hit!=null && hit.Text=="show me","exact English selection from external WPF text box");
                    Check(!hit.Area.IsEmpty && GetBounds(fixtureOwner).Contains(hit.Area),"selection bounds inside fixture");
                    Check(ReadSelection(fixtureOwner,hit.Area.Location,true)!=null,"automatic trigger near selected text");
                    var away = new GPoint(hit.Area.Right+100,hit.Area.Bottom+100);
                    Check(ReadSelection(fixtureOwner,away,true)==null,"ignore unrelated pointer location");
                    fixturePoint=fixtureControl;
                    simulateWps=true;
                    fixtureControl=Control(root,"empty",child.Id);
                    Check(ReadSelection(fixtureOwner,hit.Area.Location,true,hit.Area.Location).Text=="show me","WPS pointer selection when focused control has no text");
                    using(var pdf=Process.Start(start)){
                        try{
                            var readyPdf=pdf.StandardOutput.ReadLineAsync();
                            long secondHandle;
                            if(!readyPdf.Wait(8000)||!Int64.TryParse(readyPdf.Result,out secondHandle))
                                throw new Exception("PDF fixture did not initialize");
                            var secondRoot=AutomationElement.FromHandle(new IntPtr(secondHandle));
                            fixturePoint=Control(secondRoot,"sentence",pdf.Id);
                            Check(pdf.Id!=child.Id&&ReadSelection(fixtureOwner,hit.Area.Location,true,hit.Area.Location)==null,
                                  "unrelated external control rejected");
                            pdfProcessId=pdf.Id;
                            var external=ReadSelection(fixtureOwner,hit.Area.Location,true,hit.Area.Location);
                            Check(external!=null&&external.Text=="show me","two independent process IDs with simulated WPS and PDF roles");
                            fixturePoint=Control(secondRoot,"empty",pdf.Id);
                            bool allowed=false;
                            var emptyHit=ReadSelection(fixtureOwner,hit.Area.Location,true,hit.Area.Location,delegate{allowed=true;});
                            Check(allowed&&emptyHit!=null&&emptyHit.Text==null,"WPS PDF without text enters local highlight fallback");
                            fixturePoint=Control(secondRoot,"password",pdf.Id);allowed=false;
                            Check(ReadSelection(fixtureOwner,hit.Area.Location,true,hit.Area.Location,delegate{allowed=true;})==null&&!allowed,
                                  "password in PDF child blocks OCR fallback");
                            fixturePoint=Control(root,"sentence",child.Id);
                        }finally{
                            pdf.StandardInput.Close();
                            if(!pdf.WaitForExit(3500))throw new Exception("PDF fixture exit timeout");
                        }
                    }
                    omitBounds=true;
                    var recovered=ReadSelection(fixtureOwner,hit.Area.Location,true,new GPoint(hit.Area.Right,hit.Area.Top));
                    Check(recovered!=null&&recovered.Text=="show me"&&recovered.Area.Contains(hit.Area.Location),"WPS range without coordinates uses drag position");
                    fixtureControl = Control(root,"password",child.Id);
                    Check(ReadSelection(fixtureOwner,hit.Area.Location,true,hit.Area.Location)==null,"WPS password prevents fallback");
                    simulateWps=omitBounds=false;
                    Check(fixtureControl.Current.IsPassword && ReadSelection(fixtureOwner,GPoint.Empty,false)==null,
                        "skip password control");
                    fixtureControl = Control(root,"empty",child.Id);
                    Check(ReadSelection(fixtureOwner,GPoint.Empty,false)==null,"skip empty selection");
                } finally {
                    child.StandardInput.Close();
                    if (!child.WaitForExit(3500)) throw new Exception("Fixture exit timeout");
                }
            }
            return 0;
        }
        [STAThread] static int Main(string[] args) {
            try {
                if (args.Length!=0) return Fixture();
                return System.Threading.Tasks.Task.Run(new Func<int>(Run)).GetAwaiter().GetResult();
            } catch (Exception ex) {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }
    }
}
'@
$source = $source.Replace('// READER', $body)
$files = [System.CodeDom.Compiler.TempFileCollection]::new()
try {
    $code = $files.AddExtension('cs')
    $exe = $files.AddExtension('exe')
    [System.IO.File]::WriteAllText($code, $source, [System.Text.Encoding]::UTF8)
    $manifest = Join-Path $PSScriptRoot 'app.manifest'
    $options = @('/nologo','/langversion:5','/target:exe','/platform:x64',"/win32manifest:$manifest","/out:$exe")
    foreach ($assembly in 'System','System.Core','System.Drawing','System.Xaml','System.Xml',
        'WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','WPF\UIAutomationClient','WPF\UIAutomationTypes') {
        $options += "/reference:$fx\$assembly.dll"
    }
    & "$fx\csc.exe" @options $code
    if ($LASTEXITCODE -ne 0) { throw 'Selection probe failed to compile' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Selection probe failed' }
} finally {
    $files.Delete()
}
