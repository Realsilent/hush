param([switch]$Account,[switch]$Benchmark,[switch]$AllSaved,[switch]$Profile,[switch]$Gallery)
$ErrorActionPreference='Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
$oldPath=$env:Path
try {
    $fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
    $env:Path="$PWD\hush-desktop;$oldPath"
    New-Item -ItemType Directory -Force .tools/qa | Out-Null
    if (!(Test-Path hush-desktop/hush.exe)){throw 'Build hush first.'}
    foreach($name in 'Visual','Interaction','Gallery','AccountView','PlaybackProfile'){
        if($name -eq 'Gallery' -and !$Gallery){continue}
        if($name -eq 'AccountView' -and !$Account -and !$AllSaved){continue}
        if($name -eq 'PlaybackProfile' -and !$Profile){continue}
        & "$fx\csc.exe" /nologo /optimize+ /platform:x64 "/out:.tools\$name.exe" /lib:"$fx\WPF" /r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Net.Http.dll,System.Drawing.dll "tests\$name.cs"
        if($LASTEXITCODE){throw "$name compile failed"}
        $options=@(".tools/qa")
        if($name -eq "Gallery"){$options=@(".tools/qa/gallery")}
        if($name -eq "AccountView" -and $AllSaved){$options+="--all"}
        & ".tools\$name.exe" @options
        if($LASTEXITCODE){throw "$name checks failed"}
    }
    if($Benchmark){
        & ./hush-desktop/hush.exe --bench 2>&1 | Out-Host
        if($LASTEXITCODE){throw 'Playback benchmark failed'}
    }
} finally {
    $env:Path=$oldPath
    Pop-Location
}
