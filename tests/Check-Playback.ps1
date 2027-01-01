# Explicit live playback. Run separately from the offline desktop suite.
param([switch]$Play,[string]$Folder='hush-desktop',[switch]$AllowUnrelatedBrowser)
if(!$Play){throw 'Pass -Play to briefly play the first saved song on the built-in device.'}
$ErrorActionPreference='Stop'
Push-Location "$PSScriptRoot/.."
$old=$env:Path
try{
    $path=(Resolve-Path $Folder).Path
    $env:Path="$path;$old"
    $fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
    New-Item -ItemType Directory target -Force|Out-Null
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /out:target\BuiltIn.exe /lib:"$fx\WPF" /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll tests\BuiltIn.cs
    if($LASTEXITCODE){throw 'Playback test compilation failed'}
    $options=@("$path/hush.exe",'--play')
    if(!$AllowUnrelatedBrowser){$options+='--closed'}
    & target/BuiltIn.exe @options
    if($LASTEXITCODE){throw 'Playback test did not pass.'}
}finally{$env:Path=$old;Pop-Location}
