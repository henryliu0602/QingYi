param([switch]$Test,[string]$OutputDirectory)
$ErrorActionPreference='Stop'
$here=$PSScriptRoot
$base=Split-Path -Parent $here
$root=Split-Path -Parent $base
$out=Join-Path $base 'desktop-stage'
if($OutputDirectory){$out=$OutputDirectory}
$bin=Join-Path $out 'runtime'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$null=New-Item -ItemType Directory -Force -Path $out,$bin
if(!(Test-Path -LiteralPath "$bin/service.cjs")){throw 'Keep the packaged runtime under desktop-stage/runtime.'}
$compiler=@('/nologo','/optimize+','/codepage:65001','/platform:x64','/langversion:5',"/win32manifest:$here/app.manifest","/win32icon:$here/icon.ico","/resource:$here/Main.xaml,Main.xaml","/resource:$here/Logo.png,Logo.png")
foreach($assembly in 'System','System.Core','System.Windows.Forms','System.Drawing','System.Web.Extensions','System.Xaml','System.Xml'){
 $compiler+="/r:$fx/$assembly.dll"
}
foreach($assembly in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationClient','UIAutomationTypes'){
 $compiler+="/r:$fx/WPF/$assembly.dll"
}
if($Test){$compiler+=@('/target:exe','/define:QA',"/out:$out/qa.exe","$here/QA.cs","$here/CaptionCheck.cs","$here/PaperCheck.cs")}
else{$compiler+=@('/target:winexe',"/out:$out/轻译.exe")}
$compiler+=@("/resource:$here/Compare.xaml,Compare.xaml","$here/App.cs","$here/Picture.cs","$here/Snip.cs","$here/Engine.cs","$here/Compare.cs")
$compiler+=@("$here/Outline.cs","$here/Subselect.cs","$here/Inline.cs","$here/SourceWatch.cs","$here/Paper.cs")
$compiler+=@("$here/Preferences.cs","$here/Selection.cs","$here/WpsHighlight.cs","$here/Speech.cs","/resource:$here/Preferences.xaml,Preferences.xaml")
$compiler+=@("$here/CaptionModel.cs","$here/Loopback.cs","$here/CaptionOverlay.cs","$here/Captions.cs")
$compiler=@($compiler | ForEach-Object { if($_.StartsWith('/')){ '/'+$_.Substring(1).Replace('/','\') }else{$_.Replace('/','\')} })
& "$fx/csc.exe" @compiler
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
