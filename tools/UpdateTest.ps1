[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Previous,[Parameter(Mandatory=$true)][string]$Release,[switch]$Online)
# Test only copied programs and simulated desktop, startup and profile directories.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$previousFolder=(Resolve-Path -LiteralPath $Previous).ProviderPath
$releaseFolder=(Resolve-Path -LiteralPath $Release).ProviderPath
$work=(New-Item -ItemType Directory -Path (Join-Path $root ('build\Update-'+[guid]::NewGuid().ToString('N').Substring(0,8)))).FullName
Write-Output "Test folder $work"
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$test=Join-Path $work 'UpdateTest.exe'
& $compiler /nologo /codepage:65001 /platform:x64 /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll "/out:$test" "$root\src\LaunchOptions.cs" "$root\src\RossiUpdate.cs" "$PSScriptRoot\UpdateTest.cs"
if($LASTEXITCODE){throw 'Cannot compile integration tests.'}
foreach($name in 'Rossi-Suite-Windows.zip','Rossi-Windows.zip','Rossi-Recorder-Windows.zip'){
    $target=Join-Path $work ([IO.Path]::GetFileNameWithoutExtension($name))
    [IO.Compression.ZipFile]::ExtractToDirectory("$previousFolder\$name",$target)
    if($Online -and $name -eq 'Rossi-Recorder-Windows.zip'){& $test $target $releaseFolder $name online}
    else {& $test $target $releaseFolder $name}
    if($LASTEXITCODE){throw "Update verification failed for $name"}
}
