# Shared helpers for install.ps1 / uninstall.ps1
$ExeName = 'Fracture Point Release.exe'

function Step($t) { Write-Host ''; Write-Host "== $t" -ForegroundColor Cyan }
function Ok($t)   { Write-Host "   $t" -ForegroundColor Green }
function Warn($t) { Write-Host "   $t" -ForegroundColor Yellow }

# True if the folder holds the game. A drive that is gone (failed or unplugged) counts as "no" instead of stopping:
# Join-Path raises an error for a drive that does not exist, so the path is put together without it
function Test-GameDir([string]$dir) {
    if (-not $dir) { return $false }
    try { return (Test-Path -LiteralPath ([IO.Path]::Combine($dir, $ExeName)) -ErrorAction Stop) } catch { return $false }
}

# Looks for "<Steam library>\steamapps\common\Fracture Point" in every Steam library folder
function Find-GameDir {
    $roots = New-Object System.Collections.Generic.List[string]
    foreach ($k in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
        try {
            $p = Get-ItemProperty $k -ErrorAction Stop
            foreach ($v in @($p.SteamPath, $p.InstallPath)) { if ($v) { $roots.Add(($v -replace '/', '\')) } }
        } catch { }
    }
    $roots.Add('C:\Program Files (x86)\Steam')
    $libs = New-Object System.Collections.Generic.List[string]
    foreach ($r in ($roots | Select-Object -Unique)) {
        $libs.Add($r)
        try {
            $vdf = [IO.Path]::Combine($r, 'steamapps\libraryfolders.vdf')
            if (Test-Path -LiteralPath $vdf) {
                foreach ($m in [regex]::Matches((Get-Content -LiteralPath $vdf -Raw), '"path"\s+"([^"]+)"')) { $libs.Add(($m.Groups[1].Value -replace '\\\\', '\')) }
            }
        } catch { }
    }
    foreach ($l in ($libs | Select-Object -Unique)) {
        try { $d = [IO.Path]::Combine($l, 'steamapps\common\Fracture Point') } catch { continue }
        if (Test-GameDir $d) { return $d }
    }
    return $null
}

# Uses the given folder, else the Steam library, else asks the user
function Resolve-GameDir([string]$dir) {
    Step 'Looking for the game folder'
    if (-not $dir) { $dir = Find-GameDir }
    while (-not (Test-GameDir $dir)) {
        if ($dir) { Warn "Not found: $dir\$ExeName" }
        $dir = (Read-Host '   Enter the Fracture Point folder (the one with "Fracture Point Release.exe")').Trim('"', ' ')
        if (-not $dir) { throw 'No game folder given.' }
    }
    $dir = (Resolve-Path -LiteralPath $dir).ProviderPath   # full path (the .NET calls below do not know PowerShell's current folder)
    Ok "Game folder: $dir"
    return $dir
}

# Every path below is used as written (-LiteralPath): a folder name may hold [ ], which PowerShell reads as a pattern otherwise
function Has([string]$path) { return (Test-Path -LiteralPath $path) }
function New-Dir([string]$path) { [void][IO.Directory]::CreateDirectory($path) }

# A new folder for the backup: Documents, or the game folder when Documents cannot be used (missing drive, blocked by Windows)
function New-BackupDir([string]$gameDir, [string]$documents = [Environment]::GetFolderPath('MyDocuments')) {
    $name = 'FPMods_backup\' + (Get-Date -Format 'yyyyMMdd_HHmmss')
    foreach ($root in $documents, $gameDir) {
        if (-not $root) { continue }
        try {
            $d = [IO.Path]::Combine($root, $name); New-Dir $d
            $t = [IO.Path]::Combine($d, 'write_test.tmp'); [IO.File]::WriteAllText($t, 'x'); [IO.File]::Delete($t)
            if ($root -ne $documents) { Warn 'The Documents folder cannot be used, so the backup goes into the game folder.' }
            return $d
        } catch { }
    }
    throw 'No place for the backup: neither the Documents folder nor the game folder can be written to. Nothing was changed.'
}

# Saves a registry key to a file. Returns 'saved', 'none' (there is no such key yet) or 'failed'
function Export-Key([string]$key, [string]$file) {
    if (-not (Test-Path -LiteralPath ('Registry::' + ($key -replace '^HKCU', 'HKEY_CURRENT_USER')))) { return 'none' }
    cmd /c "reg export `"$key`" `"$file`" /y >nul 2>&1"
    if ($LASTEXITCODE -eq 0 -and [IO.File]::Exists($file) -and (New-Object IO.FileInfo $file).Length -gt 0) { return 'saved' }
    return 'failed'
}

# A folder for temporary files that really exists
function Get-TempDir([string]$fallback, [string]$temp = $env:TEMP) {
    if ($temp -and [IO.Directory]::Exists($temp)) { return $temp }
    return $fallback
}

# Unpacks a zip over a folder (Expand-Archive cannot write to a folder with [ ] in its name)
function Expand-Zip([string]$zip, [string]$to) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $a = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        foreach ($e in $a.Entries) {
            $out = [IO.Path]::Combine($to, ($e.FullName -replace '/', '\'))
            if (-not $e.Name) { New-Dir $out; continue }
            New-Dir ([IO.Path]::GetDirectoryName($out))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $out, $true)
        }
    } finally { $a.Dispose() }
}
