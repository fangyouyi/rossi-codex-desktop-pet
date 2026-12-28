[CmdletBinding()]
param([switch]$RepackArt, [switch]$Test, [switch]$WindowTests, [switch]$ProfileTests, [switch]$RealTimeTest, [string]$ExportWith = '', [switch]$KeepTestOutput)
$ErrorActionPreference = 'Stop'
$scratch = $null
$oldCodeHome = $env:CODEX_HOME
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) {throw 'The x64 .NET Framework C# compiler was not found.'}
    foreach ($folder in @('build','assets')) {
        if (-not (Test-Path -LiteralPath $folder)) { New-Item -Path $folder -ItemType Directory | Out-Null }
    }
    $runChecks = $Test -or $WindowTests -or $ProfileTests -or $RealTimeTest -or $ExportWith
    if ($runChecks -or $RepackArt) {
        $tempRoot = (Get-Item -LiteralPath ([IO.Path]::GetTempPath()) -Force).FullName.TrimEnd('\')
        # .NET Framework still enforces MAX_PATH for some test fixtures.
        # Sandboxed TEMP can be longer than the project path.
        $localBuild = (Get-Item -LiteralPath 'build').FullName
        if ($tempRoot.Length -gt 88 -and $localBuild.Length -lt $tempRoot.Length) { $tempRoot = $localBuild }
        $session = 'Rossi-' + [Guid]::NewGuid().ToString('N').Substring(0,16)
        $scratch = (New-Item -Path (Join-Path $tempRoot $session) -ItemType Directory).FullName
    }
    $common=@('/nologo','/optimize+','/codepage:65001','/platform:x64','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll')
    $wm=Join-Path $env:windir 'System32\WinMetadata'
    $refs=@('/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll','/r:System.Numerics.dll','/r:System.Numerics.Vectors.dll','/r:System.Runtime.dll',"/r:$wm\Windows.UI.winmd","/r:$wm\Windows.Foundation.winmd","/r:$wm\Windows.Graphics.winmd","/r:$wm\Windows.System.winmd","/r:$wm\Windows.Media.winmd")
    $common+=$refs
    $wpf=Join-Path (Split-Path -Parent $compiler) 'WPF'
    $common+=@("/r:$wpf\WindowsBase.dll","/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll",'/r:System.Xaml.dll')
    $resources=@('/win32manifest:src\Rossi.manifest','/win32icon:assets\Rossi.ico','/res:assets\rossi.sprites,rossi.sprites')
    if ($RepackArt) {
        $baker = Join-Path $scratch 'Bake.exe'
        & $compiler @common ('/out:'+$baker) 'tools\Bake.cs' 'tools\LapBake.cs' 'tools\ComfortBake.cs' 'tools\GestureBake.cs'
        if($LASTEXITCODE){throw 'Could not compile Bake.'}
        & $baker
        if($LASTEXITCODE){throw 'Could not repack artwork.'}
    }
    # A previously compiled binary must never be paired with changed source.
    $inputs = [ordered]@{}
    $files = @('Build.ps1','src/Rossi.manifest','assets/Rossi.ico','assets/rossi.sprites')
    $files += Get-ChildItem -LiteralPath src -Filter '*.cs' -File | ForEach-Object { 'src/'+$_.Name }
    foreach ($file in $files) { $inputs[$file]=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash }
    & $compiler @common @resources '/target:winexe' '/main:Rossi.Single' '/out:build\Rossi.exe' 'src\*.cs'
    if($LASTEXITCODE){throw 'Rossi build failed.'}
    $hash=(Get-FileHash -Algorithm SHA256 -LiteralPath 'build\Rossi.exe').Hash
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot 'build\Rossi.sha256'),$hash+"  Rossi.exe"+[Environment]::NewLine,[Text.Encoding]::ASCII)
    $package=if(Test-Path -LiteralPath 'Windows\Install.ps1'){'Windows'}else{'bin'}
    Copy-Item -LiteralPath (Join-Path $package 'Install.ps1'),(Join-Path $package '使用说明.txt') -Destination 'build' -Force
    $inputs['build/Rossi.exe']=$hash
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot 'build\Rossi.inputs.json'),($inputs | ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    Write-Output ('Built build\Rossi.exe    '+$hash)
    if (-not $runChecks) { return }

    # Older tests use relative paths for their mock libraries and rendered
    # frames. Give the entire diagnostic suite one disposable working tree.
    if ($ExportWith) {
        $encoder = (Resolve-Path -LiteralPath $ExportWith).ProviderPath
        $media = Get-Content -LiteralPath 'media.json' -Encoding UTF8 -Raw | ConvertFrom-Json
        if (!$media.files) { throw 'Missing media export list.' }
    }
    foreach ($folder in @('build','src','tools','assets','QA\Buttons','MockHome')) {
        [void][IO.Directory]::CreateDirectory((Join-Path $scratch $folder))
    }
    foreach ($folder in @('src','tools')) {
        Get-ChildItem -LiteralPath $folder -File -Filter '*.cs' |
            Copy-Item -Destination (Join-Path $scratch $folder)
    }
    Copy-Item -LiteralPath 'src\Rossi.manifest' -Destination (Join-Path $scratch 'src')
    Copy-Item -LiteralPath 'assets\Rossi.ico','assets\rossi.sprites' -Destination (Join-Path $scratch 'assets')
    $env:CODEX_HOME = Join-Path $scratch 'MockHome'
    Set-Location -LiteralPath $scratch
    function Invoke-RossiDiagnostic {
        param([string]$TaskName,[string[]]$Arguments=@(),[string[]]$AdditionalSources=@())
        $out='build\'+$TaskName+'.exe'
        $source='tools\'+$TaskName+'.cs'
        & $compiler @common @resources ('/main:Rossi.'+$TaskName) ('/out:'+$out) 'src\*.cs' $source @AdditionalSources
        if($LASTEXITCODE){throw ('Compilation failed for '+$TaskName)}
        & (Join-Path $scratch $out) @Arguments
        if($LASTEXITCODE){throw ('Check failed for '+$TaskName)}
        if ($TaskName -ne 'Export') { Remove-Item -LiteralPath $out }
    }
    if($Test) {
        $cases=Join-Path $scratch 'build\fixtures'
        Invoke-RossiDiagnostic -TaskName 'Probe' -Arguments @('test',$cases)
        Invoke-RossiDiagnostic -TaskName 'MonitorTest'
        Invoke-RossiDiagnostic -TaskName 'Audit'
        Invoke-RossiDiagnostic -TaskName 'GazeTest'
        Invoke-RossiDiagnostic -TaskName 'IntentTest'
        Invoke-RossiDiagnostic -TaskName 'LibraryTest'
        Invoke-RossiDiagnostic -TaskName 'TimerTest'
        Invoke-RossiDiagnostic -TaskName 'CycleTest'
        Invoke-RossiDiagnostic -TaskName 'HandTest'
        Invoke-RossiDiagnostic -TaskName 'ComfortTest'
    }
    if($WindowTests) {
        Invoke-RossiDiagnostic -TaskName 'CoverageTest'
        Invoke-RossiDiagnostic -TaskName 'ConversationTest'
        Invoke-RossiDiagnostic -TaskName 'ResultTest'
        Invoke-RossiDiagnostic -TaskName 'CardRefreshTest'
        Invoke-RossiDiagnostic -TaskName 'DispatchTest'
        Invoke-RossiDiagnostic -TaskName 'InputTest'
        Invoke-RossiDiagnostic -TaskName 'StackTest'
        Invoke-RossiDiagnostic -TaskName 'BridgeTest'
        Invoke-RossiDiagnostic -TaskName 'DeskTest' -AdditionalSources @('tools\DeskSamples.cs')
        Invoke-RossiDiagnostic -TaskName 'TravelTest'
        Invoke-RossiDiagnostic -TaskName 'FollowTest'
        Invoke-RossiDiagnostic -TaskName 'Resources'
        Invoke-RossiDiagnostic -TaskName 'WindowCheck'
        Invoke-RossiDiagnostic -TaskName 'ButtonTest' -AdditionalSources @('tools\DeskSamples.cs') -Arguments @('film')
        Invoke-RossiDiagnostic -TaskName 'LiquidTest' -AdditionalSources @('tools\DeskSamples.cs') -Arguments @('film')
    }
    if($RealTimeTest) {
        Invoke-RossiDiagnostic -TaskName 'TimerRealtime'
    }
    if($ProfileTests) {
        Invoke-RossiDiagnostic -TaskName 'RuntimeCheck'
        Invoke-RossiDiagnostic -TaskName 'StartCost'
        Invoke-RossiDiagnostic -TaskName 'StateStress' -Arguments @('180')
        Invoke-RossiDiagnostic -TaskName 'DeskPerf' -Arguments @('221','normal','10')
        Invoke-RossiDiagnostic -TaskName 'DeskPerf' -Arguments @('221','eco','10')
    }
    if($ExportWith) {
        Invoke-RossiDiagnostic -TaskName 'Studio'
        Invoke-RossiDiagnostic -TaskName 'WaitQA' -Arguments @('new')
        Invoke-RossiDiagnostic -TaskName 'NapQA' -Arguments @('new')
        Invoke-RossiDiagnostic -TaskName 'StyleQA'
        if(Test-Path -LiteralPath 'QA\Buttons\press-239.png'){
            & $encoder -y -v error -framerate 60 -i QA\Buttons\press-%03d.png -an -c:v libwebp_anim -lossless 1 -loop 0 -pix_fmt bgra QA\Buttons\motion.webp
            if($LASTEXITCODE){throw 'Could not render the button preview.'}
        }
        if(Test-Path -LiteralPath 'QA\Liquid\mist-239.png'){
            & $encoder -y -v error -framerate 60 -i QA\Liquid\ink-%03d.png -framerate 60 -i QA\Liquid\mist-%03d.png -filter_complex '[0:v][1:v]vstack=inputs=2' -an -c:v libwebp_anim -quality 96 -loop 0 -pix_fmt bgra QA\Liquid\tabs.webp
            if($LASTEXITCODE){throw 'Could not render the tab preview.'}
        }
        & $encoder -y -v error -start_number 11 -i QA\Wait\new-%d.png -vf 'crop=314:178:237:367,tile=4x4:padding=3:color=0xfcfbf6' -frames:v 1 QA\Wait\16-views.png
        if($LASTEXITCODE){throw 'Could not render gaze sheet.'}
        Invoke-RossiDiagnostic -TaskName 'Export' -Arguments @($encoder) -AdditionalSources @('tools\Studio.cs')
        & .\build\Export.exe $encoder 'type-study'
        if ($LASTEXITCODE) {throw 'Could not render the typing close-ups.'}
        & .\build\Export.exe $encoder 'pair'
        if ($LASTEXITCODE) {throw 'Could not render side-by-side preview.'}
        & .\build\Export.exe $encoder 'follow'
        if ($LASTEXITCODE) {throw 'Could not render continuous gaze preview.'}
        & .\build\Export.exe $encoder 'inspect'
        if ($LASTEXITCODE) {throw 'Could not render contact sheet.'}

        # Only explicitly requested exports update the reviewed media. Never
        # publish raw frame sequences or mock user data from a test session.
        foreach ($item in $media.files) {
            $path = $item.path
            if ($path -cnotmatch '^(QA|Preview)/([\w.-]+/)*[\w.-]+\.(png|webp|webm)$' -or $path -match '(^|/)\.+/') {
                throw ('Invalid media path: '+$path)
            }
            $generated = Join-Path $scratch $path
            if (Test-Path -LiteralPath $generated -PathType Leaf) {
                $destination = Join-Path $PSScriptRoot $path
                [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
                Copy-Item -LiteralPath $generated -Destination $destination -Force
            }
        }
    }
} finally {
    Pop-Location
    $env:CODEX_HOME = $oldCodeHome
    if ($scratch -and $KeepTestOutput) { Write-Output ('Test output: '+$scratch) }
    elseif ($scratch -and (Test-Path -LiteralPath $scratch -PathType Container)) {
        $absolute = (Resolve-Path -LiteralPath $scratch).ProviderPath
        $top = Get-Item -LiteralPath $absolute -Force
        if ($absolute -cne $scratch -or $top.Parent.FullName -cne $tempRoot -or
            $top.Name -cne $session -or $top.Name -cnotmatch '^Rossi-[0-9a-f]{16}$' -or
            ($top.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Unexpected temporary directory. Refusing cleanup.'
        }
        foreach ($child in (Get-ChildItem -LiteralPath $absolute -Recurse -Force)) {
            if (($child.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                !$child.FullName.StartsWith($absolute+'\',[StringComparison]::OrdinalIgnoreCase)) {
                throw 'Unexpected link in test directory. Refusing cleanup.'
            }
        }
        Remove-Item -LiteralPath $absolute -Recurse -Force
    }
}

