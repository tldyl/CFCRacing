using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;
using STS2RitsuLib.Utils.Persistence;
using Sts2RacingMod.Sts2RacingMod;
using Sts2RacingMod.Sts2RacingMod.Patches;
using Sts2RacingMod.Sts2RacingMod.Saves;
using Sts2RacingMod.Sts2RacingMod.Seeding;

string root = Path.Combine(Path.GetTempPath(), "cfc-recorder-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
ProfileManager.Root = root;
typeof(CFCRacingMod).GetMethod("InitializeTraceLifecycle", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
int checks = 0;
try {
    RunState runA = Start();
    string keyA = Key(runA), pathA = TracePath(keyA);
    Check(File.Exists(pathA) && Read(keyA).entries.Count == 0, "Enabled start persists a resumable identity");
    string prefix = "[\"combat routing\",\"" + new string('x', 260);
    string[] addresses = [prefix + "\",0]", prefix + "\",1]", "[\"combat routing\",\"" + new string('中', 4096) + "\"]"];
    foreach (string address in addresses) RaceTrace.RecordSeedline("combat routing", address, 0, 10);
    RitsuLibFramework.Publish(new RunSavingEvent());
    byte[] prefixBytes = File.ReadAllBytes(pathA);
    string[] prefixEntries = EntryJson(keyA);
    Check(Read(keyA).entries.Select(e => e.scope).SequenceEqual(addresses), "Full distinct addresses survive real file I/O");
    string savedRunA = JsonSerializer.Serialize(CFCRacingMod.RunSave.Get(runA));
    RaceTraceLifecyclePatch.Leave.Prefix();
    RaceTrace.Record("menu", "", [], 0);
    Check(RaceTrace.CurrentKey == "" && RaceTrace.Snapshot.Count == 0, "Cleanup unbinds before menu sampling");
    runA = Reload(savedRunA);
    Check(RaceTrace.CurrentKey == keyA && File.ReadAllBytes(pathA).SequenceEqual(prefixBytes), "Resume reads without rewriting prefix bytes");
    RaceTrace.Record("continued", "", [], 11);
    CFCRacingMod.FinishTrace();
    Check(Read(keyA).entries.Select(e => e.seq).SequenceEqual(Enumerable.Range(0, 4)), "Resume continues contiguous seq numbering");
    Check(EntryJson(keyA).Take(3).SequenceEqual(prefixEntries), "Append preserves every prefix entry's JSON");
    Check(RaceTrace.CurrentKey == "" && RaceTrace.Writer == null, "Finishing immediately unbinds the completed trace");
    Check(Log.Messages[^1].Contains($"race_trace_{keyA}.json"), "Finish logs the captured key after unbinding");
    byte[] completedBytes = File.ReadAllBytes(pathA);
    int completedLogs = Log.Messages.Count;
    CFCRacingMod.SetTraceEnabled(CFCRacingMod.Config, false);
    RaceTrace.Record("end-screen", "", [], 0);
    CFCRacingMod.SetTraceEnabled(CFCRacingMod.Config, true);
    CFCRacingMod.FinishTrace();
    RaceTraceLifecyclePatch.Leave.Prefix();
    Check(File.ReadAllBytes(pathA).SequenceEqual(completedBytes) && !Read(keyA).truncated,
        "End-screen toggles, sampling, repeated finish and cleanup cannot truncate or rewrite a completed run");
    Check(Log.Messages.Count == completedLogs, "Repeated finish does not claim another write");

    // A same-session reload must observe new disk content, not a registration cache.
    RaceTraceSave edited = Read(keyA);
    edited.entries.Add(new RaceTraceEntry { seq = 4, purpose = "disk-change", seed = "0x0000000000000001" });
    File.WriteAllText(pathA, JsonSerializer.Serialize(edited));
    runA = Reload(savedRunA);
    Check(RaceTrace.Snapshot.Count == 5 && RaceTrace.Snapshot[^1].purpose == "disk-change", "Reload reads disk, not stale registered data");
    File.WriteAllText(pathA, "{");
    Resume(runA, keyA);
    RaceTrace.Flush();
    Check(RaceTrace.CurrentKey == "" && File.ReadAllText(pathA) == "{", "Resume cannot flush stale memory over an invalid disk file");
    File.WriteAllText(pathA, JsonSerializer.Serialize(edited));
    Resume(runA, keyA);
    RaceTraceLifecyclePatch.Leave.Prefix();
    RunState runB = Start();
    string keyB = Key(runB);
    RaceTrace.Record("other-run", "", [], 2);
    RaceTraceLifecyclePatch.Leave.Prefix();
    byte[] savedB = File.ReadAllBytes(TracePath(keyB));
    runA = Reload(savedRunA);
    RaceTrace.Record("after-switch", "", [], 3);
    RaceTraceLifecyclePatch.Leave.Prefix();
    Check(keyA != keyB && File.ReadAllBytes(TracePath(keyB)).SequenceEqual(savedB) && Read(keyA).entries.Count == 6,
        "Two runs with the same seed retain independent keys and prefixes");
    Console.WriteLine("PASS: start/save/cleanup/reload, disk freshness, full addresses, and same-seed isolation");

    string badKey = "rejected";
    RaceTraceSave Valid() => new() { startTime = badKey, seed = "SAME-SEED", build = "BUILD/VERSION" };
    var invalidFiles = new List<string?> { null, "", "{", "null", "[]", "{}",
        "{\"seed\":\"SAME-SEED\",\"startTime\":\"rejected\",\"build\":\"BUILD/VERSION\"}",
        "{\"seed\":\"SAME-SEED\",\"startTime\":\"rejected\",\"build\":\"BUILD/VERSION\",\"truncated\":false,\"entries\":[{}]}" };
    foreach (Action<RaceTraceSave> invalidate in new Action<RaceTraceSave>[] {
        s => s.startTime = keyA, s => s.seed = "WRONG", s => s.build = "OTHER",
        s => s.entries = null!, s => s.entries = [null!], s => s.entries = [new() { seq = 1 }],
        s => s.entries = [new() { seq = 0 }, new() { seq = 0 }],
        s => s.entries = Enumerable.Range(0, 20001).Select(i => new RaceTraceEntry { seq = i }).ToList()
    }) {
        RaceTraceSave invalid = Valid();
        invalidate(invalid);
        invalidFiles.Add(JsonSerializer.Serialize(invalid));
    }
    RaceTraceEntry ValidEntry() => new() { seq = 0, purpose = "card.reward", seed = "0x0000000000000001" };
    foreach (Action<RaceTraceEntry> invalidate in new Action<RaceTraceEntry>[] {
        e => e.purpose = null!, e => e.purpose = "", e => e.purpose = " ", e => e.scope = null!,
        e => e.ordinals = null!, e => e.ordinals = "1#2", e => e.ordinals = "1\n", e => e.ordinals = "\u0660",
        e => e.seed = null!, e => e.seed = "not-a-seed", e => e.seed += "\n"
    }) {
        RaceTraceSave invalid = Valid();
        invalid.entries = [ValidEntry()];
        invalidate(invalid.entries[0]);
        invalidFiles.Add(JsonSerializer.Serialize(invalid));
    }
    foreach (string field in new[] { "purpose", "scope", "ordinals", "seed" }) {
        RaceTraceSave invalid = Valid();
        invalid.entries = [ValidEntry()];
        JsonObject json = JsonSerializer.SerializeToNode(invalid)!.AsObject();
        json["entries"]![0]!.AsObject().Remove(field);
        invalidFiles.Add(json.ToJsonString());
        json["entries"]![0]![field] = 123;
        invalidFiles.Add(json.ToJsonString());
    }
    foreach (bool enabled in new[] { true, false }) {
        CFCRacingMod.Config.enableRngTrace = enabled;
        foreach (string? invalid in invalidFiles) {
            string path = TracePath(badKey);
            if (invalid == null) File.Delete(path); else File.WriteAllText(path, invalid);
            var before = DiskSnapshot();
            Resume(new RunState(), badKey);
            RaceTrace.Record("rejected-sample", "", [], 0);
            RitsuLibFramework.Publish(new RunSavingEvent());
            CFCRacingMod.FinishTrace();
            RaceTraceLifecyclePatch.Leave.Prefix();
            ProfileManager.Instance.Switch(2);
            RitsuLibFramework.Publish(new RunSavingEvent());
            ProfileManager.Instance.Switch(1);
            Check(RaceTrace.CurrentKey == "" && SameDisk(before), "Invalid resume must not create, rename, overwrite, or register any file");
        }
    }
    CFCRacingMod.Config.enableRngTrace = true;
    foreach (string? invalidKey in new[] { null, "", "../escape", "x/y", "x\\y", "x:y", "unicode中", new string('a', 81) }) {
        var before = DiskSnapshot();
        Resume(new RunState(), invalidKey!);
        RaceTraceLifecyclePatch.Leave.Prefix();
        Check(RaceTrace.CurrentKey == "" && SameDisk(before), "Untrusted keys cannot select or create a file");
    }
    File.Delete(TracePath(badKey));
    Console.WriteLine("PASS: missing/corrupt/mismatched/oversized file rejection and path validation without disk mutation");

    var beforeDisabled = DiskSnapshot();
    RunState disabled = Start(enabled: false);
    Check(Key(disabled) == "" && RaceTrace.CurrentKey == "", "Disabled start has no key or active binding");
    RaceTrace.Record("disabled", "", [], 0);
    RitsuLibFramework.Publish(new RunSavingEvent());
    int logsBefore = Log.Messages.Count;
    CFCRacingMod.FinishTrace();
    Check(Log.Messages.Count == logsBefore, "Disabled end does not log an empty trace filename");
    CFCRacingMod.SetTraceEnabled(CFCRacingMod.Config, true);
    RaceTrace.Record("enabled-mid-run", "", [], 0);
    Resume(disabled, Key(disabled));
    RaceTraceLifecyclePatch.Leave.Prefix();
    Check(SameDisk(beforeDisabled), "Disabled start then enable/reload cannot create a partial trace");

    RunState toggled = Start();
    string toggleKey = Key(toggled);
    RaceTrace.Record("before-disable", "", [], 0);
    CFCRacingMod.SetTraceEnabled(CFCRacingMod.Config, false);
    byte[] stoppedPrefix = File.ReadAllBytes(TracePath(toggleKey));
    Check(Read(toggleKey) is { truncated: true, entries.Count: 1 },
        "Disable preserves an explicitly truncated prefix in the JSON itself");
    RaceTrace.Record("gap", "", [], 0);
    CFCRacingMod.SetTraceEnabled(CFCRacingMod.Config, true);
    RaceTrace.Record("after-gap", "", [], 0);
    Resume(new RunState(), toggleKey); // An old save still has the original key.
    RaceTraceLifecyclePatch.Leave.Prefix();
    Check(RaceTrace.CurrentKey == "" && File.ReadAllBytes(TracePath(toggleKey)).SequenceEqual(stoppedPrefix), "Off/on and an older save cannot stitch a partial trace");

    RunState disabledLoad = Start();
    string disabledLoadKey = Key(disabledLoad);
    RaceTrace.Record("before-load", "", [], 0);
    RaceTraceLifecyclePatch.Leave.Prefix();
    RaceTraceSave disabledLoadPrefix = Read(disabledLoadKey);
    CFCRacingMod.Config.enableRngTrace = false;
    Resume(new RunState(), disabledLoadKey);
    disabledLoadPrefix.truncated = true;
    Check(RaceTrace.CurrentKey == "" && RaceTrace.Writer == null &&
        JsonSerializer.Serialize(Read(disabledLoadKey)) == JsonSerializer.Serialize(disabledLoadPrefix),
        "Disabled resume marks only the validated JSON's truncated flag without binding or losing its prefix");
    byte[] disabledLoadBytes = File.ReadAllBytes(TracePath(disabledLoadKey));
    // A submission contains only this JSON, with no companion files.
    string submission = Path.Combine(root, "submitted.json");
    File.Copy(TracePath(disabledLoadKey), submission);
    Check(JsonSerializer.Deserialize<RaceTraceSave>(File.ReadAllText(submission))!.truncated,
        "A file-only submission retains the incomplete-trace flag");
    CFCRacingMod.Config.enableRngTrace = true;
    Resume(new RunState(), disabledLoadKey);
    RaceTrace.Record("after-disabled-load", "", [], 0);
    Check(!RaceTrace.IsRecording, "An older save cannot resume sampling after a disabled load");
    RaceTraceLifecyclePatch.Leave.Prefix();
    Check(File.ReadAllBytes(TracePath(disabledLoadKey)).SequenceEqual(disabledLoadBytes),
        "Reloading with tracing enabled cannot append to the truncated prefix");
    Check(!Directory.EnumerateFiles(root, "*.stopped", SearchOption.AllDirectories).Any(), "Stopping never creates sidecar files");
    Console.WriteLine("PASS: completed-run sealing, self-contained truncation, disabled starts/resumes, and permanent gap rejection");

    foreach (bool disabledResume in new[] { false, true }) {
        RunState lockedRun = Start();
        string lockedKey = Key(lockedRun), lockedPath = TracePath(lockedKey);
        RaceTrace.Record("persisted-prefix", "", [], 0);
        RaceTrace.Flush();
        byte[] beforeLock = File.ReadAllBytes(lockedPath);
        if (disabledResume) RaceTraceLifecyclePatch.Leave.Prefix();
        else RaceTrace.Record("buffered-prefix", "", [], 1);
        using (FileStream locked = new(lockedPath, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            if (disabledResume) {
                CFCRacingMod.Config.enableRngTrace = false;
                Resume(new RunState(), lockedKey);
            } else CFCRacingMod.SetTraceEnabled(CFCRacingMod.Config, false);
            Check(RaceTrace.CurrentKey == "" && File.ReadAllBytes(lockedPath).SequenceEqual(beforeLock),
                "A failed stop write preserves disk bytes and unbinds recording");
            CFCRacingMod.Config.enableRngTrace = true;
            Resume(new RunState(), lockedKey);
            RaceTrace.Record("gap", "", [], 2);
            Check(!RaceTrace.IsRecording, "A pending stop prevents same-file resume while locked");
        }
        // A profile change must still retry against the captured original path.
        ProfileManager.Instance.Switch(2);
        ProfileManager.Instance.Switch(1);
        RaceTraceSave retried = Read(lockedKey);
        Check(retried.truncated && retried.entries.Count == (disabledResume ? 1 : 2),
            "Unlocked stop retry retains the full recorded prefix and marks it incomplete");
        Resume(new RunState(), lockedKey);
        RaceTrace.Record("after-gap", "", [], 3);
        RaceTraceLifecyclePatch.Leave.Prefix();
        Check(Read(lockedKey).entries.Count == retried.entries.Count, "A retried stop never stitches across the gap");
    }

    RunState pendingRun = Start();
    string pendingKey = Key(pendingRun), pendingPath = TracePath(pendingKey);
    RaceTrace.Record("original", "", [], 0);
    RaceTrace.Flush();
    RaceTraceSave changedDisk = Read(pendingKey);
    using (FileStream locked = new(pendingPath, FileMode.Open, FileAccess.Read, FileShare.Read)) {
        CFCRacingMod.SetTraceEnabled(CFCRacingMod.Config, false);
    }
    foreach (string? invalid in new string?[] { null, "{", "{}" }) {
        if (invalid == null) File.Delete(pendingPath); else File.WriteAllText(pendingPath, invalid);
        var beforeRetry = DiskSnapshot();
        RaceTrace.Flush();
        Check(SameDisk(beforeRetry), "Pending truncation retry cannot create or overwrite a missing/corrupt file");
    }
    changedDisk.entries[0].scope = "changed-on-disk";
    File.WriteAllText(pendingPath, JsonSerializer.Serialize(changedDisk));
    int retryLogs = Log.Messages.Count;
    CFCRacingMod.FinishTrace();
    Check(Read(pendingKey).truncated && Read(pendingKey).entries[0].scope == "changed-on-disk",
        "Retry marks newly read valid contents instead of overwriting them with a stale snapshot");
    Check(Log.Messages.Count == retryLogs, "Retrying an unbound file does not log a completed run or an empty key");
    Console.WriteLine("PASS: failed-stop retries, resume blocking, profile-safe paths, and fresh disk validation");

    RunState sampling = Start();
    string samplingKey = Key(sampling);
    for (int i = 0; i < 30; i++) Sample("combat routing", i);
    RaceTraceLifecyclePatch.Leave.Prefix();
    Resume(sampling, samplingKey);
    for (int i = 30; i < 90; i++) Sample("combat routing", i);
    Check(RaceTrace.Snapshot.Count == 50, "Per-purpose sample count restores across reload");
    for (int i = 0; i < 60; i++) Sample("card rarity", i);
    Check(RaceTrace.Snapshot.Count == 110, "Decision purposes remain unsampled");
    RaceTraceLifecyclePatch.Leave.Prefix();
    Resume(sampling, samplingKey);
    Sample("combat routing", 90);
    Sample("another purpose", 0);
    Check(RaceTrace.Snapshot.Count == 111, "Exhausted and unused purposes restore independently");
    RaceTraceLifecyclePatch.Leave.Prefix();
    Console.WriteLine("PASS: Seedline per-purpose 50-sample restoration across repeated reloads");

    foreach (NetGameType type in Enum.GetValues<NetGameType>()) {
        var beforeStart = DiskSnapshot();
        RunState started = Start(type: type, multiplayer: type is NetGameType.Host or NetGameType.Client);
        Check((RaceTrace.CurrentKey.Length > 0) == (type == NetGameType.Singleplayer), $"Start filtering for {type}");
        if (type != NetGameType.Singleplayer) Check(SameDisk(beforeStart), $"{type} start creates no trace");
        RaceTraceLifecyclePatch.Leave.Prefix();
        RunState state = new();
        CFCRacingMod.RunSave.Modify(state, s => s.traceKey = samplingKey);
        RunManager manager = new() { State = state };
        manager.NetService.Type = type;
        var before = DiskSnapshot();
        RaceTraceLifecyclePatch.Load.Prefix(manager);
        Check((RaceTrace.CurrentKey == samplingKey) == (type == NetGameType.Singleplayer), $"Load filtering for {type}");
        if (type != NetGameType.Singleplayer) {
            Sample("excluded-mode", 0);
            RaceTrace.Flush();
            Check(SameDisk(before), $"{type} cannot change a live trace");
        }
        RaceTraceLifecyclePatch.Leave.Prefix();
    }
    RunManager nullManager = new() { State = null };
    nullManager.NetService.Type = NetGameType.Singleplayer;
    RaceTraceLifecyclePatch.Load.Prefix(nullManager);
    Check(RaceTrace.CurrentKey == "", "Missing run state is safe");
    var beforeMultiplayer = DiskSnapshot();
    RunState multiplayer = Start(multiplayer: true);
    RaceTrace.Record("multiplayer", "", [], 0);
    RaceTraceLifecyclePatch.Leave.Prefix();
    Check(RaceTrace.CurrentKey == "" && Key(multiplayer) == "" && SameDisk(beforeMultiplayer), "Multiplayer start creates no trace");
    Console.WriteLine("PASS: all five NetGameType values, null state, and multiplayer start exclusion");

    RunState profileRun = Start();
    string profileKey = Key(profileRun), profilePath = TracePath(profileKey);
    RaceTrace.Record("before-profile-switch", "", [], 0);
    ProfileManager.Instance.Switch(2);
    Check(RaceTrace.CurrentKey == "" && JsonSerializer.Deserialize<RaceTraceSave>(File.ReadAllText(profilePath))!.entries.Count == 1,
        "Profile switch flushes only the original captured path then unbinds");
    var beforeProfile = DiskSnapshot();
    Resume(new RunState(), profileKey);
    RaceTrace.Flush();
    Check(SameDisk(beforeProfile), "Another profile cannot load or create the first profile's trace");
    ProfileManager.Instance.Switch(1);
    Resume(profileRun, profileKey);
    Check(RaceTrace.Snapshot.Count == 1, "Original profile reload reads its own prefix");
    RaceTraceLifecyclePatch.Leave.Prefix();

    RunState capped = Start();
    string cappedKey = Key(capped);
    for (int i = 0; i < 20000; i++) RaceTrace.Record("cap", "scope", [i], (ulong)i);
    RaceTrace.Flush();
    Check(Read(cappedKey) is { truncated: false, entries.Count: 20000 }, "Exactly 20,000 entries fit");
    RaceTrace.Record("overflow", "", [], 0);
    RaceTraceLifecyclePatch.Leave.Prefix();
    Resume(capped, cappedKey);
    RaceTrace.Record("after-cap", "", [], 0);
    RaceTrace.Flush();
    Check(Read(cappedKey) is { truncated: true, entries.Count: 20000 } && Read(cappedKey).entries[^1].seq == 19999,
        "Resume retains the cap and truncated flag without changing prefix");
    RaceTraceLifecyclePatch.Leave.Prefix();
    Start();
    RaceTrace.Record("fresh", "", [], 0);
    Check(RaceTrace.Snapshot.Count == 1, "A new run resets cap state");
    RaceTraceLifecyclePatch.Leave.Prefix();
    RunState writeFailure = Start();
    string failurePath = TracePath(Key(writeFailure));
    byte[] originalFile = File.ReadAllBytes(failurePath);
    RaceTrace.Record("pending", "", [], 0);
    using (FileStream locked = new(failurePath, FileMode.Open, FileAccess.Read, FileShare.Read)) {
        Check(!RaceTrace.Flush(), "A locked destination reports write failure without affecting gameplay");
        Check(File.ReadAllBytes(failurePath).SequenceEqual(originalFile), "Failed atomic replacement preserves the old file");
    }
    Check(RaceTrace.Flush() && Read(Key(writeFailure)).entries.Count == 1, "A later flush can retry the complete prefix");
    RaceTraceLifecyclePatch.Leave.Prefix();
    Check(!Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories).Any(), "Atomic writes leave no temporary files");
    Console.WriteLine($"PASS: profile isolation, cap persistence, and atomic writes ({checks} total checks)");
} finally {
    RaceTrace.End();
    // Only the unique directory created by this test is removed.
    Directory.Delete(root, recursive: true);
}

RunState Start(bool enabled = true, bool multiplayer = false, NetGameType type = NetGameType.Singleplayer) {
    CFCRacingMod.Config.enableRngTrace = enabled;
    RunState state = new();
    RunManager.Instance = new() { State = state };
    RunManager.Instance.NetService.Type = type;
    CFCRacingMod.StartTrace(new RunStartedEvent(state, multiplayer, false, DateTimeOffset.UtcNow));
    return state;
}
void Resume(RunState state, string key) {
    CFCRacingMod.RunSave.Modify(state, s => s.traceKey = key);
    RunManager manager = new() { State = state };
    manager.NetService.Type = NetGameType.Singleplayer;
    RaceTraceLifecyclePatch.Load.Prefix(manager);
}
RunState Reload(string saveJson) {
    RunState state = new();
    CFCRacingMod.RunSave.Set(state, JsonSerializer.Deserialize<RaceRunSave>(saveJson)!);
    Resume(state, Key(state));
    return state;
}
string Key(RunState state) => CFCRacingMod.RunSave.Get(state).traceKey;
string TracePath(string key) => ProfileManager.Instance.GetFilePath($"race_trace_{key}.json", SaveScope.Profile, "CFCRacingMod");
RaceTraceSave Read(string key) => JsonSerializer.Deserialize<RaceTraceSave>(File.ReadAllText(TracePath(key)))!;
string[] EntryJson(string key) => Read(key).entries.Select(e => JsonSerializer.Serialize(e)).ToArray();
Dictionary<string, string> DiskSnapshot() => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
    .ToDictionary(p => p, p => Convert.ToBase64String(File.ReadAllBytes(p)));
bool SameDisk(Dictionary<string, string> before) {
    var after = DiskSnapshot();
    return before.Count == after.Count && before.All(p => after.TryGetValue(p.Key, out string? value) && value == p.Value);
}
void Check(bool condition, string message) {
    checks++;
    if (!condition) throw new Exception(message);
}
static void Sample(string purpose, long attempt) => typeof(SeedlineTrace)
    .GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null,
        [new object[] { 0UL, new TestAddress(JsonSerializer.Serialize(new object[] { purpose, "scope", attempt })), attempt }, 7UL]);
record TestAddress(string Key);
