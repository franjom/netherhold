# play-record-live.ps1: record the owner's play of a level in one go, commands AND live game state.
#
# Runs, from one elevated PowerShell:
#   1. reverse-engineering\dk2live.py record (the legacy outside poller) into a new add-only evidence folder,
#      started first so it waits for the game and records every world tick of the live game until it exits;
#   2. tools\oracle\play-record.ps1 (DK2's own packet recorder, -PSAVE), which starts the game, waits for it to
#      close and saves and decodes the commands into its own new study folder.
# Nothing is replayed: the state is read from the game the owner plays, so a replay desync cannot lose it.
#
#   powershell -ExecutionPolicy Bypass -File tools\oracle\play-record-live.ps1 -Level Level6b -Map 70x85
#
# Read tools\oracle\play-record.md first. Elevated; no DK2 running; run from the main checkout (D:\DungeonKeeperRemake),
# where the gitignored reverse-engineering\ folder holds dk2live.py.
param(
    [string]$Level = 'Level6b',
    [Parameter(Mandatory = $true)][string]$Map,
    [string]$Python = 'python',
    [string]$Checkout = 'D:\DungeonKeeperRemake',
    [string]$EvidenceRoot = 'F:\DK2Evidence\studies'
)
$ErrorActionPreference = 'Stop'
if ($Map -notmatch '^\d+x\d+$') { throw "-Map must be WxH, e.g. 70x85." }
if (Get-Process -Name 'DKII-DX', 'DKII' -ErrorAction SilentlyContinue) { throw 'DK2 is running: close it first.' }
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { throw 'Run this from an elevated PowerShell (the game and the memory reader need it).' }

$recorder = Join-Path $Checkout 'reverse-engineering\dk2live.py'
$player = Join-Path $Checkout 'tools\oracle\play-record.ps1'
foreach ($f in $recorder, $player) { if (-not (Test-Path $f)) { throw "Missing $f." } }

$stamp = Get-Date -Format 'yyyyMMdd-HHmm'
$short = $Level.ToLowerInvariant() -replace '^level', 'l'
$name = "$short-owner-$stamp"
$live = Join-Path $EvidenceRoot "$name-live--$(Get-Date -Format 'yyyy-MM-dd')--001"
if (Test-Path $live) { throw "$live exists: evidence is add-only." }
New-Item -ItemType Directory -Path $live | Out-Null

# 1. The state recorder, first: it waits up to an hour for the game, then for a level of this map size.
$capture = Join-Path $live 'level.dk2cap'
$recArgs = @('-u', "`"$recorder`"", 'record', "`"$capture`"", '--map', $Map, '--wait-game', '3600')
$rec = Start-Process -FilePath $Python -ArgumentList $recArgs -WorkingDirectory (Split-Path $recorder) `
    -RedirectStandardOutput (Join-Path $live 'recorder.out.txt') -RedirectStandardError (Join-Path $live 'recorder.err.txt') `
    -WindowStyle Minimized -PassThru
$null = $rec.Handle   # Windows PowerShell 5.1 reports ExitCode only for a process whose handle was read (play-record.md, Traps)
Start-Sleep -Seconds 3
if ($rec.HasExited) { throw "The state recorder stopped at once; see $live\recorder.err.txt." }
Write-Host "State recorder running (pid $($rec.Id)) -> $capture" -ForegroundColor Cyan

# 2. The game with the packet recorder; returns once the game has closed and the commands are saved and decoded.
try { & $player -Level $Level -Name $name }
finally {
    # The recorder ends by itself when the game process exits; give it time to write its closing record. If the play
    # script failed before the game ran, the recorder is still waiting for one: stop it rather than leave it running.
    if (-not $rec.WaitForExit(120000)) {
        Write-Host 'The state recorder did not stop within 2 minutes; stopping it (its capture may lack a closing record).' -ForegroundColor Yellow
        Stop-Process -Id $rec.Id
    }
}
[ordered]@{
    level = $Level; map = $Map; name = $name; capture = $capture
    recorderExit = $rec.ExitCode
    commandsStudy = (Get-ChildItem $EvidenceRoot -Directory -Filter "$name--*" | Select-Object -ExpandProperty FullName)
    note = 'Live play: state polled from outside every world tick (legacy dk2live.py record, partial regions); commands from DK2''s own -PSAVE packet recorder.'
} | ConvertTo-Json | Set-Content -Path (Join-Path $live 'live-summary.json') -Encoding UTF8
Get-ChildItem $live | ForEach-Object { $_.IsReadOnly = $true }
Write-Host "Done. State: $live   Commands: $name--<date>--001 under $EvidenceRoot" -ForegroundColor Green
