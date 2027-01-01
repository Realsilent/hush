param(
    [ValidatePattern('^\d{1,5}(\.\d{1,5}){3}$')][string]$Version='0.3.1.3',
    [string]$Feed='',
    [string]$Thumbprint=''
)
$ErrorActionPreference='Stop'
if($Version.Split('.') | Where-Object { [int]$_ -gt 65535 }){throw 'Invalid version component'}
if($Feed -and ($Feed -cnotmatch '^https://[a-zA-Z0-9.-]+(/[a-zA-Z0-9._-]+)*/hush\.application$' -or !$Thumbprint)){
    throw 'Hosted updates require an HTTPS hush.application address and a signing certificate.'
}
if($Thumbprint -and $Thumbprint -notmatch '^[0-9a-f]{40}$'){throw 'Expected a signing certificate thumbprint.'}
Push-Location "$PSScriptRoot/.."
try {
    $root='release/clickonce'
    if(Test-Path "$root/hush.application"){
        $previous=([xml](Get-Content "$root/hush.application" -Raw)).assembly
        if([version]$Version -le [version]$previous.assemblyIdentity.version){throw 'Choose a higher version. Existing releases are immutable.'}
        if($previous.deployment.deploymentProvider.codebase -ne $Feed -and ($Feed -or $previous.deployment.deploymentProvider.codebase)){
            throw 'Use a separate build folder for a different update channel.'
        }
    }
    $channel=New-Item -ItemType Directory -Force $root
    $stage="setup-"+[guid]::NewGuid()
    $root="target/$stage"
    $app="$root/$Version"
    & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" packaging/ClickOnce.proj /nologo /v:minimal "/p:Stage=$stage" "/p:Version=$Version" "/p:Feed=$Feed" "/p:Thumbprint=$Thumbprint"
    if($LASTEXITCODE){throw 'ClickOnce generation failed'}
    function Assert-PayloadDigest($element,$file){
        $digest=[Convert]::ToBase64String([Security.Cryptography.SHA256]::Create().ComputeHash([IO.File]::ReadAllBytes((Resolve-Path $file))))
        if($element.hash.DigestValue -cne $digest){throw "Incorrect package digest for $file"}
    }
    $deployment=([xml](Get-Content "$root/hush.application" -Raw)).assembly
    $entry=$deployment.dependency.dependentAssembly
    if($entry.codebase -ne "$Version\hush.exe.manifest" -or $deployment.deployment.subscription.update.expiration.maximumAge -ne '1'){throw 'Update manifest mismatch'}
    Assert-PayloadDigest $entry "$app/hush.exe.manifest"
    $manifest=([xml](Get-Content "$app/hush.exe.manifest" -Raw)).assembly
    Assert-PayloadDigest ($manifest.dependency.dependentAssembly | Where-Object codebase -eq hush.exe) "$app/hush.exe"
    Assert-PayloadDigest ($manifest.dependency.dependentAssembly | Where-Object codebase -eq Microsoft.Web.WebView2.Core.dll) "$app/Microsoft.Web.WebView2.Core.dll"
    foreach($name in 'silent_engine.dll','WebView2Loader.dll','WebView2-LICENSE.txt','WebView2-NOTICE.txt','hush.ico'){
        Assert-PayloadDigest ($manifest.file | Where-Object name -eq $name) "$app/$name"
    }
    & "$app/hush.exe" --test 2>&1 | Out-Host
    if($LASTEXITCODE){throw 'Installer payload self-test failed'}
    if($Thumbprint -and (!$deployment.Signature -or !$manifest.Signature)){throw 'Missing signed manifest'}
    if($Feed -and $deployment.deployment.deploymentProvider.codebase -cne $Feed){throw 'Unexpected update location'}
    Compress-Archive "$root/hush.application",$app "$root/hush-setup-$Version.zip"
    # Activate only a fully verified release. The previous entry stays live during validation.
    $destination=Join-Path $channel.FullName 'hush.application'
    Move-Item -LiteralPath $app -Destination $channel.FullName
    Move-Item -LiteralPath "$root/hush-setup-$Version.zip" -Destination 'release'
    if(Test-Path $destination){
        [IO.File]::Replace((Resolve-Path "$root/hush.application").Path,$destination,(Join-Path (Resolve-Path $root).Path "previous.application"))
    }else{Move-Item -LiteralPath "$root/hush.application" -Destination $destination}
    Write-Output "Verified hush $Version. Extract the setup ZIP and open hush.application."
} finally {Pop-Location}
