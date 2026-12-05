# Run with PowerShell 5.1 or later; no test framework required.
$ErrorActionPreference = 'Stop'
$comparator = Join-Path $PSScriptRoot '../../tools/compare-race-trace.ps1'
$shell = (Get-Process -Id $PID).Path
$temp = Join-Path ([IO.Path]::GetTempPath()) ('cfc-trace-tests-' + [guid]::NewGuid())
$null = New-Item -ItemType Directory -Path $temp
$checks = 0

function Entry([string]$scope = '', [string]$seed = '0x0000000000000001') {
    @{ purpose = 'card.reward'; scope = $scope; ordinals = ''; seed = $seed }
}
function Trace($entries = @((Entry))) {
    @{ seed = 'RUN'; build = 'BUILD/1.2.1'; truncated = $false; entries = @($entries) }
}
function Check($left, $right, [string]$verdict, [string[]]$options = @(), [int]$identical = -1) {
    $leftPath = Join-Path $temp 'left.json'
    $rightPath = Join-Path $temp 'right.json'
    foreach ($pair in @(@($left, $leftPath), @($right, $rightPath))) {
        $raw = if ($pair[0] -is [string]) { $pair[0] } else { ConvertTo-Json -InputObject $pair[0] -Depth 10 }
        [IO.File]::WriteAllText($pair[1], $raw)
    }
    $output = & $shell -NoProfile -File $comparator $leftPath $rightPath -Json @options
    $code = $LASTEXITCODE
    $result = $output | ConvertFrom-Json
    $expectedCode = if ($verdict -in @('PASS', 'PASS_WITH_ROUTE_DIFF')) { 0 } else { 1 }
    if ($result.verdict -ne $verdict -or $code -ne $expectedCode -or
        ($identical -ge 0 -and $result.identical -ne $identical)) {
        throw "Expected $verdict/$expectedCode (identical=$identical), got $output / exit $code"
    }
    $script:checks++
}

try {
    Check (Trace) (Trace) 'PASS' -identical 1
    Check (Trace) (Trace @((Entry), (Entry 'extra'))) 'PASS_WITH_ROUTE_DIFF'
    Check (Trace) (Trace @((Entry), (Entry 'extra'))) 'FAIL_STRICT_MISSING' -options '-Strict'
    Check (Trace) (Trace @((Entry '' '0x0000000000000002'))) 'FAIL_SEED_MISMATCH'
    Check (Trace @()) (Trace @()) 'INCONCLUSIVE_NO_COMPARABLE_ENTRIES'
    Check (Trace @()) (Trace) 'INCONCLUSIVE_NO_COMPARABLE_ENTRIES'
    Check (Trace @((Entry 'left'))) (Trace @((Entry 'right'))) 'INCONCLUSIVE_NO_COMPARABLE_ENTRIES'
    Check (Trace) (Trace) 'INCONCLUSIVE_NO_COMPARABLE_ENTRIES' -options @('-Purpose', 'absent')
    foreach ($field in @('seed', 'build')) {
        $bad = Trace; $bad[$field] = 'OTHER'
        Check (Trace) $bad 'INCOMPATIBLE_TRACE'
        foreach ($value in @($null, '', 123)) {
            $bad = Trace; $bad[$field] = $value
            Check $bad (Trace) 'INVALID_TRACE'
        }
    }
    foreach ($raw in @('', '{', 'null', '[]')) { Check $raw (Trace) 'INVALID_TRACE' }
    Check ('[' + (ConvertTo-Json (Trace) -Depth 10) + ']') (Trace) 'INVALID_TRACE'
    $bad = Trace; $bad.build = 'unknown/1.2.1'
    Check $bad $bad 'INVALID_TRACE'
    foreach ($value in @($null, @{}, 'entries')) {
        $bad = Trace; $bad.entries = $value
        Check $bad (Trace) 'INVALID_TRACE'
    }
    foreach ($value in @($null, 'false', 0)) {
        $bad = Trace; $bad.truncated = $value
        Check $bad (Trace) 'INVALID_TRACE'
    }
    foreach ($field in @('purpose', 'scope', 'ordinals', 'seed')) {
        $entry = Entry; $entry.Remove($field)
        Check (Trace @($entry)) (Trace) 'INVALID_TRACE'
        $entry = Entry; $entry[$field] = 123
        Check (Trace @($entry)) (Trace) 'INVALID_TRACE'
    }
    $entry = Entry; $entry.seed = 'not-a-seed'
    Check (Trace @($entry)) (Trace) 'INVALID_TRACE'
    $entry = Entry; $entry.ordinals = '1#2'
    Check (Trace @($entry)) (Trace) 'INVALID_TRACE'
    $entry = Entry; $entry.ordinals = '-1,0,2'
    Check (Trace @($entry)) (Trace @($entry)) 'PASS'
    $cut = Trace; $cut.truncated = $true
    Check $cut (Trace) 'INCONCLUSIVE_TRUNCATED'
    Check (Trace) $cut 'INCONCLUSIVE_TRUNCATED'
    Check $cut (Trace @((Entry '' '0x0000000000000002'))) 'INCONCLUSIVE_TRUNCATED'
    $prefix = '["card.reward","' + ('x' * 260)
    $a = Entry ($prefix + '",0]')
    $b = Entry ($prefix + '",1]') '0x0000000000000002'
    Check (Trace @($a, $b)) (Trace @($b, $a)) 'PASS' -options '-Strict' -identical 2
    $a.scope = $a.scope.Substring(0, 256) + [char]0x2026
    $b.scope = $a.scope
    Check (Trace @($a, $b)) (Trace @($b, $a)) 'INCONCLUSIVE_TRUNCATED'
    Write-Host "PASS: $checks trace comparison checks"
} finally {
    # Only remove the unique test directory created above.
    Remove-Item -LiteralPath $temp -Recurse -Force
}
