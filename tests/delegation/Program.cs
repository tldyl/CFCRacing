using System.Text.Json;
using MegaCrit.Sts2.Core.Modding;
using Sts2RacingMod.Sts2RacingMod.Saves;
using Sts2RacingMod.Sts2RacingMod.Seeding;

Check(false);
var seedline = new Mod { manifest = new() { id = "Seedline" } };
ModManager.Mods.Add(seedline);
foreach (var state in Enum.GetValues<ModLoadState>()) {
    seedline.state = state;
    Check(state == ModLoadState.Loaded);
}

// Recheck when Seedline finishes loading after CFC's initializer.
seedline.state = ModLoadState.None;
Check(false);
seedline.state = ModLoadState.Loaded;
Check(true);
seedline.manifest!.id = "seedline";
Check(true);
seedline.manifest.id = "OtherMod";
Check(false);
seedline.manifest = null;
Check(false);

// Existing config files may still contain either value of the removed switch.
foreach (string value in new[] { "true", "false" }) {
    var config = JsonSerializer.Deserialize<RaceConfigSave>(
        $$"""{"delegateDeterminismToSeedline":{{value}},"enableRngTrace":false}""")!;
    if (config.enableRngTrace || !config.normalizeFpsTiming
        || JsonSerializer.Serialize(config).Contains("delegateDeterminismToSeedline")) {
        throw new Exception("Legacy config was not loaded cleanly");
    }
}
Console.WriteLine("PASS: delegation states, late loading, and legacy configs");

static void Check(bool expected) {
    Determinism.Refresh();
    if (Determinism.Delegated != expected || Determinism.SeedlineDetected != expected) {
        throw new Exception($"Expected delegation={expected}");
    }
}

// Minimal game boundary for running the production decision code without Godot.
namespace MegaCrit.Sts2.Core.Modding {
    public enum ModLoadState { None, Loaded, Failed, Disabled, DisabledDuplicate, AddedAtRuntime }
    public sealed class ModManifest { public string? id; }
    public sealed class Mod { public ModLoadState state; public ModManifest? manifest; }
    public static class ModManager { public static List<Mod> Mods { get; } = []; }
}

namespace MegaCrit.Sts2.Core.Logging {
    public static class Log { public static void Info(string message) { } }
}
