[CmdletBinding()]
param([string]$Encoder = '')

# Optional documentation build. Render only the example card built into
# CaptureDemo.cs and keep the results separate from the reviewed Guide files.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ($Encoder) { $Encoder = (Resolve-Path -LiteralPath $Encoder).ProviderPath }
Push-Location -LiteralPath $root
try {
    if (!(Test-Path -LiteralPath 'build')) { $null = New-Item -ItemType Directory -Path 'build' }
    $destination = (New-Item -ItemType Directory -Path ('build\Guide-' + [guid]::NewGuid().ToString('N').Substring(0,12))).FullName
    $app = Join-Path $destination 'CaptureDemo.exe'
    $frames = Join-Path $destination 'frames'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $wm = Join-Path $env:WINDIR 'System32\WinMetadata'
    $wpf = Join-Path (Split-Path -Parent $compiler) 'WPF'
    $flags = @('/nologo','/unsafe+','/codepage:65001','/optimize+','/platform:x64',
        '/main:Rossi.CaptureDemo',('/out:'+$app),'/win32manifest:src\Rossi.manifest',
        '/res:assets\rossi.sprites,rossi.sprites','/win32icon:assets\Rossi.ico')
    $flags += 'System.IO.Compression','Microsoft.CSharp','System.Drawing','System.Windows.Forms','System.Web.Extensions','System.Runtime.WindowsRuntime',
        'System.Runtime.InteropServices.WindowsRuntime','System.Numerics','System.Numerics.Vectors','System.Runtime',
        'Accessibility','System.Security','System.Net.Http','System.Xaml' | ForEach-Object { '/r:' + $_ + '.dll' }
    $flags += 'WindowsBase','PresentationFramework','PresentationCore','UIAutomationClient','UIAutomationTypes' |
        ForEach-Object { "/r:$wpf\$_.dll" }
    $flags += 'UI','Foundation','Graphics','System','Media','Globalization','Storage' |
        ForEach-Object { "/r:$wm\Windows.$_.winmd" }
    & $compiler @flags 'src\*.cs' 'tools\CaptureDemo.cs'
    if ($LASTEXITCODE) { throw 'Could not compile the demo.' }
    foreach($name in @('selection','rows')){
        if($name -eq 'rows'){
            $frames=Join-Path $destination 'rows'
            & $app $frames 'rows'
        } else {
            & $app $frames
        }
        if ($LASTEXITCODE) { throw 'Capture demo failed.' }
        if ($Encoder) {
            $webp = Join-Path $destination ($name+'.webp')
            & $Encoder -nostdin -hide_banner -loglevel error -n -framerate 50 -i (Join-Path $frames '%04d.png') -an -c:v libwebp_anim -lossless 1 -compression_level 4 -loop 0 $webp
            if ($LASTEXITCODE) { throw 'Could not encode the WebP.' }
        }
    }
    Write-Output ('Demo output   ' + $destination)
}
finally { Pop-Location }
