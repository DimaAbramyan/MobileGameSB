param(
    [string]$ProjectPath = 'C:\My project',
    [string[]]$Filters = @('InfinitePreparationTests', 'InfiniteModeTests', 'InfiniteModePlayModeTests', 'WaveCheckpointTests', 'LevelRewardsTests', 'WaveCheckpointCompatibilityTests')
)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $ProjectPath
try {
    foreach ($filter in $Filters) {
        # Fail before TestRunner can open its Save Modified Scenes dialog.
        $preflightText = & unity command run_script --file AgentScripts/InfiniteTestPreflight.cs --entry InfiniteTestPreflight.Run --project-path $ProjectPath --format json
        $preflight = ($preflightText -join "`n") | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0 -or !$preflight.success -or !$preflight.data.result.success -or !$preflight.data.result.result.ready) { throw "Preflight failed: $($preflightText -join "`n")" }
        $mode = if ($filter -eq 'WaveCheckpointCompatibilityTests' -or $filter -eq 'InfiniteModeTests' -or $filter -eq 'InfinitePreparationTests') { 'editor' } else { 'playmode' }
        $startText = & unity command run_tests --mode $mode --filter $filter --async_tests true --project-path $ProjectPath --format json
        $start = ($startText -join "`n") | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0 -or !$start.success) { throw "Test start failed: $($startText -join "`n")" }
        $deadline = (Get-Date).AddMinutes(5)
        do {
            Start-Sleep -Seconds 3
            $statusText = & unity command test_status --project-path $ProjectPath --format json
            $status = ($statusText -join "`n") | ConvertFrom-Json
            if ($LASTEXITCODE -ne 0 -or !$status.success) {
                # PlayMode/domain reload can reset the socket; do not start a second run.
                if ((Get-Date) -gt $deadline) { throw "Cannot reconnect to test status: $($statusText -join "`n")" }
                $result = [pscustomobject]@{status='running'}
                continue
            }
            $result = $status.data.result
            if ($result -is [string]) { $result = $result | ConvertFrom-Json }
            if ((Get-Date) -gt $deadline) { throw 'Test timeout; inspect Unity for a modal dialog. Do not automatically save/discard scenes.' }
        } while ($result.status -eq 'running')
        $statusText | Set-Content -LiteralPath "AgentArtifacts/Infinite/$filter.json" -Encoding utf8
        Write-Output "$filter : $($result.status), $($result.summary.passed)/$($result.summary.total) passed"
        if ($result.status -ne 'completed' -or $result.summary.total -eq 0 -or $result.summary.failed -ne 0) { throw "$filter did not pass. See AgentArtifacts/Infinite/$filter.json" }
    }
} finally { Pop-Location }

