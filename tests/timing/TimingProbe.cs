using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using MegaCrit.Sts2.Core.Modding;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.Commands;

// Workload and observations only. Never installs standalone timing implementations.
[ModInitializer(nameof(Initialize))]
public static class TimingProbe {
    public static void Initialize() {
        string root = System.Environment.GetEnvironmentVariable("RACE_TIMING_ROOT") ?? throw new Exception("Isolated profile required");
        if (!Path.GetFullPath(OS.GetUserDataDir()).StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new Exception("Refusing non-isolated profile");
        _ = Run(root);
    }

    static async Task Run(string root) {
        try {
            await NGame.Instance!.GameStartupComplete;
            await RunSuite(root);
            File.WriteAllText(Path.Combine(root, "done.txt"), "PASS");
            NGame.Instance.GetTree().Quit();
        } catch (Exception error) {
            File.WriteAllText(Path.Combine(root, "error.txt"), error.ToString());
            ((SceneTree)Engine.GetMainLoop()).Quit(1);
        }
    }

    static Assembly Mod = null!;
    static SceneTree Tree = null!;
    static Type Root = null!, Scoped = null!;
    static object Store = null!;
    static readonly JsonSerializerOptions Json = new(){WriteIndented=true};
    static readonly List<object> Rows=[],Checks=[];
    static readonly List<string> Faults=[];
    static bool CountPhysics;
    static int PhysicsCalls;
    static Type Type(string suffix)=>Mod.GetType("Sts2RacingMod.Sts2RacingMod."+suffix,true)!;
    static object? Field(Type type,string name)=>AccessTools.Field(type,name).GetValue(null);
    static int SelectedCount()=>((IDictionary)Field(Scoped,"selected")!).Count;
    static IList Failed= null!;
    static void Save(string path,object value)=>File.WriteAllText(path,JsonSerializer.Serialize(value,Json));
    static async Task Frame()=>await Tree.ToSignal(Tree,SceneTree.SignalName.ProcessFrame);
    static void SetEnabled(bool value)=>typeof(TimingProbe).GetMethod(nameof(SetConfig),BindingFlags.NonPublic|BindingFlags.Static)!
        .MakeGenericMethod(Type("Saves.RaceConfigSave")).Invoke(null,[value]);
    static void SetConfig<T>(bool value) {
        var modify=Store.GetType().GetMethods().Single(m=>m.Name=="Modify"&&m.IsGenericMethodDefinition&&m.GetParameters().Length==2).MakeGenericMethod(typeof(T));
        modify.Invoke(Store,["ConfigSave",(Action<T>)(save=>typeof(T).GetProperty("normalizeFpsTiming")!.SetValue(save,value))]);
        if((bool)AccessTools.Property(Type("Patches.Timing.TimingPatches"),"Configured").GetValue(null)! != value)throw new Exception("Config toggle not applied");
        CombatScenarios.ObservationMode(value?"on":"off");
    }
    static void Physics(Tween.TweenProcessMode __0){if(CountPhysics&&__0==Tween.TweenProcessMode.Physics)PhysicsCalls++;}
    static void Check(string path,string kind,bool pass,object detail) {
        Checks.Add(new{kind,pass,detail});Save(Path.Combine(path,"production-checks.json"),Checks);
        if(!pass)throw new Exception("Production check failed: "+kind);
    }
    sealed class TestAction(ulong owner,Func<Task> execute):GenericHookGameAction(10050,owner,GameActionType.Combat) {
        protected override Task ExecuteAction()=>execute();
        public override string ToString()=>"PRODUCTION_EXPECTED_FAULT_ACTION";
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static int RollbackTarget()=>1;
    static bool RollbackPrefix(ref int __result){__result=2;return false;}

    static async Task Boundaries(string path) {
        var installer=Type("Patches.Timing.TimingPatches");
        bool patchObserved=false;
        AccessTools.Method(installer,"Install").Invoke(null,["RollbackCheck",(Action<Harmony>)(h=>{
            h.Patch(AccessTools.Method(typeof(TimingProbe),nameof(RollbackTarget)),prefix:new HarmonyMethod(typeof(TimingProbe),nameof(RollbackPrefix)));
            patchObserved=RollbackTarget()==2;
            if(!patchObserved)throw new Exception("Injected patch did not take effect");
            throw new Exception("PRODUCTION_EXPECTED_INSTALL_FAILURE");
        })]);
        bool rollback=patchObserved && RollbackTarget()==1 && Failed.Contains("Timing.RollbackCheck")
            && !Harmony.GetAllPatchedMethods().Any(m=>Harmony.GetPatchInfo(m)?.Owners.Contains("CFCRacingMod.Timing.RollbackCheck")==true);
        Check(path,"transaction_rollback",rollback,new{patchObserved,failedRecorded=Failed.Contains("Timing.RollbackCheck")});
        Failed.Remove("Timing.RollbackCheck");

        foreach(bool enabled in new[]{false,true}) {
            SetEnabled(enabled);
            foreach(string kind in new[]{"completed","pending","cancel","fault"}) {
                Faults.Clear();
                var player=Player.CreateForNewRun<MegaCrit.Sts2.Core.Models.Characters.Ironclad>(UnlockState.all,1);
                var queue=new ActionQueueSet(new[]{player});queue.CombatStarted();var executor=new ActionExecutor(queue);
                var gate=new TaskCompletionSource();if(kind=="completed")gate.SetResult();
                var action=new TestAction(player.NetId,()=>gate.Task);queue.EnqueueWithoutSynchronizing(action);
                var done=executor.FinishedExecutingActions();
                if(kind!="completed") {
                    await Frame();
                    if(kind=="cancel"){queue.Reset();executor.Cancel();}
                    else if(kind=="fault")gate.SetException(new Exception("PRODUCTION_EXPECTED_FAULT"));
                    else gate.SetResult();
                }
                await done.WaitAsync(TimeSpan.FromSeconds(3));
                bool pass=done.IsCompletedSuccessfully&&(kind!="fault"||Faults.Count(s=>s.Contains("completed with exception:"))==1)
                    &&(kind!="cancel"||!gate.Task.IsCompleted);
                if(kind=="cancel"){gate.SetResult();await action.CompletionTask;}
                Check(path,"executor_"+kind,pass,new{enabled});
            }
            foreach(string kind in new[]{"callback","cancel","owner_exit","subtween"}) {
                var node=new Control();Tree.Root.AddChild(node);var tween=node.CreateTween();int calls=0;
                tween.TweenCallback(Callable.From(()=>calls++));
                if(kind=="subtween"){var child=node.CreateTween();child.TweenInterval(.03);tween.TweenSubtween(child);}
                using var cts=new CancellationTokenSource();
                if(kind=="cancel")cts.Cancel();if(kind=="owner_exit")Tree.Root.RemoveChild(node);
                var task=tween.AwaitFinished(node,cts.Token);int immediate=calls;
                bool untouched=tween.IsValid()&&tween.IsRunning();
                var outcome=await task.WaitAsync(TimeSpan.FromSeconds(3));
                if(kind=="owner_exit")Tree.Root.AddChild(node);
                await Frame();await Frame();
                Check(path,"zero_"+kind,calls==1&&immediate==(enabled&&kind=="callback"?1:0)
                    &&(kind is not ("cancel" or "owner_exit")||untouched)
                    &&outcome.ToString()==(kind=="cancel"?"Cancelled":kind=="owner_exit"?"OwnerExited":"Finished"),new{enabled,immediate,outcome=outcome.ToString()});
                if(tween.IsValid())tween.Kill();node.QueueFree();
            }
            foreach(int hz in new[]{60,120}) {
                Engine.PhysicsTicksPerSecond=hz;await Frame();
                long start=System.Diagnostics.Stopwatch.GetTimestamp();
                Task wait=Cmd.Wait(.1f);bool pending=!wait.IsCompleted;
                await wait;
                bool physics=Engine.IsInPhysicsFrame();
                double elapsedMs=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                Check(path,"timer_guard",pending&&elapsedMs>=50&&physics==(enabled&&hz==60),new{enabled,hz,pending,physics,elapsedMs});
            }
            Engine.PhysicsTicksPerSecond=60;
        }

        foreach(string kind in new[]{"unawaited","toggle_off","owner_reentry","cancel","scale_change","normal","instant"}) {
            SetEnabled(true);await Frame();
            if(kind=="normal")SaveManager.Instance.PrefsSave.FastMode=FastModeType.Normal;
            var node=new Control();Tree.Root.AddChild(node);var tween=node.CreateTween();tween.TweenProperty(node,"position",Vector2.One,.04);
            var scope=Activator.CreateInstance(Scoped.GetNestedType("Scope",BindingFlags.NonPublic)!,true)!;
            AccessTools.Field(scope.GetType(),"Credit").SetValue(scope,.012);
            AccessTools.Field(scope.GetType(),"FinishedFrame").SetValue(scope,Engine.GetProcessFrames());
            AccessTools.Method(Scoped,"Register").Invoke(null,[Tree,tween,scope,.04]);
            using var cts=new CancellationTokenSource();Task<TweenOutcome>? task=null;Tween? control=null;
            if(kind=="instant")SaveManager.Instance.PrefsSave.FastMode=FastModeType.Instant;
            if(kind!="unawaited")task=(Task<TweenOutcome>)AccessTools.Method(Scoped,"AwaitSelected").Invoke(null,[tween,node,cts.Token])!;
            if(kind=="toggle_off")SetEnabled(false);
            if(kind=="owner_reentry")Tree.Root.RemoveChild(node);
            if(kind=="cancel")cts.Cancel();
            if(kind=="scale_change"){control=node.CreateTween();control.TweenInterval(.04);Engine.TimeScale=0;}
            await Tree.ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            bool nativeScale=control==null||Math.Abs(tween.GetTotalElapsedTime()-control.GetTotalElapsedTime())<1e-9;
            Engine.TimeScale=1;
            if(task!=null)await task.WaitAsync(TimeSpan.FromSeconds(3));
            if(kind=="owner_reentry")Tree.Root.AddChild(node);
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
            while(node.Position!=Vector2.One&&System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalSeconds<1)await Frame();
            Check(path,"scoped_"+kind,nativeScale&&SelectedCount()==0&&node.Position==Vector2.One
                &&(kind=="normal"||(double)AccessTools.Field(scope.GetType(),"Credit").GetValue(scope)! == 0),new{remaining=SelectedCount()});
            if(tween.IsValid())tween.Kill();if(control!=null&&control.IsValid())control.Kill();node.QueueFree();
            SaveManager.Instance.PrefsSave.FastMode=FastModeType.Fast;
        }
    }

    public static async Task RunSuite(string root) {
        Tree=NGame.Instance!.GetTree();Mod=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="CFCRacingMod");
        Root=Type("CFCRacingMod");Scoped=Type("Patches.Timing.ScopedCardDrawTweenPatch");
        Store=Field(Root,"ConfigSave")!;Failed=(IList)Field(Root,"FailedPatches")!;
        if(Failed.Count!=0)throw new Exception("Production patch failures: "+JsonSerializer.Serialize(Failed));
        string[] owners=Harmony.GetAllPatchedMethods().SelectMany(m=>Harmony.GetPatchInfo(m)!.Owners).Distinct().Order().ToArray();
        if(owners.Any(o=>o is "CFCRacing.PhysicsWaitStage1" or "CFCRacing.ScopedCardPileStage2" or "CFCRacing.Stage3Hygiene"))throw new Exception("Standalone timing patches loaded");
        if(owners.Count(o=>o.StartsWith("CFCRacingMod.Timing."))!=5)throw new Exception("Missing production timing owners");
        bool seedline=(bool)AccessTools.Property(Type("Seeding.Determinism"),"SeedlineDetected").GetValue(null)!;
        if(seedline!=(System.Environment.GetEnvironmentVariable("RACE_EXPECT_SEEDLINE")=="1"))throw new Exception("Unexpected Seedline state");
        Save(Path.Combine(root,"production-load.json"),new{assembly=Mod.Location,failedPatches=Failed.Count,seedline,owners});
        GD.Print($"PRODUCTION_LOADED FailedPatches={Failed.Count} TimingFeatures=5 Seedline={seedline}");
        CombatScenarios.InstallObservationOnly(SelectedCount);
        var h=new Harmony("CFCRacing.ProductionValidation");
        h.Patch(AccessTools.Method(typeof(Tween),"SetProcessMode"),prefix:new HarmonyMethod(typeof(TimingProbe),nameof(Physics)));
        Log.LogCallback+=(_,text,_)=>{if(text.Contains("PRODUCTION_EXPECTED_FAULT"))Faults.Add(text);};
        SetEnabled(false);string warm=Path.Combine(root,"warmup");Directory.CreateDirectory(warm);await CombatScenarios.Run(warm,60,true);
        await Boundaries(root);await NGame.Instance.ReturnToMainMenu();
        bool smoke=System.Environment.GetEnvironmentVariable("RACE_TIMING_SMOKE")=="1";
        var states=new Dictionary<string,string>();var traces=new Dictionary<string,string>();
        foreach(var fastMode in new[]{FastModeType.Fast,FastModeType.Normal,FastModeType.Instant})
        for(int repeat=1;repeat<=(fastMode==FastModeType.Fast&&!smoke?3:1);repeat++)
        foreach(int cap in (fastMode==FastModeType.Fast&&!smoke?(repeat==2?new[]{500,144,60}:new[]{60,144,500}):new[]{60}))
        foreach(bool enabled in (repeat==2?new[]{true,false}:new[]{false,true}))
        foreach(string scenario in new[]{"expanded","axebots"}) {
            string mode=enabled?"on":"off";string sample=$"{fastMode}-{scenario}-{repeat}-{cap}-{mode}";
            SetEnabled(enabled);
            string path=Path.Combine(root,sample);Directory.CreateDirectory(path);PhysicsCalls=0;CountPhysics=true;
            try{await CombatScenarios.Run(path,cap,scenario=="expanded",fastMode);}finally{CountPhysics=false;}
            using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(path,"results.json")));var result=doc.RootElement.Clone();
            string key=fastMode+"/"+scenario;
            string state=JsonSerializer.Serialize(new[]{result.GetProperty("initial"),result.GetProperty("final")});
            if(states.TryGetValue(key,out var expected)&&expected!=state)throw new Exception("Production combat state drift: "+sample);
            states[key]=state;
            object trace=AccessTools.Property(Type("Seeding.RaceTrace"),"Snapshot").GetValue(null)!;
            string rng=JsonSerializer.Serialize(trace,trace.GetType());
            if(!((IEnumerable)trace).Cast<object>().Any())throw new Exception("Empty production RNG trace: "+sample);
            using var traceDoc=JsonDocument.Parse(rng);
            if(seedline&&!traceDoc.RootElement.EnumerateArray().Any(e=>e.GetProperty("scope").GetString()!.StartsWith("[")))
                throw new Exception("No Seedline address samples: "+sample);
            if(traces.TryGetValue(key,out var oldTrace)&&oldTrace!=rng)throw new Exception("Production RNG trace drift: "+sample);
            traces[key]=rng;File.WriteAllText(Path.Combine(path,"rng-trace.json"),rng);
            if(SelectedCount()!=0||PhysicsCalls!=0||Failed.Count!=0)throw new Exception("Production lifecycle/native-mode failure");
            Rows.Add(new{sample,mode,scenario,cap,repeat,fastMode=fastMode.ToString(),seedline,physicsModeCalls=PhysicsCalls,selectedRemaining=SelectedCount(),result});
            Save(Path.Combine(root,"results.json"),Rows);
            await NGame.Instance.ReturnToMainMenu();GD.Print($"PRODUCTION {Rows.Count} {sample} PASS");
        }
    }
}
