# 战斗时序验证

用于验证通用设置中的「统一战斗时序」（默认开启）。

## 使用

需要 Windows、PowerShell 7、.NET 9、Python 3.11+、STS2 和 RitsuLib。工具在隔离目录运行实际 mod，不改动已安装的游戏或存档。

```powershell
# 快速验证；第二条需要安装 Seedline
./tests/timing/run.ps1 -Smoke
./tests/timing/run.ps1 -Smoke -WithSeedline
# 完整测试，覆盖 60 / 144 / 500 帧率上限
./tests/timing/run.ps1
python tests/timing/analyze.py <结果目录> --smoke
python -m unittest discover -s tests/timing -p test_analyze.py
```

可用 `-GameDir` 指定游戏目录。结果默认保存到 `.godot/timing-tests`；分析完整测试时去掉 `--smoke`。

## 结果

既有完整测试中，60 与 500 帧率上限之间的平均耗时差如下（毫秒，每组 3 次）。

| 场景 | 关闭 | 开启 |
| --- | ---: | ---: |
| AxebotsNormal | 196.01 | 7.54 |
| 连续出牌、洗牌、抽牌、消耗 | 254.40 | 24.99 |

精简后的工具重新通过了有／无 Seedline 各 12 次战斗验证、各 28 项边界检查，以及 4 项分析器测试。各测试配置内，开关前后的战斗状态和随机轨迹一致。构建无错误，保留 109 条已有警告。

500 是设置上限，实测未达到；Seedline 仅验证了 60 上限。此功能减小跨帧率差异，不保证每个帧率下都更快。
