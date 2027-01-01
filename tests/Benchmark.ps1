# Record anonymous, machine-readable measurements. No account access.
$ErrorActionPreference='Stop'
$oldPath=$env:Path
Push-Location "$PSScriptRoot/.."
try {
    $env:Path="$PWD\hush-desktop;$oldPath"
    $fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
    New-Item -ItemType Directory -Force .tools/metrics | Out-Null
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /out:.tools\MeasureUI.exe /lib:"$fx\WPF" /r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll tests\Visual.cs
    if($LASTEXITCODE){throw 'Visual harness compilation failed'}
    $renders=foreach($i in 1..7){
        $result=& .tools/MeasureUI.exe .tools/metrics hush-desktop/hush.exe --startup
        if($LASTEXITCODE -or $result -notmatch '^render '){throw 'First render failed'}
        [double]::Parse($result.Substring(7),[cultureinfo]::CurrentCulture)
    }
    $list=& .tools/MeasureUI.exe .tools/metrics
    if($LASTEXITCODE){throw 'Scrolling failed'}
    $playback=@(& ./hush-desktop/hush.exe --bench 2>&1 | ForEach-Object { "$_" })
    if($LASTEXITCODE -or !($playback -match '^End position')){throw 'Playback failed'}
    $report=[ordered]@{
        os=[Environment]::OSVersion.Version.ToString()
        cpu=(Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\CentralProcessor\0' -Name ProcessorNameString).ProcessorNameString.Trim()
        logicalProcessors=[Environment]::ProcessorCount
        binariesBytes=(Get-Item hush-desktop/hush.exe,hush-desktop/silent_engine.dll|Measure-Object Length -Sum).Sum
        firstRenderMs=$renders
        medianRenderMs=($renders|Sort-Object)[3]
        scroll200Ms=@{}
        playback=@($playback|Where-Object {$_ -match '^(Idle|WAV|End position|Duration property)'})
    }
    foreach($size in 1120,720){
        $samples=@($list|Where-Object {$_ -like "$size scroll *"}|ForEach-Object {[int]($_.Split(' ')[2])})
        if($samples.Count -ne 3){throw 'Missing scroll samples'}
        $report.scroll200Ms["$size"]=$samples
    }
    $report|ConvertTo-Json -Depth 4|Tee-Object -FilePath .tools/metrics/results.json
}finally{$env:Path=$oldPath;Pop-Location}
