$f="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$f\csc.exe" /nologo CompileGlass.cs
if($LASTEXITCODE){exit 1}
.\CompileGlass.exe
if($LASTEXITCODE){exit 1}
$refs = Get-ChildItem "$env:windir\System32\WinMetadata\*.winmd" | ForEach-Object { "/r:$($_.FullName)" }
& "$f\csc.exe" /nologo /lib:$f /lib:$f\WPF /r:System.Runtime.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll @refs /codepage:65001 /target:winexe /optimize+ /win32icon:MusicBar.ico /out:MusicBar.exe MusicBar.cs OutputVolume.cs Interaction.cs Motion.cs Backdrop.cs Games.cs Lyrics.cs TimedLyrics.cs /r:System.Net.Http.dll /r:System.Runtime.Serialization.dll /resource:Glass.ps,Glass.ps
