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
function Check($left, $right, [string]$verdict, [string[]]$options = @(), [int]$identical = -1,
    [string[]]$reasonContains = @(), [int]$onlyLeft = -1, [int]$onlyRight = -1, [string]$stoppedSide = '') {
    $leftPath = Join-Path $temp 'left.json'
    $rightPath = Join-Path $temp 'right.json'
    foreach ($pair in @(@($left, $leftPath), @($right, $rightPath))) {
        $raw = if ($pair[0] -is [string]) { $pair[0] } else { ConvertTo-Json -InputObject $pair[0] -Depth 10 }
        [IO.File]::WriteAllText($pair[1], $raw)
    }
    $marker = if ($stoppedSide) { Join-Path $temp ($stoppedSide + '.json.stopped') } else { $null }
    if ($marker) { [IO.File]::WriteAllText($marker, '') }
    $output = & $shell -NoProfile -File $comparator $leftPath $rightPath -Json @options
    $code = $LASTEXITCODE
    if ($marker) { Remove-Item -LiteralPath $marker }
    $result = $output | ConvertFrom-Json
    $expectedCode = if ($verdict -in @('PASS', 'PASS_WITH_ROUTE_DIFF')) { 0 } else { 1 }
    if ($result.verdict -ne $verdict -or $code -ne $expectedCode -or
        ($identical -ge 0 -and $result.identical -ne $identical) -or
        ($onlyLeft -ge 0 -and @($result.onlyLeft).Count -ne $onlyLeft) -or
        ($onlyRight -ge 0 -and @($result.onlyRight).Count -ne $onlyRight)) {
        throw "Expected $verdict/$expectedCode (identical=$identical), got $output / exit $code"
    }
    foreach ($text in $reasonContains) {
        if (-not $result.reason -or -not $result.reason.Contains($text)) {
            throw "Missing diagnostic '$text': $output"
        }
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
        Check (Trace) $bad 'INCOMPATIBLE_TRACE' -reasonContains @($field, (Trace)[$field], 'OTHER')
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
    foreach ($field in @('seed', 'ordinals')) {
        $entry = Entry; $entry[$field] += "`n"
        Check (Trace @($entry)) (Trace @($entry)) 'INVALID_TRACE'
    }
    $entry = Entry; $entry.ordinals = [string][char]0x0660
    Check (Trace @($entry)) (Trace @($entry)) 'INVALID_TRACE'

    # Scope and purpose identities are ordinal, including filters and the purpose union.
    $a = Entry 'Alpha'; $b = Entry 'alpha' '0x0000000000000002'
    Check (Trace @((Entry 'Alpha'))) (Trace @((Entry 'alpha'))) 'INCONCLUSIVE_NO_COMPARABLE_ENTRIES'
    Check (Trace @($a, $b)) (Trace @($b, $a)) 'PASS' -options '-Strict' -identical 2
    $a = Entry; $a.purpose = 'Alpha'
    $b = Entry '' '0x0000000000000002'; $b.purpose = 'alpha'
    Check (Trace @($a, $b)) (Trace @($b, $a)) 'PASS' -options '-Strict' -identical 2
    Check (Trace @($a, $b)) (Trace @($b, $a)) 'PASS' -options @('-Purpose', 'Alpha') -identical 1
    Check (Trace @($a)) (Trace @($a)) 'INCONCLUSIVE_NO_COMPARABLE_ENTRIES' -options @('-Purpose', 'alpha')
    $a.purpose = [string][char]0x00E9
    $b.purpose = 'e' + [char]0x0301
    Check (Trace @($a, $b)) (Trace @($b, $a)) 'PASS' -options '-Strict' -identical 2

    # An unrelated duplicate must not shift another key's occurrence numbers.
    $a = Entry 'a'; $b = Entry 'b'
    Check (Trace @($a, $a, $b, $b, $b)) (Trace @($b, $b, $b, $a, $a)) 'PASS' -options '-Strict' -identical 5
    $a.purpose = 'other'
    Check (Trace @($a, $a, $b, $b)) (Trace @($b, $b, $a, $a)) 'PASS' -options '-Strict' -identical 4
    Check (Trace @($a, $a, $b, $b)) (Trace @($b, $b)) 'PASS_WITH_ROUTE_DIFF' -identical 2 -onlyLeft 2 -onlyRight 0
    $cut = Trace; $cut.truncated = $true
    Check (Trace) (Trace) 'INCONCLUSIVE_TRUNCATED' -stoppedSide 'left' -reasonContains '.stopped'
    Check (Trace) (Trace) 'INCONCLUSIVE_TRUNCATED' -stoppedSide 'right' -reasonContains '.stopped'
    Check $cut (Trace) 'INCONCLUSIVE_TRUNCATED' -reasonContains 'truncated=true'
    Check (Trace) $cut 'INCONCLUSIVE_TRUNCATED' -reasonContains 'truncated=true'
    Check $cut (Trace @((Entry '' '0x0000000000000002'))) 'INCONCLUSIVE_TRUNCATED'
    $prefix = '["card.reward","' + ('x' * 260)
    $a = Entry ($prefix + '",0]')
    $b = Entry ($prefix + '",1]') '0x0000000000000002'
    Check (Trace @($a, $b)) (Trace @($b, $a)) 'PASS' -options '-Strict' -identical 2
    $a.scope = $a.scope.Substring(0, 256) + [char]0x2026
    $b.scope = $a.scope
    Check (Trace @($a, $b)) (Trace @($b, $a)) 'INCONCLUSIVE_TRUNCATED' -reasonContains 'Seedline'

    # Directory mode chooses the latest two files, ignoring matching directory names.
    $date = [datetime]'2026-01-01'
    foreach ($name in @('old', 'middle', 'latest')) {
        $path = Join-Path $temp "race_trace_$name.json"
        $raw = if ($name -eq 'old') { '{}' } else { ConvertTo-Json (Trace) -Depth 10 }
        [IO.File]::WriteAllText($path, $raw)
        (Get-Item -LiteralPath $path).LastWriteTime = $date
        $date = $date.AddMinutes(1)
    }
    $directory = New-Item -ItemType Directory -Path (Join-Path $temp 'race_trace_directory.json')
    $directory.LastWriteTime = $date
    $output = & $shell -NoProfile -File $comparator $temp -Json
    $code = $LASTEXITCODE; $result = $output | ConvertFrom-Json
    if ($code -ne 0 -or $result.verdict -ne 'PASS' -or
        $result.left.path -ne (Join-Path $temp 'race_trace_latest.json') -or
        $result.right.path -ne (Join-Path $temp 'race_trace_middle.json')) {
        throw "Directory selection failed: $output"
    }
    $checks++
    $output = & $shell -NoProfile -File $comparator $temp
    if ($LASTEXITCODE -ne 0 -or ($output -join "`n") -notmatch 'seed=RUN\s+build=BUILD/1.2.1') {
        throw "Text output failed: $output"
    }
    $checks++
    $bad = Trace; $bad.build = 'OTHER'
    $path = Join-Path $temp 'race_trace_latest.json'
    [IO.File]::WriteAllText($path, (ConvertTo-Json $bad -Depth 10))
    $output = & $shell -NoProfile -File $comparator $path (Join-Path $temp 'race_trace_middle.json')
    if ($LASTEXITCODE -ne 1 -or ($output -join "`n") -notmatch 'INCOMPATIBLE_TRACE.*build.*OTHER.*BUILD/1.2.1') {
        throw "Text rejection lost diagnostics: $output"
    }
    $checks++
    Write-Host "PASS: $checks trace comparison checks"
} finally {
    # Only remove the unique test directory created above.
    Remove-Item -LiteralPath $temp -Recurse -Force
}
