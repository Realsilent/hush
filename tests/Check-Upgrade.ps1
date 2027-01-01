param([Parameter(Mandatory)][version]$From,[Parameter(Mandatory)][version]$To)
$ErrorActionPreference='Stop'
if($From -ge $To){throw 'Expected two increasing release versions'}
Push-Location "$PSScriptRoot/.."
try {
    $folder=New-Item -ItemType Directory -Path ("target/upgrade-"+[guid]::NewGuid())
    foreach($version in $From,$To){
        Expand-Archive -LiteralPath "release/hush-setup-$version.zip" -DestinationPath $folder.FullName -Force
        $deployment=([xml](Get-Content "$folder/hush.application" -Raw)).assembly
        $current=$deployment.assemblyIdentity
        $entry=$deployment.dependency.dependentAssembly
        $exe=if($version -le [version]"0.2.3.0"){"SILENT.exe"}else{"hush.exe"}
        if($current.version -ne "$version" -or $entry.codebase -ne "$version\$exe.manifest"){throw 'Wrong version or entry point'}
        if($version -eq $From){$first=$current;$oldExe=$exe}
        foreach($property in 'name','publicKeyToken','processorArchitecture','language'){
            if($first.$property -cne $current.$property){throw "Update identity changed at $property"}
        }
        $expiration=$deployment.deployment.subscription.update.expiration
        if($expiration.unit -ne 'days' -or $expiration.maximumAge -ne 1){throw 'Missing daily background schedule'}
        & "$folder/$version/$exe" --test 2>&1 | Out-Host
        if($LASTEXITCODE){throw "Extracted $version failed"}
    }
    if(!(Test-Path "$folder/$From/$oldExe")){throw 'Older payload no longer present'}
    Write-Output "Verified extracted $From and $To manifests and executable self-tests."
} finally {Pop-Location}
