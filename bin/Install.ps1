[CmdletBinding()]
param([switch]$NoShortcut, [switch]$NoLaunch, [switch]$DraftsSaved)
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'Rossi.exe'
if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw 'Keep Install.ps1 next to Rossi.exe.' }
$folder = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'RossiCompanion'
$exe = Join-Path $folder 'Rossi.exe'
$desktop = [Environment]::GetFolderPath('DesktopDirectory')
$sourceHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
$checksum = Join-Path $PSScriptRoot 'Rossi.sha256'
if (-not (Test-Path -LiteralPath $checksum -PathType Leaf)) { throw 'Missing Rossi.sha256.' }
$expected = (Get-Content -LiteralPath $checksum -Encoding ASCII -TotalCount 1).Trim().Split(' ')[0]
if ($expected -ne $sourceHash) { throw 'The packaged program does not match Rossi.sha256.' }
if ((Get-Item -LiteralPath $source).VersionInfo.ProductName -ne 'Rossi Companion') { throw 'Unexpected program.' }
$session=[Diagnostics.Process]::GetCurrentProcess().SessionId
$instances=@(Get-Process -Name Rossi -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session -and $_.Path })
foreach($instance in $instances) {
    if($instance.Path -ne $exe -and (Get-Item -LiteralPath $instance.Path -ErrorAction SilentlyContinue).VersionInfo.ProductName -eq 'Rossi Companion') {
        throw 'Rossi is running from a different folder. Save your edits and exit that copy before installing.'
    }
}
if (-not (Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder | Out-Null }
if ((Get-Item -LiteralPath $folder).Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'A redirected installation folder already exists. Use the portable copy.'
}
$backup = $null
$copy = $true
if (Test-Path -LiteralPath $exe) {
    $item = Get-Item -LiteralPath $exe
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.VersionInfo.ProductName -ne 'Rossi Companion') {
        throw 'An unrelated file already occupies the target. Nothing was replaced.'
    }
    $copy = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $sourceHash
    if ($copy) {
        $live = @($instances | Where-Object { $_.Path -eq $exe })
        if ($live.Count) {
            # Older executables cannot ask the editor about unsaved changes.
            if(!$DraftsSaved -and [version]$item.VersionInfo.FileVersion -lt [version]'2.5.0.0') {
                throw 'This running version cannot confirm unsaved edits. Save and exit Rossi, or use -DraftsSaved after saving your work.'
            }
            Start-Process -FilePath $exe -ArgumentList '/quit' -WindowStyle Hidden -Wait
            foreach ($process in $live) {
                if (-not $process.WaitForExit(8500)) { throw 'Quit the previous companion from its tray menu, then retry.' }
            }
        }
        $backup = Join-Path $folder ('previous-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'.exe.bak')
        if (Test-Path -LiteralPath $backup) { throw 'Backup already exists.' }
        foreach ($itemName in 'desk.json','desk.json.bak','desk-view.json','preferences.json','preferences.json.bak') {
            $local = Join-Path $folder $itemName
            if (Test-Path -LiteralPath $local -PathType Leaf) {
                $library = Get-Item -LiteralPath $local
                if (-not ($library.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    $snapshot = $backup + '.' + $itemName
                    [IO.File]::Copy($local,$snapshot,$false)
                    if ((Get-FileHash -LiteralPath $snapshot).Hash -ne (Get-FileHash -LiteralPath $local).Hash) {
                        throw 'Could not verify personal data backup.'
                    }
                }
            }
        }
    }
}
if ($copy) {
    $staged = Join-Path $folder ('Rossi.'+[Guid]::NewGuid().ToString('N')+'.pending')
    [IO.File]::Copy($source, $staged, $false)
    if ((Get-FileHash -LiteralPath $staged -Algorithm SHA256).Hash -ne $sourceHash) { throw 'Staged file failed verification.' }
    if ($backup) {
        [IO.File]::Replace($staged, $exe, $backup)
        Write-Output ('Backup '+[IO.Path]::GetFileName($backup))
    } else {
        [IO.File]::Move($staged, $exe)
    }
    if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $sourceHash) { throw 'Copy verification failed.' }
}
if (-not $NoShortcut -and (Test-Path -LiteralPath $desktop -PathType Container)) {
    $link = Join-Path $desktop '洛茜 · Rossi.lnk'
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($link)
    if ((Test-Path -LiteralPath $link) -and $shortcut.TargetPath -ne $exe) {
        $link = Join-Path $desktop '洛茜 · Rossi Companion.lnk'
        $shortcut = $shell.CreateShortcut($link)
        if ((Test-Path -LiteralPath $link) -and $shortcut.TargetPath -ne $exe) { throw 'Unrelated desktop shortcuts exist.' }
    }
    $shortcut.TargetPath = $exe
    $shortcut.WorkingDirectory = $folder
    $shortcut.IconLocation = $exe + ',0'
    $shortcut.Description = '洛茜 · 桌面搭档'
    $shortcut.Arguments = ''
    $shortcut.Save()
    if ($shell.CreateShortcut($link).TargetPath -ne $exe) { throw 'Shortcut verification failed.' }
    Write-Output $link
}
if (-not $NoLaunch) {
    if ($NoShortcut) { Start-Process -FilePath $exe -WorkingDirectory $folder -ArgumentList '/noShortcut' -WindowStyle Hidden }
    else { Start-Process -FilePath $exe -WorkingDirectory $folder -WindowStyle Hidden }
}
Write-Output $exe

