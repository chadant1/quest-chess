# Plays the Windows preview build automatically and reports what happened.
# net-host and net-join play each other, so always run them together.
# Usage: .\run_tests.ps1 [-Suites hammer-0,special] [-Out folder] [-AtOnce 4]
param([string[]]$Suites = @('net-host','net-join','world-0','world-1','world-2','world-3','world-4','hammer-0','cannon-3','bomb-1','throw-2','throw-0','special','game-1','keys','walk-0','walk-1','walk-2','walk-3','walk-4'),
      [string]$Out = "$env:TEMP\QuestChessTests", [int]$AtOnce = 4, [int]$Limit = 110)
$exe = Join-Path $PSScriptRoot '..\Build\Windows\QuestChess.exe'
if (-not (Test-Path $exe)) { throw 'Build the Windows preview first (Unity menu: Quest Chess > Build Windows preview).' }
$exe = (Resolve-Path $exe).Path
New-Item -ItemType Directory -Force $Out | Out-Null
$queue = [Collections.Queue]::new(@($Suites | ForEach-Object { $_ -split ',' })); $running = @(); $failed = 0
while ($queue.Count -or $running.Count) {
    while ($queue.Count -and $running.Count -lt $AtOnce) {
        $s = $queue.Dequeue()
        Remove-Item "$Out\$s.txt", "$Out\${s}_*.png" -ErrorAction SilentlyContinue
        $p = Start-Process $exe -ArgumentList "-screen-fullscreen 0 -screen-width 960 -screen-height 540 -logFile `"$Out\$s.log`" -qctest $s `"$Out`"" -PassThru
        $null = $p.Handle
        $running += [pscustomobject]@{ Suite = $s; P = $p; End = (Get-Date).AddSeconds($Limit) }
    }
    Start-Sleep -Milliseconds 300
    foreach ($r in $running) {
        $done = $r.P.HasExited
        if (-not $done -and (Get-Date) -lt $r.End) { continue }
        if (-not $done) { $r.P.Kill(); $r.P.WaitForExit() }
        $text = if (Test-Path "$Out\$($r.Suite).txt") { Get-Content "$Out\$($r.Suite).txt" } else { @('no output') }
        $ok = $done -and $r.P.ExitCode -eq 0
        if (-not $ok) { $failed++ }
        "== $($r.Suite): $(if ($ok) {'PASS'} elseif ($done) {'FAIL'} else {'TIMED OUT'})"
        $text
        $r | Add-Member Finished $true
    }
    $running = @($running | Where-Object { -not $_.Finished })
}
"$failed suite(s) failed. Screenshots: $Out"
exit $failed
