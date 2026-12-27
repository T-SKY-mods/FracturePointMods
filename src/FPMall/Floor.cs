using System;
using System.Collections;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using Il2CppDungeonArchitect.Builders.Snap;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AI;

namespace FPMall
{
    // エンドレスの階の抽選に割り込む：選ばれたらオフィスの生成器の部品をモールの部品に差し替えて作らせ、作り終わったら元に戻す
    public static class Floor
    {
        public static bool Active { get; private set; }        // 今の階がモール
        public static int Built, Fallbacks, Reseeds;
        const int Retries = 6; static int _retry;
        public static string LastReport = "";
        static SnapConfig _cfg;
        static Il2CppReferenceArray<SnapModuleEntry> _orig;
        static readonly System.Random _rng = new();

        public static float ChanceNow => Chance;
        // 端末のマップの選択（FPEndless）より、試験用・デバッグ用の指定を優先する
        static bool Override => Config.AllMall || Environment.GetEnvironmentVariable("FP_MALL_CHANCE") != null;
        public static bool WantedInRun => Chance > 0f && (Override || !Link.IsMallOff());
        static int _pick = -1;   // 次に作る階の種類（-1 = 選択なし）
        static float Chance
        {
            get
            {
                if (float.TryParse(Environment.GetEnvironmentVariable("FP_MALL_CHANCE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var e)) return e;
                return Config.Chance;
            }
        }

        public static bool Install(HarmonyLib.Harmony h)
        {
            // 他の mod（ボス部屋・サバイバル）の後に見る
            bool ok = true;
            try { h.Patch(HarmonyLib.AccessTools.Method(typeof(LevelElevator), "SetupEndlessFloor"), new HarmonyLib.HarmonyMethod(CoopGuard.Wrap(HarmonyLib.AccessTools.Method(typeof(Floor), nameof(Setup_Pre)))) { priority = HarmonyLib.Priority.Last }); }
            catch (Exception e) { Main.Log("patch SetupEndlessFloor failed: " + e.Message); SafePatcher.Track("FPExtraMaps", "LevelElevator.SetupEndlessFloor", e.GetType().Name); ok = false; }
            ok &= SafePatcher.Patch(h, typeof(LevelElevator), "OnPostDungeonBuild", null, nameof(PostBuild_Pre), nameof(PostBuild_Post), typeof(Floor));
            // BuildDungeon は 2 階目からの抽選と、前の階で差し替えた部品を戻す所。当たらないと全部の階がモールのままになり得るので必須
            ok &= SafePatcher.Patch(h, typeof(LevelElevator), "BuildDungeon", null, nameof(Build_Pre), null, typeof(Floor));
            SafePatcher.Patch(h, typeof(Il2CppCoop.CoopFloors), "ResolveSeed", null, null, nameof(Seed_Post), typeof(Floor));
            SafePatcher.Patch(h, typeof(Il2CppDungeonArchitect.Dungeon), "Build", Type.EmptyTypes, nameof(DungeonBuild_Pre), null, typeof(Floor));
            Hooked = ok;
            return ok;
        }

        static bool _firstGameDone;   // 試験用
        public static bool Hooked;   // 必須の patch が全部当たったか（当たっていなければモールにしない＝本編の階のまま）
        static bool _nextActive;
        static void Setup_Pre(LevelElevator __instance, ref int forcedLocation)
        {
            if (!Hooked) return;
            // 2026-12-16：出口の部屋に入ると出口のエレベーターが起きて、ここが呼ばれる。まだ前の階にいるので、前の階の印と空気はそのまま。次の階を作るとき（Build_Pre）に切り替える
            bool here = Active;
            try
            {
                Restore();   // 前の階の差し替えが残っていたら戻す
                Main.Log($"floor: setup endless floor on '{__instance?.name}' (forced {forcedLocation})");
                // 試験用：本編の階の種類を決める（密度の測定で、オフィス以外の階も測る。FP_MALL_FORCELOC）
                if (int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_FORCELOC"), out var fl)) { forcedLocation = fl; Main.Log($"floor: location forced {fl} (test)"); }
                Active = false; _fromSetup = true; _runAllowed = false; _pick = -1;
                if (CoopGuard.Off || Link.InSurvival()) return;
                _pick = Override ? -1 : Link.PickEndless(__instance);
                if (_pick >= 0) { if (Link.IsMallOff()) return; }   // モールを選んでいないラン：部品も作らない
                else if (forcedLocation >= 0 && !Override) return;   // 他の mod が種類を決めた
                _runAllowed = true;
                // 2026-12-14（ユーザーの指示）：ラン中（階の間のエレベーター）では固まらないように、部品はランを始める読み込みの間に必ず作る。
                //   起動して最初のエンドレスランだけ開始の読み込みが長い。ここで作れなかったら、このランではモールにしない（途中で作らない）
                if (!Kit.Ready && Kit.Failed) { _runAllowed = false; Degrade("the parts could not be built"); return; }
                if (!Kit.Ready && Chance > 0f)
                {
                    var cfg = Resources.FindObjectsOfTypeAll<SnapConfig>().FirstOrDefault(c => c != null && c.gameObject.name == "DungeonSnapOffice");
                    if (cfg == null || !Kit.Build(cfg)) { _runAllowed = false; Degrade("parts of the game the map needs were not found"); return; }
                    Main.Log("floor: kit built at the start of the run");
                }
                if (Environment.GetEnvironmentVariable("FP_MALL_FIRSTGAME") == "1" && !_firstGameDone) { _firstGameDone = true; forcedLocation = 0; Main.Log("floor: first floor kept as a game office floor (test)"); return; }
                bool boss = false; try { boss = Link.EndlessBossFloor?.Invoke() == true; } catch { }
                if (boss) { Main.Log("floor: boss room, no mall"); return; }
                if (_pick >= 0 ? _pick != 4 : _rng.NextDouble() >= Chance) return;
                int b0 = Kit.Builds; var sws = System.Diagnostics.Stopwatch.StartNew(); bool later = __instance != null && __instance.name != "LevelElevator_0";
                if (!Swap()) { Degrade("parts of the game the map needs were not found"); return; }
                if (later) { MidRunSwapMs = sws.ElapsedMilliseconds; MidRunBuilds += Kit.Builds - b0; MidRunMalls++; }
                forcedLocation = 0;
                Active = true;
                Main.Log($"floor: MALL (chance {Chance:0.##}), modules {_cfg.Modules.Length}");
            }
            catch (Exception e) { Main.Log("floor: setup failed: " + e); Restore(); Active = false; Degrade("setup failed"); }
            finally { _nextActive = Active; Active = here; }
        }

        // 2 階目からは SetupEndlessFloor が呼ばれず、同じ生成器で BuildDungeon だけが呼ばれる（FloorProbe 2026-12-12）。
        //   そのため階ごとの抽選はここでする：オフィスの生成器の階だけ（ボス部屋など他の生成器はそのまま）
        static bool _fromSetup, _runAllowed;
        public static long MidRunSwapMs; public static int MidRunBuilds, MidRunMalls;
        static void Build_Pre(LevelElevator __instance)
        {
            try
            {
                DungeonBuild_Pre();   // 前の階の部屋を記録（Dungeon.Build の patch は呼ばれないことがある）
                _buildAt = System.Diagnostics.Stopwatch.StartNew();
                if (_fromSetup) { _fromSetup = false; Active = _nextActive; Air.OnMallFloor(false); return; }   // 1 階目は SetupEndlessFloor で決めた
                Restore(); Active = false; Air.OnMallFloor(false);
                if (!_runAllowed || CoopGuard.Off || Link.InSurvival()) return;
                var b = __instance?.LevelBuilder; string bn = b != null ? b.gameObject.name : "(none)";
                if (bn != "DungeonSnapOffice") { Main.Log($"floor: next floor builder '{bn}', no mall"); return; }
                bool boss = false; try { boss = Link.EndlessBossFloor?.Invoke() == true; } catch { }
                if (boss) { Main.Log("floor: boss room, no mall"); return; }
                if (_pick >= 0 ? _pick != 4 : _rng.NextDouble() >= Chance) { Main.Log("floor: next floor is a game floor"); return; }
                // ラン中は部品を作らない（作るのはランの開始の読み込みだけ）。無ければ本編の階のまま
                if (!Kit.Ready) { Main.Log("floor: next floor would be the mall, but the parts were not built at the run start -> game floor"); return; }
                int b0 = Kit.Builds; var sw = System.Diagnostics.Stopwatch.StartNew();
                bool swapped = Swap();
                MidRunSwapMs = sw.ElapsedMilliseconds; MidRunBuilds += Kit.Builds - b0; MidRunMalls++;
                Main.Log($"[time] next-floor swap {MidRunSwapMs} ms (parts built during the run: {Kit.Builds - b0})");
                if (!swapped) { Degrade("parts of the game the map needs were not found"); return; }
                Active = true;
                Main.Log($"floor: MALL on the next floor (chance {Chance:0.##}), modules {_cfg.Modules.Length}");
            }
            catch (Exception e) { Main.Log("floor: next floor setup failed: " + e); Restore(); Active = false; Degrade("next floor setup failed"); }
        }

        // オフィスの生成器の部品をモールの部品に差し替える（ゲームの部品のうち、開始・出口・境目のカテゴリは残す）
        public static bool Swap()
        {
            {
                _cfg = Resources.FindObjectsOfTypeAll<SnapConfig>().FirstOrDefault(c => c != null && c.gameObject.name == "DungeonSnapOffice");
                if (_cfg == null) { Main.Log("floor: office config not found"); return false; }
                if (!Kit.Build(_cfg)) return false;
                if (_orig != null) Restore();
                _orig = _cfg.Modules;
                var list = _orig.Where(m => m != null && !Kit.ByCategory.ContainsKey(m.category)).Select(m => new SnapModuleEntry { category = m.category, module = m.module }).ToList();
                foreach (var kv in Kit.ByCategory) foreach (var g in kv.Value) list.Add(new SnapModuleEntry { category = kv.Key, module = g });
                var arr = new Il2CppReferenceArray<SnapModuleEntry>(list.Count);
                for (int i = 0; i < list.Count; i++) arr[i] = list[i];
                _cfg.Modules = arr;
                Active = true;
                if (_swapLogs++ < 1) Main.Log($"floor: kept game categories: {string.Join(", ", _orig.Where(m => m != null && !Kit.ByCategory.ContainsKey(m.category)).Select(m => m.category).Distinct())}");
                return true;
            }
        }
        static int _swapLogs;

        // アップデートでゲームの部品が変わって作れないとき：その階は本編の階のまま。拠点で「一部機能が停止中（マップ追加）」と知らせる（1 回だけ）
        static bool _degraded;
        public static void Degrade(string why)
        {
            Main.Log("[deps] map OFF on this floor: " + why);
            if (_degraded) return; _degraded = true;
            try { GameVersion.AddDegraded("マップ追加（モール）"); } catch { }
        }
        static void Restore()
        {
            try { if (_cfg != null && _orig != null) { _cfg.Modules = _orig; } } catch { }
            _orig = null;
        }

        static uint _seedForTest;
        public static void SeedForTest(uint s) => _seedForTest = s;
        static void Seed_Post(ref uint __result)
        {
            if (_seedForTest != 0 && Active) { __result = _seedForTest; Main.Log($"floor: seed forced {__result}"); }
            if (Active) LastSeed = __result;
        }
        public static uint LastSeed;
        public static void MarkActiveForTest(uint seed) { Active = true; LastSeed = seed; }

        // 作り直しの前にあった部屋（消す予約だけされて、まだ残っている）を覚えておき、中身を決めるときに除く
        public static readonly System.Collections.Generic.HashSet<IntPtr> OldRooms = new();
        static void DungeonBuild_Pre()
        {
            try
            {
                OldRooms.Clear(); LootBoost.UpdateLuck();
                foreach (var el in Core.FindAll<LevelElevator>()) { var lp = el?.levelParent; if (lp == null) continue; for (int i = 0; i < lp.childCount; i++) OldRooms.Add(lp.GetChild(i).gameObject.Pointer); }
            }
            catch { }
        }
        // 中身を決める（ゲームの処理の前）
        public static int BuildErrors;
        // 2026-12-16：組み立てを何コマにも分ける（以前は 1 コマの中で 4.6〜9.8 秒。エレベーターの中で固まっていた）。
        //   本編の OnPostDungeonBuild は「次の階の準備（SetupNewLevel）を始める」だけなので、預かって、組み立てが終わってから渡す。扉はその後で開く
        static bool _pass; static int _job; static System.Diagnostics.Stopwatch _buildAt;
        public static bool Checking;   // 渡した後の確かめが終わるまで（試験用）
        public static bool Assembling; public static double LastAssembleSeconds; public static string LastAssemble = "";
        static readonly bool SliceOn = Environment.GetEnvironmentVariable("FP_MALL_SLICE") != "0";
        // 1 コマに使う時間（ミリ秒）
        static readonly double BudgetMs = double.TryParse(Environment.GetEnvironmentVariable("FP_MALL_BUDGET"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var bm) ? bm : 6.0;
        static bool PostBuild_Pre(LevelElevator __instance, Il2CppDungeonArchitect.Dungeon dungeon, Il2CppDungeonArchitect.DungeonModel model)
        {
            if (_pass || !Active || _orig == null || __instance?.levelParent == null || __instance.levelParent.childCount == 0) return true;
            try
            {
                Restore(); Built++;   // 部品の差し替えは生成が終わったら要らない
                if (_buildAt != null) Main.Log($"[time] the game placed the rooms in {_buildAt.ElapsedMilliseconds} ms");
                int job = ++_job; Assembling = true;
                Doors(__instance, false);
                MelonLoader.MelonCoroutines.Start(Assemble(__instance, dungeon, model, job));
                return false;
            }
            catch (Exception e) { Main.Log("floor: could not start the assembly: " + e); Assembling = false; Doors(__instance, true); return true; }
        }
        static void PostBuild_Post() { }
        static SimulationMode _physMode = SimulationMode.FixedUpdate;
        static System.Collections.IEnumerator Assemble(LevelElevator el, Il2CppDungeonArchitect.Dungeon dungeon, Il2CppDungeonArchitect.DungeonModel model, int job)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); int f0 = Time.frameCount; if (Physics.simulationMode != SimulationMode.Script) _physMode = Physics.simulationMode; var mode = _physMode; Slice.Runner run = null;
            try
            {
                uint seed = dungeon?.Config != null ? dungeon.Config.Seed : LastSeed;
                // 物理を止める：分けている間に、置いた物や湧いた物が落ちたり動いたりしない（プレイヤーは CharacterController なので動ける）
                Physics.simulationMode = SimulationMode.Script;
                if (SliceOn)
                {
                    var fresh = new System.Collections.Generic.HashSet<int>(); var lp = el.levelParent;
                    for (int i = 0; i < lp.childCount; i++) { var c = lp.GetChild(i); if (!OldRooms.Contains(c.gameObject.Pointer)) fresh.Add(c.GetInstanceID()); }
                    yield return null;   // 前の階の部屋が消えるのを待つ（消えた物の番地は使い回されるので、番号で覚え直す）
                    if (el != null && el.levelParent != null) { OldRooms.Clear(); lp = el.levelParent; for (int i = 0; i < lp.childCount; i++) { var c = lp.GetChild(i); if (!fresh.Contains(c.GetInstanceID())) OldRooms.Add(c.gameObject.Pointer); } }
                }
                if (el != null && float.TryParse(Environment.GetEnvironmentVariable("FP_MALL_SHIFT"), out var sh)) { el.levelParent.position += new Vector3(sh, 0f, sh * 0.6f); Physics.SyncTransforms(); Main.Log($"floor: test shift {sh:0} m"); }   // テスト：離れた所で組み立てる（実際のプレイの 2 階目以降で起きる）
                if (el != null) run = new Slice.Runner(AssembleSteps(el, seed));
                while (run != null)
                {
                    if (el == null || el.levelParent == null || job != _job) { run.Abort(); Main.Log("floor: assembly stopped (left the run or a newer floor)"); yield break; }
                    bool done; try { done = run.Step(SliceOn ? BudgetMs : double.MaxValue); } catch (Exception e) { BuildErrors++; Main.Log("compose failed: " + e); done = true; }
                    if (done) break;
                    yield return null;
                }
            }
            finally { if (job == _job) { Physics.simulationMode = mode; Assembling = false; } }
            if (el == null || el.levelParent == null) yield break;
            LastAssembleSeconds = sw.Elapsed.TotalSeconds; LastAssemble = run?.Report() ?? "";
            Main.Log($"[time] floor assembly {LastAssembleSeconds:0.0} s over {Time.frameCount - f0} frames (budget {(SliceOn ? BudgetMs : 0):0.#} ms): {LastAssemble}");
            if (Environment.GetEnvironmentVariable("FP_MALL_DIGEST") == "1") try { Digest(el.levelParent); } catch (Exception e) { Main.Log("digest: " + e.Message); }
            _pass = true; Doors(el, true);
            try { el.OnPostDungeonBuild(dungeon, model); } catch (Exception e) { Main.Log("floor: handing over to the game failed: " + e); } finally { _pass = false; }
            MelonLoader.MelonCoroutines.Start(SeatCulling(el));
            if (Environment.GetEnvironmentVariable("FP_MALL_NAVDIAG") == "1") MelonLoader.MelonCoroutines.Start(NavDiag(el));
            MelonLoader.MelonCoroutines.Start(CheckFloor(el));
        }
        // 2026-12-17：本編の部屋の明かりは「近づくと点く」部品（Optimizer の Static）が点け消しする。この部品は最初の 1 コマで自分の場所を覚える。
        // 本編は部屋を置いたコマの中で階全体をエレベーターに合わせて動かすが、モールは組み立てを何コマにも分けるので、動かす前の場所を覚えてしまい、出口の部屋がずっと暗かった。動かした後の場所に直す
        public static int Reseated;
        static System.Collections.IEnumerator SeatCulling(LevelElevator el)
        {
            Reseated = 0;
            for (int pass = 0; pass < 3; pass++)
            {
                if (el == null || el.levelParent == null) yield break;
                int seen = 0, moved = 0, multi = 0, none = 0; float far = 0f;
                try
                {
                    var lp = el.levelParent;
                    for (int i = 0; i < lp.childCount; i++)
                    {
                        var room = lp.GetChild(i); if (room == null || OldRooms.Contains(room.gameObject.Pointer)) continue;
                        foreach (var o in room.GetComponentsInChildren<Il2CppFIMSpace.FOptimizing.Optimizer_Base>(true))
                        {
                            if (o == null || o.OptimizingMethod != Il2CppFIMSpace.FOptimizing.EOptimizingMethod.Static) continue; seen++;
                            if (o.UseMultiShape) { multi++; continue; }
                            var box = o.OwnerContainer; var arr = box != null ? box.CullingSpheres : o.visibilitySpheres; int id = box != null ? o.ContainerSphereId : 0;
                            if (arr == null || id < 0 || id >= arr.Length) { none++; continue; }
                            var s = arr[id]; var at = o.transform.TransformPoint(o.DetectionOffset); float d = (s.position - at).magnitude; if (d < 0.5f) continue;
                            s.position = at; arr[id] = s; moved++; far = Mathf.Max(far, d);
                        }
                    }
                }
                catch (Exception e) { Main.Log("culling seats: " + e); yield break; }
                Reseated += moved; Main.Log($"[cull] pass {pass}: {seen} static, {moved} moved to their place (up to {far:0.0} m off), multi-shape {multi}, not started {none}");
                for (int k = 0; k < (pass == 0 ? 2 : 60); k++) yield return null;
            }
        }
        // 組み立てが終わるまで扉を開けない。まれな作り直しでは、前の組み立ての「扉を開ける」が組み立て中に来る（開ける動きは作り直しの後にもう一度来る）
        static void Doors(LevelElevator el, bool on)
        {
            try { var a = el?.Anims; if (a == null || a.enabled == on) return; if (on) a.Stop(); a.enabled = on; } catch { }
        }
        // 試験用：渡した後の、歩ける場所の様子
        static System.Collections.IEnumerator NavDiag(LevelElevator el)
        {
            float t0 = Time.realtimeSinceStartup; int f0 = Time.frameCount;
            foreach (var at in new[] { 0f, 0.05f, 0.4f, 0.8f, 1.5f, 3f, 6f })
            {
                while (Time.realtimeSinceStartup - t0 < at) yield return null;
                try
                {
                    int hit = 0; string who = ""; { var l0 = el.levelParent; for (int i = 0; i < l0.childCount; i++) { var c = l0.GetChild(i); bool h = NavMesh.SamplePosition(c.position, out var nh, 4f, NavMesh.AllAreas); if (h) hit++; who += (h ? "o" : "x"); } }
                    var cp = Camera.main != null ? Camera.main.transform.position : Vector3.zero; bool near = NavMesh.SamplePosition(cp, out var nn, 30f, NavMesh.AllAreas);
                    var lp = el.levelParent; var rooms = new Bounds(); bool first = true; int act = 0; for (int i = 0; i < lp.childCount; i++) { var c = lp.GetChild(i); if (c.gameObject.activeInHierarchy) act++; if (first) { rooms = new Bounds(c.position, Vector3.zero); first = false; } else rooms.Encapsulate(c.position); }
                    Main.Log($"[navdiag] +{at:0.00} s (frame {Time.frameCount - f0}): walkable at {hit} rooms [{who}], nearest to the camera {(near ? nn.position.ToString() : "none")}; rooms {lp.childCount} active {act} {rooms}; parent {lp.position} rot {lp.eulerAngles} active {lp.gameObject.activeInHierarchy}; elevator {el.transform.position} enabled {el.isActiveAndEnabled}; physics {Physics.simulationMode} timeScale {Time.timeScale}; camera {Camera.main?.transform.position}");
                    foreach (var u in Core.FindAll<ElevatorUtils>()) { var sf = u.SceneNavMesh; Main.Log($"[navdiag]   utils '{u.name}' active {u.isActiveAndEnabled} at {u.transform.position} cam '{u.Camera?.name}' {u.Camera?.position}; surface '{sf?.name}' active {sf?.isActiveAndEnabled} collect {sf?.collectObjects} use {sf?.useGeometry} mask {sf?.layerMask.value} centre {sf?.center} size {sf?.size} at {sf?.transform.position} data {(sf?.navMeshData != null ? sf.navMeshData.sourceBounds.ToString() : "none")}"); }
                }
                catch (Exception e) { Main.Log("[navdiag] " + e.Message); }
            }
        }
        // 試験用：分けても分けなくても同じ階になるかを比べる要約（部屋ごとの、見えている物の名前と位置 1 cm 単位）
        static void Digest(Transform lp)
        {
            for (int i = 0; i < lp.childCount; i++)
            {
                var m = lp.GetChild(i); if (OldRooms.Contains(m.gameObject.Pointer)) continue; int n = 0; ulong h = 1469598103934665603;
                foreach (var t in m.GetComponentsInChildren<Transform>(false))
                { n++; var p = t.position; foreach (var ch in $"{t.name}|{Mathf.Round(p.x * 50f)}|{Mathf.Round(p.y * 50f)}|{Mathf.Round(p.z * 50f)}") h = unchecked((h ^ ch) * 1099511628211); }
                Main.Log($"[digest] {i} {m.name} objects {n} hash {h:x16}");
            }
        }
        static System.Collections.IEnumerator AssembleSteps(LevelElevator el, uint seed)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); Compose.Result r = null; var lp0 = el.levelParent;
            yield return Compose.Steps(lp0, seed, true, x => r = x);
            yield return Slice.Try("settle", Dress(lp0, seed), () => BuildErrors++);
            // 湧きの設定（UserData/FPMall の loot_tables・loot_fixed・enemy_spawns）。ゲームが湧かせる前に間引く。開始・出口の近くの敵は消す
            yield return null;
            yield return Slice.Try("[spawns]", Slice.Do(() =>
            {
                Vector3 sp = el.transform.position, ep = sp + Vector3.forward * 1000f;
                for (int i = 0; i < lp0.childCount; i++)
                {
                    var c = lp0.GetChild(i); if (OldRooms.Contains(c.gameObject.Pointer)) continue;
                    if (c.name.StartsWith("Start_")) sp = c.position; else if (c.name.Contains("EndOfFloor")) ep = c.position;
                }
                SpawnConfig.Apply(lp0, seed, m => OldRooms.Contains(m.gameObject.Pointer), sp, ep);
            }));
            yield return null;
            // 武器部屋（カードキー）：武器を置き、読み取り機をつなぐ
            yield return Slice.Try("[armory]", Slice.Do(() => { var rooms = new System.Collections.Generic.List<Transform>(); for (int i = 0; i < lp0.childCount; i++) { var c = lp0.GetChild(i); if (!OldRooms.Contains(c.gameObject.Pointer)) rooms.Add(c); } Armory.Prepare(rooms, seed); }), () => BuildErrors++);
            // 見えない部屋の描画と照明を止める（RoomCull）
            yield return null; yield return Slice.Try("[cull]", Slice.Do(() => { var rooms = new System.Collections.Generic.List<Transform>(); for (int i = 0; i < lp0.childCount; i++) { var c = lp0.GetChild(i); if (!OldRooms.Contains(c.gameObject.Pointer) && IsMall(c.name)) rooms.Add(c); } RoomCull.Build(lp0, rooms); }));
            Air.OnMallFloor(true);
            Main.Log($"compose {r} ({sw.ElapsedMilliseconds} ms incl. settle and loot)");
        }
        static System.Collections.IEnumerator Dress(Transform lp0, uint seed)
        {
            var mall = new System.Collections.Generic.List<Transform>();
            for (int i = 0; i < lp0.childCount; i++) { var c = lp0.GetChild(i); if (!OldRooms.Contains(c.gameObject.Pointer) && IsMall(c.name)) mall.Add(c); }
            // 落ちた物・倒れた物を物理で落として位置を決める（PLACEMENT_REQUEST 2-2）。play4：落とす処理の失敗で敵・漁る物の処理まで止まらないように
            Physics.SyncTransforms(); yield return Slice.Try("settle step", Settle.Steps(mall), () => BuildErrors++);
            // play1：拾える物・探す家具・武器と弾の置き場を本編の密度に近づける（LootBoost）
            if (Kit.Patterns) { Physics.SyncTransforms(); int p0 = LootBoost.Points, s0 = LootBoost.Search, a0 = LootBoost.ArmsOn, n0 = LootBoost.Arms; foreach (var c in mall) { yield return null; yield return Slice.Try("lootboost " + c.name, Slice.Do(() => LootBoost.Run(c, seed))); } Main.Log($"[lootboost] floor: +{LootBoost.Points - p0} loot points, +{LootBoost.Search - s0} search furniture, arms spots {LootBoost.ArmsOn - a0}/{LootBoost.Arms - n0}"); }
            // play2：自販機・ATM の向き、家具のない「漁る」、同じ見た目の家具はすべて漁れる、浮いた戦利品、敵は特殊部隊
            if (Kit.Patterns) { Physics.SyncTransforms(); int f0 = Play2Fix.Faced, o0 = Play2Fix.SpotsOff, u0 = Play2Fix.Unified, d0 = Play2Fix.Dropped, l0 = Play2Fix.LootOff, e0 = Play2Fix.Enemies; yield return Slice.Try("[play2]", Play2Fix.Steps(mall, true)); Main.Log($"[play2] floor: dupes {Play2Fix.Dupes}, cleared {Play2Fix.Cleared}, orphaned {Play2Fix.Orphaned}, reverted {Play2Fix.Reverted}, faced {Play2Fix.Faced - f0}, spots off {Play2Fix.SpotsOff - o0}, unified {Play2Fix.Unified - u0}, loot dropped {Play2Fix.Dropped - d0}, loot off {Play2Fix.LootOff - l0}, special forces {Play2Fix.Enemies - e0}"); }
            yield return null;
            if (Kit.Patterns) Main.Log($"[play3] floor: open-furniture search off {Play2Fix.OpenOff}, cupboard loot points {Play2Fix.OpenLoot}, shelf loot points built {Kit.ShelfLootPoints}, searchable now {mall.Sum(r => r.GetComponentsInChildren<LootableChanceItems>(false).Length)}, loot points now {mall.Sum(r => r.GetComponentsInChildren<LootSpawnPoint>(false).Length)} (totals)");
            yield return null;
            if (Kit.Patterns)
            {
                Physics.SyncTransforms(); yield return Slice.Try("[play3] slits", Play3Fix.Slits(mall)); Physics.SyncTransforms(); yield return Slice.Try("[play3] openings", Play3Fix.Openings(mall));
                Physics.SyncTransforms(); yield return Slice.Try("[play3] faces", Play3Fix.CrossRoomFaces(mall));
                yield return Slice.Try("[play2] mix", Slice.Do(() => Main.Log("[play2] loot mix mall floor: " + Play2Fix.Mix(mall))));
            }
            if (Kit.Patterns && Audit.LiveOn) { Physics.SyncTransforms(); Audit.Live(mall); yield return null; yield return Slice.Try("[leak]", Slice.Do(() => LeakCheck.Run(mall))); }
            // 跳弾・着弾：本編と同じく当たり判定ごとに材質（MallBallistics）
            { int a0b = MallBallistics.Added; yield return Slice.Try("[ballistics]", MallBallistics.Steps(mall)); Main.Log($"[ballistics] floor: +{MallBallistics.Added - a0b} ballistic objects"); }
            if (BalProbe.On) BalProbe.Scan("mall floor", mall.Select(t => t.gameObject));
        }

        // 作った階を確かめる：出口のエレベーター部屋がちょうど 1 つ、開始から出口までナビメッシュで行ける
        // 壁や小物に埋まった湧き位置（戦利品・敵）を、近くの歩ける空いた所へ移す（モールの部屋だけ）
        public static int Moved, Unmovable;
        static bool Buried(Vector3 p, float r, Transform self)
        {
            foreach (var c in Physics.OverlapSphere(p, r, ~0, QueryTriggerInteraction.Ignore))
            { if (self != null && c.transform.IsChildOf(self)) continue; if (c.GetComponentInParent<CharacterController>() != null || c.GetComponentInParent<Il2CppEnemyAI.EnemyHealth>() != null) continue; return true; }
            return false;
        }
        static System.Collections.IEnumerator Unbury(Transform lp)
        {
            Physics.SyncTransforms();
            int moved = 0, stuck = 0, nU = 0;
            void Fix(Transform t, float y, float r)
            {
                var p = t.position;
                bool nav = NavMesh.SamplePosition(p, out var h0, 1.6f, NavMesh.AllAreas);
                if (nav && !Buried((y > 0.5f ? h0.position : p) + Vector3.up * y, r, t)) return;
                for (float d = 0.5f; d <= 3.01f; d += 0.5f)
                    for (int a = 0; a < 12; a++)
                    {
                        var q = p + Quaternion.Euler(0f, a * 30f, 0f) * Vector3.forward * d;
                        if (!NavMesh.SamplePosition(q, out var h, 0.6f, NavMesh.AllAreas) || Mathf.Abs(h.position.y - p.y) > 0.6f) continue;
                        if (Buried(h.position + Vector3.up * y, r, t) || Armory.Inside(h.position)) continue;
                        t.position = h.position + Vector3.up * (nav ? Mathf.Clamp(p.y - h0.position.y, 0f, 0.3f) : 0f); moved++;
                        // play1 9：木箱の上の点を横へ移すと、元の高さ（最大 0.3 m）のまま宙に浮いた → 戦利品は真下の面に下ろす
                        if (y < 0.5f && LootPlace.Below(t.position, t, out var bh) && t.position.y - bh.point.y > 0.06f) t.position = bh.point + Vector3.up * 0.03f;
                        return;
                    }
                stuck++; t.gameObject.SetActive(false);   // 移せない所は使わない
            }
            for (int i = 0; i < lp.childCount; i++)
            {
                var m = lp.GetChild(i); if (OldRooms.Contains(m.gameObject.Pointer) || !IsMall(m.name)) continue;
                if (!Kit.Patterns) LootPlace.PlaceAll(m, (uint)(Mathf.RoundToInt(m.position.x) * 73856093 ^ Mathf.RoundToInt(m.position.z) * 19349663));   // onto counters/shelves, drop floating ones
                Physics.SyncTransforms();
                foreach (var x in m.GetComponentsInChildren<LootSpawnPoint>(false)) { if (++nU % 3 == 0) yield return null; if (x != null) Fix(x.transform, 0.15f, 0.08f); }
                foreach (var x in m.GetComponentsInChildren<EnemySpawner>(false)) { if (++nU % 3 == 0) yield return null; if (x != null) Fix(x.transform, 0.9f, 0.3f); }
            }
            Moved += moved; Unmovable += stuck;
            if (moved + stuck > 0) Main.Log($"floor: moved {moved} buried spawn points, {stuck} could not be moved");
            Main.Log($"loot place: to furniture {LootPlace.ToFurniture}, settled {LootPlace.Settled}, left on floor {LootPlace.OnFloor}, off junk {LootPlace.OffJunk}");
        }

        public static int ValidOk, ValidFail;
        public static bool ForceFailForTest, NoReseedForTest;
        static System.Collections.IEnumerator Wrap(object o) { yield return o; }
        static System.Collections.IEnumerator CheckFloor(LevelElevator el) { Checking = true; var it = Validate(el); while (it.MoveNext()) yield return it.Current; Checking = false; }
        static System.Collections.IEnumerator Validate(LevelElevator el)
        {
            // ナビメッシュが作られるのを待つ。2026-12-16：固まらなくなってコマが速く進むので、コマ数でなく、出口の近くに歩ける所ができるまで（最長 20 秒）
            {
                float t0 = Time.realtimeSinceStartup; int seen = 0;
                for (int i = 0; i < 120; i++) yield return null;
                while (Time.realtimeSinceStartup - t0 < 20f && seen < 3)
                {
                    if (el == null || el.levelParent == null || Assembling) yield break;
                    bool ok = false;
                    try
                    {
                        Transform ex = null, st = null; var lp0 = el.levelParent;
                        for (int i = 0; i < lp0.childCount; i++) { var c = lp0.GetChild(i); if (OldRooms.Contains(c.gameObject.Pointer)) continue; if (c.name.Contains("EndOfFloor")) ex = c; else if (c.name.StartsWith("Start_")) st = c; }
                        ok = ex == null || st == null || (NavMesh.SamplePosition(ex.position, out _, 4f, NavMesh.AllAreas) && NavMesh.SamplePosition(st.position, out _, 4f, NavMesh.AllAreas));
                    }
                    catch { }
                    seen = ok ? seen + 1 : 0; yield return null;
                }
                Main.Log($"[time] walkable area ready {Time.realtimeSinceStartup - t0:0.0} s after the game took over{(seen < 3 ? " (not found in time)" : "")}");
            }
            if (el == null || el.levelParent == null) yield break;
            {
                var ub = new Slice.Runner(Slice.Try("unbury", Unbury(el.levelParent)) is Slice.Guarded g0 ? Wrap(g0) : null);
                while (el != null && el.levelParent != null && !ub.Step(BudgetMs)) yield return null;
                if (el == null || el.levelParent == null) { ub.Abort(); yield break; }
                Main.Log("[time] unbury: " + ub.Report(4)); yield return null;
            }
            var swv = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var lp = el.levelParent;
                try { LootLayout.TopUp(lp, m => OldRooms.Contains(m.gameObject.Pointer) || !IsMall(m.name)); } catch (Exception e) { Main.Log("[lootlayout] top up: " + e.Message); }
                int ends = 0, mall = 0, all = 0;
                for (int i = 0; i < lp.childCount; i++)
                {
                    if (OldRooms.Contains(lp.GetChild(i).gameObject.Pointer)) continue;
                    var n = lp.GetChild(i).name; all++;
                    if (n.StartsWith("Office_EndOfFloor") || n.Contains("EndOfFloor")) ends++;
                    if (IsMall(n)) mall++;
                }
                LevelElevator exit = null;
                for (int i = 0; i < lp.childCount && exit == null; i++) { var m = lp.GetChild(i); if (!OldRooms.Contains(m.gameObject.Pointer) && m.name.Contains("EndOfFloor")) exit = m.GetComponentInChildren<LevelElevator>(true); }
                if (exit == null) exit = Core.FindAll<LevelElevator>().Where(e => e != null && e.Pointer != el.Pointer).OrderByDescending(e => Vector3.Distance(e.transform.position, el.transform.position)).FirstOrDefault();
                bool path = false; float len = 0f;
                if (exit != null)
                {
                    var a = el.EnterCollider != null ? el.EnterCollider.bounds.center : el.transform.position;
                    // 始点はモールの開始部屋の中（エレベーターの扉が閉まっている間でも測れるように）。開始部屋とエレベーターの間は扉の口の確認で別に見る
                    for (int i = 0; i < lp.childCount; i++) { var c = lp.GetChild(i); if (OldRooms.Contains(c.gameObject.Pointer) || !c.name.StartsWith("Start_")) continue; a = c.position + Vector3.up * 0.5f; break; }
                    var b = exit.EnterCollider != null ? exit.EnterCollider.bounds.center : exit.transform.position;
                    if (NavMesh.SamplePosition(a, out var ha, 4f, NavMesh.AllAreas) && NavMesh.SamplePosition(b, out var hb, 4f, NavMesh.AllAreas))
                    {
                        var p = new NavMeshPath();
                        if (NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, p) && p.status == NavMeshPathStatus.PathComplete)
                        { path = true; for (int i = 1; i < p.corners.Length; i++) len += Vector3.Distance(p.corners[i - 1], p.corners[i]); }
                        else if (p.corners.Length > 0)
                        {
                            // 止まった所：一番近い部屋の名前と、その部屋の中の位置
                            var end = p.corners[p.corners.Length - 1]; string near = "?"; float best = 1e9f; Vector3 loc = Vector3.zero;
                            for (int i = 0; i < lp.childCount; i++) { var c = lp.GetChild(i); if (OldRooms.Contains(c.gameObject.Pointer)) continue; var d = (c.position - end).magnitude; if (d < best) { best = d; near = c.name; loc = c.InverseTransformPoint(end); } }
                            Main.Log($"floor: path stops at {end:F1} near '{near}' local {loc:F1} (status {p.status}, corners {p.corners.Length}); start {ha.position:F1} exit {hb.position:F1}");
                            var around = new System.Collections.Generic.List<string>();
                            foreach (var c in Physics.OverlapSphere(end + Vector3.up * 0.9f, 2.2f, ~0, QueryTriggerInteraction.Ignore))
                            {
                                var t = c.transform; string cpath = t.name; int k = 0; while (t.parent != null && t.parent != lp && k++ < 5) { t = t.parent; cpath = t.name + "/" + cpath; }
                                around.Add($"{cpath} @{c.bounds.center - end:F1} size {c.bounds.size:F1}");
                            }
                            Main.Log($"floor: colliders around the stop: {string.Join(" | ", around)}");
                        }
                    }
                }
                var comp = Compose.Last; bool reseeded = false;
                bool ok = ends == 1 && path && !ForceFailForTest && (comp == null || comp.Ok);
                if (ok) ValidOk++; else ValidFail++;
                LastReport = $"seed {el.LevelBuilder?.Config?.Seed}: modules {all} (mall {mall}), exit rooms {ends}, path start->exit {(path ? $"{len:0} m" : "NONE")}; {comp}";
                Main.Log($"floor check {(ok ? "OK" : "FAILED")}: {LastReport}"); Main.Log($"[time] floor check {swv.ElapsedMilliseconds} ms");
                // 失敗：新しいシードで作り直す（最大 Retries 回）。それでもだめならゲームの部品で同じ場所をもう一度作る＝ふつうのオフィスの階になる
                if (!ok && !ForceFailForTest && !NoReseedForTest && _retry < Retries)
                {
                    _retry++; Reseeds++;
                    try
                    {
                        uint ns = (uint)_rng.Next(1, int.MaxValue);
                        if (Swap()) { el.LevelBuilder.SetSeed((int)ns); Main.Log($"floor: reseed {_retry}/{Retries} with {ns}"); el.LevelBuilder.Build(); reseeded = true; }
                    }
                    catch (Exception e) { Main.Log("floor: reseed failed: " + e.Message); }
                }
                if (reseeded) { }
                else if (ok) _retry = 0;
                else if (NoReseedForTest) { }
                else
                {
                    _retry = 0; Air.OnMallFloor(false);
                    ForceFailForTest = false; Active = false; Fallbacks++;
                    try { el.LevelBuilder.Build(); Main.Log("floor: rebuilt as a normal office floor (fallback)"); }
                    catch (Exception e) { Main.Log("floor: fallback rebuild failed: " + e.Message); }
                }
                Rooms.Clear();
                for (int i = 0; i < lp.childCount; i++) Rooms.Add(lp.GetChild(i).name.Replace("(Clone)", ""));
            }
            catch (Exception e) { Main.Log("floor: check failed: " + e.Message); }
        }
        public static readonly System.Collections.Generic.List<string> Rooms = new();
        public static bool IsMall(string n) { var z = Compose.ZoneOf(n.Replace("(Clone)", "").Trim()); return z != "game" && z != "elevator"; }
    }

    // 設定（UserData/FPMall/config.json）。依頼者がコードを触らず変えられる
    public static class Config
    {
        public static float Chance = 0.25f;
        // デバッグモード（tools/debug_mode.ps1 -Start）の間だけ置くファイル debug_allmall：エンドレスの階をすべてモールにする。
        //   1 行目に開発中の素材の場所（無ければ UserData/FPMall/models）
        public static bool AllMall; public static string AssetsOverride;
        public static string Dir => Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "FPExtraMaps");
        static string OldDir => Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "FPMall");   // 前の名前のフォルダ（あれば移す）
        public static void Load()
        {
            try
            {
                // 名前を変えた（FPMall → FPExtraMaps）：前のフォルダ（設定・素材）があれば、そのまま新しい名前へ移す
                //   新しいフォルダが先にできていても（デバッグ・試験）、無い物だけ移す（同じ名前は新しい方を残す）
                if (Directory.Exists(OldDir))
                {
                    try
                    {
                        if (!Directory.Exists(Dir)) Directory.Move(OldDir, Dir);
                        else
                        {
                            foreach (var d in Directory.GetDirectories(OldDir)) { var to = Path.Combine(Dir, Path.GetFileName(d)); if (!Directory.Exists(to)) Directory.Move(d, to); }
                            foreach (var f in Directory.GetFiles(OldDir)) { var to = Path.Combine(Dir, Path.GetFileName(f)); if (!File.Exists(to)) File.Move(f, to); }
                            if (Directory.GetFileSystemEntries(OldDir).Length == 0) Directory.Delete(OldDir);
                        }
                        Main.Log($"config: moved UserData/FPMall into UserData/FPExtraMaps (old folder left: {Directory.Exists(OldDir)})");
                    }
                    catch (Exception e) { Main.Log("config: could not move the old folder: " + e.Message); }
                }
                Directory.CreateDirectory(Dir);
                var dm = Path.Combine(Dir, "debug_allmall");
                if (File.Exists(dm))
                {
                    AllMall = true; Chance = 1f;
                    var l = File.ReadAllLines(dm).FirstOrDefault()?.Trim();
                    if (!string.IsNullOrEmpty(l) && Directory.Exists(l)) AssetsOverride = l;
                    Main.Log($"config: debug all-mall ON, assets {AssetsOverride ?? "(default)"}");
                    return;
                }
                var p = Path.Combine(Dir, "config.json");
                if (!File.Exists(p)) { File.WriteAllText(p, "{\n  \"chance\": 0.25\n}\n"); return; }
                var t = File.ReadAllText(p);
                var m = System.Text.RegularExpressions.Regex.Match(t, "\"chance\"\\s*:\\s*([0-9.]+)");
                if (m.Success) Chance = Mathf.Clamp01(float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception e) { Main.Log("config failed: " + e.Message); }
        }
    }
}
