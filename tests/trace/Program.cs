using System.Text.Json;
using Sts2RacingMod.Sts2RacingMod.Saves;
using Sts2RacingMod.Sts2RacingMod.Seeding;

RaceTraceSave? saved = null;
RaceTrace.Writer = (_, snapshot) => saved = JsonSerializer.Deserialize<RaceTraceSave>(JsonSerializer.Serialize(snapshot));
RaceTrace.Begin("test", "RUN", true);
string prefix = "[\"combat routing\",\"" + new string('x', 260);
string[] addresses = [prefix + "\",0]", prefix + "\",1]", "[\"combat routing\",\"" + new string('中', 4096) + "\"]"];
for (int i = 0; i < addresses.Length; i++) {
    RaceTrace.RecordSeedline("combat routing", addresses[i], 0, (ulong)i);
}
RaceTrace.Flush();
Check(saved is { truncated: false } && saved.entries.Select(e => e.scope).SequenceEqual(addresses),
    "Full distinct addresses must survive recording and JSON serialization");

for (int i = addresses.Length; i < 20000; i++) {
    RaceTrace.RecordSeedline("combat routing", "short", i, (ulong)i);
}
RaceTrace.Flush();
Check(saved is { truncated: false, entries.Count: 20000 }, "Exactly 20,000 entries fit");
RaceTrace.RecordSeedline("combat routing", "overflow", 20000, 0);
RaceTrace.Flush();
Check(saved is { truncated: true, entries.Count: 20000 } && saved.entries[0].scope == addresses[0]
    && saved.entries[^1].ordinals == "19999", "Overflow must set truncated without replacing entries");
RaceTrace.Begin("next", "RUN", true);
RaceTrace.RecordSeedline("combat routing", addresses[0], 0, 0);
RaceTrace.Flush();
Check(saved is { truncated: false, entries.Count: 1 }, "New run must reset the cap");
Console.WriteLine("PASS: full-address serialization and 20,000-entry cap");

static void Check(bool condition, string message) {
    if (!condition) throw new Exception(message);
}

// Minimal game boundary; the recorder and save model above are production sources.
namespace MegaCrit.Sts2.Core.Runs {
    public sealed class RunManager {
        public static RunManager? Instance => null;
        public RunState? DebugOnlyGetState() => null;
    }
    public sealed class RunState {
        public int CurrentActIndex => 0;
        public int TotalFloor => 0;
        public Room? CurrentRoom => null;
    }
    public sealed class Room { public string RoomType => ""; }
}
namespace MegaCrit.Sts2.Core.Logging {
    public static class Log { public static void Warn(string message) { } }
}
