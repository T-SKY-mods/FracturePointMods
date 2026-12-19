using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 5-4・7-3・7-4 の検証（autotest -Dev -Scenario mallplay、FP_MALL_CHANCE=1）：
    //   いくつかのシードで作った階ごとに
    //   - 5-4 出口のエレベーター部屋の入口が小物・戦利品・扉で塞がれていない
    //   - 7-3 全部の湧き位置と探す家具がナビメッシュの近くにあり、壁や小物に埋まっていない。探す家具は開けると中身が出る
    //   - 7-4 全部の敵の出現位置がナビメッシュ上で、埋まっていない
    //   最後に出口のエレベーターに乗って、実際に次の階へ進めるか（5-4）
    public static class PlayTest
    {
        public static void Register() { TestMode.ExternalScenarios["mallplay"] = Steps; }
        static void Log(string m) => Main.Log("[play] " + m);
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        internal static LevelElevator Start => Core.FindAll<LevelElevator>().Where(e => e.LevelBuilder != null).OrderByDescending(e => e.levelParent != null ? e.levelParent.childCount : -1).FirstOrDefault();
        static readonly uint[] Seeds = { 0, 11, 222, 3333, 44444, 5150 };
        static int _blocked, _lootBad, _lootAll, _searchBad, _searchAll, _spawnBad, _spawnAll, _floors, _opened, _openTried, _openItems;
        static readonly List<string> _bad = new();

        public static float Floor1Avg = -1f;
        static System.Collections.IEnumerator FrameCheck(string what)
        {
            var dts = new List<float>();
            for (int i = 0; i < 300; i++) { yield return null; dts.Add(Time.unscaledDeltaTime * 1000f); }
            float max = dts.Max(); dts.Sort(); float avg = dts.Average(), p99 = dts[(int)(dts.Count * 0.99f)];
            Log($"frames on {what}: avg {avg:0.0} ms ({1000f / avg:0} fps), 1% low {p99:0.0} ms, longest {max:0} ms");
            if (what.StartsWith("first")) { Floor1Avg = avg; yield break; }
            Check($"no frame drops on the {what}: longest frame {max:0} ms (< 250), avg {1000f / avg:0} fps vs first floor {(Floor1Avg > 0 ? (1000f / Floor1Avg).ToString("0") : "?")} fps", max < 250f && (Floor1Avg <= 0 || avg < Floor1Avg * 1.5f + 2f));
        }
        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            Wait(s, 4);
            s.Add(("start run", () =>
            {
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f;
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 18);
            s.Add(("ride up", () => Ride(Start)));
            Wait(s, 20);
            s.Add(("invincible", () => { G1Test.PickCard(); try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } }));
            // 1) 普通に作られた最初の階を調べる → 出口のエレベーターで次の階へ（作り直しの前に。作り直した階は出口の配線が本編の流れと違う）
            s.Add(("inspect first", () => { G1Test.PickCard(); try { Inspect(0); } catch (Exception e) { Log("inspect failed: " + e); _bad.Add("inspect exception"); } }));
            BoxLootShot.AddSteps(s, (l, n) => Wait(l, n), () => Start?.levelParent, 8);
            // 出口のエレベーターに乗って次の階へ
            if (Environment.GetEnvironmentVariable("FP_MALL_FIRSTGAME") == "1") { s.Add(("frames floor 1", () => MelonLoader.MelonCoroutines.Start(FrameCheck("first floor (game floor)")))); Wait(s, 8); }
            s.Add(("note floor", () => { _floorBefore = Core.FindAll<LevelElevator>().Max(e => e.CurrentFloor); _builtBefore = Floor.Built + Floor.Fallbacks; _roomsBefore = Rooms(); G1Test.PickCard(); }));
            if (uint.TryParse(Environment.GetEnvironmentVariable("FP_MALL_SEED"), out var fs)) s.Add(("force seed", () => Floor.SeedForTest(fs)));
            s.Add(("walk into the exit room", () => WalkIn())); Wait(s, 3);
            s.Add(("exit button", () => _carried = RideExit()));
            for (int i = 0; i < 15; i++) { s.Add(("card", () => G1Test.PickCard())); Wait(s, 1); }
            s.Add(("check next floor", () =>
            {
                int after = Core.FindAll<LevelElevator>().Max(e => e.CurrentFloor);
                var now = Rooms(); bool changed = now.Count > 0 && !now.Overlaps(_roomsBefore);
                Check($"5-4: riding the exit elevator reaches the next floor (exit elevator awake and button pressed {_carried}; floor {_floorBefore} -> {after}, built {_builtBefore} -> {Floor.Built + Floor.Fallbacks}, new rooms {changed})", _carried && (after > _floorBefore || Floor.Built + Floor.Fallbacks > _builtBefore || changed));
            }));
            // 2026-12-14：ラン中に固まらない・フレームレートが落ちない（FP_MALL_FIRSTGAME=1：1 階目は本編の階、エレベーターで上がった階がモール）
            if (Environment.GetEnvironmentVariable("FP_MALL_FIRSTGAME") == "1")
            {
                s.Add(("elevator check", () =>
                {
                    Check($"no freeze in the run: the later mall floor used the parts built at the run start (mall {Floor.Active}, mid-run malls {Floor.MidRunMalls}, parts built during the run {Floor.MidRunBuilds}, swap {Floor.MidRunSwapMs} ms)",
                          Floor.Active && Floor.MidRunMalls >= 1 && Floor.MidRunBuilds == 0 && Floor.MidRunSwapMs < 2000);
                    MelonLoader.MelonCoroutines.Start(FrameCheck("mall floor in the run"));
                }));
                Wait(s, 8);
            }
            Wait(s, 2);
            s.Add(("inspect second", () => { G1Test.PickCard(); try { Inspect(1); } catch (Exception e) { Log("inspect failed: " + e); _bad.Add("inspect exception"); } }));
            // 2) 同じ場所で別のシードを作り直して調べる
            int n = int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_SEEDS"), out var ns) ? Math.Clamp(ns, 1, Seeds.Length) : Seeds.Length;
            for (int i = 1; i < n; i++)
            {
                uint seed = Seeds[i];
                s.Add(("rebuild " + seed, () => Rebuild(seed))); Wait(s, 6);
                s.Add(("inspect " + seed, () => { G1Test.PickCard(); try { Inspect(seed); } catch (Exception e) { Log("inspect failed: " + e); _bad.Add("inspect exception"); } }));
            }
            s.Add(("open search furniture", () => { try { OpenSome(); } catch (Exception e) { Log("open failed: " + e); } }));
            s.Add(("open doors", () => { try { OpenDoors(); } catch (Exception e) { Log("door open failed: " + e); } }));
            Wait(s, 4);
            s.Add(("door result", () =>
            {
                int moved = 0;
                foreach (var (d, r0) in _doorRot)
                {
                    // 事務所と同じ扉は蹴破り式（breakOnBreach）：使うと壊れて通れるようになる。壊れて消えたら「開いた」
                    if (d == null || d.door == null) { Log($"door broken through: door {(d == null ? "destroyed" : "ok")}, leaf {(d != null && d.door != null ? "ok" : "destroyed")}"); moved++; continue; }
                    float ang = Quaternion.Angle(d.door.rotation, r0);
                    Log($"door {d.name}: turned {ang:F0} deg, isOpen {d.isOpen}, openAngle {d.openAngle}, speed {d.speed}");
                    if (ang > 20f) moved++;
                }
                if (Kit.Patterns) Check($"7-5: no door leaves on the mall floors, as the user asked on 2026-12-06 (play1 6); doors on the floor {_doorCount}", _doorCount == 0);
                else Check($"7-5: mall floors have the game's doors and they open like the office doors ({moved}/{_doorRot.Count} opened or broken through, doors on the floor {_doorCount})", _doorCount > 0 && _doorRot.Count > 0 && moved == _doorRot.Count);
            }));
            s.Add(("open result", () =>
            {
                Check($"7-3: search furniture rolls its contents when opened ({_opened}/{_openTried}, items {_openItems})", _openTried > 0 && _opened == _openTried && _openItems > 0);
                Check($"5-3: no module entrance is blocked inside the module (modules with blocked entrances {Kit.Blocked})", Kit.Blocked == 0);
                Check($"5-4: no exit elevator entrance is blocked ({_floors - _blocked}/{_floors})", _floors > 0 && _blocked == 0);
                Check($"7-3: every loot point is on the walkable area and not inside walls ({_lootAll - _lootBad}/{_lootAll})", _lootAll > 0 && _lootBad == 0);
                Check($"7-3: every search furniture is reachable and not inside walls ({_searchAll - _searchBad}/{_searchAll})", _searchAll > 0 && _searchBad == 0);
                Check($"7-4: every enemy spawn is on the walkable area and not inside walls ({_spawnAll - _spawnBad}/{_spawnAll})", _spawnAll > 0 && _spawnBad == 0);
                foreach (var b in _bad.Take(30)) Log("bad: " + b);
            }));
            Wait(s, 2);
            return s;
        }
        static int _floorBefore, _builtBefore; static bool _carried; static HashSet<IntPtr> _roomsBefore = new();
        static HashSet<IntPtr> Rooms() { var h = new HashSet<IntPtr>(); var lp = Start?.levelParent; for (int i = 0; lp != null && i < lp.childCount; i++) h.Add(lp.GetChild(i).gameObject.Pointer); return h; }

        internal static LevelElevator Exit()
        {
            var st = Start; if (st == null) return null;
            // 今の階の出口の部屋（EndOfFloor）の中のエレベーター
            var lp = st.levelParent;
            for (int i = 0; lp != null && i < lp.childCount; i++)
            {
                var m = lp.GetChild(i); if (Floor.OldRooms.Contains(m.gameObject.Pointer) || !m.name.Contains("EndOfFloor")) continue;
                var e = m.GetComponentInChildren<LevelElevator>(true); if (e != null) return e;
            }
            Log("exit room has no LevelElevator; using the farthest one");
            return Core.FindAll<LevelElevator>().Where(e => e != null && e.Pointer != st.Pointer).OrderByDescending(e => Vector3.Distance(e.transform.position, st.transform.position)).FirstOrDefault();
        }

        // 本当の乗り方（2026-12-16）：出口の部屋の入口の感知範囲に入る → 出口のエレベーターが起きて扉が開く（本編の OnTriggerAction）→ 箱の中で上のボタン
        internal static LevelElevator ExitEl;
        internal static void WalkIn()
        {
            ExitEl = Exit(); if (ExitEl == null) { Log("no exit elevator"); return; }
            Transform trig = null; foreach (var t in ExitEl.transform.parent.GetComponentsInChildren<OnTriggerAction>(true)) trig = t.transform;
            if (trig == null) { Log("no trigger in the exit room"); return; }
            var col = trig.GetComponent<Collider>(); RideTest.Put(col != null ? col.bounds.center : trig.position);
        }
        internal static bool RideExit()
        {
            if (ExitEl == null || !ExitEl.enabled) { Log($"the exit elevator did not wake up ({(ExitEl == null ? "none" : ExitEl.name)})"); return false; }
            Ride(ExitEl); return true;
        }

        // 箱の中央の床（EnterCollider は扉のすぐ外で、前の階が消えると床が無くなって落ちる。2026-12-16）
        internal static Vector3 Cabin(LevelElevator el)
        {
            foreach (var m in el.GetComponentsInChildren<MeshCollider>(true)) if (m.name == "Elevator" && (el.levelParent == null || !m.transform.IsChildOf(el.levelParent))) { var b = m.bounds; return new Vector3(b.center.x, el.transform.position.y + .05f, b.center.z); }
            return el.transform.position;
        }

        // エレベーターの中へ移って「上」のボタンを押す（ゲームの普通の乗り方）
        internal static void Ride(LevelElevator el)
        {
            var fps = Refs.Fps; if (el == null || fps == null) { Log("no elevator to ride"); return; }
            var p = Cabin(el);
            var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false;
            fps.transform.position = p; if (cc != null) cc.enabled = true;
            var b = Core.FindAll<ElevatorButton>().FirstOrDefault(x => x.type == ElevatorButton.ButtonType.Up && x.elevator != null && x.elevator.Pointer == el.Pointer && !x.activated);
            Log($"ride '{el.name}' at {el.transform.position:F1} parent '{el.transform.parent?.name}' floor {el.CurrentFloor}, button {(b != null)}, elevators {string.Join(", ", Core.FindAll<LevelElevator>().Select(e => $"{e.name}@{e.transform.position:F0} floor {e.CurrentFloor} builder {(e.LevelBuilder != null)}"))}");
            if (b != null) b.Interact(); else el.MoveToNextFloor();
            _exitButton = b;
        }
        static ElevatorButton _exitButton;

        internal static void Rebuild(uint seed)
        {
            var el = Start; var d = el?.LevelBuilder; if (d == null) return;
            if (!Floor.Swap()) { Log("swap failed"); return; }
            RideTest.Put(Cabin(el));   // 部屋の中に立ったまま作り直すと、床が消えて落ちる
            Floor.MarkActiveForTest(seed); d.SetSeed((int)seed); d.Build();
        }

        // 埋まり：その点の少し上に小さな球を置いて、トリガーでない当たり判定（自分の家具を除く）と重なるか
        static bool Buried(Vector3 p, float r, Transform self)
        {
            foreach (var c in Physics.OverlapSphere(p, r, ~0, QueryTriggerInteraction.Ignore))
            {
                if (self != null && c.transform.IsChildOf(self)) continue;
                if (c.GetComponentInParent<CharacterController>() != null) continue;
                if (c.GetComponentInParent<Il2CppEnemyAI.EnemyHealth>() != null) continue;   // 倒れた敵の体
                bool body = false; for (var t = c.transform; t != null; t = t.parent) if (t.name.Contains("_enemy(Clone)") || t.name == "PuppetMaster") body = true; if (body) continue;   // 近くに立っている敵の体（EnemyHealth の親子の外にある部分）
                return true;
            }
            return false;
        }

        static void Inspect(uint seed)
        {
            var st = Start; var lp = st?.levelParent; if (lp == null) return;
            if (!Floor.Active) { Log($"seed {seed}: not a mall floor ({Floor.LastReport})"); return; }
            _floors++;
            // モールの部屋の中だけを見る（本編の部屋は対象外）
            bool Old(Transform t) { var r = t; while (r.parent != null && r.parent != lp) r = r.parent; return Floor.OldRooms.Contains(r.gameObject.Pointer) || !Floor.IsMall(r.name); }
            int mallRooms = 0; for (int i = 0; i < lp.childCount; i++) if (!Floor.OldRooms.Contains(lp.GetChild(i).gameObject.Pointer) && Floor.IsMall(lp.GetChild(i).name)) mallRooms++;
            if (mallRooms == 0) { Log($"seed {seed}: no mall rooms on this floor (a game floor), skipped"); _floors--; return; }
            // 7-3 戦利品の湧き位置（床の上に物が出る点）
            foreach (var x in lp.GetComponentsInChildren<LootSpawnPoint>(false))
            {
                if (Old(x.transform)) continue; _lootAll++;
                var p = x.transform.position; bool nav = NavMesh.SamplePosition(p, out var h, 1.5f, NavMesh.AllAreas);
                // 棚の上の点（高さ 1.4 m）は高さだけで 1.5 m を使い切る → 点の真下から横 1.0 m 以内に立てる床があるかを見る（手の届く距離。基準は床の点より厳しい）
                for (float dy = 0.6f; !nav && dy <= 1.65f; dy += 0.35f) nav = NavMesh.SamplePosition(p - Vector3.up * dy, out h, 1.0f, NavMesh.AllAreas) && h.position.y < p.y - 0.3f;
                bool buried = Buried(p + Vector3.up * 0.15f, 0.08f, x.transform);
                if (!nav || buried) { _lootBad++; _bad.Add($"seed {seed} loot {Path(x.transform, lp)} nav {nav} buried {buried} by {string.Join(",", Physics.OverlapSphere(p + Vector3.up * 0.15f, 0.1f, ~0, QueryTriggerInteraction.Ignore).Where(c => !c.transform.IsChildOf(x.transform)).Select(c => Path(c.transform, lp)).Take(4))} at {lp.InverseTransformPoint(p):F2}"); }
            }
            // 探す家具：手前 0.9 m のどこかがナビメッシュで、家具の中心が他の物に埋まっていない
            foreach (var x in lp.GetComponentsInChildren<LootableChanceItems>(false))
            {
                if (Old(x.transform) || x.GetComponentInParent<Il2CppEnemyAI.EnemyHealth>() != null) continue; _searchAll++;
                if (x.name.StartsWith(LootLayout.SearchName))
                {   // 棚・引き出しの面：前 0.75 m に歩いて立て、目の高さから見て最初に当たるのがその面
                    //   家具の種類ごとに付けた箱（unify）は家具を丸ごと包み、向きを持たない → 4 方向のどこかから見えて立てれば良い（2026-12-15。以前は常に +z を見ていて、正しい家具を不合格にしていた）
                    var sp = x.transform.position; bool okF = false; string why = "no place to stand"; bool uni = x.name.StartsWith(LootLayout.SearchName + " unify"); var bc = x.GetComponent<BoxCollider>();
                    foreach (var f in uni ? new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left } : new[] { x.transform.forward })
                    {
                        float dist = 0.75f + (uni && bc != null ? Mathf.Abs(Vector3.Dot(bc.bounds.extents, f)) : 0f); var stand = new Vector3(sp.x, uni ? x.transform.position.y - (bc != null ? bc.bounds.extents.y : 0f) : sp.y, sp.z) + f * dist;
                        if (!NavMesh.SamplePosition(stand, out var nh, 1.6f, NavMesh.AllAreas) || Vector2.Distance(new Vector2(nh.position.x, nh.position.z), new Vector2(stand.x, stand.z)) >= 0.5f) continue;
                        foreach (float eh in new[] { 1.6f, 1.0f })
                        {
                            var eye = nh.position + Vector3.up * eh; if (Physics.Raycast(eye, sp - eye, out var fh, 4f, ~0, QueryTriggerInteraction.Ignore) && fh.transform == x.transform) { okF = true; break; }
                            why = fh.transform != null ? "hidden by " + Path(fh.transform, lp) : "nothing hit";
                        }
                        if (okF) break;
                    }
                    if (!okF && uni && bc != null)
                    {   // 4 方向の真ん中だけでなく、家具のまわりを歩いて立てる所すべてから、箱の見えている面を狙う（実際の遊び方。立つ所と箱の間に何かあれば不合格のまま）
                        var bb = bc.bounds; var first = why; int stands = 0;
                        for (float u = -bb.extents.x - 0.75f; u <= bb.extents.x + 0.76f && !okF; u += 0.25f)
                            for (float v = -bb.extents.z - 0.75f; v <= bb.extents.z + 0.76f && !okF; v += 0.25f)
                            {
                                if (Mathf.Abs(u) < bb.extents.x + 0.3f && Mathf.Abs(v) < bb.extents.z + 0.3f) continue;
                                var sv = new Vector3(bb.center.x + u, bb.min.y, bb.center.z + v); if (!NavMesh.SamplePosition(sv, out var h2, 0.6f, NavMesh.AllAreas) || Vector2.Distance(new Vector2(h2.position.x, h2.position.z), new Vector2(sv.x, sv.z)) > 0.12f) continue; stands++;
                                var ey = h2.position + Vector3.up * 1.6f; foreach (var aim in new[] { bb.ClosestPoint(ey), bb.ClosestPoint(h2.position + Vector3.up * 0.6f) }) { var dir = aim - ey; if (Physics.Raycast(ey, dir, out var h3, dir.magnitude + 0.1f, ~0, QueryTriggerInteraction.Ignore) && h3.transform == x.transform && h3.distance < 2f) { okF = true; break; } }
                            }
                        why = first + $" (stands tried {stands})";
                    }
                    if (!okF) _bad.Add($"seed {seed} search {Path(x.transform, lp)} {why}");
                    if (!okF) _searchBad++; continue;
                }
                var p = x.transform.position; bool nav = false;
                foreach (var d in new[] { x.transform.forward, -x.transform.forward, x.transform.right, -x.transform.right })
                    if (NavMesh.SamplePosition(p + d * 0.9f, out var h, 0.8f, NavMesh.AllAreas)) { nav = true; break; }
                var root = x.transform.parent != null ? x.transform.parent : x.transform;
                bool buried = Buried(p + Vector3.up * 0.4f, 0.05f, root);
                if (!nav || buried) { _searchBad++; _bad.Add($"seed {seed} search {Path(x.transform, lp)} nav {nav} buried {buried}"); }
            }
            // 7-4 敵の出現位置
            foreach (var x in lp.GetComponentsInChildren<EnemySpawner>(false))
            {
                if (Old(x.transform)) continue; _spawnAll++;
                var p = x.transform.position; bool nav = NavMesh.SamplePosition(p, out var h, 1.0f, NavMesh.AllAreas);
                bool buried = Buried((nav ? h.position : p) + Vector3.up * 0.9f, 0.3f, x.transform);
                if (!nav || buried) { _spawnBad++; string by = ""; foreach (var c in Physics.OverlapSphere((nav ? h.position : p) + Vector3.up * 0.9f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) { string q = c.name; for (var t = c.transform.parent; t != null && t != lp; t = t.parent) q = t.name + "/" + q; by += $" {q} (layer {c.gameObject.layer}, rigid {c.attachedRigidbody != null})"; } _bad.Add($"seed {seed} spawn {Path(x.transform, lp)} at {p} nav {nav} buried {buried} by{by}"); }
            }
            // 5-4 出口の入口：出口エレベーター部屋のつなぎ目の前後 1.2 m に、モールの小物・戦利品・扉がないか
            int blocked = 0;
            for (int i = 0; i < lp.childCount; i++)
            {
                var m = lp.GetChild(i); if (Floor.OldRooms.Contains(m.gameObject.Pointer) || !m.name.Contains("EndOfFloor")) continue;
                foreach (var c in m.GetComponentsInChildren<Il2CppDungeonArchitect.Frameworks.Snap.SnapConnection>(true))
                {
                    var cp = c.transform.position + Vector3.up * 1.1f;
                    var hits = Physics.OverlapBox(cp, new Vector3(0.6f, 0.8f, 1.2f), c.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
                    foreach (var h in hits)
                    {
                        var t = h.transform; while (t.parent != null && t.parent != lp) t = t.parent;
                        if (t == m) continue;                  // 出口の部屋そのもの（枠）
                        if (h.GetComponentInParent<Il2CppEnemyAI.EnemyHealth>() != null || h.GetComponentInParent<CharacterController>() != null) continue;   // 動く人（敵・プレイヤー）
                        var n = h.transform.name.ToLower();
                        if (n == "floor" || n.StartsWith("ceiling") || n.StartsWith("wall") || n.Contains("edge")) continue;
                        blocked++; _bad.Add($"seed {seed} exit entrance blocked by {Path(h.transform, lp)}");
                    }
                    foreach (var l in lp.GetComponentsInChildren<LootableChanceItems>(false)) if ((l.transform.position - c.transform.position).magnitude < 1.2f) { blocked++; _bad.Add($"seed {seed} exit entrance: search furniture {Path(l.transform, lp)}"); }
                }
            }
            if (blocked > 0) _blocked++;
            Log($"seed {seed}: loot {_lootAll} (bad {_lootBad}), search {_searchAll} (bad {_searchBad}), spawns {_spawnAll} (bad {_spawnBad}), exit blocked {blocked}; {Floor.LastReport}");
        }

        // いくつかの探す家具を実際に開けて、中身（拾える物）が増えるか
        static readonly List<(Door d, Quaternion r0)> _doorRot = new(); static int _doorCount;
        // モールの部品の中のゲームの扉を数え、3 枚まで「使う」（DoorInteraction.Interact）。数秒後に扉の板が回ったかを見る
        static void OpenDoors()
        {
            _doorRot.Clear(); _doorCount = 0; var seen = new HashSet<IntPtr>();
            foreach (var di in Core.FindAll<DoorInteraction>())
            {
                if (di == null || di.door == null || !di.gameObject.activeInHierarchy) continue;
                bool mall = false; for (var t = di.transform; t != null; t = t.parent) if (t.name == "doorset") { mall = true; break; }
                if (!mall) continue;
                if (!seen.Add(di.door.Pointer)) continue;
                _doorCount++;
                if (_doorRot.Count >= 3 || di.door.door == null) continue;
                _doorRot.Add((di.door, di.door.door.rotation));
                di.Interact();
                Log($"door used: {di.door.name} under {di.door.transform.parent?.name}/{di.door.transform.parent?.parent?.name}, isOpen {di.door.isOpen}, leaf {di.door.door.name} turned {Quaternion.Angle(di.door.door.rotation, _doorRot[_doorRot.Count - 1].r0):F0}");
            }
            Log($"doors: {_doorCount} in mall rooms, opened {_doorRot.Count}");
        }
        static void OpenSome()
        {
            var lp = Start?.levelParent; if (lp == null) return;
            var list = lp.GetComponentsInChildren<LootableChanceItems>(false).Where(x => Floor.IsMall(Root(x.transform, lp).name)).Take(12).ToList();
            foreach (var x in list)
            {
                _openTried++;
                try { x.Interact(); } catch (Exception e) { Log("interact: " + e.Message); }
                // 開けると中身の抽選（DroppedItems）が決まる。空の抽選（何も入っていない）もゲームの仕様としてあり
                int got = -1; try { got = x.DroppedItems?.Count ?? -1; } catch { }
                bool empty = false; try { empty = x.CoopEmptyRoll; } catch { }
                Log($"open {Path(x.transform, lp)}: rolled items {got}, empty roll {empty}, loot table {(x.loot != null ? x.loot.name : "none")}");
                if (got >= 0 && x.loot != null) { _opened++; _openItems += Math.Max(0, got); } else _bad.Add($"open {Path(x.transform, lp)}: no roll");
            }
        }
        static Transform Root(Transform t, Transform lp) { while (t.parent != null && t.parent != lp) t = t.parent; return t; }
        static string Path(Transform t, Transform lp) { var s = t.name; var p = t.parent; int k = 0; while (p != null && p != lp && k++ < 4) { s = p.name + "/" + s; p = p.parent; } return s; }
    }
}
