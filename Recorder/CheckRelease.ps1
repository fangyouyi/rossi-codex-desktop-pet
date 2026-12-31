[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Pair)
$ErrorActionPreference='Stop'
$pairFolder=(Resolve-Path -LiteralPath $Pair).ProviderPath
$root=Split-Path -Parent $PSScriptRoot
$work=Join-Path $root ('build\Recorder\Launch-'+[guid]::NewGuid().ToString('N').Substring(0,10))
[void](New-Item -ItemType Directory -Path $work)
[void](New-Item -ItemType Directory -Path "$work\payload")
foreach($file in 'Rossi','Rossi.Recorder'){
    $hash=(Get-FileHash -LiteralPath "$pairFolder\$file.exe").Hash
    if((Get-Content -LiteralPath "$pairFolder\$file.sha256" -TotalCount 1).Trim() -ne "$hash  $file.exe"){
        throw "Release checksum mismatch for $file"
    }
}
$net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@("/r:$net\WPF\WindowsBase.dll","/r:$net\WPF\PresentationFramework.dll","/r:$net\WPF\PresentationCore.dll",'/r:System.Xaml.dll')
& "$net\csc.exe" /nologo /utf8output /codepage:65001 /optimize+ /platform:x64 /target:winexe "/out:$work\LaunchProbe.exe" @refs "$PSScriptRoot\host\LaunchProbe.cs"
if($LASTEXITCODE){throw 'Probe build failed'}
Copy-Item -LiteralPath "$pairFolder\Rossi.exe" -Destination $work
Copy-Item -LiteralPath "$pairFolder\Rossi.Recorder.exe" -Destination "$work\payload"
Copy-Item -LiteralPath "$work\LaunchProbe.exe" -Destination "$work\Rossi.Recorder.exe"
$result=Start-Process -FilePath "$work\LaunchProbe.exe" -WorkingDirectory $work -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput "$work\log.txt" -RedirectStandardError "$work\error.txt"
Get-Content -LiteralPath "$work\log.txt","$work\error.txt"
if($result.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$work\hit.txt")){throw "Release launch verification failed in $work"}
Write-Output "PASS release buttons and local launch in $work"
