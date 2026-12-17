param([string]$picture, [int]$x,[int]$y,[int]$w,[int]$h)
$ErrorActionPreference='Stop'
$src=Get-Content -Encoding UTF8 -Raw -LiteralPath "$PSScriptRoot/Picture.cs"
$enc=$src.Substring($src.IndexOf('internal static string Encode('))
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$cs=@"
using System;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace QingYi {
public class Fixture {
 public static void Main(string[] args) { Console.WriteLine(Read(args[0],int.Parse(args[1]),int.Parse(args[2]),int.Parse(args[3]),int.Parse(args[4]))); }
 public static string Read(string path,int x,int y,int w,int h) {
   using(var s=System.IO.File.OpenRead(path)){
     var bitmap=BitmapDecoder.Create(s,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
     return Encode(bitmap,new Int32Rect(x,y,w,h));
   }
 }
 $enc
"@
Set-Content -Encoding UTF8 -LiteralPath "$PSScriptRoot/../desktop-stage/fixture.cs" -Value $cs
$out=Join-Path (Split-Path -Parent $PSScriptRoot) 'desktop-stage'
& "$fx\..\csc.exe" /nologo /codepage:65001 /platform:x64 "/r:$fx\PresentationCore.dll" "/r:$fx\WindowsBase.dll" /r:System.Xaml.dll "/out:$out\fixture.exe" "$out\fixture.cs"
if($LASTEXITCODE -ne 0){throw 'fixture build failed'}
