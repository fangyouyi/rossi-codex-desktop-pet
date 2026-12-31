[CmdletBinding()]
param([switch]$Test,[string[]]$Cases=@('unit'),[switch]$OnlyTests,[switch]$WithRossi,[switch]$HostChecks,
    [string]$HostRoot=(Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference='Stop'
$HostRoot=(Resolve-Path -LiteralPath $HostRoot).ProviderPath
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $csc=Join-Path $net 'csc.exe'
    $wm=Join-Path $env:WINDIR 'System32\WinMetadata'
    $out='build\Recorder'
    [IO.Directory]::CreateDirectory((Join-Path (Get-Location).Path $out)) | Out-Null
    & (Join-Path $PSScriptRoot 'BuildArt.ps1') -OutputFolder (Join-Path (Get-Location).Path $out)
    $refs=@('/nologo','/target:winexe','/optimize+','/unsafe+','/platform:x64','/codepage:65001','/utf8output','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:Microsoft.CSharp.dll',
        '/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll','/r:System.Runtime.dll',
        "/r:$wm\Windows.Foundation.winmd","/r:$wm\Windows.Graphics.winmd","/r:$wm\Windows.System.winmd","/r:$wm\Windows.UI.winmd","/r:$wm\Windows.Media.winmd",
        "/r:$net\WPF\WindowsBase.dll","/r:$net\WPF\PresentationFramework.dll","/r:$net\WPF\PresentationCore.dll",'/r:System.Xaml.dll',
        '/win32manifest:Recorder\Recorder.manifest',"/win32icon:$out\Camera.ico","/res:$out\Portrait.png,Rossi.Portrait")
    $files=@(Get-ChildItem -LiteralPath Recorder -Filter '*.cs' -File | ForEach-Object { $_.FullName })
    foreach($name in 'Surface','WindowCoverage','DeskSurface','ButtonGlass','DeskLight','LensOptics','Motion','LaunchOptions','RossiUpdate'){
        $files+=Join-Path $HostRoot "src\$name.cs"
    }
    if($OnlyTests -and ($WithRossi -or $HostChecks)){throw 'OnlyTests does not build paired binaries.'}
    if(!$OnlyTests){
        $inputs=[ordered]@{}
        foreach($file in ($files+@('Recorder\Build.ps1','Recorder\BuildArt.ps1','Recorder\Recorder.manifest','Recorder\Art\Camera.png'))){
            $key=[IO.Path]::GetRelativePath((Get-Location).Path,(Resolve-Path -LiteralPath $file).ProviderPath).Replace('\','/')
            $inputs[$key]=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
        }
        & $csc @refs "/out:$out\Rossi.Recorder.exe" '/main:Rossi.Recording.App' @files
        if($LASTEXITCODE){throw '录屏编译失败'}
        $hash=(Get-FileHash "$out\Rossi.Recorder.exe" -Algorithm SHA256).Hash
        Set-Content -LiteralPath "$out\Rossi.Recorder.sha256" -Value "$hash  Rossi.Recorder.exe" -Encoding ascii
        $inputs['build/Recorder/Rossi.Recorder.exe']=$hash
        $inputs | ConvertTo-Json | Set-Content -LiteralPath "$out\Recorder.inputs.json" -Encoding utf8
        Write-Output "Built $out\Rossi.Recorder.exe  $hash"
    }
    if($Test -or $OnlyTests){
        & $csc @refs '/target:exe' "/out:$out\RecorderTests.exe" '/main:Rossi.Recording.Tests' @files 'Recorder\tests\*.cs'
        if($LASTEXITCODE){throw '录屏测试编译失败'}
        & ".\$out\RecorderTests.exe" @Cases
        if($LASTEXITCODE){throw "录屏验证失败 $LASTEXITCODE"}
    }
    if($WithRossi -or $HostChecks){
        & (Join-Path $PSScriptRoot 'Pair.ps1') -HostRoot $HostRoot -HostChecks:$HostChecks
    }
} finally { Pop-Location }
