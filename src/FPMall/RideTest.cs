using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using Il2CppKINEMATION;
using UnityEngine;
using FPModOption;

namespace FPMall
{
    // 2026-12-16：エレベーターの中で固まらないこと。上のボタンを押してから扉が開いて 5 秒後まで、全部のコマの時間を測る。
    //   FP_MALL_CHANCE=0 で流すと本編の階だけの基準になる。FP_MALL_RIDES で乗る回数
    public static class RideTest
    {
        public static void Register() { TestMode.ExternalScenarios["mallride"] = Steps; TestMode.Hold = () => LoadScreen.Covering || Floor.Assembling || (Floor.Checking && !_recording); }   // ロード画面で最初の階を預かっている間はテストを進めない（エレベーターに先に乗ると階が作られない）
        static void Log(string m) => Main.Log("[ride] " + m);
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }

        sealed class Rec { public int No; public bool Mall; public int Agents, OnNav, Movers; public float Far; public float Low = 9f, LowAt; public float Longest, LongestAt, Avg, OpenAt = -1f; public int Over50, Over100, Frames; public string Worst = ""; public bool Done; }
        static readonly List<Rec> Recs = new(); static bool _recording;
        public static bool DoorMoves(LevelElevator el) { try { return el?.Anims != null && el.Anims.isPlaying; } catch { return false; } }
        static Transform Leaf(LevelElevator el) { foreach (var t in el.GetComponentsInChildren<Transform>(true)) if (t.name == "Door_R_01") return t; return null; }
        static System.Collections.IEnumerator Record(LevelElevator el, int no)
        {
            var r = new Rec { No = no }; Recs.Add(r); _recording = true; var all = new List<(float t, float ms, string st)>(); float t0 = Time.realtimeSinceStartup; bool closed = false, built = false, lastAnim = false; int b0 = Floor.Built; uint seed0 = el.LevelBuilder?.Config?.Seed ?? 0;
            var leaf = Leaf(el); Vector3 shut = Vector3.zero; var sw = System.Diagnostics.Stopwatch.StartNew(); float openT = -1f;
            while (true)
            {
                yield return null; float ms = (float)sw.Elapsed.TotalMilliseconds; sw.Restart(); float t = Time.realtimeSinceStartup - t0; if (el == null) break;
                bool nowBuilt = Floor.Built > b0 || (el.LevelBuilder?.Config?.Seed ?? 0) != seed0; if (nowBuilt && !built) { built = true; if (leaf != null) shut = leaf.localPosition; }
                bool anim = DoorMoves(el); if (anim && !built) closed = true; if (anim != lastAnim) { string cl = ""; try { foreach (var o in el.Anims) { var a = o.Cast<AnimationState>(); if (a != null && a.enabled) cl += a.name + " "; } } catch (Exception e) { cl = e.Message; } Log($"ride {no} at {t:0.00} s: elevator animation {(anim ? "plays " + cl : "stopped")}, assembling {Floor.Assembling}"); lastAnim = anim; }
                string st = !built ? (closed ? "closed, before the build" : "doors closing") : openT >= 0f ? "doors open" : Floor.Assembling ? "assembling" : "game setup";
                all.Add((t, ms, st)); var pf = Refs.Fps; if (pf != null && openT < 0f) { float d = pf.transform.position.y - el.transform.position.y; if (d < r.Low) { r.Low = d; r.LowAt = t; } }
                if (built && openT < 0f && leaf != null && (leaf.localPosition - shut).magnitude > 0.15f) { openT = t; if (Floor.Assembling) Log($"ride {no}: THE DOORS OPENED DURING THE ASSEMBLY"); var pl = Refs.Fps; if (pl != null) { var lp2 = el.levelParent; Log($"ride {no}: doors open, player {Vector3.Distance(pl.transform.position, el.transform.position):0.0} m from the cabin at {pl.transform.position}, rooms {(lp2 != null ? lp2.childCount : -1)}, elevator '{el.name}'"); } }
                if (openT >= 0f && t > openT + 5f) break;
                if (t > 150f) { Log("ride " + no + ": doors did not open within 150 s"); break; }
            }
            r.Mall = Floor.Active; r.OpenAt = openT; r.Frames = all.Count; r.Avg = all.Average(x => x.ms);
            foreach (var x in all) { if (x.ms > r.Longest) { r.Longest = x.ms; r.LongestAt = x.t; } if (x.ms > 50f) r.Over50++; if (x.ms > 100f) r.Over100++; }
            r.Worst = string.Join(", ", all.OrderByDescending(x => x.ms).Take(10).Select(x => $"{x.ms:0} ms at {x.t:0.0} s ({x.st})"));
            Log($"ride {no} ({(r.Mall ? "mall" : "game floor")}): doors open at {openT:0.0} s, frames {r.Frames}, avg {r.Avg:0.0} ms, longest {r.Longest:0} ms, over 50 ms {r.Over50}, over 100 ms {r.Over100}; {r.Worst}");
            foreach (var g in all.GroupBy(x => x.st)) { var l = g.Select(x => x.ms).OrderBy(x => x).ToList(); Log($"ride {no}   {g.Key}: {l.Sum() / 1000f:0.0} s, frames {l.Count}, avg {l.Average():0.0} ms, 99% {l[(int)(l.Count * .99f)]:0} ms, longest {l[^1]:0} ms"); }
            if (r.Mall) Log($"ride {no} assembly: {Floor.LastAssemble}");
            MelonLoader.MelonCoroutines.Start(Enemies(r));
            r.Done = true; _recording = false;
        }
        // 試験用：出口のボタンを押した後、どのエレベーターがどう動くか
        static bool _hooked;
        static System.Collections.IEnumerator ExitDiag()
        {
            if (!_hooked) { _hooked = true; try { Application.add_logMessageReceived(new Action<string, string, LogType>((m, st, ty) => { if (ty == LogType.Exception || ty == LogType.Error || m == "Destroyed") Log($"[unity {ty}] {m} | {(st ?? "").Replace('\n', ' ')}"); })); } catch (Exception e) { Log("log hook failed: " + e.Message); } }
            float t0 = Time.realtimeSinceStartup; float next = 0f;
            while (Time.realtimeSinceStartup - t0 < 14f)
            {
                yield return null; float t = Time.realtimeSinceStartup - t0; if (t < next) continue; next += 1f;
                try { Log($"[exit] +{t:0.0} s player {Refs.Fps?.transform.position} parent '{Refs.Fps?.transform.parent?.name}'; " + string.Join(" | ", Resources.FindObjectsOfTypeAll<LevelElevator>().Where(e => e.gameObject.scene.IsValid()).Select(e => $"{e.name} under '{e.transform.parent?.name}' root '{e.transform.root.name}' at {e.transform.position} active {e.gameObject.activeInHierarchy} enabled {e.enabled} floor {e.CurrentFloor} builder {(e.LevelBuilder != null)} level {(e.levelParent != null ? e.levelParent.childCount.ToString() : "none")} anim {DoorMoves(e)}"))); }
                catch (Exception e) { Log("[exit] " + e.Message); }
            }
        }
        // 試験用：出口の部屋に付いている部品と、イベントのつなぎ先
        static void ExitParts(LevelElevator ex)
        {
            if (ex == null) { Log("[parts] no exit"); return; }
            var room = ex.transform.parent != null ? ex.transform.parent : ex.transform;
            foreach (var c in room.GetComponentsInChildren<MonoBehaviour>(true))
            {
                try
                {
                    if (c == null) continue; var ty = c.GetIl2CppType(); string n = ty.FullName; if (n.StartsWith("UnityEngine.Rendering") || n.StartsWith("UnityEngine.UI") || n.Contains("Loot")) continue;
                    string p = c.name; for (var q = c.transform.parent; q != null && q != room; q = q.parent) p = q.name + "/" + p;
                    string ev = "";
                    foreach (var fi in ty.GetFields((Il2CppSystem.Reflection.BindingFlags)52))
                    {
                        var v = fi.GetValue(c); if (v == null) continue; string ft = fi.FieldType.FullName;
                        var ue = v.TryCast<UnityEngine.Events.UnityEventBase>();
                        if (ue != null) { for (int i = 0; i < ue.GetPersistentEventCount(); i++) ev += $" {fi.Name}->{ue.GetPersistentTarget(i)?.name}({ue.GetPersistentTarget(i)?.GetIl2CppType().Name}).{ue.GetPersistentMethodName(i)}"; }
                        else if (ft.Contains("Elevator") || ft.Contains("GameObject") || ft.Contains("Behaviour") || ft == "System.Boolean") ev += $" {fi.Name}={v.ToString()}";
                    }
                    Log($"[parts] {p} : {n} enabled {c.enabled} active {c.gameObject.activeInHierarchy}{ev}");
                }
                catch (Exception e) { Log("[parts] " + e.Message); }
            }
            foreach (var c in room.GetComponentsInChildren<Collider>(true)) if (c.isTrigger) Log($"[parts] trigger {c.transform.parent?.name}/{c.name} layer {c.gameObject.layer} bounds {c.bounds}");
        }
        // 試験用：ボタンから 12 秒間、プレイヤーの高さと足元の物
        static string PathOf(Transform t) { string p = t.name; for (var q = t.parent; q != null; q = q.parent) p = q.name + "/" + p; return p; }
        static System.Collections.IEnumerator FeetDiag(LevelElevator el)
        {
            foreach (var c in el.GetComponentsInChildren<Collider>(true)) if (el.levelParent == null || !c.transform.IsChildOf(el.levelParent)) Log($"[feet] cabin collider {PathOf(c.transform)} {c.GetIl2CppType().Name} on {c.enabled} active {c.gameObject.activeInHierarchy} trigger {c.isTrigger} layer {c.gameObject.layer} bounds {c.bounds}");
            float t0 = Time.realtimeSinceStartup, next = 0f; string last = "";
            while (el != null && Time.realtimeSinceStartup - t0 < 12f)
            {
                yield return null; float t = Time.realtimeSinceStartup - t0; var f = Refs.Fps; if (f == null) continue;
                string under = ""; try { foreach (var h in Physics.RaycastAll(f.transform.position + Vector3.up * .6f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore)) if (h.collider.transform.root != f.transform.root) under += $" {PathOf(h.collider.transform)}({h.distance - .6f:0.00} m, layer {h.collider.gameObject.layer})"; } catch { }
                if (t < next && (under == last || under.Length * last.Length > 0)) continue; last = under; next = t + .5f;
                var cc = f.GetComponent<CharacterController>(); Log($"[feet] +{t:0.00} s y {f.transform.position.y:0.00} (cabin {el.transform.position.y:0.00}) cc {cc?.enabled} grounded {cc?.isGrounded} under:{(under == "" ? " nothing" : under)}");
            }
        }
        // 着いてから 55 秒：湧いた敵が歩ける場所に立っていて、歩いているか
        static System.Collections.IEnumerator Enemies(Rec r)
        {
            var pos = new Dictionary<int, Vector3>(); var walked = new Dictionary<int, float>(); var nav = new Dictionary<int, bool>(); float t0 = Time.realtimeSinceStartup;
            int tick = 0;
            while (Time.realtimeSinceStartup - t0 < 55f)
            {
                if (Environment.GetEnvironmentVariable("FP_MALL_STILL") == "1" && tick++ % 10 == 9)
                    try
                    {
                        foreach (var c in UnityEngine.Object.FindObjectsOfType<Il2CppEnemyAI.StateController>(false))
                        {
                            if (c == null) continue; var l = c.patrolWayPoints; var g = c.generalStats; var nv = c.nav; string wd = l == null ? "none" : string.Join("/", Enumerable.Range(0, l.Count).Select(i => l[i] == null ? "null" : $"{(l[i].position - c.transform.position).magnitude:0.0}"));
                            Log($"[ai] ride {r.No} +{Time.realtimeSinceStartup - t0:0} s {c.transform.parent?.name}#{c.GetInstanceID()} {c.currentState?.name} on {c.enabled} active {c.aiActive} idx {c.waypointIndex} wp dist {wd} paused {c.paused} timer {c.pauseTimer:0.0} before {c.pauseBeforeMove:0.0} speed {nv?.speed} vel {(nv != null ? nv.velocity.magnitude : -1f):0.0} path {nv?.hasPath}/{nv?.pathPending} rest {(nv != null && nv.isOnNavMesh ? nv.remainingDistance : -1f):0.0} stop {nv?.stoppingDistance} wait {g?.patrolWaitTime} pspeed {g?.patrolSpeed} cull {c.cullingRange} player {(Refs.Fps != null ? (Refs.Fps.transform.position - c.transform.position).magnitude : -1f):0}");
                        }
                    }
                    catch (Exception e) { Log("[ai] " + e.Message); }
                float n = Time.realtimeSinceStartup + .5f; while (Time.realtimeSinceStartup < n) yield return null;
                try
                {
                    foreach (var h in UnityEngine.Object.FindObjectsOfType<Il2CppEnemyAI.EnemyHealth>(false))
                    {
                        if (h == null || h.health <= 0f) continue; int id = h.GetInstanceID(); var p = h.transform.position;
                        if (pos.TryGetValue(id, out var q)) { var d = p - q; d.y = 0f; if (d.magnitude > .05f) walked[id] += d.magnitude; } else walked[id] = 0f;
                        pos[id] = p; nav[id] = UnityEngine.AI.NavMesh.SamplePosition(p, out _, 1.2f, UnityEngine.AI.NavMesh.AllAreas);
                    }
                }
                catch (Exception e) { Log("enemies: " + e.Message); yield break; }
            }
            try   // 止まったままの敵：どこに居て、道があるか
            {
                Log($"[still] time scale {Time.timeScale}, physics {Physics.simulationMode}, player {(Refs.Fps != null ? Refs.Fps.transform.position.ToString("F1") : "?")}");
                var pp = Refs.Fps != null ? Refs.Fps.transform.position : Vector3.zero; bool pn = UnityEngine.AI.NavMesh.SamplePosition(pp, out var ph, 2f, UnityEngine.AI.NavMesh.AllAreas);
                foreach (var c in UnityEngine.Object.FindObjectsOfType<Il2CppEnemyAI.StateController>(false))
                {
                    if (c == null) continue; var l = c.patrolWayPoints; string w = "";
                    if (l != null) for (int i = 0; i < l.Count; i++)
                    {
                        var t = l[i]; if (t == null) { w += " [null]"; continue; } string st = "off the ground";
                        if (UnityEngine.AI.NavMesh.SamplePosition(t.position, out var wh, 1f, UnityEngine.AI.NavMesh.AllAreas)) { var np = new UnityEngine.AI.NavMeshPath(); UnityEngine.AI.NavMesh.CalculatePath(c.transform.position, wh.position, UnityEngine.AI.NavMesh.AllAreas, np); st = $"{np.status} {(wh.position - t.position).magnitude:0.00} m off"; }
                        w += $" [{t.name} in {t.parent?.name} {t.position:F1} {st}]";
                    }
                    Log($"[still] wp {c.transform.name} at {c.transform.position:F1} state {c.currentState?.name} index {c.waypointIndex} count {(l == null ? -1 : l.Count)}:{w}");
                }
                foreach (var h in UnityEngine.Object.FindObjectsOfType<Il2CppEnemyAI.EnemyHealth>(false))
                {
                    if (h == null || !walked.TryGetValue(h.GetInstanceID(), out var w)) continue; var root = h.transform; var ag = root.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() ?? root.GetComponentInChildren<UnityEngine.AI.NavMeshAgent>(); var ep = root.position;
                    string path = "no ground"; if (pn && UnityEngine.AI.NavMesh.SamplePosition(ep, out var eh, 2f, UnityEngine.AI.NavMesh.AllAreas)) { var np = new UnityEngine.AI.NavMeshPath(); UnityEngine.AI.NavMesh.CalculatePath(eh.position, ph.position, UnityEngine.AI.NavMesh.AllAreas, np); path = np.status.ToString(); }
                    Log($"[still] {PathOf(root)} walked {w:0.0} at {ep:F1} path to player {path}; agent {(ag == null ? "none" : $"{ag.name} at {ag.transform.position:F1} on {ag.enabled} active {ag.gameObject.activeInHierarchy} onNav {ag.isOnNavMesh}" + (ag.isOnNavMesh ? $" stopped {ag.isStopped} speed {ag.speed} vel {ag.velocity.magnitude:0.0} hasPath {ag.hasPath} {ag.pathStatus} dest {ag.destination:F1}" : ""))}");
                }
            }
            catch (Exception e) { Log("[still] " + e.Message); }
            // FP_MALL_APPROACH=1：休んでいる敵（AI が切れている）の 25 m 手前まで近づくと動き出すか
            if (r.Mall && Environment.GetEnvironmentVariable("FP_MALL_APPROACH") == "1")
            {
                Il2CppEnemyAI.StateController far = null; foreach (var c in UnityEngine.Object.FindObjectsOfType<Il2CppEnemyAI.StateController>(false)) if (c != null && !c.enabled) far = c;
                if (far == null) Log("[approach] no resting enemy");
                else
                {
                    var e0 = far.transform.position; Vector3 best = e0; float bd = 999f;
                    for (int i = 0; i < 400; i++)
                    {
                        var q = e0 + Quaternion.Euler(0f, i * 23f, 0f) * Vector3.forward * (18f + i % 13); if (!UnityEngine.AI.NavMesh.SamplePosition(q, out var qh, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                        float d = Mathf.Abs((qh.position - e0).magnitude - 25f); if (d < bd) { bd = d; best = qh.position; }
                    }
                    Log($"[approach] enemy resting at {e0:F1}, range {far.cullingRange}, player {(Refs.Fps.transform.position - e0).magnitude:0.0} m away -> moving to {(best - e0).magnitude:0.0} m"); Put(best + Vector3.up * 1.1f);
                    float w2 = 0f; var last = e0; bool woke = false; float ta = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - ta < 15f) { yield return null; if (far == null) break; woke |= far.enabled; w2 += (far.transform.position - last).magnitude; last = far.transform.position; }
                    Check($"a resting enemy wakes and walks when the player comes within its range (woke {woke}, walked {w2:0.0} m in 15 s)", woke && w2 > 2f);
                }
            }
            r.Agents = pos.Count; r.OnNav = nav.Values.Count(x => x); r.Movers = walked.Values.Count(x => x > 2f); r.Far = walked.Count > 0 ? walked.Values.Max() : 0f;
            Log($"ride {r.No} ({(r.Mall ? "mall" : "game floor")}) enemies in 55 s: {r.Agents}, on walkable ground {r.OnNav}, walked over 2 m {r.Movers}, farthest {r.Far:0.0} m");
        }
        static bool _left;
        static System.Collections.IEnumerator LeaveWhileAssembling(string hub)
        {
            float t0 = Time.realtimeSinceStartup; while (!Floor.Assembling && Time.realtimeSinceStartup - t0 < 10f) yield return null;
            if (!Floor.Assembling) { Log("no assembly to leave from"); yield break; }
            float t1 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t1 < 2f) yield return null;
            _left = Floor.Assembling; Log($"leaving for '{hub}' while assembling {_left}"); UnityEngine.SceneManagement.SceneManager.LoadScene(hub);
        }
        static LevelElevator _exit;
        internal static void Put(Vector3 p) { var fps = Refs.Fps; if (fps == null) return; var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false; fps.transform.position = p; if (cc != null) cc.enabled = true; }
        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>(); Wait(s, 4); float start0 = 0f;
            if (uint.TryParse(Environment.GetEnvironmentVariable("FP_MALL_SEED"), out var fs)) Floor.SeedForTest(fs);
            s.Add(("start run", () =>
            {
                // FP_MALL_TUNED=1：エンドレス調整（強さ 4・数 2・体力 2）で始める
                if (Environment.GetEnvironmentVariable("FP_MALL_TUNED") == "1") { var tt = Type.GetType("FPEndless.Tuning, FPEndless"); tt?.GetMethod("SetForTest")?.Invoke(null, new object[] { true, 4f, 2f, 2f }); Link.SetSurvivalTabletPage?.Invoke(0); if (Refs.Inv != null) Refs.Inv.DollarsCount = 200000f; Log($"tuned run asked (found {tt != null})"); }
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f; start0 = Time.realtimeSinceStartup;
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            s.Add(("after start", () => Log($"start of the run: first step {Time.realtimeSinceStartup - start0:0.0} s after the button")));
            Wait(s, 18);
            s.Add(("ride up", () => { var el = PlayTest.Start; MelonLoader.MelonCoroutines.Start(Record(el, 0)); PlayTest.Ride(el); }));
            int rides = int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_RIDES"), out var rn) ? rn : 3;
            for (int k = 1; k <= rides + 1; k++)
            {
                int no = k;
                for (int i = 0; i < 24; i++) { s.Add(("card", () => G1Test.PickCard())); Wait(s, 1); }
                s.Add(("invincible", () => { try { var p = UnityEngine.Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } }));
                if (k > rides) break;
                if (k == 2 && Environment.GetEnvironmentVariable("FP_MALL_SEEDONCE") == "1") s.Add(("free seed", () => Floor.SeedForTest(0)));
                s.Add(("walk into the exit room", () =>
                {
                    if (_recording) Log("still recording the last ride"); _exit = PlayTest.Exit(); if (_exit == null) { Log("no exit elevator"); return; }
                    Transform trig = null; foreach (var t in _exit.transform.parent.GetComponentsInChildren<OnTriggerAction>(true)) trig = t.transform;
                    if (trig == null) { Log("no trigger in the exit room"); return; } var col = trig.GetComponent<Collider>(); Put(col != null ? col.bounds.center : trig.position);
                }));
                Wait(s, 3);
                s.Add(("exit button", () =>
                {
                    if (_exit == null) return; Log($"exit elevator awake {_exit.enabled}, name '{_exit.name}', builder {_exit.LevelBuilder != null}"); if (!_exit.enabled) return;
                    if (Environment.GetEnvironmentVariable("FP_MALL_NAVDIAG") == "1") MelonLoader.MelonCoroutines.Start(FeetDiag(_exit));
                    MelonLoader.MelonCoroutines.Start(Record(_exit, no)); PlayTest.Ride(_exit);
                }));
            }
            if (Environment.GetEnvironmentVariable("FP_MALL_LEAVE") == "1")
            {
                string hub = Core.HubScene; int err0 = 0;
                s.Add(("walk in (leave)", () => PlayTest.WalkIn())); Wait(s, 3);
                s.Add(("button (leave)", () => { err0 = Floor.BuildErrors; PlayTest.RideExit(); MelonLoader.MelonCoroutines.Start(LeaveWhileAssembling(hub)); }));
                Wait(s, 16);
                s.Add(("leave result", () => Check($"leaving for the hub in the middle of the assembly is safe (left while assembling {_left}, assembling now {Floor.Assembling}, physics {Physics.simulationMode}, scene '{Main.CurrentScene}', new build errors {Floor.BuildErrors - err0})", _left && !Floor.Assembling && Physics.simulationMode == SimulationMode.FixedUpdate && Floor.BuildErrors == err0)));
            }
            if (Environment.GetEnvironmentVariable("FP_MALL_TUNED") == "1") s.Add(("tuned?", () => { var v = Type.GetType("FPEndless.Tuning, FPEndless")?.GetProperty("Active")?.GetValue(null); Check($"the run is a tuned run (active {v})", v is true); }));
            s.Add(("result", () =>
            {
                var m = Recs.Where(r => r.No > 0 && r.Done).ToList(); float lim = float.TryParse(Environment.GetEnvironmentVariable("FP_MALL_MAXMS"), out var mx) ? mx : 360f;   // 本編の階どうしの移動でも 360 ms 前後（部屋を置くコマ）
                foreach (var r in m) Check($"ride {r.No} ({(r.Mall ? "mall" : "game floor")}): no freeze from the button to 5 s after the doors open (longest {r.Longest:0} ms at {r.LongestAt:0.0} s, limit {lim:0}; doors open at {r.OpenAt:0.0} s)", r.OpenAt > 0f && r.Longest < lim);
                foreach (var r in m) Check($"ride {r.No}: enemies came, stand on walkable ground and walk (enemies {r.Agents}, on walkable ground {r.OnNav}, walked over 2 m {r.Movers}, farthest {r.Far:0} m)", r.Agents > 0 && r.OnNav >= r.Agents * 0.8f && r.Movers > 0);
                foreach (var r in m) Check($"ride {r.No}: the player stays on the cabin floor until the doors open (lowest {r.Low:0.00} m at {r.LowAt:0.0} s)", r.Low > -0.3f && r.Low < 5f);
                Check($"all rides were recorded ({m.Count}/{rides})", m.Count == rides);
                Check($"mall floors checked OK (ok {Floor.ValidOk}, failed {Floor.ValidFail}, build errors {Floor.BuildErrors}, parts built during the run {Floor.MidRunBuilds})", Floor.ValidFail == 0 && Floor.BuildErrors == 0 && Floor.MidRunBuilds == 0);
            }));
            Wait(s, 2); return s;
        }
    }
}
