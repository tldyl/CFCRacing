using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;
using MegaCrit.Sts2.Core.Unlocks;
using System.Diagnostics;
using System.Text.Json;

public static class CombatScenarios {
    static SceneTree Tree = null!;
    static string Mode = "off", Phase = "";
    static bool Active;
    static long Origin;
    static int IntervalCount, PhysicsModes, ShuffleChecks, ShuffleHooks;
    [ThreadStatic] static bool BuildingPileTween;
    static Func<int> SelectedEntries = null!;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static void InstallObservationOnly(Func<int> selectedEntries) {
        Tree=NGame.Instance!.GetTree(); SelectedEntries=selectedEntries;
        var h=new Harmony("CFCRacing.BuiltModObservation");
        HarmonyMethod Observer(string name) => new(typeof(CombatScenarios),name);
        h.Patch(AccessTools.Method(typeof(Tween),"TweenInterval"),prefix:Observer(nameof(Interval)));
        h.Patch(AccessTools.Method(typeof(Tween),"SetProcessMode"),prefix:Observer(nameof(Physics)));
        h.Patch(AccessTools.Method(typeof(Hook),"AfterShuffle"),prefix:Observer(nameof(AfterShuffle)));
        h.Patch(AccessTools.Method(typeof(CardPileCmd),"GetTweenForCardsChangingPiles",[typeof(IEnumerable<CardPileAddResult>),typeof(bool)]),
            prefix:Observer(nameof(BeforePileBuild)),postfix:Observer(nameof(ObserveShuffleCard)),finalizer:Observer(nameof(AfterPileBuild)));
    }
    public static void ObservationMode(string mode) => Mode=mode;
    static void ObserveShuffleCard() { if(Active&&Phase=="shuffle")ShuffleChecks++; }
    static void BeforePileBuild(out bool __state) { __state=BuildingPileTween;BuildingPileTween=true; }
    static void AfterPileBuild(bool __state) => BuildingPileTween=__state;
    static void Interval(double __0) { if(Active&&Phase=="exhaust"&&BuildingPileTween&&__0>0)IntervalCount++; }
    static void Physics(Tween.TweenProcessMode __0) { if(Active&&__0==Tween.TweenProcessMode.Physics)PhysicsModes++; }
    static void AfterShuffle() { if(Active)ShuffleHooks++; }
    static double Now() => Stopwatch.GetElapsedTime(Origin).TotalMilliseconds;
    static void Save(string path, object data) => File.WriteAllText(path,JsonSerializer.Serialize(data,Json));
    static async Task Frame() => await Tree.ToSignal(Tree,SceneTree.SignalName.ProcessFrame);
    sealed class ActionSpan {
        public string name { get; set; } = "";
        public double startMs { get; set; }
        public double endMs { get; set; }
        public string state { get; set; } = "";
    }
    sealed class ProbeAction(ulong owner,string name,Func<Task> run,uint hookId=10000) : GenericHookGameAction(hookId,owner,GameActionType.Combat) {
        protected override Task ExecuteAction() => run();
        public override string ToString() => name;
    }
    public static async Task Run(string root, int cap, bool expanded = false, FastModeType fastMode = FastModeType.Fast)
    {
        var game = NGame.Instance!;
        var tree = game.GetTree();
        if (NonInteractiveMode.IsActive) throw new Exception("Interactive combat required");
        SaveManager.Instance.SetFtuesEnabled(false);
        SaveManager.Instance.PrefsSave.FastMode = fastMode;
        SaveManager.Instance.SettingsSave.LimitFpsInBackground = false;
        if (DisplayServer.GetName() != "headless")
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(new Vector2I(1280, 720));
            DisplayServer.WindowSetPosition(new Vector2I(-3000, -3000));
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        }
        Engine.TimeScale = 1;
        Engine.MaxFps = cap;
        var player = Player.CreateForNewRun<Ironclad>(UnlockState.all, 1);
        GD.Print("ENEMY_PROBE starting run");
        var run = await game.StartNewSingleplayerRun(player, false, ActModel.GetDefaultList(), [], "RACETIMING", GameMode.Standard, false);
        GD.Print("ENEMY_PROBE entering Axebot room");
        await RunManager.Instance.EnterRoomDebug(RoomType.Monster, model: ModelDb.Encounter<AxebotsNormal>().ToMutable(), showTransition: false);
        var manager = CombatManager.Instance;
        var combat = manager.DebugOnlyGetState() ?? throw new Exception("No combat");
        bool Ready() => player.PlayerCombatState!.Phase == PlayerTurnPhase.Play
            && !manager.PlayerActionsDisabled && !RunManager.Instance.ActionExecutor.IsPaused
            && NPlayerHand.Instance!.CurrentMode == NPlayerHand.Mode.Play;
        var timeout = Stopwatch.StartNew();
        while (!Ready())
        {
            if (timeout.Elapsed.TotalSeconds > 30) throw new Exception("Initial player turn did not become playable");
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
        // Settle all opening animation and resource work outside the measured interval.
        long settle = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(settle).TotalSeconds < 2)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        if (player.PlayerCombatState!.TurnNumber != 1) throw new Exception("Expected first turn");
        if (expanded) { await RunExpanded(root, cap, player, combat); return; }
        // The run seed controls gameplay RNG. Pin cosmetic RNG at the measured boundary too.
        Rng.Chaotic.LoadFromSerializable(new Rng(123456).ToSerializable());
        object Snapshot() => new {
            turn = player.PlayerCombatState!.TurnNumber,
            phase = player.PlayerCombatState.Phase.ToString(),
            hp = player.Creature.CurrentHp,
            hand = player.PlayerCombatState.Hand.Cards.Select(c => c.Id.ToString()).ToArray(),
            draw = player.PlayerCombatState.DrawPile.Cards.Select(c => c.Id.ToString()).ToArray(),
            discard = player.PlayerCombatState.DiscardPile.Cards.Select(c => c.Id.ToString()).ToArray(),
            enemies = combat.Enemies.Select(c => new { id = c.Monster!.Id.ToString(), hp = c.CurrentHp, nextMove = c.Monster.NextMove.Id }).ToArray()
        };
        var initial = Snapshot();
        int firstDraw = 0;
        int drawnAtReady = 0;
        long accepted = 0, completed = 0, enemyStarted = 0;
        var frames = new List<long>(4096);
        var finished = new TaskCompletionSource();
        void OnFrame() { if (accepted > 0 && completed == 0) frames.Add(Stopwatch.GetTimestamp()); }
        void OnEnd(Player p, bool canBackOut)
        {
            if (p == player && accepted == 0)
            {
                accepted = Stopwatch.GetTimestamp();
                firstDraw = Engine.GetFramesDrawn();
            }
        }
        void OnTurn(CombatState state)
        {
            if (accepted == 0) return;
            if (manager.IsEnemyTurnStarted) enemyStarted = Stopwatch.GetTimestamp();
            if (player.PlayerCombatState!.TurnNumber == 2 && Ready())
            {
                completed = Stopwatch.GetTimestamp();
                drawnAtReady = Engine.GetFramesDrawn();
                finished.TrySetResult();
            }
        }
        manager.PlayerEndedTurn += OnEnd;
        manager.TurnStarted += OnTurn;
        tree.ProcessFrame += OnFrame;
        try
        {
            GD.Print($"ENEMY_PROBE ending turn cap={cap}");
            Rng.Chaotic.LoadFromSerializable(new Rng(123456).ToSerializable());
            NCombatRoom.Instance!.Ui.EndTurnButton.CallReleaseLogic();
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(45));
            if (accepted == 0 || completed == 0 || enemyStarted == 0 || !Ready()) throw new Exception("Missing turn boundary");
            var durationMs = Stopwatch.GetElapsedTime(accepted, completed).TotalMilliseconds;
            var frameMs = frames.Zip(frames.Skip(1), (a, b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds).ToArray();
            var final = Snapshot();
            var result = new {
                cap, seed = "RACETIMING", cosmeticSeed = 123456, encounter = "AxebotsNormal", character = "Ironclad",
                fastMode = SaveManager.Instance.PrefsSave.FastMode.ToString(), Engine.TimeScale,
                nonInteractive = NonInteractiveMode.IsActive, renderer = DisplayServer.GetName(),
                drawnFrames = drawnAtReady - firstDraw,
                elapsedMs = durationMs, endTurnToEnemyStartMs = Stopwatch.GetElapsedTime(accepted, enemyStarted).TotalMilliseconds,
                enemyStartToPlayableMs = Stopwatch.GetElapsedTime(enemyStarted, completed).TotalMilliseconds,
                frames = frames.Count, achievedFps = 1000 / frameMs.Average(), maxFrameMs = frameMs.Max(), frameMs,
                initial, final, liveCombatScene = NCombatRoom.Instance != null, playableAtEnd = Ready()
            };
            File.WriteAllText(Path.Combine(root, "results.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            GD.Print($"ENEMY_PROBE PASS cap={cap} elapsed={durationMs:F2}ms fps={1000/frameMs.Average():F1}");
        }
        finally
        {
            manager.PlayerEndedTurn -= OnEnd;
            manager.TurnStarted -= OnTurn;
            tree.ProcessFrame -= OnFrame;
        }
    }
    public static async Task RunExpanded(string root, int cap, Player player, CombatState combat)
    {
        // A curated 36-card deck makes the native shuffle cadence branch observable.
        for (int i = 0; i < 26; i++)
        {
            CardModel card = i % 2 == 0 ? combat.CreateCard<DefendIronclad>(player) : combat.CreateCard<StrikeIronclad>(player);
            await CardPileCmd.Add(card, PileType.Discard, skipVisuals: true);
        }
        await PlayerCmd.SetEnergy(3, player);
        long settled = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(settled).TotalSeconds < 1) await Frame();
        var pcs = player.PlayerCombatState!;
        object Snapshot() => new {
            turn = pcs.TurnNumber, phase = pcs.Phase.ToString(), hp = player.Creature.CurrentHp, energy = pcs.Energy,
            block = player.Creature.Block, maxHp = player.Creature.MaxHp,
            powers = player.Creature.Powers.Select(p => new {id=p.Id.ToString(),amount=p.Amount}).ToArray(),
            hand = pcs.Hand.Cards.Select(c => c.Id.ToString()).ToArray(),
            draw = pcs.DrawPile.Cards.Select(c => c.Id.ToString()).ToArray(),
            discard = pcs.DiscardPile.Cards.Select(c => c.Id.ToString()).ToArray(),
            exhaust = pcs.ExhaustPile.Cards.Select(c => c.Id.ToString()).ToArray(),
            enemies = combat.Enemies.Select(c => new {id=c.Monster!.Id.ToString(),hp=c.CurrentHp,block=c.Block,
                powers=c.Powers.Select(p=>new{id=p.Id.ToString(),amount=p.Amount}).ToArray(),nextMove=c.Monster.NextMove.Id}).ToArray()
        };
        var initial = Snapshot();
        var context = new ThrowingPlayerChoiceContext();
        var actions = pcs.Hand.Cards.Where(c => c is StrikeIronclad or DefendIronclad).Take(3).Select(c => (GameAction)new PlayCardAction(c, c.TargetType == TargetType.AnyEnemy ? combat.Enemies.First() : null)).ToList();
        actions.Add(new ProbeAction(player.NetId,"shuffle",()=>CardPileCmd.Shuffle(context,player)));
        actions.Add(new ProbeAction(player.NetId,"draw",async()=>{await CardPileCmd.Draw(context,6,player);},10001));
        actions.Add(new ProbeAction(player.NetId,"exhaust",async()=>{
            foreach(var card in pcs.DrawPile.Cards.Take(2).ToArray()) await CardCmd.Exhaust(context,card);
        },10002));
        int cancelled = 0;
        foreach(var action in actions) action.BeforeCancelled += _ => cancelled++;
        var executor = RunManager.Instance.ActionExecutor;
        var spans = new Dictionary<GameAction,ActionSpan>(); var frames = new List<double>();
        Origin = 0; Active = false; IntervalCount = PhysicsModes = 0;
        ShuffleChecks=ShuffleHooks=0;
        void Started(GameAction action)
        {
            if (!actions.Contains(action)) return;
            if (Origin == 0) { Origin=Stopwatch.GetTimestamp(); Active=true; }
            Phase = action is PlayCardAction p ? "play-"+p.CardModelId : action.ToString()!;
            spans.Add(action,new ActionSpan{name=Phase,startMs=Now()});
        }
        void Finished(GameAction action) { if(spans.TryGetValue(action,out var s)){s.endMs=Now();s.state=action.State.ToString();} }
        void SampleFrame() {if(Active) frames.Add(Now());}
        executor.BeforeActionExecuted+=Started; executor.AfterActionExecuted+=Finished; Tree.ProcessFrame+=SampleFrame;
        try
        {
            executor.Pause();
            Rng.Chaotic.LoadFromSerializable(new Rng(123456).ToSerializable());
            foreach(var action in actions) RunManager.Instance.ActionQueueSet.EnqueueWithoutSynchronizing(action);
            executor.Unpause();
            await executor.FinishedExecutingActions().WaitAsync(TimeSpan.FromSeconds(30));
            double elapsed=Now(); Active=false;
            var final=Snapshot();
            if(cancelled!=0 || pcs.Energy!=0 || spans.Count!=6 || spans.Values.Any(s=>s.state!="Finished") || IntervalCount!=2 || pcs.ExhaustPile.Cards.Count!=2 || PhysicsModes!=0 || ShuffleHooks!=1 || ShuffleChecks<25) throw new Exception($"Expanded coverage/state failed: actions={spans.Count} cancelled={cancelled} energy={pcs.Energy} intervals={IntervalCount} exhausted={pcs.ExhaustPile.Cards.Count} hooks={ShuffleHooks} checks={ShuffleChecks}");
            var frameMs=frames.Zip(frames.Skip(1),(a,b)=>b-a).ToArray();
            await Tree.ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            if(SelectedEntries()!=0) throw new Exception("Scoped registry retained completed tweens");
            Save(Path.Combine(root,"results.json"),new{cap,mode=Mode,scenario="expanded",seed="RACETIMING",elapsedMs=elapsed,achievedFps=1000/frameMs.Average(),maxFrameMs=frameMs.Max(),frameMs,
                initial,final,actions=spans.Values.ToArray(),exhaustIntervals=IntervalCount,physicsModeCalls=PhysicsModes,selectedRemaining=SelectedEntries(),renderer=DisplayServer.GetName(),
                shuffleChecks=ShuffleChecks,shuffleHooks=ShuffleHooks});
            GD.Print($"EXPANDED PASS mode={Mode} cap={cap} elapsed={elapsed:F2} fps={1000/frameMs.Average():F1}");
            // Exhaust VFX finishes after the gameplay command, then delays pool
            // release by 2 s. Let it drain before tearing down this scene.
            long drain=Stopwatch.GetTimestamp();
            while(Stopwatch.GetElapsedTime(drain).TotalSeconds<3)await Frame();
            if(JsonSerializer.Serialize(final)!=JsonSerializer.Serialize(Snapshot()))throw new Exception("Combat state changed during VFX drain");
        }
        finally {Active=false; executor.BeforeActionExecuted-=Started;executor.AfterActionExecuted-=Finished;Tree.ProcessFrame-=SampleFrame;executor.Unpause();}
    }
}
