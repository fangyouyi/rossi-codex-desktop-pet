[CmdletBinding()]
param([switch]$HostChecks,[string]$HostRoot=(Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if((Resolve-Path -LiteralPath $HostRoot).ProviderPath -ne $root){
    throw 'For a paired build, run Recorder\Build.ps1 -WithRossi from the combined source tree without -HostRoot.'
}
# The ordinary host detects a recorder in its own directory at runtime.
# Use the exact same binary and model notices in both distributions.
Push-Location -LiteralPath $root
try {
    & .\Build.ps1 -Test:$HostChecks -WindowTests:$HostChecks
    $work=Join-Path $root 'build\Recorder'
    & "$PSScriptRoot\VerifyLink.ps1" -Preview $work
    $out=Join-Path $work 'Together'
    [void][IO.Directory]::CreateDirectory($out)
    Copy-Item -LiteralPath 'build\Rossi.exe','build\Rossi.sha256','build\OCR-NOTICE.txt',
        "$work\Rossi.Recorder.exe","$work\Rossi.Recorder.sha256" -Destination $out -Force
    Write-Output "Paired build $out"
} finally {Pop-Location}
