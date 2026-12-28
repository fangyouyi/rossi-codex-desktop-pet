# PowerShell 7. Resolve optional preview and QA media without overwriting edits.
[CmdletBinding()]
param([string]$Archive = '', [switch]$CheckOnly)
$ErrorActionPreference = 'Stop'
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'media.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($manifest.version -notmatch '^\d+\.\d+\.\d+$' -or !$manifest.files) {throw 'Invalid media version or file list.'}
$missing = [Collections.Generic.List[object]]::new()
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in $manifest.files) {
    if ($item.path -cnotmatch '^(QA|Preview)/([A-Za-z0-9_-]+/)*[A-Za-z0-9_-]+\.(png|webp|webm)$' -or
        $item.sha256 -notmatch '^[a-f0-9]{64}$' -or !$seen.Add($item.path)) {throw ('Invalid media entry '+$item.path)}
    $file = Join-Path $PSScriptRoot $item.path
    $dir = [IO.Path]::GetDirectoryName($file)
    while ($dir -ne $PSScriptRoot) {
        if (!$dir.StartsWith($PSScriptRoot+'\',[StringComparison]::OrdinalIgnoreCase) -or
            ([IO.Directory]::Exists($dir) -and ([IO.File]::GetAttributes($dir) -band [IO.FileAttributes]::ReparsePoint))) {
            throw ('Unexpected destination '+$dir)
        }
        $dir = [IO.Path]::GetDirectoryName($dir)
    }
    if (Test-Path -LiteralPath $file) {
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $item.sha256) {
            throw ('Local file changed. Preserving your edit to '+$item.path)
        }
    } else { $missing.Add($item) }
}
if (!$missing.Count) {Write-Output ('Verified all '+$seen.Count+' media files.');return}
if ($CheckOnly) {throw ('Missing '+$missing.Count+' media files. Run .\Restore-Media.ps1 to fetch them.')}
$download = $null
try {
    if (!$Archive) {
        $download = [IO.Path]::GetTempFileName()
        $uri = 'https://github.com/fangyouyi/rossi-codex-desktop-pet/releases/download/v'+$manifest.version+'/Rossi-Full.zip'
        Write-Output ('Downloading optional assets from '+$uri)
        Invoke-WebRequest -Uri $uri -OutFile $download -MaximumRetryCount 2
        $Archive = $download
    }
    $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).ProviderPath)
    try {
        # Check the entire set first. Never extract executables or arbitrary ZIP paths.
        foreach ($item in $missing) {
            $entry=$zip.GetEntry($item.path)
            if (!$entry -or $entry.Length -gt 64MB) {throw ('Missing or oversized media '+$item.path)}
            $stream=$entry.Open()
            try { $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if ($hash -ne $item.sha256) {throw ('Unexpected media contents '+$item.path)}
        }
        foreach ($item in $missing) {
            $file=Join-Path $PSScriptRoot $item.path
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
            $staged=$file+'.'+[Guid]::NewGuid().ToString('N')+'.tmp'
            try {
                [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($item.path),$staged,$false)
                if ((Get-FileHash -LiteralPath $staged).Hash -ne $item.sha256) {throw 'Write verification failed.'}
                [IO.File]::Move($staged,$file)
            } finally {if ([IO.File]::Exists($staged)) {Remove-Item -LiteralPath $staged}}
        }
    } finally { $zip.Dispose() }
    Write-Output ('Restored '+$missing.Count+' media files. Verified '+$seen.Count+' in total.')
} finally {
    if ($download -and [IO.File]::Exists($download)) { Remove-Item -LiteralPath $download }
}
