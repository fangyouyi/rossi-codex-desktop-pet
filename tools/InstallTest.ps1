[CmdletBinding()]
param([string]$Previous='')
$ErrorActionPreference='Stop'
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root 'build'
$case = Join-Path $build ('Install-'+[Guid]::NewGuid().ToString('N').Substring(0,16))
if ((Get-Item -LiteralPath $build -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected build link.' }
$null = New-Item -ItemType Directory -Path $case
try {
$source = Join-Path $build 'Rossi.exe'
$hash = (Get-FileHash -LiteralPath $source).Hash
Copy-Item -LiteralPath $source -Destination $case
$checksum = Join-Path $case 'Rossi.sha256'
$script = Join-Path $case 'Install.ps1'
$text = Get-Content -LiteralPath (Join-Path $build 'Install.ps1') -Raw
$original = '$folder = Join-Path ([Environment]::GetFolderPath(''LocalApplicationData'')) ''RossiCompanion'''
if (!$text.Contains($original)) { throw 'Installer directory assignment changed. Test was not run.' }
# Redirect process enumeration and the destination in a private script copy.
# Intercept quit requests as well. No real app can be shut down by this test.
$text = $text.Replace($original,'$folder = Join-Path $PSScriptRoot ''test-install''')
$probe='Get-Process -Name Rossi -ErrorAction SilentlyContinue'
$quit='Start-Process -FilePath $exe -ArgumentList ''/quit'' -WindowStyle Hidden -Wait'
if (!$text.Contains($probe) -or !$text.Contains($quit)) { throw 'Cannot isolate installer process checks.' }
$text=$text.Replace($probe,'$fixtureProcesses').Replace($quit,"throw 'quit intercepted'")
$fixtureProcesses=@()
[IO.File]::WriteAllText($script,$text)
$dest = Join-Path $case 'test-install'
$exe = Join-Path $dest 'Rossi.exe'
function Invoke-InstallFixture {
    & $script -NoLaunch -NoShortcut | Out-Null
}
function Confirm-InvalidFixture([string]$message,[switch]$Saved) {
    $result='Installer did not stop'
    try {
        if($Saved){ & $script -NoLaunch -NoShortcut -DraftsSaved | Out-Null }
        else { Invoke-InstallFixture }
    } catch { $result=$_.Exception.Message }
    if ($result -notmatch $message) { throw "Expected '$message'. Actual result was '$result'." }
}
Confirm-InvalidFixture 'Missing Rossi.sha256'
if (Test-Path -LiteralPath $dest) { throw 'Unexpected files before verification.' }
Write-Output 'PASS missing checksum rejected before installation'
Copy-Item -LiteralPath (Join-Path $build 'Rossi.sha256') -Destination $case
Invoke-InstallFixture
if ((Get-FileHash -LiteralPath $exe).Hash -ne $hash) { throw 'Fresh installation differs.' }
Write-Output 'PASS fresh install in isolated test directory, no launch or shortcut'
if ($Previous) {
    $prior = (Get-FileHash -LiteralPath $Previous).Hash
    if ($prior -eq $hash) { throw 'Test needs a different previous release.' }
    Copy-Item -LiteralPath $Previous -Destination $exe -Force
    $session=[Diagnostics.Process]::GetCurrentProcess().SessionId
    $fixtureProcesses=@([pscustomobject]@{Path=$exe;SessionId=$session})
    if([version](Get-Item -LiteralPath $exe).VersionInfo.FileVersion -lt [version]'2.5.0.0') {
        Confirm-InvalidFixture 'cannot confirm unsaved edits'
        Write-Output 'PASS legacy app never receives quit before saving edits'
    }
    Confirm-InvalidFixture 'quit intercepted' -Saved
    $fixtureProcesses=@([pscustomobject]@{Path=$source;SessionId=$session})
    Confirm-InvalidFixture 'different folder' -Saved
    if((Get-FileHash -LiteralPath $exe).Hash -ne $prior){throw 'Replaced app while another instance was running.'}
    Write-Output 'PASS confirmed quit is scoped to the intended app and conflicting portable copies prevent replacement'
    $fixtureProcesses=@()
    $samples = @{}
    foreach ($name in 'desk.json','desk.json.bak','desk-view.json','preferences.json','preferences.json.bak') {
        $file=Join-Path $dest $name
        [IO.File]::WriteAllText($file,'{"fixture":"'+$name+'"}')
        $samples[$name]=(Get-FileHash -LiteralPath $file).Hash
    }
    Invoke-InstallFixture
    $backup = @(Get-ChildItem -LiteralPath $dest -Filter 'previous-*.exe.bak')
    if ($backup.Count -ne 1 -or (Get-FileHash -LiteralPath $backup[0].FullName).Hash -ne $prior) { throw 'Upgrade backup differs.' }
    foreach ($item in $samples.GetEnumerator()) {
        if ((Get-FileHash -LiteralPath (Join-Path $dest $item.Key)).Hash -ne $item.Value -or
            (Get-FileHash -LiteralPath ($backup[0].FullName+'.'+$item.Key)).Hash -ne $item.Value) { throw 'User data or backup differs.' }
    }
    Write-Output 'PASS upgrade preserved previous binary and 5 synthetic data files with matching backups'
}
$before=@(Get-ChildItem -LiteralPath $dest -File).Count
Invoke-InstallFixture
if (@(Get-ChildItem -LiteralPath $dest -File).Count -ne $before) { throw 'Duplicate backups.' }
Write-Output 'PASS same version does not create a duplicate backup'
[IO.File]::WriteAllText($checksum,('0'*64)+'  Rossi.exe')
Confirm-InvalidFixture 'does not match'
if ((Get-FileHash -LiteralPath $exe).Hash -ne $hash) { throw 'Changed installation on failed verification.' }
Write-Output 'PASS wrong checksum rejected, installation intact'
if ($Previous) {
    $restore=Join-Path $case 'restore'
    $null=New-Item -ItemType Directory -Path $restore
    Copy-Item -LiteralPath $backup[0].FullName -Destination (Join-Path $restore 'Rossi.exe')
    if ((Get-FileHash -LiteralPath (Join-Path $restore 'Rossi.exe')).Hash -ne $prior) { throw 'Binary rollback failed.' }
    foreach ($item in $samples.GetEnumerator()) {
        $restored=Join-Path $restore $item.Key
        Copy-Item -LiteralPath ($backup[0].FullName+'.'+$item.Key) -Destination $restored
        if ((Get-FileHash -LiteralPath $restored).Hash -ne $item.Value) { throw 'Data rollback failed.' }
    }
    Write-Output 'PASS rollback restored the exact previous binary and all 5 synthetic data files'
}
} finally {
    $verified=(Resolve-Path -LiteralPath $case).ProviderPath
    $dir=Get-Item -LiteralPath $verified -Force
    if ($verified -cne $case -or $dir.Parent.FullName -cne $build -or
        $dir.Name -cnotmatch '^Install-[0-9a-f]{16}$' -or
        ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Refusing unsafe fixture cleanup.' }
    foreach ($file in (Get-ChildItem -LiteralPath $verified -Recurse -Force)) {
        if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            !$file.FullName.StartsWith($verified+'\',[StringComparison]::OrdinalIgnoreCase)) {
            throw 'Unexpected nested path in installer test.'
        }
    }
    Remove-Item -LiteralPath $verified -Recurse -Force
}
