using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>
/// 观测 Seedline 的随机采样，喂给本 mod 的轨迹落盘。
///
/// Seedline 的所有随机值最终都走 <c>AddressRandom.Sample(seed, address, attempt)</c>，
/// 而 <c>address.Key</c> 是 JSON 数组（<c>["purpose","scope...",ordinal]</c>），
/// 正好能映射回轨迹的 purpose/scope/ordinals 三个字段，现有比对脚本可以直接复用。
///
/// 这里用 Harmony 反射挂 Postfix，不编译期依赖 Seedline.dll（它是可选 mod），
/// 并且在热路径上先做便宜的字符串判断再决定是否记录：战斗内的高频采样
/// （shuffle key / card key / card occurrence 之类）默认只留少量样本，
/// 否则一局会从几百条涨到几万条。
/// </summary>
public static class SeedlineTrace {
    private const string SeedlineAssembly = "Seedline";
    private const string AddressRandomTypeName = "Seedline.AddressRandom";
    /// <summary>非白名单 purpose 的每局记录上限（只留"有这件事"的证据，不刷爆存档）。</summary>
    private const int PerPurposeLimit = 50;

    /// <summary>决策层 purpose：跨路线可比对的点，全记。</summary>
    private static readonly HashSet<string> DecisionPurposes = new(StringComparer.Ordinal) {
        "card triple", "card rarity", "card identity", "card offer", "event card", "potion card generation",
        "relic identity", "relic rarity", "relic allocation", "relic order", "replacement rarity",
        "potion identity", "potion rarity", "potion drop",
        "room type", "Rare threshold", "condition selection",
        "chest", "chest gold", "gold reward",
        "shop", "shop card", "shop card rarity", "shop card identity",
        "Courier card identity", "Courier card rarity", "base price", "sale slot",
        "combat", "event combat", "permanent card identity"
    };

    private static Type? addressRandomType;
    private static bool attached;
    private static PropertyInfo? keyProperty;
    private static Type? keyPropertyOwner;
    private static readonly Dictionary<string, int> PurposeCounts = new(StringComparer.Ordinal);

    /// <summary>Seedline 的 <c>AddressRandom</c> 类型；没装 Seedline 时为 null。</summary>
    internal static Type? AddressRandomType() {
        if (addressRandomType != null) {
            return addressRandomType;
        }
        // 优先走游戏自己的 mod 列表：它能区分「没装」「装了但加载失败/被禁用」
        try {
            foreach (Mod mod in ModManager.Mods) {
                foreach (Assembly assembly in mod.assemblies) {
                    Type? type = assembly.GetType(AddressRandomTypeName);
                    if (type != null) {
                        addressRandomType = type;
                        return type;
                    }
                }
            }
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 遍历 mod 程序集失败：{e.Message}");
        }
        // 兜底：已加载程序集
        try {
            Assembly? assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, SeedlineAssembly, StringComparison.Ordinal));
            addressRandomType = assembly?.GetType(AddressRandomTypeName);
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 查找 Seedline 程序集失败：{e.Message}");
        }
        return addressRandomType;
    }

    /// <summary>
    /// 输出一次探测结果。主机菜单就绪时调用，让玩家/赛事方一眼看出是
    /// 「没装 Seedline」还是「装了但没加载成功」还是「加载了但类型对不上」。
    /// </summary>
    public static void ReportStatus() {
        try {
            Mod? seedline = ModManager.Mods.FirstOrDefault(m =>
                string.Equals(m.manifest?.id, SeedlineAssembly, StringComparison.OrdinalIgnoreCase) ||
                m.assemblies.Any(a => string.Equals(a.GetName().Name, SeedlineAssembly, StringComparison.Ordinal)));
            if (seedline == null) {
                Log.Info($"[CFCRacingMod] 未检测到 Seedline。当前 mod 列表：{DescribeMods()}");
                return;
            }
            Type? type = AddressRandomType();
            if (type == null) {
                Log.Warn($"[CFCRacingMod] 发现 Seedline（state={seedline.state}，程序集 {seedline.assemblies.Count} 个）" +
                         $"但找不到 Seedline.AddressRandom；若 state 不是 Loaded，请看 Seedline 自己的报错。mod 列表：{DescribeMods()}");
                return;
            }
            MethodInfo? sample = AccessTools.Method(type, "Sample");
            Log.Info($"[CFCRacingMod] 检测到 Seedline {(seedline.version?.ToString() ?? "?")}（state={seedline.state}），" +
                     $"AddressRandom.Sample {(sample != null ? "已找到" : "未找到")}。");
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 探测 Seedline 失败：{e.Message}");
        }
    }

    private static string DescribeMods() {
        try {
            return string.Join(", ", ModManager.Mods
                .Select(m => $"{m.manifest?.id ?? "?"}({m.state})")
                .OrderBy(text => text, StringComparer.OrdinalIgnoreCase));
        } catch {
            return "?";
        }
    }

    /// <summary>
    /// 挂上采样观测。Seedline 可能比本 mod 晚初始化，所以允许重复调用（已挂上就直接返回）。
    /// </summary>
    public static bool TryAttach(Harmony harmony) {
        if (attached) {
            return true;
        }
        Type? type = AddressRandomType();
        if (type == null) {
            return false;
        }
        MethodInfo? sample = AccessTools.Method(type, "Sample");
        if (sample == null) {
            Log.Warn("[CFCRacingMod] 找不到 Seedline.AddressRandom.Sample，轨迹观测不可用。");
            return false;
        }
        try {
            harmony.Patch(sample, postfix: new HarmonyMethod(AccessTools.Method(typeof(SeedlineTrace), nameof(Postfix))));
            attached = true;
            Log.Info("[CFCRacingMod] 已接入 Seedline 随机采样观测，随机轨迹继续记录。");
            return true;
        } catch (Exception e) {
            Log.Warn($"[CFCRacingMod] 挂载 Seedline 观测失败：{e.Message}");
            return false;
        }
    }

    /// <summary>每局开始清空限流计数。</summary>
    public static void ResetCounters() {
        PurposeCounts.Clear();
    }

    /// <summary>恢复本局已经用掉的采样额度，读档不能重新获得每 purpose 的 50 条额度。</summary>
    public static void RestoreCounters() {
        ResetCounters();
        foreach (var entry in RaceTrace.Snapshot) {
            if (!DecisionPurposes.Contains(entry.purpose) &&
                TryGetPurpose(entry.scope, out string purpose) && purpose == entry.purpose) {
                PurposeCounts.TryGetValue(purpose, out int count);
                PurposeCounts[purpose] = count + 1;
            }
        }
    }

    /// <summary>
    /// <c>AddressRandom.Sample</c> 的 Postfix。
    /// 用 <c>__args</c> 取参数，避免编译期引用 Seedline 的 internal 类型。
    /// </summary>
    private static void Postfix(object[] __args, ulong __result) {
        if (!RaceTrace.IsRecording || __args is not {Length: >= 3} || __args[1] is not { } address) {
            return;
        }
        long attempt = __args[2] is long value ? value : 0L;
        string? key = GetKey(address);
        if (key == null || !TryGetPurpose(key, out string purpose) || !ShouldRecord(purpose)) {
            return;
        }
        RaceTrace.RecordSeedline(purpose, key, attempt, __result);
    }

    private static bool ShouldRecord(string purpose) {
        if (DecisionPurposes.Contains(purpose)) {
            return true;
        }
        PurposeCounts.TryGetValue(purpose, out int count);
        if (count >= PerPurposeLimit) {
            return false;
        }
        PurposeCounts[purpose] = count + 1;
        return true;
    }

    /// <summary>address.Key 的取值器（按类型缓存，热路径上每次采样都会用到）。</summary>
    private static string? GetKey(object address) {
        Type owner = address.GetType();
        if (keyProperty == null || keyPropertyOwner != owner) {
            keyProperty = owner.GetProperty("Key", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            keyPropertyOwner = owner;
        }
        return keyProperty?.GetValue(address) as string;
    }

    /// <summary>
    /// 从 <c>["purpose","a",1]</c> 里取出第一个元素。
    /// 先做便宜的字符串扫描；只有遇到转义（嵌套 JSON，战斗作用域就是这种）才退回完整解析。
    /// </summary>
    internal static bool TryGetPurpose(string key, out string purpose) {
        purpose = "";
        // 合法 key 一定形如 ["purpose",...]，首两个字符是 [ 和 "，末尾是 ]。
        if (key.Length < 4 || key[0] != '[' || key[1] != '"' || key[^1] != ']') {
            return false;
        }
        int end = key.IndexOf('"', 2);
        if (end <= 2) {
            return false;
        }
        string raw = key.Substring(2, end - 2);
        if (!raw.Contains('\\')) {
            purpose = raw;
            return purpose.Length > 0;
        }
        try {
            using JsonDocument document = JsonDocument.Parse(key);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0) {
                return false;
            }
            purpose = root[0].GetString() ?? "";
            return purpose.Length > 0;
        } catch {
            return false;
        }
    }

}
