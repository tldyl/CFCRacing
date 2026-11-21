using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.Random;

namespace Sts2RacingMod.Sts2RacingMod.Seeding;

/// <summary>
/// 统一的随机种子派生。
///
/// 所有 RNG 都从 (run seed, purpose, scope, ordinals) 派生，不再用「seed + 计数器 × 常数」拼种子：
///   * purpose 负责域分离，不同用途之间必然不同，新增用途不需要再挑一个新常数；
///   * scope 放房间/楼层这类作用域标识；
///   * ordinals 放该作用域内的序号，多个维度分开传，避免「两个计数器相加」产生重复种子
///     （原来的 (monsterKilled + cardRngIndex) 会让本房间第 2 次与下房间第 1 次撞成同一个种子）。
///
/// 派生是纯函数（splitmix64 finalizer），跨平台/跨运行一致，且不依赖游戏内部的 MegaRandom 实现。
/// </summary>
public static class RngSeeds {
    private const ulong Golden = 0x9E3779B97F4A7C15UL;
    private const ulong FnvOffsetBasis = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    private static readonly ConcurrentDictionary<string, ulong> IdHashes = new(StringComparer.Ordinal);

    /// <summary>派生一个种子值。</summary>
    public static ulong Derive(ulong rootSeed, string purpose, string? scope = null, params long[] ordinals) {
        ulong hash = Mix(rootSeed ^ HashId(purpose));
        if (!string.IsNullOrEmpty(scope)) {
            // scope 里带楼层，数量随局数增长，不放进缓存，直接算。
            hash = Mix(hash ^ HashUncached(scope));
        }
        for (int i = 0; i < ordinals.Length; i++) {
            // 乘 golden ratio 再异或位置索引：既打散相邻序号，也让不同长度的序号序列不会撞车。
            hash = Mix(hash ^ ((ulong) ordinals[i] * Golden ^ (ulong) (i + 1)));
        }
        return Mix(hash);
    }

    /// <summary>派生一个新的 <see cref="Rng"/> 实例。每个消费者必须各自持有独立实例，不要共享。</summary>
    public static Rng New(ulong rootSeed, string purpose, string? scope = null, params long[] ordinals) {
        ulong seed = Derive(rootSeed, purpose, scope, ordinals);
        // 轨迹记录是旁路：内部吞掉全部异常，不会影响派生本身。
        RaceTrace.Record(purpose, scope, ordinals, seed);
        return new Rng(seed);
    }

    /// <summary>splitmix64 的 finalizer。</summary>
    internal static ulong Mix(ulong x) {
        x += Golden;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    /// <summary>FNV-1a 64，用于把 purpose/scope 字符串稳定地变换成哈希值（不能用 string.GetHashCode）。</summary>
    private static ulong HashId(string value) {
        return IdHashes.GetOrAdd(value, static text => HashUncached(text));
    }

    private static ulong HashUncached(string value) {
        ulong hash = FnvOffsetBasis;
        foreach (char c in value) {
            hash ^= c;
            hash *= FnvPrime;
        }
        return hash;
    }
}
