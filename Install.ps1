# Per-user install. Run from an extracted hush package.
$ErrorActionPreference='Stop'
$destination=Join-Path $env:LOCALAPPDATA 'Programs\SILENT'
New-Item -ItemType Directory -Path $destination -Force | Out-Null
foreach($file in 'hush.exe','silent_engine.dll','WebView2Loader.dll','Microsoft.Web.WebView2.Core.dll','WebView2-LICENSE.txt','WebView2-NOTICE.txt'){
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $destination -Force
}
$programs=[Environment]::GetFolderPath('Programs')
$shell=New-Object -ComObject WScript.Shell
$link=$shell.CreateShortcut((Join-Path $programs 'hush.lnk'))
$link.TargetPath=Join-Path $destination 'hush.exe'
$link.WorkingDirectory=$destination
$link.Save()
Write-Output 'hush installed for this user. Launch from Start.'
