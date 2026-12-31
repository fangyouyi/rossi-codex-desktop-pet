[CmdletBinding()]
param([string]$Preview='')
$ErrorActionPreference='Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler=Join-Path $net 'csc.exe'
    $wm=Join-Path $env:WINDIR 'System32\WinMetadata'
    $out=Join-Path (Get-Location).Path ('build\Recorder\Desk-'+[guid]::NewGuid().ToString('N').Substring(0,8))
    [void][IO.Directory]::CreateDirectory($out)
    $argsForHost=@('/nologo','/optimize+','/codepage:65001','/platform:x64','/unsafe+','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:Microsoft.CSharp.dll',
        '/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll','/r:System.Numerics.dll','/r:System.Numerics.Vectors.dll','/r:System.Runtime.dll','/r:System.Security.dll','/r:System.Net.Http.dll',
        "/r:$net\WPF\WindowsBase.dll","/r:$net\WPF\PresentationFramework.dll","/r:$net\WPF\PresentationCore.dll",'/r:System.Xaml.dll',
        '/r:Accessibility.dll',"/r:$net\WPF\UIAutomationClient.dll","/r:$net\WPF\UIAutomationTypes.dll",
        '/win32manifest:src\Rossi.manifest','/res:assets\rossi.sprites,rossi.sprites')
    foreach($ns in 'UI','Foundation','Graphics','System','Media','Globalization','Storage') {
        $argsForHost+="/r:$wm\Windows.$ns.winmd"
    }
    $test=Join-Path $out 'DeskLinkTest.exe'
    & $compiler @argsForHost '/main:Rossi.DeskLinkTest' "/out:$test" 'src\*.cs' 'Recorder\host\DeskLinkTest.cs' 'tools\DeskSamples.cs'
    if($LASTEXITCODE){throw 'Cannot compile desk integration tests'}
    & $test absent
    if($LASTEXITCODE){throw 'Desk without the recorder failed'}
    Copy-Item -LiteralPath 'build\Recorder\Rossi.Recorder.exe' -Destination $out
    & $test present
    if($LASTEXITCODE){throw 'Desk with the recorder failed'}
    if($Preview) {
        Copy-Item -LiteralPath "$out\QA\host-620.png","$out\QA\host-764.png" -Destination $Preview -Force
        Write-Output "Preview $Preview\host-764.png"
    } else {Write-Output "Preview $out\QA"}
} finally {Pop-Location}
