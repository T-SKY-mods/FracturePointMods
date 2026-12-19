using System;
using Il2Cpp;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 配置の自動チェック（PLACEMENT_REQUEST 3、FP_MALL_AUDIT=<シード数>）。
    //   シードごとに全部の部品を作り、組（Compose）を決め、物理で落とし（Settle）、戦利品を置き（LootPlace）、部屋ごとに調べる。
    //   めり込み・浮き・壁付け・場違い・出どころ・通り道・繰り返し・床の戦利品。撮影の条件は一斉撮影（camcheck）の記録で別に数える。
    //   結果は "audit ..." の行でログへ（tools/placement_audit.py が docs/rework/placement_report.md にまとめる）。
    public static partial class Audit
    {
        public static int Seeds => int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_AUDIT"), out var n) ? Math.Clamp(n, 0, 1000) : 0;
        static readonly Dictionary<string, int> Cats = new();
        static readonly Dictionary<string, (int n, string detail)> Where = new();
        static int _seeds, _rooms, _items;
        // 固定配置の床の物（追加依頼 1-3）：什器・壁のそば（1.2 m 以内）の床なら可。通り道の真ん中は違反のまま
        internal static bool NearProp(Vector3 p)
        {
            foreach (var c in Physics.OverlapCapsule(p + Vector3.up * 1.3f, p + Vector3.up * 1.6f, 1.2f, ~0, QueryTriggerInteraction.Ignore)) if (c.GetComponentInParent<CharacterController>() == null) return true;
            foreach (var c in Physics.OverlapSphere(p + Vector3.up * 0.75f, 1.2f * 0.5f, ~0, QueryTriggerInteraction.Ignore)) if (c.bounds.max.y > p.y + 0.5f) return true;
            return false;
        }
        static void V(string cat, string room, string obj, string detail)
        {
            if (LiveLog) { Main.Log($"[live] V {cat} | {room} | {obj} | {detail}"); return; }
            Cats[cat] = Cats.TryGetValue(cat, out var c) ? c + 1 : 1;
            var k = cat + "|" + room + "|" + obj;
            Where[k] = Where.TryGetValue(k, out var w) ? (w.n + 1, w.detail) : (1, detail);
        }

        public static void AddSteps(List<(string, Action)> s, Action<List<(string, Action)>, int> wait)
        {
            int n = Seeds;
            int i0 = int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_AUDIT_FROM"), out var f0) ? Math.Max(1, f0) : 1; for (int i = i0; i < i0 + n; i++) { uint seed = (uint)(i * 7919 + 13); s.Add(($"audit seed {i}", () => RunSeed(seed))); wait(s, 1); }
            s.Add(("audit report", Report));
        }

        static readonly Vector3 Origin = new(-3000f, 0f, -3000f);
        static void RunSeed(uint seed)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var root = new GameObject("FPMall audit"); root.SetActive(false);
            var all = Kit.All; var rooms = new List<Transform>();
            for (int i = 0; i < all.Count; i++)
            {
                var g = Object.Instantiate(all[i], root.transform); g.name = all[i].name;
                g.transform.position = Origin + new Vector3((i % 8) * 70f, 0f, (i / 8) * 70f);
                foreach (var x in g.GetComponentsInChildren<EnemySpawner>(true)) Object.DestroyImmediate(x);
                foreach (var x in g.GetComponentsInChildren<LootSpawnPoint>(true)) Object.DestroyImmediate(x);
                foreach (var x in g.GetComponentsInChildren<LootableChanceItems>(true)) Object.DestroyImmediate(x);
                rooms.Add(g.transform);
            }
            int before = Cats.Values.Sum();
            try
            {
                Compose.Run(root.transform, seed, record: false);
                root.SetActive(true);
                Physics.SyncTransforms();
                Settle.Run(rooms);
                Physics.SyncTransforms();
                if (Kit.Patterns) { Play2Fix.Run(rooms, false); Physics.SyncTransforms(); }
                var global = new Dictionary<string, int>();
                foreach (var r in rooms) { if (r == null) continue; try { CheckRoom(r, seed, global); } catch (Exception e) { Main.Log($"audit {r.name}: {e}"); } _rooms++; }
                foreach (var kv in global) if (Kit.GlobalCap.TryGetValue(kv.Key, out var cap) && kv.Value > cap) V("repeat", "(map)", kv.Key, $"{kv.Value} > cap {cap}");
            }
            catch (Exception e) { Main.Log("audit seed " + seed + ": " + e); }
            finally { Object.DestroyImmediate(root); }
            _seeds++;
            Main.Log($"audit seed {seed}: violations {Cats.Values.Sum() - before}, {sw.ElapsedMilliseconds} ms");
        }

        // ---- 場違い：部屋の種類ごとに置ける物 ----
        static readonly (string word, Kit.RK[] kinds)[] ItemRules =
        {
            ("mannequin", new[] { Kit.RK.Apparel, Kit.RK.Outdoor }), ("clothes_rack", new[] { Kit.RK.Apparel, Kit.RK.Outdoor }),   // アウトドアの店も服（ジャケット）を吊るす
            ("tent_dome", new[] { Kit.RK.Outdoor }), ("kayak_rack", new[] { Kit.RK.Outdoor }),
            ("tv_wall", new[] { Kit.RK.Electronics }), ("display_el", new[] { Kit.RK.Electronics }),
            ("food_stall", new[] { Kit.RK.FoodCourt, Kit.RK.FoodHall }),
            ("Toilet", new[] { Kit.RK.Toilet }), ("Washbasin", new[] { Kit.RK.Toilet }), ("HandDryer", new[] { Kit.RK.Toilet }), ("Urinal", new[] { Kit.RK.Toilet }),
            ("Dumpster", new[] { Kit.RK.Dock }), ("Generator", new[] { Kit.RK.Machine, Kit.RK.Works }),
            ("CashRegister", new[] { Kit.RK.Grocery, Kit.RK.Pharmacy, Kit.RK.Electronics, Kit.RK.Apparel, Kit.RK.Outdoor, Kit.RK.Bank, Kit.RK.FoodCourt }),
            ("bedroll", new[] { Kit.RK.BackHall, Kit.RK.Dock, Kit.RK.Storage, Kit.RK.Machine, Kit.RK.Security, Kit.RK.Stairs, Kit.RK.Locker, Kit.RK.Works, Kit.RK.Border, Kit.RK.Outdoor, Kit.RK.Electronics, Kit.RK.Apparel, Kit.RK.Mall, Kit.RK.Atrium, Kit.RK.SiteOffice }),
        };
        static readonly Dictionary<string, Kit.RK[]> ExtraSets = new()
        {
            { "stripped_fixtures", new[] { Kit.RK.Works } }, { "dropped_goods", new[] { Kit.RK.Grocery, Kit.RK.Pharmacy, Kit.RK.Electronics, Kit.RK.Apparel, Kit.RK.Outdoor, Kit.RK.Bank, Kit.RK.FoodCourt } },
        };
        static Kit.RK KindAt(Transform t, Transform room)
        {
            for (var p = t; p != null && p != room; p = p.parent)
            {
                var n = p.name;
                if (n.StartsWith("v:type:") || n.StartsWith("chosen type:")) { var ty = n.Substring(n.IndexOf(':', 2) + 1); int a = ty.IndexOf('@'); if (a >= 0) ty = ty.Substring(0, a); return Kit.KindOf("Shop_" + ty + "_A"); }
                if (n.StartsWith("unit:shop:")) return Kit.KindOf("Shop_" + n.Substring(10) + "_A");
            }
            return Kit.KindOf(room.name);
        }
        static string BaseName(Transform t)
        {
            var n = t.name; int k = n.IndexOf(" ~", StringComparison.Ordinal); if (k >= 0) n = n.Substring(0, k);
            if (n.StartsWith("prop ")) n = n.Substring(5); else if (n.StartsWith("model ")) n = n.Substring(6);
            return n;
        }
        static readonly string[] RubbleWords = { "rubble_a", "rubble_b", "rubble2", "ceiling_debris", "concrete chunk", "fallen slab" };
        static readonly string[] SourceWords = { "ceiling hole", "ceiling gap", "collapse hole", "wall breach", "half wall", "source:" };

        // 違和感の洗い出し（ログだけ、合否には入れない）：傾いた大物・床に沈んだ物・支えのない浮き
        static readonly Dictionary<string, (int n, string d)> OddSeen = new();
        static readonly int[] OddN = new int[5];
        static void Odd(Transform room, List<Transform> items, float fy)
        {
            foreach (var t in items)
            {
                OddN[0]++;
                if (t == null || !t.gameObject.activeInHierarchy) continue; var tg = Settle.TagOf(t); if (tg == "c" || tg == "w") continue;
                bool nested = false; for (var p = t.parent; p != null && p != room; p = p.parent) if (Settle.TagOf(p) != null) { nested = true; break; }
                if (nested) continue; OddN[1]++;
                var rs = t.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.GetComponent<MeshFilter>() is MeshFilter mf && !Settle.IsDecal(mf)).ToList(); if (rs.Count == 0) continue; OddN[2]++;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); float big = Mathf.Max(b.size.x, b.size.y, b.size.z); if (big < 0.6f) continue; OddN[3]++;
                string nm = BaseName(t), kind = null, d = "";
                float tilt = Vector3.Angle(t.up, room.up); float lie = Mathf.Min(tilt, Mathf.Abs(90f - tilt), Mathf.Abs(180f - tilt));
                if (lie > 6f) { kind = "tilt"; d = $"{tilt:0} deg"; }
                else if (b.min.y < fy - 0.08f && b.min.y > fy - 3f) { kind = "sunk"; d = $"{(fy - b.min.y):0.00} m under, top {b.max.y - fy:0.00}"; }
                else if (b.min.y > fy + 0.08f && tg != "x")
                {
                    var cs = t.GetComponentsInChildren<Collider>(false); foreach (var c0 in cs) c0.enabled = false;
                    bool sup = Physics.BoxCast(new Vector3(b.center.x, b.min.y + 0.03f, b.center.z), new Vector3(b.extents.x * 0.6f, 0.01f, b.extents.z * 0.6f), Vector3.down, Quaternion.identity, 0.08f, ~0, QueryTriggerInteraction.Ignore);
                    foreach (var c0 in cs) c0.enabled = true;
                    if (!sup) { kind = "float"; d = $"{b.min.y - fy:0.00} m up"; }
                }
                if (kind == null) continue; OddN[4]++;
                var lp = room.InverseTransformPoint(b.center); var k = $"{room.name} | {kind} | {nm} ~{tg}";
                d += $" at ({lp.x:0.0},{lp.z:0.0}) size {b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0} < {(t.parent != null ? t.parent.name : "")}";
                OddSeen[k] = OddSeen.TryGetValue(k, out var o) ? (o.n + 1, o.d) : (1, d);
            }
        }
        static void CheckRoom(Transform room, uint seed, Dictionary<string, int> global)
        {
            var info = Kit.InfoOf(room.name); if (info == null) return;
            var items = room.GetComponentsInChildren<Transform>(false).Where(t => Settle.TagOf(t) != null).ToList();
            _items += items.Count;
            float fy = room.position.y;
            try { Odd(room, items, fy); } catch (Exception e) { Main.Log("odd " + room.name + ": " + e.Message); }
            // 当たり判定のない物に一時的な当たり（めり込み・壁・浮きを調べるため）
            var temps = new List<GameObject>();
            foreach (var t in items) if (t.GetComponentInChildren<Collider>(false) == null) { Settle.AddTemp(t.gameObject, true); temps.Add(t.gameObject); }
            foreach (var mf in room.GetComponentsInChildren<MeshFilter>(false))
            {
                if (mf.sharedMesh == null || Settle.IsDecal(mf) || mf.GetComponent<Collider>() != null || Settle.TagOf(mf.transform) != null || Settle.InTagged(mf.transform, room) || mf.GetComponent<MeshRenderer>() == null) continue;
                var c = new GameObject(Settle.TmpName); c.transform.SetParent(mf.transform, false);
                var bc = c.AddComponent<BoxCollider>(); bc.center = mf.sharedMesh.bounds.center; bc.size = Vector3.Max(mf.sharedMesh.bounds.size, Vector3.one * 0.005f); temps.Add(c);
            }
            Physics.SyncTransforms();
            try
            {
                var seen = new HashSet<long>(); var pairs = new HashSet<string>();
                var roomUse = new Dictionary<string, int>();
                foreach (var t in items)
                {
                    var tg = Settle.TagOf(t); var bn = BaseName(t); string obj = bn + " ~" + tg;
                    // 場違い
                    var kind = KindAt(t, room);
                    foreach (var (w, ks) in ItemRules) if (bn.Contains(w) && !ks.Contains(kind) && !(w == "CashRegister" && t.parent != null && t.parent.name.StartsWith("kiosk"))) V("misplaced", room.name, obj, $"{bn} in {kind}");
                    // 繰り返し
                    if (Kit.SmallItems.Contains(bn)) { roomUse[bn] = roomUse.TryGetValue(bn, out var u) ? u + 1 : 1; global[bn] = global.TryGetValue(bn, out var gu) ? gu + 1 : 1; }
                    if (tg == "x" || tg == "c") continue;
                    var cols = t.GetComponentsInChildren<Collider>(false).Where(c => c.enabled && !c.isTrigger && !IsSearchBox(c.transform)).ToArray();
                    var rs = t.GetComponentsInChildren<Renderer>(false); if (rs.Length == 0) continue;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    // めり込み（物どうし・物と壁や床）
                    foreach (var ca in cols)
                    {
                        foreach (var cb in Physics.OverlapBox(ca.bounds.center, ca.bounds.extents + Vector3.one * 0.005f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (cb.transform.IsChildOf(t)) continue;
                            var ot = Owner(cb.transform, room); var otg = ot != null ? Settle.TagOf(ot) : null;
                            if (otg == "x" || otg == "c") continue; if (t.IsChildOf(cb.transform) || (cb.transform.parent != null && cb.transform.parent != room && t.IsChildOf(cb.transform.parent) && cb.name.EndsWith(" collider"))) continue;
                            if (cb.GetComponentInParent<CharacterController>() != null) continue;
                            if (Skip(cb.transform, room) || IsSearchBox(cb.transform)) continue;   // 漁る箱（当たりの見えない箱）は物ではない
                            long key = Math.Min(ca.GetInstanceID(), cb.GetInstanceID()) * 1000003L + Math.Max(ca.GetInstanceID(), cb.GetInstanceID()); if (!seen.Add(key)) continue;
                            if (cb is MeshCollider mc && !mc.convex && ca is MeshCollider ma && !ma.convex) continue;
                            if (bn == "food_stall" && cb.bounds.min.y > fy + info.H - 1.2f) continue;   // 登録した例外：屋台の排気ダクトは天井の中へ続く
                            if (Physics.ComputePenetration(ca, ca.transform.position, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out _, out var dist) && dist > 0.01f
                                && pairs.Add(Math.Min(t.GetInstanceID(), (ot ?? cb.transform).GetInstanceID()) + ":" + Math.Max(t.GetInstanceID(), (ot ?? cb.transform).GetInstanceID())))
                                V("penetration", room.name, obj, $"{dist * 100f:0}cm into {(ot != null ? BaseName(ot) : Path(cb.transform, room))} at {room.InverseTransformPoint(t.position).ToString("F1")} in {t.parent?.name}");
                        }
                    }
                    // 浮き・沈み（床置き・上置き・落とした物）
                    if (tg == "f" || tg == "t" || tg == "d")
                    {
                        float best = -99f, bestFloor = -99f; int hits = 0;
                        foreach (var o in new[] { Vector2.zero, new Vector2(0.3f, 0.3f), new Vector2(-0.3f, 0.3f), new Vector2(0.3f, -0.3f), new Vector2(-0.3f, -0.3f) })
                        {
                            var p0 = new Vector3(b.center.x + o.x * b.size.x, b.min.y + Mathf.Min(0.5f, b.size.y * 0.5f + 0.02f), b.center.z + o.y * b.size.z);
                            foreach (var h in Physics.RaycastAll(p0, Vector3.down, 2.5f, ~0, QueryTriggerInteraction.Ignore))
                            {
                                if (h.transform.IsChildOf(t) || Skip(h.transform, room)) continue;
                                var ot = Owner(h.transform, room); if (ot != null && Settle.TagOf(ot) == "c") continue;
                                if (h.point.y > best) best = h.point.y; hits++;
                                if (ot == null && h.point.y > bestFloor) bestFloor = h.point.y;   // 床・段・仮設の床など（置いた物ではない面）
                            }
                        }
                        // 落とした物（網・斜め・凹凸で光線が支えをすり抜ける）は、1 cm 下げたら何かに触れるかでも確かめる
                        bool touchBelow = false;
                        if (tg == "d" && (hits == 0 || b.min.y - best > 0.01f))
                            foreach (var ca in cols)
                            {
                                foreach (var cb in Physics.OverlapBox(ca.bounds.center + Vector3.down * 0.012f, ca.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                                {
                                    if (cb.transform.IsChildOf(t) || Skip(cb.transform, room)) continue;
                                    if (cb is MeshCollider mc2 && !mc2.convex && ca is MeshCollider ma2 && !ma2.convex) continue;
                                    if (Physics.ComputePenetration(ca, ca.transform.position + Vector3.down * 0.012f, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out var dd, out var dist2) && dist2 > 0.0005f && dd.y > 0.3f) { touchBelow = true; break; }
                                }
                                if (touchBelow) break;
                            }
                        if (touchBelow) { }
                        else if (hits == 0) V("floating", room.name, obj, "nothing below");
                        else if (b.min.y - best > 0.01f) V("floating", room.name, obj, $"{(b.min.y - best) * 100f:0}cm above support");
                        // 沈み：床・段（置いた物でない面）より下に底がある。置いた物との重なりは上のめり込みで測る（棚の下段の箱・瓦礫に載った板を沈みと数えない）
                        else if (bestFloor - b.min.y > 0.03f && tg != "d") V("penetration", room.name, obj, $"{(bestFloor - b.min.y) * 100f:0}cm sunk into the floor");
                    }
                    // 壁付け：背面が壁に接する
                    if (tg == "w")
                    {
                        bool touch = false;
                        foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                        {
                            // 背面の 9 点のどれかが壁に接する（金具・枠で背面が平らでない物）
                            var u1 = d.x != 0f ? Vector3.forward * b.extents.z : Vector3.right * b.extents.x; var u2 = Vector3.up * b.extents.y;
                            for (int ia = -1; ia <= 1 && !touch; ia++) for (int ib = -1; ib <= 1 && !touch; ib++)
                                {
                                    var face = b.center + Vector3.Scale(d, b.extents) + u1 * (ia * 0.8f) + u2 * (ib * 0.8f);
                                    foreach (var h in Physics.RaycastAll(face - d * 0.02f, d, 0.03f, ~0, QueryTriggerInteraction.Ignore))
                                        if (!h.transform.IsChildOf(t) && !Skip(h.transform, room)) { touch = true; break; }
                                }
                            if (touch) break;
                        }
                        if (!touch) { var wp = room.InverseTransformPoint(b.center); V("wall", room.name, obj, $"back not on a wall at ({wp.x:0.0},{wp.y:0.0},{wp.z:0.0}) < {t.parent?.name}"); }
                    }
                }
                foreach (var kv in roomUse) if (kv.Value > Kit.RoomCap) V("repeat", room.name, kv.Key, $"{kv.Value} in one room");
                // セットの場違い、瓦礫の出どころ
                foreach (var t in room.GetComponentsInChildren<Transform>(false))
                {
                    if (t.name.StartsWith("set:"))
                    {
                        var sn = t.name.Substring(4); var kind = KindAt(t, room);
                        var allow = Kit.SetAllowList.FirstOrDefault(x => x.set == sn).allow ?? (ExtraSets.TryGetValue(sn, out var ex) ? ex : null);
                        if (allow != null && !allow.Contains(kind) && sn != "ceiling_collapse" && sn != "wall_breach") V("misplaced", room.name, "set:" + sn, $"in {kind}");
                    }
                    var bn = t.name.ToLowerInvariant();
                    if (RubbleWords.Any(w => bn.Contains(w)) && (t.name.StartsWith("model ") || t.name.StartsWith("concrete chunk") || t.name.Contains("fallen slab")))
                    {
                        Transform set = null; for (var p = t.parent; p != null && p != room; p = p.parent) if (p.name == "set:ceiling_collapse" || p.name == "set:wall_breach") { set = p; break; }
                        bool src = set != null && set.GetComponentsInChildren<Transform>(true).Any(c => SourceWords.Any(w => c.name.StartsWith(w)));
                        if (!src) V("source", room.name, BaseName(t), set == null ? "rubble outside a collapse/breach set" : "set without a hole or breach");
                    }
                }
                // 戦利品：床の真ん中に置かない
                LootPlace.PlaceAll(room, seed);
                Physics.SyncTransforms();
                foreach (var t in room.GetComponentsInChildren<Transform>(false))
                {
                    if (!t.name.StartsWith("FPMall loot") || t.name == LootLayout.LootName + " group") continue;
                    if (LootPlace.Below(t.position, t, out var h) && h.point.y - fy < 0.25f && !Container(h.transform) && !(t.name.StartsWith(LootLayout.LootName) && NearProp(t.position))) V("loot", room.name, "loot point", $"on the floor at {room.InverseTransformPoint(t.position):0.0}");
                }
                Paths(room, info);
                if (Kit.Patterns) CheckRebuild(room, info, items);
                if (Kit.Patterns) try { CheckPlay2(room, info); } catch (Exception e) { Main.Log("play2 check " + room.name + ": " + e.Message); }
                var dl = Density.MeasureMall(room); if (dl != null) Main.Log(dl + " seed=" + seed);
            }
            finally { foreach (var g in temps) if (g != null) { if (g.name == Settle.TmpName) Object.DestroyImmediate(g); else Settle.RemoveTemp(g.transform); } Physics.SyncTransforms(); }
        }
        static bool Container(Transform t) { for (var p = t; p != null; p = p.parent) { var n = p.name; if (n.Contains("Locker") || n.Contains("Cabinet") || n.Contains("crate") || n.Contains("Crate")) return true; } return false; }
        // 調べない物：扉・つなぎ目の塞ぎ・プレイヤー
        static bool Skip(Transform t, Transform room) => !t.IsChildOf(room) || t.GetComponentInParent<CharacterController>() != null;
        // 通り道では扉（開けられる）と、つながっていないつなぎ目の塞ぎ（並べただけの部品なので）を障害にしない
        static bool SkipPath(Transform t, Transform room)
        {
            for (var p = t; p != null && p != room; p = p.parent) { var n = p.name; if (n.StartsWith("FPMall door") || n.StartsWith("FPMall elevator") || n == "doorset" || n == "plug") return true; }
            return !t.IsChildOf(room);
        }
        static Transform Owner(Transform t, Transform room) { for (var p = t; p != null && p != room; p = p.parent) if (Settle.TagOf(p) != null) return p; return null; }
        static string Path(Transform t, Transform room) { var s = t.name == Settle.TmpName ? t.parent.name : t.name; return s.Length > 40 ? s.Substring(0, 40) : s; }

        // ---- 通り道：部屋の扉どうしが幅 1.0 m 以上でつながる（店は入口から奥へ 0.9 m 以上） ----
        const float G = 0.1f;
        static void Paths(Transform room, Kit.Info i)
        {
            if (i.Cons.Count < 2) return;
            int nx = Mathf.CeilToInt(i.SX / G), nz = Mathf.CeilToInt(i.SZ / G);
            var block = new bool[nx * nz]; var who0 = new int[nx * nz]; var names = new List<string>();
            Vector3 W(int a, int b) => room.TransformPoint(new Vector3(-i.SX / 2f + (a + 0.5f) * G, 0f, -i.SZ / 2f + (b + 0.5f) * G));
            float fy = room.position.y;
            // 腰の高さまで（0.2〜1.0 m）にある当たり判定と、当たり判定のない背の高い置き物（一時的な当たりで）
            var center = room.TransformPoint(new Vector3(0f, 0.6f, 0f));
            foreach (var c in Physics.OverlapBox(center, new Vector3(i.SX / 2f, 0.4f, i.SZ / 2f), room.rotation, ~0, QueryTriggerInteraction.Ignore))
            {
                if (SkipPath(c.transform, room)) continue;
                var ot = Owner(c.transform, room); if (ot != null && Settle.TagOf(ot) == "c") continue;
                var bb = c.bounds; if (bb.max.y < fy + 0.2f || bb.min.y > fy + 1.0f) continue;
                if (c.name == Settle.TmpName && ot == null && bb.size.y < 0.3f) continue;   // 当たりのない細い帯（立入禁止のテープなど）は通れる
                var lo = room.InverseTransformPoint(bb.min); var hi = room.InverseTransformPoint(bb.max);
                int a0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(lo.x, hi.x) + i.SX / 2f) / G), 0, nx - 1), a1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(lo.x, hi.x) + i.SX / 2f) / G), 0, nx - 1);
                int b0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(lo.z, hi.z) + i.SZ / 2f) / G), 0, nz - 1), b1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(lo.z, hi.z) + i.SZ / 2f) / G), 0, nz - 1);
                bool aligned = c is BoxCollider && Aligned(c.transform.rotation, room.rotation);
                var lo2 = room.InverseTransformPoint(bb.center); names.Add($"{(ot != null ? BaseName(ot) : Path(c.transform, room))}@{lo2.x:0.0},{lo2.z:0.0}"); int nid = names.Count;
                for (int b = b0; b <= b1; b++) for (int a = a0; a <= a1; a++)
                    {
                        if (block[b * nx + a]) continue;
                        if (aligned) { block[b * nx + a] = true; who0[b * nx + a] = nid; continue; }
                        var w = W(a, b); w.y = Mathf.Clamp(w.y + 0.6f, bb.min.y, bb.max.y);
                        var q = c.ClosestPoint(w); var dq = q - w; dq.y = 0f;
                        if (dq.magnitude < G * 0.75f) { block[b * nx + a] = true; who0[b * nx + a] = nid; }
                    }
            }
            // 壁からの距離（チェビシェフに近い 3-4 の距離）
            var dist = new float[nx * nz];
            for (int k = 0; k < dist.Length; k++) dist[k] = block[k] ? 0f : 1e6f;
            for (int b = 0; b < nz; b++) for (int a = 0; a < nx; a++) { int k = b * nx + a; if (a == 0 || b == 0 || a == nx - 1 || b == nz - 1) dist[k] = Mathf.Min(dist[k], block[k] ? 0f : G * 0.5f); }
            for (int b = 0; b < nz; b++) for (int a = 0; a < nx; a++) { int k = b * nx + a; if (a > 0) dist[k] = Mathf.Min(dist[k], dist[k - 1] + G); if (b > 0) dist[k] = Mathf.Min(dist[k], dist[k - nx] + G); if (a > 0 && b > 0) dist[k] = Mathf.Min(dist[k], dist[k - nx - 1] + G * 1.414f); if (a < nx - 1 && b > 0) dist[k] = Mathf.Min(dist[k], dist[k - nx + 1] + G * 1.414f); }
            for (int b = nz - 1; b >= 0; b--) for (int a = nx - 1; a >= 0; a--) { int k = b * nx + a; if (a < nx - 1) dist[k] = Mathf.Min(dist[k], dist[k + 1] + G); if (b < nz - 1) dist[k] = Mathf.Min(dist[k], dist[k + nx] + G); if (a < nx - 1 && b < nz - 1) dist[k] = Mathf.Min(dist[k], dist[k + nx + 1] + G * 1.414f); if (a > 0 && b < nz - 1) dist[k] = Mathf.Min(dist[k], dist[k + nx - 1] + G * 1.414f); }
            // 扉の内側の升（扉の口から 0.6 m 入った所）
            List<int> DoorCells(Kit.Side s, float off)
            {
                var l = new List<int>();
                for (float t = -1.2f; t <= 1.2f; t += G)
                {
                    float x, z;
                    switch (s) { case Kit.Side.N: x = off + t; z = i.SZ / 2f - 0.6f; break; case Kit.Side.S: x = off + t; z = -i.SZ / 2f + 0.6f; break; case Kit.Side.E: x = i.SX / 2f - 0.6f; z = off + t; break; default: x = -i.SX / 2f + 0.6f; z = off + t; break; }
                    int a = Mathf.FloorToInt((x + i.SX / 2f) / G), b = Mathf.FloorToInt((z + i.SZ / 2f) / G);
                    if (a >= 0 && b >= 0 && a < nx && b < nz) l.Add(b * nx + a);
                }
                return l;
            }
            bool Reach(List<int> from, List<int> to, float width)
            {
                float need = width / 2f; var seen = new bool[nx * nz]; var q = new Queue<int>();
                foreach (var k in from) if (dist[k] >= need) { seen[k] = true; q.Enqueue(k); }
                var goal = new HashSet<int>(to);
                while (q.Count > 0)
                {
                    int k = q.Dequeue(); if (goal.Contains(k)) return true;
                    int a = k % nx, b = k / nx;
                    foreach (var (da, db) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int a2 = a + da, b2 = b + db; if (a2 < 0 || b2 < 0 || a2 >= nx || b2 >= nz) continue;
                        int k2 = b2 * nx + a2; if (seen[k2] || dist[k2] < need) continue; seen[k2] = true; q.Enqueue(k2);
                    }
                }
                return false;
            }
            bool shop = room.name.StartsWith("Shop_");
            for (int x = 0; x < i.Cons.Count; x++)
                for (int y = x + 1; y < i.Cons.Count; y++)
                {
                    float wdt = shop ? 0.9f : 1.0f;
                    if (!Reach(DoorCells(i.Cons[x].side, i.Cons[x].off), DoorCells(i.Cons[y].side, i.Cons[y].off), wdt))
                    {
                        if (_gridDumped.Add(room.name))
                            try
                            {
                                // 塞がった升の図（# = 障害、. = 幅の半分以上空き、, = 空きだが狭い）。上が北
                                var sb = new System.Text.StringBuilder();
                                for (int b = nz - 1; b >= 0; b -= 2) { for (int a = 0; a < nx; a += 2) { int k = b * nx + a; sb.Append(block[k] ? Code(who0[k]) : dist[k] >= wdt / 2f ? '.' : ','); } sb.Append((char)10); }
                                var used = new HashSet<int>(who0); for (int n = 1; n <= names.Count; n++) if (used.Contains(n)) sb.Append(Code(n)).Append(' ').Append(names[n - 1]).Append((char)10);
                                System.IO.File.WriteAllText(System.IO.Path.Combine(Environment.GetEnvironmentVariable("FP_MALL_GRIDDIR") ?? System.IO.Path.GetTempPath(), "pathgrid_" + room.name + ".txt"), sb.ToString());
                            }
                            catch { }
                        var who = new Dictionary<string, float>();
                        Vector2 DC(Kit.Side sd, float off) => sd == Kit.Side.N ? new Vector2(off, i.SZ / 2f) : sd == Kit.Side.S ? new Vector2(off, -i.SZ / 2f) : sd == Kit.Side.E ? new Vector2(i.SX / 2f, off) : new Vector2(-i.SX / 2f, off);
                        var d1 = DC(i.Cons[x].side, i.Cons[x].off); var d2 = DC(i.Cons[y].side, i.Cons[y].off);
                        foreach (var c in Physics.OverlapBox(center, new Vector3(i.SX / 2f, 0.4f, i.SZ / 2f), room.rotation, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (SkipPath(c.transform, room)) continue; var bb = c.bounds; if (bb.max.y < fy + 0.2f || bb.min.y > fy + 1.0f) continue;
                            var lo = room.InverseTransformPoint(bb.center); float sx = Mathf.Max(Mathf.Abs(room.InverseTransformVector(bb.extents).x), 0.05f), sz = Mathf.Max(Mathf.Abs(room.InverseTransformVector(bb.extents).z), 0.05f);
                            if (sx > i.SX * 0.45f && sz < 0.4f || sz > i.SZ * 0.45f && sx < 0.4f) continue;   // 外の壁
                            var ow = Owner(c.transform, room); var nm = ow != null ? BaseName(ow) : Path(c.transform, room); var lp = new Vector2(lo.x, lo.z); who[$"{nm}@{lo.x:0.0},{lo.z:0.0}"] = Mathf.Min((lp - d1).magnitude, (lp - d2).magnitude);
                        }
                        V("path", room.name, $"{i.Cons[x].side}{i.Cons[x].off:0}->{i.Cons[y].side}{i.Cons[y].off:0}", $"no {wdt:0.0} m path; near the doors {string.Join(" ", who.OrderBy(kv => kv.Value).Select(kv => kv.Key).Take(12))}");
                    }
                }
        }
        static readonly HashSet<string> _gridDumped = new();
        static char Code(int n) { const string cs = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"; return n <= 0 ? '#' : cs[(n - 1) % cs.Length]; }
        static bool Aligned(Quaternion a, Quaternion room)
        {
            var e = (Quaternion.Inverse(room) * a).eulerAngles;
            bool R(float v) { v = Mathf.Repeat(v, 90f); return v < 0.5f || v > 89.5f; }
            return R(e.x) && R(e.y) && R(e.z);
        }

        static void Report()
        {
            Main.Log("odd stages " + string.Join(",", OddN));
            foreach (var kv in OddSeen.OrderBy(k => k.Key)) Main.Log($"[odd] {kv.Key} x{kv.Value.n} {kv.Value.d}");
            Main.Log($"audit summary: seeds {_seeds}, rooms {_rooms}, tagged items {_items}, violations {Cats.Values.Sum()}, set types {Kit.SetTypes}");
            foreach (var kv in Cats.OrderByDescending(k => k.Value)) Main.Log($"audit cat {kv.Key}: {kv.Value}");
            foreach (var kv in Where.OrderByDescending(k => k.Value.n).Take(3000)) Main.Log($"audit where {kv.Value.n} | {kv.Key} | {kv.Value.detail}");
            foreach (var kv in Kit.SetsPlaced.OrderByDescending(k => k.Value)) Main.Log($"audit sets {kv.Key}: {kv.Value}");
        }
    }
}
