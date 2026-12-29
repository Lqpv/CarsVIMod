<#
.SYNOPSIS
    For CarsVIMod.exe up to version 1.7.0, which updates the mod through this script; later ones install it themselves.
    Installs (or removes) CarsVIMod (CarsVIMod.dll: the manual gearbox, the garage and your own cars) into the mods folder of the game's runner.
.DESCRIPTION
    The runners of larp's family (larp and its forks, whatever their names) load every .dll of a "mods" folder
    before the game starts. A runner is told by what its program holds (the switch that turns its mods off,
    "<NAME>_NO_MODS"), not by its name; its mods folder is the one beside the program, or the one a folder
    above when the program is in "bin". A folder with more than one runner gets the mod in each. A folder
    given by hand counts with any program, as long as it has a mods folder.
    The mod needs the runner's original program: one with Manual 6 built in (an older way of installing it)
    would hook the game twice, so it is swapped back for the original found in the folder's backups (and kept
    in backups\manual6-builtin-exe).
.EXAMPLE
    .\scripts\install.ps1 -Interactive
.EXAMPLE
    .\scripts\install.ps1 -LarpDir "C:\Games\Larp"
.EXAMPLE
    .\scripts\install.ps1 -Uninstall -Interactive
#>
param(
    [string]$LarpDir = "",
    [switch]$Interactive,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath (Split-Path -Parent $PSScriptRoot)).Path
$Package = Join-Path $Root 'package'
$Dll = Join-Path $Package 'CarsVIMod.dll'
$Assets = Join-Path $Package 'CarsVIMod'
# Text found only in a runner with Manual 6 built in.
$BuiltInMarker = 'manual gearbox hooked'

function Say([string]$Text, [string]$Color = 'Gray') { Write-Host $Text -ForegroundColor $Color }

# Text every runner of the family holds: the name of the switch that turns its mods off ends in it. The
# runner's launcher may hold it too; the runner itself also reads the pads (one of $PadMarks).
$RunnerMark = '_NO_MODS'
$PadMarks = @('XInputGetState', 'SDL_GetGamepad')
$RunnerKnown = @{}

# Whether a file holds a text (read in pieces: a runner is tens of megabytes).
function Test-Contains([string]$File, [string]$Text) {
    $latin = [System.Text.Encoding]::GetEncoding(28591)
    $stream = [System.IO.File]::Open($File, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    try {
        $buf = New-Object byte[] (4MB)
        $tail = ''
        while ($true) {
            $n = $stream.Read($buf, 0, $buf.Length)
            if ($n -le 0) { return $false }
            $piece = $tail + $latin.GetString($buf, 0, $n)
            if ($piece.IndexOf($Text, [System.StringComparison]::Ordinal) -ge 0) { return $true }
            $keep = [Math]::Min($Text.Length - 1, $piece.Length)
            $tail = $piece.Substring($piece.Length - $keep)
        }
    } finally { $stream.Dispose() }
}

# The first word of a program's name, in capitals ("name-engine.exe": NAME).
function Get-Prefix([string]$File) {
    return ([regex]::Match([System.IO.Path]::GetFileNameWithoutExtension($File), '^[A-Za-z0-9]*').Value).ToUpperInvariant()
}

# What a program is: 3 a runner that reads one mods folder of its own (no "_NO_MODS", but a list of the mods that
# are on, "<NAME>_MODS"; the folder is %LOCALAPPDATA%\<Name>\mods), 2 a runner of the family, 1 a program of the family that reads no pads (a launcher), 0 neither.
function Test-Runner([string]$File) {
    try {
        $info = Get-Item -LiteralPath $File -ErrorAction Stop
        if ($info.Length -lt 1MB -or $info.Length -gt 400MB) { return 0 }
        $key = "$($info.FullName)|$($info.Length)|$($info.LastWriteTimeUtc.Ticks)"
        if (-not $RunnerKnown.ContainsKey($key)) {
            $kind = 0
            if (Test-Contains $info.FullName $RunnerMark) {
                $kind = 1
                foreach ($m in $PadMarks) { if (Test-Contains $info.FullName $m) { $kind = 2; break } }
            } else {
                $own = Get-Prefix $info.FullName
                if ($own.Length -gt 2 -and (Test-Contains $info.FullName ($own + '_MODS')) -and -not (Test-Contains $info.FullName ($own + '_MODS_DIR'))) {
                    foreach ($m in $PadMarks) { if (Test-Contains $info.FullName $m) { $kind = 3; break } }
                }
            }
            $RunnerKnown[$key] = $kind
        }
        return $RunnerKnown[$key]
    } catch { return 0 }
}

# The runners' programs of a folder: those in its "bin", then those in the folder itself (the launchers only
# when no runner is there).
function Get-Runners([string]$Dir) {
    $list = @()
    $others = @()
    if (-not $Dir) { return $list }
    foreach ($d in @((Join-Path $Dir 'bin'), $Dir)) {
        if (-not (Test-Path -LiteralPath $d -PathType Container)) { continue }
        foreach ($exe in @(Get-ChildItem -LiteralPath $d -Filter '*.exe' -File -ErrorAction SilentlyContinue)) {
            $kind = Test-Runner $exe.FullName
            if ($kind -eq 2) { $list += $exe.FullName } elseif ($kind -eq 1) { $others += $exe.FullName }
        }
    }
    if ($list.Count -gt 0) { return $list }
    if ($others.Count -gt 0) { return $others }
    return @(Get-OwnRunners $Dir)
}

# The runners with a mods folder of their own: they keep their engine in "native".
function Get-OwnRunners([string]$Dir) {
    foreach ($d in @($Dir, (Join-Path $Dir 'native'), (Join-Path $Dir 'bin\native'))) {
        if (-not (Test-Path -LiteralPath $d -PathType Container)) { continue }
        foreach ($exe in @(Get-ChildItem -LiteralPath $d -Filter '*.exe' -File -ErrorAction SilentlyContinue)) {
            if ((Test-Runner $exe.FullName) -eq 3) { $exe.FullName }
        }
    }
}

function Get-OwnMods([string]$File) {
    $name = Get-Prefix $File
    return Join-Path $env:LOCALAPPDATA ($name.Substring(0, 1) + $name.Substring(1).ToLowerInvariant() + '\mods')
}

# The mods folder of a program in $ExeDir: where the mod already is (both places if it is in both), else the
# folder that is there (the one beside the program first), else the one beside the program, which every
# runner of the family reads.
function Get-ModsOf([string]$ExeDir) {
    $beside = Join-Path $ExeDir 'mods'
    $both = @($beside)
    $above = $null
    if ((Split-Path -Leaf $ExeDir) -ieq 'bin') { $above = Join-Path (Split-Path -Parent $ExeDir) 'mods'; $both += $above }
    $with = @($both | Where-Object { $m = $_; @('CarsVIMod.dll', 'manual6.dll', 'carloader.dll') | Where-Object { Test-Path -LiteralPath (Join-Path $m $_) -PathType Leaf } })
    if ($with.Count -gt 0) { return $with }
    if (Test-Path -LiteralPath $beside -PathType Container) { return @($beside) }
    if ($above -and (Test-Path -LiteralPath $above -PathType Container)) { return @($above) }
    return @($beside)
}

# The mods folders of the runners in a folder. -ByHand: the folder was given by the user, so one whose program
# is not known as a runner still counts when it has a mods folder (any other runner).
function Get-ModsDirs([string]$Dir, [switch]$ByHand) {
    $list = @()
    if (-not $Dir -or -not (Test-Path -LiteralPath $Dir -PathType Container)) { return $list }
    foreach ($exe in @(Get-Runners $Dir)) {
        $where = if ((Test-Runner $exe) -eq 3) { Get-OwnMods $exe } else { Get-ModsOf (Split-Path -Parent $exe) }
        foreach ($m in @($where)) {
            if ($list -notcontains $m) { $list += $m }
        }
    }
    if ($list.Count -eq 0 -and $ByHand) {
        foreach ($m in @((Join-Path $Dir 'bin\mods'), (Join-Path $Dir 'mods'))) {
            if (Test-Path -LiteralPath $m -PathType Container) { $list += $m }
        }
    }
    return $list
}

function Test-LarpDir([string]$Dir) {
    return (@(Get-ModsDirs $Dir -ByHand).Count -gt 0)
}

# The runners' names, as their programs are called.
function Get-RunnerName([string]$Dir) {
    $names = @(Get-Runners $Dir | ForEach-Object { [System.IO.Path]::GetFileNameWithoutExtension($_) } | Select-Object -Unique)
    if ($names.Count -eq 0) { return 'mods' }
    return ($names -join ' + ')
}

# Runner folders under the usual places (four folders deep). Only programs in a "bin" folder or beside a
# "mods" folder are looked into.
function Find-LarpDirs {
    $found = New-Object System.Collections.Generic.List[string]
    $starts = @(
        (Split-Path -Parent $Root),
        (Join-Path $env:USERPROFILE 'Downloads'),
        (Join-Path $env:USERPROFILE 'Desktop'),
        (Join-Path $env:USERPROFILE 'Documents'),
        'C:\Games', 'D:\Games'
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Container) } | Select-Object -Unique
    foreach ($s in $starts) {
        foreach ($exe in @(Get-ChildItem -LiteralPath $s -Filter '*.exe' -Recurse -Depth 4 -File -ErrorAction SilentlyContinue)) {
            if ($exe.Directory.Name -ieq 'native') {
                $dir = $exe.Directory.Parent.FullName
                if (-not $found.Contains($dir) -and (Test-Runner $exe.FullName) -eq 3) { $found.Add($dir) }
                continue
            }
            $inBin = $exe.Directory.Name -ieq 'bin'
            if (-not $inBin -and -not (Test-Path -LiteralPath (Join-Path $exe.Directory.FullName 'mods') -PathType Container)) { continue }
            $dir = if ($inBin) { $exe.Directory.Parent.FullName } else { $exe.Directory.FullName }
            if ($dir -like '*\target\*' -or $dir -like '*Manual6-Custom-Backup*' -or $dir -like '*\backups\*' -or $found.Contains($dir)) { continue }
            if ((Test-Runner $exe.FullName) -gt 0) { $found.Add($dir) }
        }
    }
    # Where installers put programs: only a "native" folder right in one is looked into.
    foreach ($s in @((Join-Path $env:LOCALAPPDATA 'Programs'), $env:ProgramFiles)) {
        foreach ($d in @(Get-ChildItem -LiteralPath $s -Directory -ErrorAction SilentlyContinue)) {
            if ($found.Contains($d.FullName) -or -not (Test-Path -LiteralPath (Join-Path $d.FullName 'native') -PathType Container)) { continue }
            if (@(Get-ChildItem -LiteralPath (Join-Path $d.FullName 'native') -Filter '*.exe' -File -ErrorAction SilentlyContinue | Where-Object { (Test-Runner $_.FullName) -eq 3 }).Count -gt 0) { $found.Add($d.FullName) }
        }
    }
    return $found
}

function Get-LarpVersion([string]$Dir) {
    $file = Join-Path $Dir 'BUILD.txt'
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { return '' }
    $first = Get-Content -LiteralPath $file -TotalCount 1 -ErrorAction SilentlyContinue
    if ($first -match '(v\d+\.\d+\.\d+)') { return $Matches[1] }
    return ''
}

function Stop-IfRunning([string]$Dir) {
    $under = $Dir.TrimEnd('\') + '\'
    $names = @(Get-Runners $Dir | ForEach-Object { [System.IO.Path]::GetFileNameWithoutExtension($_) } | Select-Object -Unique)
    if ($names.Count -eq 0) { return }
    $running = @(Get-Process -Name $names -ErrorAction SilentlyContinue | Where-Object {
        try { $_.Path -and $_.Path.StartsWith($under, [System.StringComparison]::OrdinalIgnoreCase) } catch { $false }
    })
    if ($running.Count -gt 0) {
        Say ""
        Say ("  [!] The game is running: {0}" -f (($running | ForEach-Object { "$($_.Name) (PID $($_.Id))" }) -join ', ')) Red
        Say "      Close the game completely, then run this again." Yellow
        throw "the game is running"
    }
}

# ---- Pick the runner's folder ---------------------------------------------------------------------------
Say ""
Say "=== CarsVIMod (manual gearbox, garage, your own cars) - By Lqpv ===" Cyan
if ($Uninstall) { Say "    Uninstall" Cyan } else { Say "    Install into the mods folder of the game's runner" Cyan }
Say ""

if (-not $Uninstall -and -not (Test-Path -LiteralPath $Dll -PathType Leaf)) { throw "Missing $Dll" }

if (-not (Test-LarpDir $LarpDir)) {
    if ($LarpDir) {
        Say "  '$LarpDir' has no runner of the game and no mods folder." Yellow
        # A folder was named and it is not one: nothing is installed anywhere else unasked.
        if (-not $Interactive) { throw "not a runner's folder: $LarpDir" }
    }
    $LarpDir = ""
    Say "  Looking for your runner's folder..." Gray
    $dirs = @(Find-LarpDirs)
    if ($dirs.Count -eq 1 -and -not $Interactive) {
        $LarpDir = $dirs[0]
    } elseif ($dirs.Count -ge 1) {
        for ($i = 0; $i -lt $dirs.Count; $i++) {
            Say ("   [{0}] {1}   ({2} {3})" -f ($i + 1), $dirs[$i], (Get-RunnerName $dirs[$i]), (Get-LarpVersion $dirs[$i])) White
        }
        Say "   [0] Type another folder" White
        $pick = Read-Host "  Number"
        if ($pick -match '^\d+$' -and [int]$pick -ge 1 -and [int]$pick -le $dirs.Count) { $LarpDir = $dirs[[int]$pick - 1] }
    }
    while (-not (Test-LarpDir $LarpDir)) {
        $LarpDir = (Read-Host "  Paste the runner's folder (the one with its program, or with bin and a mods folder inside)").Trim('"', ' ')
        if (-not $LarpDir) { throw "No folder given" }
        if (-not (Test-LarpDir $LarpDir)) { Say "  No runner of the game and no mods folder there." Yellow }
    }
}
$LarpDir = (Resolve-Path -LiteralPath $LarpDir).Path
$ModsDirs = @(Get-ModsDirs $LarpDir -ByHand)
Say "  Folder: $LarpDir   ($(Get-RunnerName $LarpDir) $(Get-LarpVersion $LarpDir))" Green
Stop-IfRunning $LarpDir

# ---- Uninstall ----------------------------------------------------------------------------------------
if ($Uninstall) {
    $gone = $false
    foreach ($Mods in $ModsDirs) {
        # (the installed cars in CarsVIMod\cars stay: only the mod's own files go)
        $own = Join-Path $Mods 'CarsVIMod'
        $files = @(Join-Path $Mods 'CarsVIMod.dll')
        if (Test-Path -LiteralPath $own -PathType Container) { $files += @(Get-ChildItem -LiteralPath $own -File | ForEach-Object { $_.FullName }) }
        foreach ($p in $files) {
            if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force; $gone = $true; Say "  Removed: $p" Gray }
        }
    }
    if ($gone) { Say "  Removed CarsVIMod." Green } else { Say "  CarsVIMod was not installed." Gray }
    exit 0
}

# ---- A runner with Manual 6 built in goes back to the original ------------------------------------------
foreach ($Exe in @(Get-Runners $LarpDir)) {
    if (-not (Test-Contains $Exe $BuiltInMarker)) { continue }
    $name = Split-Path -Leaf $Exe
    Say "  Your $name has an older Manual 6 built in: putting the original $name back..." Yellow
    $version = Get-LarpVersion $LarpDir
    $originals = @(Get-ChildItem -LiteralPath (Join-Path $LarpDir 'backups') -Filter $name -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object { -not (Test-Contains $_.FullName $BuiltInMarker) -and (-not $version -or (Test-Contains $_.FullName $version)) } |
        Sort-Object LastWriteTime -Descending)
    if ($originals.Count -eq 0) {
        Say "  [!] No original $name ($version) found in the folder's backups." Red
        Say "      Put the original $name of your runner's release beside the old one (from its zip), then run this again." Yellow
        exit 1
    }
    $keep = Join-Path $LarpDir 'backups\manual6-builtin-exe'
    New-Item -ItemType Directory -Path $keep -Force | Out-Null
    Copy-Item -LiteralPath $Exe -Destination (Join-Path $keep $name) -Force
    Copy-Item -LiteralPath $originals[0].FullName -Destination $Exe -Force
    Say "  Original $name back (from $($originals[0].Directory.Name)); the old one kept in backups\manual6-builtin-exe." Gray
}

# ---- Copy the mod ---------------------------------------------------------------------------------------
foreach ($Mods in $ModsDirs) {
    $Own = Join-Path $Mods 'CarsVIMod'
    New-Item -ItemType Directory -Path $Own -Force | Out-Null
    try {
        # The two older mods this one replaces (manual6, carloader): their cars move to the new place, their files go.
        $oldCars = Join-Path $Mods 'carloader'
        $cars = Join-Path $Own 'cars'
        if ((Test-Path -LiteralPath $oldCars -PathType Container) -and -not (Test-Path -LiteralPath $cars)) {
            Move-Item -LiteralPath $oldCars -Destination $cars -ErrorAction Stop
            Say "  Your installed cars moved to $cars" Gray
        }
        New-Item -ItemType Directory -Path $cars -Force | Out-Null
        Copy-Item -LiteralPath $Dll -Destination (Join-Path $Mods 'CarsVIMod.dll') -Force -ErrorAction Stop
        Copy-Item -Path (Join-Path $Assets '*') -Destination $Own -Recurse -Force -ErrorAction Stop
        # The display's files up to version 1.7.0: CarsVIMod-Gauge.exe took their place.
        foreach ($old in @('Gear-Overlay.ps1', 'Gauges.cs', 'Overlay.cs', 'Menu.cs', 'Perf.cs', 'Update.cs', 'Height.cs', 'Stickers.cs')) {
            $p = Join-Path $Own $old
            if ((Test-Path -LiteralPath $p) -and -not (Test-Path -LiteralPath (Join-Path $Assets $old))) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue }
        }
        foreach ($old in @((Join-Path $Mods 'manual6.dll'), (Join-Path $Mods 'carloader.dll'), (Join-Path $Mods 'manual6'))) {
            if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force -ErrorAction Stop; Say "  Older mod file removed: $old" Gray }
        }
    } catch {
        Say "  [!] Could not copy into $Mods : $($_.Exception.Message)" Red
        Say "      Close the game, or run the installer as Administrator." Yellow
        throw
    }
    Get-ChildItem -LiteralPath $Mods -Recurse -File | Where-Object { $_.Name -like 'CarsVIMod*' -or $_.DirectoryName -like '*\CarsVIMod' } |
        ForEach-Object { try { Unblock-File -LiteralPath $_.FullName -ErrorAction SilentlyContinue } catch {} }
    $VersionFile = Join-Path $Package 'version.txt'
    $Version = if (Test-Path -LiteralPath $VersionFile) { (Get-Content -LiteralPath $VersionFile -TotalCount 1).Trim() } else { '?' }
    @(
        "CarsVIMod installed $(Get-Date -Format 'yyyy-MM-dd HH:mm')"
        "Version: $Version"
        "Files: $Mods\CarsVIMod.dll, $Mods\CarsVIMod\  (CarsVIMod.exe removes them; your cars in CarsVIMod\cars stay)"
    ) | Set-Content -LiteralPath (Join-Path $Mods 'CarsVIMod\installed.txt') -Encoding UTF8
    Say "  Installed in $Mods" Gray
}

Say ""
Say "  Done. CarsVIMod is installed." Green
if (@(Get-Runners $LarpDir | Where-Object { (Test-Runner $_) -eq 3 }).Count -gt 0) {
    Say "  Your runner loads only the mods that are on: turn CarsVIMod on in its Mods tab." Yellow
}
Say "  Pad: B+X = manual on/off, B = up, X = down, LB = clutch." Gray
Say "  Gear gauge: shown while driving; style and place in the in-game menu (R1 + Right or Home) or on the Gauge page of CarsVIMod.exe. Your cars: the first row of that menu." Gray
Say "  Log: logs\manual6.log beside the mods folder. MANUAL6=0 turns the gearbox part off, CARSVIMOD_CARS=0 the cars, MANUAL6_OVERLAY=0 the display." Gray
exit 0
