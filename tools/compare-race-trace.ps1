<#
.SYNOPSIS
    比对两份 Slay the Spire 2「猫粮杯竞速比赛专用mod」的随机轨迹（race_trace_*.json）。

.DESCRIPTION
    轨迹文件由 mod 在每局游戏的每个关键随机派生点自动记录，每条内容为
    (purpose, scope, ordinals, seed)。本脚本按 purpose 分组、按 (scope, ordinals)
    配对比较 seed，用来回答一个问题：两名选手在同一决策点上，随机序列是否真的相同。

    判定口径：
      SEED_MISMATCH  —— (scope, ordinals) 相同但 seed 不同。说明派生输入不同
                        （run seed 不同 / 游戏或 mod 版本不同 / 代码路径不同），
                        这是真正需要排查的分叉。
      ONLY_LEFT/RIGHT—— 某个 (scope, ordinals) 只在一方出现。通常是路线不同
                        （一方多打了一场战斗、多进了一个事件），不算歪种。
      IDENTICAL      —— 全部配对且 seed 相同。

.PARAMETER Left
    左侧轨迹文件；也可以传一个目录，此时自动取该目录下最新的两份。

.PARAMETER Right
    右侧轨迹文件。Left 传目录时可省略。

.PARAMETER Purpose
    只比较指定的 purpose（例如 card.reward、combat.MonsterAi）。

.PARAMETER Strict
    严格模式：只有一方出现的条目也算失败。

.PARAMETER Json
    以 JSON 输出结果（便于批量/二次处理）。

.EXAMPLE
    .\compare-race-trace.ps1 .\race_trace_A.json .\race_trace_B.json

.EXAMPLE
    .\compare-race-trace.ps1 'C:\path\to\profile' -Purpose card.reward

.EXAMPLE
    .\compare-race-trace.ps1 A.json B.json -Strict
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [string]$Left,

    [Parameter(Position = 1)]
    [string]$Right,

    [string]$Purpose,

    [switch]$Strict,

    [switch]$Json
)

$ErrorActionPreference = 'Stop'

function Read-Trace {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) {
        throw "找不到文件: $Path"
    }
    $raw = Get-Content -Raw -LiteralPath $Path -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) {
        throw "文件为空: $Path"
    }
    $trace = $raw | ConvertFrom-Json
    if ($null -eq $trace.entries) {
        throw "不是有效的轨迹文件（缺少 entries）: $Path"
    }
    return $trace
}

function Build-Map {
    param($Trace, [string]$PurposeFilter)
    $map = @{}
    $duplicates = 0
    foreach ($e in $Trace.entries) {
        if ($PurposeFilter -and $e.purpose -ne $PurposeFilter) {
            continue
        }
        if (-not $map.ContainsKey($e.purpose)) {
            $map[$e.purpose] = @{}
        }
        $bucket = $map[$e.purpose]
        $key = "$($e.scope)#$($e.ordinals)"
        if ($bucket.ContainsKey($key)) {
            $duplicates++
            $key = "$key~$duplicates"
        }
        $bucket[$key] = $e
    }
    return @{ Map = $map; Duplicates = $duplicates }
}

# ---- 解析输入 ----
if (-not $Right) {
    if (-not (Test-Path -LiteralPath $Left -PathType Container)) {
        throw "只给了一个参数时必须传目录（自动取最新两份轨迹），或同时给两个文件。"
    }
    $files = Get-ChildItem -LiteralPath $Left -Filter 'race_trace_*.json' |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 2
    if ($files.Count -lt 2) {
        throw "目录里找不到两份 race_trace_*.json: $Left"
    }
    $leftPath = $files[0].FullName
    $rightPath = $files[1].FullName
} else {
    foreach ($candidate in @($Left, $Right)) {
        if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            throw "找不到文件: $candidate"
        }
    }
    $leftPath = (Resolve-Path -LiteralPath $Left).Path
    $rightPath = (Resolve-Path -LiteralPath $Right).Path
}

$leftTrace = Read-Trace -Path $leftPath
$rightTrace = Read-Trace -Path $rightPath
$leftBuilt = Build-Map -Trace $leftTrace -PurposeFilter $Purpose
$rightBuilt = Build-Map -Trace $rightTrace -PurposeFilter $Purpose

# ---- 比较 ----
$same = 0
$seedMismatch = New-Object System.Collections.Generic.List[object]
$onlyLeft = New-Object System.Collections.Generic.List[object]
$onlyRight = New-Object System.Collections.Generic.List[object]

$purposes = @(@($leftBuilt.Map.Keys) + @($rightBuilt.Map.Keys) | Sort-Object -Unique)
foreach ($p in $purposes) {
    $lb = $leftBuilt.Map[$p]
    $rb = $rightBuilt.Map[$p]

    if ($null -eq $lb) {
        foreach ($k in $rb.Keys) {
            $onlyRight.Add([pscustomobject]@{ purpose = $p; key = $k; entry = $rb[$k] })
        }
        continue
    }
    if ($null -eq $rb) {
        foreach ($k in $lb.Keys) {
            $onlyLeft.Add([pscustomobject]@{ purpose = $p; key = $k; entry = $lb[$k] })
        }
        continue
    }

    foreach ($k in $lb.Keys) {
        if ($rb.ContainsKey($k)) {
            if ($lb[$k].seed -eq $rb[$k].seed) {
                $same++
            } else {
                $seedMismatch.Add([pscustomobject]@{
                    purpose  = $p
                    scope    = $lb[$k].scope
                    ordinals = $lb[$k].ordinals
                    left     = $lb[$k].seed
                    right    = $rb[$k].seed
                })
            }
        } else {
            $onlyLeft.Add([pscustomobject]@{ purpose = $p; key = $k; entry = $lb[$k] })
        }
    }
    foreach ($k in $rb.Keys) {
        if (-not $lb.ContainsKey($k)) {
            $onlyRight.Add([pscustomobject]@{ purpose = $p; key = $k; entry = $rb[$k] })
        }
    }
}

$seedFail = $seedMismatch.Count -gt 0
$onlyFail = $Strict -and (($onlyLeft.Count + $onlyRight.Count) -gt 0)
$verdict = if ($seedFail) { 'FAIL_SEED_MISMATCH' }
           elseif ($onlyFail) { 'FAIL_STRICT_MISSING' }
           elseif (($onlyLeft.Count + $onlyRight.Count) -gt 0) { 'PASS_WITH_ROUTE_DIFF' }
           else { 'PASS' }

# ---- 输出 ----
if ($Json) {
    $result = [ordered]@{
        verdict      = $verdict
        left         = [ordered]@{
            path      = $leftPath
            seed      = $leftTrace.seed
            build     = $leftTrace.build
            entries   = @($leftTrace.entries).Count
            truncated = [bool]$leftTrace.truncated
        }
        right        = [ordered]@{
            path      = $rightPath
            seed      = $rightTrace.seed
            build     = $rightTrace.build
            entries   = @($rightTrace.entries).Count
            truncated = [bool]$rightTrace.truncated
        }
        identical    = $same
        # PS 5.1 的 ConvertTo-Json 不能直接处理 Generic.List，先转成数组。
        seedMismatch = $seedMismatch.ToArray()
        onlyLeft     = @($onlyLeft | ForEach-Object { "$($_.purpose)@$($_.key)" })
        onlyRight    = @($onlyRight | ForEach-Object { "$($_.purpose)@$($_.key)" })
    }
    $result | ConvertTo-Json -Depth 6
} else {
    Write-Host ''
    Write-Host '=== 文件 ===' -ForegroundColor Cyan
    Write-Host ("左: {0}" -f $leftPath)
    Write-Host ("    seed={0}  build={1}  条目={2}  truncated={3}" -f $leftTrace.seed, $leftTrace.build, $leftTrace.entries.Count, [bool]$leftTrace.truncated)
    Write-Host ("右: {0}" -f $rightPath)
    Write-Host ("    seed={0}  build={1}  条目={2}  truncated={3}" -f $rightTrace.seed, $rightTrace.build, $rightTrace.entries.Count, [bool]$rightTrace.truncated)
    if ($Purpose) {
        Write-Host ("过滤 purpose: {0}" -f $Purpose) -ForegroundColor DarkGray
    }

    Write-Host ''
    Write-Host '=== 结果 ===' -ForegroundColor Cyan
    Write-Host ("一致条目      : {0}" -f $same)
    Write-Host ("seed 不一致   : {0}" -f $seedMismatch.Count) -ForegroundColor $(if ($seedFail) { 'Red' } else { 'Gray' })
    Write-Host ("仅左侧有      : {0}" -f $onlyLeft.Count) -ForegroundColor Gray
    Write-Host ("仅右侧有      : {0}" -f $onlyRight.Count) -ForegroundColor Gray

    if ($seedMismatch.Count -gt 0) {
        Write-Host ''
        Write-Host '--- SEED_MISMATCH（同一决策点种子不同，需要排查）---' -ForegroundColor Red
        $shown = 0
        foreach ($m in $seedMismatch) {
            if ($shown -ge 20) {
                Write-Host ("... 其余 {0} 条省略" -f ($seedMismatch.Count - $shown)) -ForegroundColor DarkGray
                break
            }
            Write-Host ("[{0}] scope={1} ordinals={2}" -f $m.purpose, $m.scope, $m.ordinals)
            Write-Host ("     左 {0}   右 {1}" -f $m.left, $m.right) -ForegroundColor DarkYellow
            $shown++
        }
    }

    if ($onlyLeft.Count + $onlyRight.Count -gt 0) {
        Write-Host ''
        Write-Host '--- 只在一方出现（通常是路线不同，正常）---' -ForegroundColor Yellow
        $groups = @{}
        foreach ($x in $onlyLeft) { $k = "L|$($x.purpose)"; if (-not $groups.ContainsKey($k)) { $groups[$k] = 0 }; $groups[$k]++ }
        foreach ($x in $onlyRight) { $k = "R|$($x.purpose)"; if (-not $groups.ContainsKey($k)) { $groups[$k] = 0 }; $groups[$k]++ }
        foreach ($k in ($groups.Keys | Sort-Object)) {
            $side = if ($k.StartsWith('L|')) { '左' } else { '右' }
            Write-Host ("  {0}侧  {1}: {2} 条" -f $side, $k.Substring(2), $groups[$k])
        }
    }

    if ($leftBuilt.Duplicates -gt 0 -or $rightBuilt.Duplicates -gt 0) {
        Write-Host ''
        Write-Host ("注意: 存在重复的 (purpose, scope, ordinals) 键（左 {0} / 右 {1}），已加后缀区分。" -f $leftBuilt.Duplicates, $rightBuilt.Duplicates) -ForegroundColor DarkYellow
    }

    Write-Host ''
    Write-Host '=== 判定 ===' -ForegroundColor Cyan
    switch ($verdict) {
        'PASS' { Write-Host '一致：两条轨迹在所有决策点上完全相同。' -ForegroundColor Green }
        'PASS_WITH_ROUTE_DIFF' { Write-Host '一致（路线不同）：没有发现种子分叉，差异只来自路线选择。' -ForegroundColor Green }
        'FAIL_SEED_MISMATCH' { Write-Host '不一致：存在同一决策点种子不同的情况，需要排查。' -ForegroundColor Red }
        'FAIL_STRICT_MISSING' { Write-Host '严格模式失败：存在只在一方出现的条目。' -ForegroundColor Red }
    }
    if ($leftTrace.seed -ne $rightTrace.seed) {
        Write-Host '提示: 两份文件的 run seed 不同，比对结果没有意义（不是同种子开局）。' -ForegroundColor Red
    }
    if ($leftTrace.build -ne $rightTrace.build) {
        Write-Host '提示: 两份文件的 build 不同（游戏或 mod 版本不一致），先统一环境再比。' -ForegroundColor Red
    }
    Write-Host ''
}

if ($seedFail -or $onlyFail) {
    exit 1
}
exit 0
