using System.Reflection;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;

// Only external game/framework boundaries are stubbed. Trace lifecycle, models,
// key validation, sampler, recorder, serialization and file I/O are production code.
namespace MegaCrit.Sts2.Core.Runs {
    public sealed class RunManager {
        public static RunManager? Instance { get; set; }
        public RunState? State { get; set; } = new();
        public NetService NetService { get; } = new();
        public RunState? DebugOnlyGetState() => State;
        public void CleanUp() { }
    }
    public sealed class RunState {
        public int CurrentActIndex => 0;
        public int TotalFloor => 0;
        public Room? CurrentRoom => null;
        public RunRng Rng { get; } = new();
    }
    public sealed class RunRng { public string StringSeed { get; set; } = "SAME-SEED"; }
    public sealed class Room { public string RoomType => ""; }
}
namespace MegaCrit.Sts2.Core.Logging {
    public static class Log {
        public static List<string> Messages { get; } = [];
        public static void Warn(string message) => Messages.Add(message);
        public static void Info(string message) => Messages.Add(message);
    }
}
namespace MegaCrit.Sts2.Core.Modding {
    public sealed class ModManifest { public string? id; }
    public sealed class Mod {
        public ModManifest? manifest;
        public List<Assembly> assemblies = [];
        public string state = "Loaded";
        public Version? version;
    }
    public static class ModManager { public static List<Mod> Mods { get; } = []; }
}
namespace HarmonyLib {
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute { public HarmonyPatch(Type type, string method) { } }
    public sealed class Harmony { public void Patch(MethodInfo method, HarmonyMethod postfix) { } }
    public sealed class HarmonyMethod { public HarmonyMethod(MethodInfo? method) { } }
    public static class AccessTools {
        public static MethodInfo? Method(Type type, string name) => type.GetMethod(name,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
    }
}
namespace MegaCrit.Sts2.Core.Multiplayer.Game {
    public enum NetGameType { None, Singleplayer, Host, Client, Replay }
    public sealed class NetService { public NetGameType Type { get; set; } }
}
namespace MegaCrit.Sts2.Core.Entities.Relics { public enum RelicRarity { Common, Uncommon, Rare } }
namespace Godot {
    public static class ProjectSettings { public static string GlobalizePath(string path) => path; }
}
namespace STS2RitsuLib.Utils.Persistence {
    public enum SaveScope { Profile }
    public sealed class ProfileManager {
        public static string Root = "";
        public static ProfileManager Instance { get; } = new();
        private int profile = 1;
        public event Action<int, int>? ProfileChanged;
        public string GetFilePath(string filename, SaveScope scope, string modId) => Path.Combine(Root, modId, profile.ToString(), filename);
        public void Switch(int next) { int old = profile; profile = next; ProfileChanged?.Invoke(old, next); }
    }
}
namespace STS2RitsuLib {
    public readonly record struct RunStartedEvent(RunState RunState, bool IsMultiplayer, bool IsDaily, DateTimeOffset OccurredAtUtc);
    public readonly record struct RunSavingEvent;
    public static class RitsuLibFramework {
        private static readonly Dictionary<Type, Delegate> Handlers = [];
        public static void SubscribeLifecycle<T>(Action<T> handler) => Handlers[typeof(T)] = handler;
        public static void Publish<T>(T evt) => ((Action<T>)Handlers[typeof(T)])(evt);
    }
}
namespace Sts2RacingMod.Sts2RacingMod {
    public partial class CFCRacingMod {
        public static readonly TestRunSave RunSave = new();
        public static readonly TestConfigStore ConfigSave = new();
        public static readonly RaceConfigSave Config = new();
        public const string ConfigSaveKey = "ConfigSave";
        public static HarmonyLib.Harmony Harmony { get; } = new();
    }
    public sealed class TestRunSave {
        private readonly Dictionary<RunState, RaceRunSave> saves = [];
        public RaceRunSave Get(RunState state) {
            if (!saves.ContainsKey(state)) saves[state] = new();
            return saves[state];
        }
        public void Set(RunState state, RaceRunSave save) => saves[state] = save;
        public void Modify(RunState state, Action<RaceRunSave> action) => action(Get(state));
    }
    public sealed class TestConfigStore {
        public T Get<T>(string key) => (T)(object)CFCRacingMod.Config;
    }
}
namespace Sts2RacingMod.Sts2RacingMod.Seeding {
    public static class EnvironmentSnapshot {
        public const string GameBuild = "BUILD", ModVersion = "VERSION";
    }
    public static class Determinism { public static void Refresh() { } }
}
