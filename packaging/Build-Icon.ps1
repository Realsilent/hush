# Import the supplied artwork. Keep icon frames and SVG source bytes intact.
$ErrorActionPreference='Stop'
Push-Location "$PSScriptRoot/.."
try {
    [xml]$mark=Get-Content branding/hush-mark.svg -Raw
    [xml]$icon=Get-Content branding/hush-icon.svg -Raw
    [xml]$word=Get-Content branding/hush-wordmark.svg -Raw
    [xml]$motion=Get-Content branding/hush-animated.svg -Raw
    $animation=$motion.svg.path.animate
    $frames=$animation.values.Split(';')
    if($frames.Count -ne 4 -or $frames[-1] -ne $mark.svg.path.d -or $icon.svg.path.d -ne $mark.svg.path.d -or
       $animation.dur -ne '1.6s' -or $animation.keyTimes -ne '0;.3;.6;1' -or
       $animation.keySplines -ne '.65 0 .35 1;.65 0 .35 1;.65 0 .35 1'){
        throw 'Updated artwork requires reviewing the native keyframe timing.'
    }
    $lines=@(
        '<!-- Hush logo -->'
        '<Style x:Key="MarkStroke" TargetType="Path"><Setter Property="StrokeThickness" Value="44"/><Setter Property="StrokeStartLineCap" Value="Round"/><Setter Property="StrokeEndLineCap" Value="Round"/><Setter Property="StrokeLineJoin" Value="Round"/></Style>'
        '<PathGeometry x:Key="QuietMark" Figures="'+$mark.svg.path.d+'"/>'
        '<PathGeometry x:Key="WordmarkPath" Figures="'+$word.svg.path.d+'"/>'
        for($i=0;$i -lt $frames.Count;$i++){
            $points=$frames[$i] -replace '[MC]',' '
            if(($points.Trim() -split '\s+').Count -ne 32){throw 'Expected five cubic curves'}
            '<PointCollection x:Key="Wave'+$i+'">'+$points.Trim()+'</PointCollection>'
        }
        '<!-- End hush logo -->'
    )
    $xaml=Get-Content desktop/Main.xaml -Raw
    $pattern='(?s)<!-- Hush logo -->.*?<!-- End hush logo -->'
    if($xaml -notmatch $pattern){throw 'Missing branding resource block'}
    [regex]::Replace($xaml,$pattern,($lines -join [Environment]::NewLine)) |Set-Content desktop/Main.xaml -NoNewline -Encoding utf8BOM
    Copy-Item branding/hush.ico hush.ico -Force
    Copy-Item branding/hush-mark.svg logo.svg -Force
    Copy-Item branding/hush-icon.svg docs/images/mark.svg -Force
}finally{Pop-Location}
