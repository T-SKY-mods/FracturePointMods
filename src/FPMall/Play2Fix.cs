using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // play2（2026-12-12 ユーザーのデバッグプレイ）の直し。階を組んだ後、部屋の種類（店の種類など）が決まってから掛ける。
    //   部屋パターンの戦利品の固定配置（LootLayout）は、エディタで 1 通りの部屋の中身を見て決めたもの。
    //   階ごとに店の種類などが変わると、家具のない所に「漁る」が残ったり、同じ見た目の家具でも漁れたり漁れなかったりした（play2 3・6）、
    //   載せる面のない所に戦利品が浮いた（play2 5・11）。ここで階ごとに合わせ直す。
    public static class Play2Fix
    {
        public static int Faced, SpotsOff, Unified, Dropped, LootOff, Enemies;
        // 本編の働き（自販機：飲み物を買う、ATM：口座の出し入れ）を残す物。正面はどれも置いた物の +z
        public static readonly string[] Working = { "VendingMachine1", "VendingMachine2", "ATM" };
        // 同じ見た目なら必ず漁れる、扉・引き出しのある家具（棚・ラックのような開いた物は入れない）
        // 弾・回復・武器の置き場の部屋（青いロッカーの並ぶ部屋：ユーザー指示）
        public static bool Armory(string room) => room.StartsWith("Back_Locker") || room.StartsWith("Back_Security");

        static string Base(Transform t)
        {
            var n = t.name; foreach (var p in new[] { "prop ", "model ", "cc0 ", "FPMall search " }) if (n.StartsWith(p)) { n = n.Substring(p.Length); break; }
            int k = n.IndexOf(" ~", StringComparison.Ordinal); if (k >= 0) n = n.Substring(0, k);
            k = n.IndexOf(" (", StringComparison.Ordinal); if (k >= 0) n = n.Substring(0, k);
            return n.Trim();
        }
        internal static Bounds? RB(Transform t)
        {
            Bounds? b = null;
            foreach (var r in t.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue; var mf = r.GetComponent<MeshFilter>(); if (mf != null && Settle.IsDecal(mf)) continue;
                if (IsLoot(r.transform)) continue;   // play3：棚・戸棚の上に湧いた拾える物は家具の大きさに入れない
                if (b == null) b = r.bounds; else { var x = b.Value; x.Encapsulate(r.bounds); b = x; }
            }
            return b;
        }
        static bool IsLoot(Transform t) { for (var p = t; p != null; p = p.parent) { var n = p.name; if (n.StartsWith("FPMall loot") || n.StartsWith(LootLayout.SearchName)) return true; if (p.GetComponent<LootableItem>() != null) return true; } return false; }

        public static void Run(List<Transform> rooms, bool live) => Slice.Drain(Steps(rooms, live));
        public static System.Collections.IEnumerator Steps(List<Transform> rooms, bool live)
        {
            if (live) try
            {   // 自販機・ATM の本編の機能が残っているか（play2 6・7）
                int vm = 0, atm = 0, vmOk = 0, atmOk = 0;
                foreach (var room in rooms) { if (room == null) continue;
                    foreach (var v in room.GetComponentsInChildren<VendingMachine>(true)) { vm++; if (v.sodaPrefab != null && v.gameObject.activeInHierarchy) vmOk++; }
                    foreach (var a in room.GetComponentsInChildren<ATM>(true)) { atm++; if (a.MainPage != null && a.gameObject.activeInHierarchy) atmOk++; } }
                Main.Log($"[play2] working machines: vending {vmOk}/{vm}, atm {atmOk}/{atm}");
            }
            catch (Exception e) { Main.Log("[play2] machines: " + e.Message); }
            foreach (var room in rooms)
            {
                if (room == null) continue;
                { yield return Slice.Try("[play2] dedupe " + room.name, Dedupe(room)); yield return null; }
                { yield return Slice.Try("[play2] face " + room.name, Face(room)); yield return null; }
                Physics.SyncTransforms();
                { yield return Slice.Try("[play2] unflush " + room.name, Unflush(room)); yield return null; }
                if (false && live) try { Slabs(room); } catch (Exception e) { Main.Log("[play3] slabs " + room.name + ": " + e.Message); }
                { yield return Slice.Try("[play2] posters " + room.name, LoosePosters(room)); yield return null; }
                { yield return Slice.Try("[play2] spread " + room.name, MachineSpread(room)); yield return null; }
                { yield return Slice.Try("[play2] shelfclash " + room.name, ShelfClash(room)); yield return null; }
                { yield return Slice.Try("[play2] unclash " + room.name, Unclash(room)); yield return null; }
                Physics.SyncTransforms();
                // 2026-12-14：重なりの解消で壁へ押された棚（ロッカー）が、壁から 35 cm 以内で横を向いたまま残った → 向きをもう一度直す（回せなければ置かない）
                if (Environment.GetEnvironmentVariable("FP_MALL_NOFACE2") != "1") { yield return Slice.Try("[play2] face2 " + room.name, Face(room)); yield return null; }
                Physics.SyncTransforms();
                { yield return Slice.Try("[play2] orphans " + room.name, Orphans(room)); yield return null; }
                try
                {   // 吊り下げ灯がエスカレーターを貫いていた（78 cm）→ 消す。ケーブルも
                    var esc = room.GetComponentsInChildren<Transform>(false).Where(x => x.name.Contains("escalator")).Select(x => RB(x)).Where(b => b != null).Select(b => b.Value).ToList();
                    foreach (var l in room.GetComponentsInChildren<Transform>(false).Where(x => x.name.Contains("hanging_industrial_lamp")).ToList())
                    { var lb = RB(l); if (lb == null || !esc.Any(e => e.Intersects(lb.Value))) continue; l.gameObject.SetActive(false); Cleared++;
                      foreach (var c in room.GetComponentsInChildren<Transform>(false).Where(x => x.name == "lamp cable").ToList()) { var cbb = RB(c); if (cbb != null && Mathf.Abs(cbb.Value.center.x - lb.Value.center.x) < 0.3f && Mathf.Abs(cbb.Value.center.z - lb.Value.center.z) < 0.3f) c.gameObject.SetActive(false); } }
                }
                catch (Exception e) { Main.Log("[play2] lamps " + room.name + ": " + e.Message); }
                try
                {   // play3：閉じたシャッターに天井の照明器具が 6 cm 刺さっていた → 照明をシャッターの手前へずらす（無理なら消す）
                    var sh = room.GetComponentsInChildren<Transform>(false).Where(x => x.name.Contains("shutter_down")).Select(x => RB(x)).Where(b => b != null).Select(b => b.Value).ToList();
                    foreach (var l in room.GetComponentsInChildren<Transform>(false).Where(x => x.name.Contains("ph_mounted_fluorescent_lights")).ToList())
                    {
                        var lb = RB(l); if (lb == null) continue; var hit = sh.FirstOrDefault(b => b.Intersects(lb.Value)); if (hit.size == Vector3.zero) continue;
                        var d = lb.Value.center - hit.center; d.y = 0f; var ax = Mathf.Abs(d.x) * hit.size.z > Mathf.Abs(d.z) * hit.size.x ? new Vector3(Mathf.Sign(d.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(d.z));
                        float need = ax.x != 0f ? (ax.x > 0 ? hit.max.x - lb.Value.min.x : lb.Value.max.x - hit.min.x) : (ax.z > 0 ? hit.max.z - lb.Value.min.z : lb.Value.max.z - hit.min.z);
                        var mates = room.GetComponentsInChildren<Transform>(false).Where(x => (x.name.StartsWith("lamp glow") || x.name.StartsWith("lamp frame")) && Mathf.Abs(x.position.x - l.position.x) < 0.6f && Mathf.Abs(x.position.z - l.position.z) < 0.6f && Mathf.Abs(x.position.y - l.position.y) < 0.3f).ToList();
                        if (need > 0f && need < 0.5f) { var mv = ax * (need + 0.03f); l.position += mv; foreach (var m in mates) m.position += mv; Pushed++; } else { l.gameObject.SetActive(false); foreach (var m in mates) m.gameObject.SetActive(false); Cleared++; }
                    }
                }
                catch (Exception e) { Main.Log("[play3] shutter lights " + room.name + ": " + e.Message); }
            }
            Physics.SyncTransforms();
            foreach (var room in rooms)
            {
                if (room == null) continue;
                { yield return Slice.Try("[play2] spots " + room.name, Spots(room)); yield return null; }
                { yield return Slice.Try("[play2] droploot " + room.name, DropLoot(room)); yield return null; }
                Physics.SyncTransforms();
                { yield return Slice.Try("[play3] open " + room.name, Open(room)); yield return null; }
                { yield return Slice.Try("[play6] direct " + room.name, Direct(room)); yield return null; }
                { yield return Slice.Try("[play2] unify " + room.name, Unify(room)); yield return null; }
                if (live) { yield return Slice.Try("[play2] foes " + room.name, Foes(room)); yield return null; }
            }
        }

        // ---- 壁ぎわの物の向き：背中を近い壁へ向け、壁に寄せる（play2 6・7・9：ATM・自販機・書類棚が横向き・壁向きだった） ----
        //   正面の向きは、本編の部屋でその物の背中が壁に付いている面から決めた（[p2probe] back to wall、置いた物の座標で）
        static readonly Dictionary<string, Vector3> FrontAxis = new()
        {
            ["VendingMachine1"] = Vector3.forward, ["VendingMachine2"] = Vector3.forward, ["ATM"] = Vector3.forward, ["FileCabinet_01"] = Vector3.forward, ["FileCabinet_02"] = Vector3.forward,
            ["LockerRooms"] = Vector3.forward, ["PrinterPro"] = Vector3.forward, ["Cupboard"] = Vector3.right, ["SM_Open_Cupboard_NN5"] = Vector3.right, ["cupboard1"] = Vector3.right,
        };
        static bool IsUnit(Transform t, Transform room) { for (var p = t; p != null && p != room; p = p.parent) { var n = p.name; if (n.StartsWith("prop ") || n.StartsWith("model ") || n.StartsWith("cc0 ") || n.StartsWith("FPMall search ")) return true; } return false; }
        // 壁（置いた物でない、背の高い当たり）までの、物の面からの距離が一番近い向き
        static bool NearWall(Transform t, Transform room, out Vector3 bd, out float gap)
        {
            bd = Vector3.zero; gap = 9f; var b0 = RB(t); if (b0 == null) return false; var b = b0.Value;
            foreach (var d in new[] { room.forward, -room.forward, room.right, -room.right })
            {
                float ext = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(d.x), 0f, Mathf.Abs(d.z))));
                foreach (var y in new[] { 0.5f, 1.2f })
                {
                    var o = new Vector3(b.center.x, b.min.y + y, b.center.z);
                    foreach (var h in Physics.RaycastAll(o, d, ext + 1.5f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (h.transform.IsChildOf(t) || IsLoot(h.transform) || !h.transform.IsChildOf(room) || IsUnit(h.transform, room)) continue;
                        if (h.collider.bounds.size.y < 1.6f) continue;
                        float g = h.distance - ext; if (g < gap) { gap = g; bd = d; }
                    }
                }
            }
            return gap < 9f;
        }
        // 湧く物の見込み（表ごとに「何も出ない」確率と、種類の数の割合で）：拾う点と漁る家具に分けて
        public static string Mix(IEnumerable<Transform> rooms, bool inact = false)
        {
            var pts = new Dictionary<string, float>(); var srch = new Dictionary<string, float>(); int np = 0, ns = 0;
            void Add(Dictionary<string, float> d, SpawnableLoot t)
            {
                if (t == null || t.lootDrop == null || t.lootDrop.Count == 0) return; float p = (100f - t.chanceOfNothing) / 100f; var a = t.lootDrop.ToArray();
                foreach (var g in a.GroupBy(x => x.dropType.ToString())) d[g.Key] = (d.TryGetValue(g.Key, out var v) ? v : 0f) + p * g.Count() / a.Length;
            }
            foreach (var r in rooms)
            {
                if (r == null) continue;
                foreach (var x in r.GetComponentsInChildren<LootSpawnPoint>(inact)) { np++; Add(pts, x.loot); }
                foreach (var x in r.GetComponentsInChildren<LootableChanceItems>(inact)) { ns++; Add(srch, x.loot); }
            }
            string F(Dictionary<string, float> d) { float tot = d.Values.Sum(); return $"{tot:0.0} expected: " + string.Join(", ", d.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value:0.0} ({(tot > 0 ? k.Value / tot * 100f : 0):0}%)")); }
            return $"points {np} -> {F(pts)} | search {ns} -> {F(srch)}";
        }
        public static int Reverted, Dupes, Cleared;
        // 部屋に置いた物の単位（入れ子でない）
        internal static List<Transform> Units(Transform room) => room.GetComponentsInChildren<Transform>(false)
            .Where(t => (t.name.StartsWith("prop ") || t.name.StartsWith("model ") || t.name.StartsWith("cc0 ") || (t.name.StartsWith("FPMall search ") && !t.name.StartsWith(LootLayout.SearchName)) || t.name.StartsWith("loot ")) && !IsLoot(t))
            .Where(t => { for (var p = t.parent; p != null && p != room; p = p.parent) { var n = p.name; if (n.StartsWith("prop ") || n.StartsWith("model ") || n.StartsWith("cc0 ") || n.StartsWith("FPMall search ") || n.StartsWith("loot ")) return false; } return true; }).ToList();
        // 天井を抜ける・天井に付く物（重なっても良い：エスカレーター・シャッター・足場・天井の板・照明）
        static readonly string[] ThroughCeiling = { "ceiling grid", "escalator", "shutter", "scaffold", "light", "Light", "lamp", "Lamp", "Duct", "duct", "Airduct", "pipe", "Pipe", "beam", "truss" };
        // 残す方：漁る家具・戦利品の入れ物・大きい物。消す方：散らばった箱・パレット・看板・樽など（play2 10：決めて置いた組み物どうしの重なり）
        static readonly string[] Loose = { "Cardboard_Box", "Box", "box", "Pallet", "pallet", "board_pallet", "ad_board", "Barrel", "Bucket", "Cone", "Trolley", "crate", "Crate", "bag", "Bag", "Paper", "Chair", "chair", "Plant", "Trash", "Garbage" };
        static int Keep(Transform t)
        {
            var n = Base(t); if (t.name.StartsWith("FPMall search ") || t.name.StartsWith("loot ") || t.GetComponentInChildren<LootableChanceItems>(true) != null || Working.Contains(n)) return 3;
            for (var p = t.parent; p != null; p = p.parent) { var pn = p.name; if (pn.Contains("stack") || pn.StartsWith("set:") || pn.Contains("stock") || pn.Contains("pair") || pn.StartsWith("island") || pn == "gondola") return 2; if (pn.StartsWith("Shop_") || pn.StartsWith("Back_") || pn.StartsWith("Mall_")) break; }   // 積んだ組の一部は残す（下の箱を消すと上が浮く）
            if (Loose.Any(w => n.Contains(w))) return 0;
            return t.parent != null && t.parent.name == "fill" ? 1 : 2;
        }
        // 下を消して支えの無くなった小物（積んだ箱の上など）を消す
        public static int Orphaned;
        static System.Collections.IEnumerator Orphans(Transform room)
        {
            float fy = room.position.y;
            for (int pass = 0; pass < 3; pass++)
            {
                int n0 = Orphaned;
                foreach (var t in Units(room))
                {
                    if (t == null || !t.gameObject.activeInHierarchy) continue; var n = Base(t); if (!Loose.Any(w => n.Contains(w)) || n.StartsWith("Plant")) continue;
                    var b0 = RB(t); if (b0 == null) continue; var b = b0.Value; if (b.min.y < fy + 0.05f || b.min.y > fy + 3f) continue; yield return null; if (t == null) continue;
                    var cs = t.GetComponentsInChildren<Collider>(false); var was = cs.Select(c => c.enabled).ToArray(); foreach (var c in cs) c.enabled = false;
                    bool sup = false;
                    foreach (var (dx, dz) in new[] { (0f, 0f), (-0.3f, -0.3f), (0.3f, -0.3f), (-0.3f, 0.3f), (0.3f, 0.3f) })
                    {
                        foreach (var h in Physics.RaycastAll(new Vector3(b.center.x + dx * b.size.x, b.min.y + 0.03f, b.center.z + dz * b.size.z), Vector3.down, 0.1f, ~0, QueryTriggerInteraction.Ignore))
                            if (h.transform.IsChildOf(room) && !h.collider.name.StartsWith(LootLayout.SearchName) && !IsLoot(h.transform)) { sup = true; break; }
                        if (sup) break;
                    }
                    for (int i = 0; i < cs.Length; i++) cs[i].enabled = was[i];
                    if (!sup) { t.gameObject.SetActive(false); Orphaned++; Physics.SyncTransforms(); }
                }
                if (Orphaned == n0) break;
            }
        }
        static float Vol(Transform t) { var b = RB(t); return b == null ? 0f : b.Value.size.x * b.Value.size.y * b.Value.size.z; }
        static bool Thru(string n) => ThroughCeiling.Any(w => n.Contains(w)) && !n.Contains("hanging");
        static bool Struct(string n) => n.Contains("shutter") || n.Contains("escalator") || n.Contains("door") || n.Contains("column") || n.Contains("wall") || n.Contains("planter");
        static Transform GroupRoot(Transform t, Transform room) { for (var p = t.parent; p != null && p != room; p = p.parent) if (p.name.StartsWith("set:vending") || p.name.Contains("vending pair") || p.name.Contains("vending island")) return p; return t; }
        static System.Collections.IEnumerator Unclash(Transform room)
        {
            var us = Units(room);
            foreach (var t in us)
            {
                if (t == null || !t.gameObject.activeInHierarchy) continue; var nt = Base(t); if (nt.Contains("ceiling")) continue; yield return null;
                foreach (var ca in t.GetComponentsInChildren<Collider>(false))
                {
                    if (!t.gameObject.activeInHierarchy) break;
                    if (!ca.enabled || ca.isTrigger || ca.name.StartsWith(LootLayout.SearchName)) continue;
                    foreach (var cb in Physics.OverlapBox(ca.bounds.center, ca.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (cb == null || cb.transform.IsChildOf(t) || !cb.transform.IsChildOf(room) || cb.name.StartsWith(LootLayout.SearchName) || IsLoot(cb.transform)) continue;
                        var o = us.FirstOrDefault(u => u != null && u != t && cb.transform.IsChildOf(u)); if (o == null || !o.gameObject.activeInHierarchy) continue;
                        var no = Base(o); if (no.Contains("ceiling")) continue;
                        if (Thru(nt) && Thru(no)) continue;   // 天井へ抜ける物どうし（照明と配管など）
                        if (cb is MeshCollider mc && !mc.convex && ca is MeshCollider ma && !ma.convex) continue;
                        if ((nt.StartsWith("Plant") && no.Contains("planter")) || (no.StartsWith("Plant") && nt.Contains("planter"))) continue;   // 鉢に植えた植物
                        if (!Physics.ComputePenetration(ca, ca.transform.position, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out var dir, out var d) || d < 0.04f) continue;
                        int kt = Keep(t), ko = Keep(o); if (Struct(nt)) kt = 4; if (Struct(no)) ko = 4; if (nt.Contains("hanging")) kt = -1; if (no.Contains("hanging")) ko = -1;
                        if (Mathf.Min(kt, ko) >= 3)
                        {   // どちらも残す物：自販機の組なら押し出す（play2：閉めたシャッターに 8〜17 cm めり込んでいた）
                            bool mt = Working.Contains(nt), mo = Working.Contains(no); if (!mt && !mo) continue;
                            var mv = mt ? GroupRoot(t, room) : GroupRoot(o, room); var v = (mt ? dir : -dir) * (d + 0.02f); v.y = 0f;
                            if (v.magnitude < 0.5f) { mv.position += v; Physics.SyncTransforms(); Pushed++; Main.Log($"[play2] unclash {room.name}: pushed {mv.name} {v.magnitude * 100f:0} cm from {(mt ? o.name : t.name)}"); }
                            continue;
                        }
                        var lose = kt != ko ? (kt < ko ? t : o) : (Vol(t) < Vol(o) ? t : o);
                        lose.gameObject.SetActive(false); Cleared++; Main.Log($"[play2] unclash {room.name}: off {lose.name} (overlap {d * 100f:0} cm with {(lose == t ? o.name : t.name)})"); Physics.SyncTransforms();
                        if (lose == t) break;
                    }
                }
            }
        }
        // 棚・ラックどうし（当たりが凹んだ形で重なりを測れない）は描画の箱で見る（play2 1）
        static System.Collections.IEnumerator ShelfClash(Transform room)
        {
            int nS = 0; var rbc = new Dictionary<int, Bounds?>(); Bounds? RC(Transform t) { int id = t.GetInstanceID(); if (!rbc.TryGetValue(id, out var v)) rbc[id] = v = RB(t); return v; } var sh = Units(room).Where(t => { var n = Base(t); return n.StartsWith("Rack") || n.StartsWith("Shelf_") || n.StartsWith("Metal_Shelf") || n.Contains("shelf") || n.Contains("racking"); }).ToList();
            for (int i = 0; i < sh.Count; i++) for (int j = i + 1; j < sh.Count; j++)
                {
                    var a = sh[i]; var b = sh[j]; if (!a.gameObject.activeInHierarchy || !b.gameObject.activeInHierarchy || a.IsChildOf(b) || b.IsChildOf(a)) continue;
                    if (++nS % 15 == 0) yield return null; var A = RC(a); var B = RC(b); if (A == null || B == null) continue; var x = A.Value; var y = B.Value;
                    float ox = Mathf.Min(x.max.x, y.max.x) - Mathf.Max(x.min.x, y.min.x), oz = Mathf.Min(x.max.z, y.max.z) - Mathf.Max(x.min.z, y.min.z), oy = Mathf.Min(x.max.y, y.max.y) - Mathf.Max(x.min.y, y.min.y);
                    if (ox <= 0.04f || oz <= 0.04f || oy <= 0.3f) continue;
                    var lose = Vol(a) < Vol(b) ? a : b; lose.gameObject.SetActive(false); rbc.Clear(); Cleared++; Main.Log($"[play2] unclash {room.name}: off {lose.name} (shelf overlap {Mathf.Min(ox, oz) * 100f:0} cm)");
                }
        }
        // 自販機・ATM どうしが重なる（並べる間隔が幅より狭い：前面が同じ平面でちらついた）→ 中心を結ぶ向きに離す
        static System.Collections.IEnumerator MachineSpread(Transform room)
        {
            var ms = Units(room).Where(t => Working.Contains(Base(t))).ToList();
            for (int i = 0; i < ms.Count; i++) for (int j = i + 1; j < ms.Count; j++)
                {
                    var A = RB(ms[i]); var B = RB(ms[j]); if (A == null || B == null) continue; var x = A.Value; var y = B.Value;
                    float ox = Mathf.Min(x.max.x, y.max.x) - Mathf.Max(x.min.x, y.min.x), oz = Mathf.Min(x.max.z, y.max.z) - Mathf.Max(x.min.z, y.min.z);
                    if (ox <= 0.02f || oz <= 0.02f) continue;
                    var d = y.center - x.center; d.y = 0f; bool alongX = Mathf.Abs(d.x) >= Mathf.Abs(d.z);
                    var v = alongX ? new Vector3(Mathf.Sign(d.x) * (ox + 0.02f), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(d.z) * (oz + 0.02f));
                    if (v.magnitude > 0.8f) continue; ms[j].position += v; Pushed++; Physics.SyncTransforms(); Main.Log($"[play2] spread {room.name}: {ms[j].name} {v.magnitude * 100f:0} cm");
                }
            yield break;
        }
        // 壁の無い所に貼られた貼り紙（壁の裏が通路だった等）→ 消す
        static System.Collections.IEnumerator LoosePosters(Transform room)
        {
            foreach (var r in room.GetComponentsInChildren<Renderer>(false).ToList())
            {
                var n = r.name; if (!(n.StartsWith("poster") || n.StartsWith("notice") || n.StartsWith("keepout"))) continue;
                yield return null; var b = r.bounds; var e = b.extents; int ax = e.x < e.z ? 0 : 2; if (e[ax] > 0.04f) continue;
                var d = ax == 0 ? Vector3.right : Vector3.forward; bool ok = false; float best = 9f; Vector3 bdir = d;
                foreach (var dir in new[] { d, -d }) foreach (var h in Physics.RaycastAll(b.center, dir, 0.2f, ~0, QueryTriggerInteraction.Ignore)) if (!h.transform.IsChildOf(r.transform) && h.distance < best) { best = h.distance; bdir = dir; }
                if (best < 0.2f) ok = true;   // 寄せると壁にめり込んだ（監査 12）→ 寄せない。壁の無い物だけ消す
                if (!ok) { r.gameObject.SetActive(false); Cleared++; Main.Log($"[play2] poster off {room.name} at {room.InverseTransformPoint(b.center)}"); }
            }
        }
        // play3 2：床に立っている薄い板（壁にも支えにも付いていない）を探す。まず名前を記録する
        static void Slabs(Transform room)
        {
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>(false))
            {
                var b = r.bounds; float th = Mathf.Min(b.size.x, b.size.z), wd = Mathf.Max(b.size.x, b.size.z);
                if (b.size.y < 1.0f || wd < 0.6f || th > 0.25f) continue;
                var n = r.name; string path = n; for (var p = r.transform.parent; p != null && p != room; p = p.parent) path = p.name + "/" + path;
                if (path.Contains("wall") || path.Contains("door") || path.Contains("shutter") || path.Contains("glass") || path.Contains("rail") || path.Contains("partition") || path.Contains("column") || path.Contains("frame") || path.Contains("fascia") || path.Contains("sign") || path.Contains("clad") || path.Contains("bay") || path.Contains("shell") || path.Contains("well")) continue;
                float lift = b.min.y - room.position.y; if (lift > 0.3f && Mathf.Abs(lift - 4.5f) > 0.4f && Mathf.Abs(lift - 5f) > 0.6f) continue;
                Main.Log($"[play3] slab {room.name}: {path} size {b.size.x:0.00}x{b.size.y:0.00}x{b.size.z:0.00} at {room.InverseTransformPoint(b.center)}");
            }
        }
        // play3 1・3：中が見える家具（棚・ラック・戸の開いた戸棚・ハンガー・ガラスの冷蔵ケース・陳列ケース）は漁れない。
        //   載っていた「漁る」の箱は外し、戸棚は棚板の上に拾える物の湧き位置を置く（本編のように直に湧く）
        static readonly string[] OpenKinds = { "Rack", "Shelf_", "Metal_Shelf", "gondola", "Cupboard", "cupboard1", "SM_Open_Cupboard", "clothes_rack", "garment_rail", "fold_table", "bl2_roll_cage", "Displayfridge", "CounterFridge", "display_el", "tv_island", "Workbench", "ms_rusty_metal_shelf", "ms_pallet_racking" };
        static readonly string[] ShelfFill = { "Cupboard", "cupboard1", "SM_Open_Cupboard" };
        public static int OpenOff, OpenLoot;
        static bool IsOpen(string bn) => OpenKinds.Any(w => bn.StartsWith(w) || bn.Contains(w));
        static System.Collections.IEnumerator Open(Transform room)
        {
            var units = Units(room).Where(t => IsOpen(Base(t))).ToList();
            yield return null; var ub = new List<Bounds>(); foreach (var t in units) { var b = RB(t); yield return null; if (b == null) continue; var x = b.Value; x.Expand(0.05f); ub.Add(x); }
            foreach (var c in room.GetComponentsInChildren<LootableChanceItems>(false).ToList())
            {
                var n = c.name; if (!(n.StartsWith(LootLayout.SearchName) || n.StartsWith("FPMall search"))) continue;
                var col = c.GetComponent<BoxCollider>(); var ctr = col != null ? col.bounds.center : c.transform.position;
                bool onOpen = ub.Any(b => b.Contains(ctr));
                string kind = n.StartsWith(LootLayout.SearchName + " ") ? n.Substring(LootLayout.SearchName.Length + 1) : "";
                if (onOpen || kind is "shelf" or "rack" or "case" or "stack" or "clothes" or "cage") { c.gameObject.SetActive(false); OpenOff++; }
            }
            if (Kit.LootTemplate == null) yield break;
            foreach (var t in units)
            {
                if (!ShelfFill.Any(w => Base(t).StartsWith(w))) continue; yield return null;
                if (t.GetComponentsInChildren<Transform>(false).Any(x => x.name.StartsWith(LootLayout.LootName))) continue;
                var b0 = RB(t); if (b0 == null) continue; var b = b0.Value; float floorY = b.min.y;
                var lng = b.size.x > b.size.z ? Vector3.right : Vector3.forward; float half = Mathf.Max(b.size.x, b.size.z) / 2f;
                var r = new System.Random((int)(b.center.x * 97f) ^ (int)(b.center.z * 131f)); int placed = 0;
                foreach (float off in new[] { -0.25f, 0.25f })
                {
                    var p = b.center + lng * off * half * 2f * 0.5f; float y = b.max.y - 0.03f; float lastY = b.max.y;
                    for (int it = 0; it < 6 && y > floorY + 0.1f; it++)
                    {
                        Physics.SyncTransforms();
                        if (!Physics.Raycast(new Vector3(p.x, y, p.z), Vector3.down, out var h, y - floorY + 0.05f, ~0, QueryTriggerInteraction.Ignore)) break;
                        bool own = h.transform.IsChildOf(t);
                        float clear = lastY - h.point.y; lastY = h.point.y; y = h.point.y - 0.03f;
                        if (!own || h.point.y < floorY + 0.12f || h.point.y > floorY + 1.9f || clear < 0.22f) continue;
                        if (r.NextDouble() > 0.65 || placed >= 4) continue;
                        var x = Object.Instantiate(Kit.LootTemplate, t); x.name = LootLayout.LootName + " cupboard";
                        x.transform.position = h.point + Vector3.up * 0.03f; x.transform.rotation = Quaternion.Euler(0f, (float)r.NextDouble() * 360f, 0f);
                        var lp = x.GetComponent<LootSpawnPoint>(); if (lp != null) lp.loot = LootLayout.Mix(room.name.Replace("(Clone)", "").Trim(), x.transform.position) ?? LootBoost.Vanilla("DefaultLootList") ?? lp.loot;
                        placed++; OpenLoot++; yield return null;
                    }
                }
            }
        }
        // play6（2026-12-15 ユーザー指定）：ロッカーは漁れない。中の棚に、拾える物が直に湧く。青いコンテナ（小さい箱を積んだ物）と大きい貨物コンテナは漁れず、何も湧かない、ただの置物
        static readonly string[] DirectKinds = { "Locker" };
        public static int DirectOff, DirectLoot, DirectUnits, DirectEmpty;
        public static bool IsCargo(string bn) => bn.EndsWith("container") || bn.EndsWith("crate stack");
        public static bool IsDirect(string bn) => DirectKinds.Any(w => bn.StartsWith(w) || bn.EndsWith(w));
        static System.Collections.IEnumerator Direct(Transform room)
        {
            var units = Units(room).Where(t => IsDirect(DName(t))).ToList();
            units = units.Where(t => !units.Any(p => p != t && t.IsChildOf(p))).ToList();
            var ub = units.Concat(Units(room).Where(t => IsCargo(DName(t)))).Select(t => RB(t)).Where(b => b != null).Select(b => { var x = b.Value; x.Expand(0.1f); return x; }).ToList();
            // コンテナの中・上の湧き位置も外す（置物）
            foreach (var t in Units(room).Where(t => IsCargo(DName(t)))) { var cb = RB(t); if (cb == null) continue; var x = cb.Value; x.Expand(0.1f); foreach (var l in room.GetComponentsInChildren<LootSpawnPoint>(false).ToList()) if (x.Contains(l.transform.position)) { l.gameObject.SetActive(false); LootOff++; } }
            foreach (var c in room.GetComponentsInChildren<LootableChanceItems>(false).ToList())
            {
                var n = c.name; if (!n.StartsWith(LootLayout.SearchName)) continue;
                var col = c.GetComponent<BoxCollider>(); var ctr = col != null ? col.bounds.center : c.transform.position;
                string kind = n.Length > LootLayout.SearchName.Length + 1 ? n.Substring(LootLayout.SearchName.Length + 1) : "";
                if (kind is "locker" or "crates" or "container" || ub.Any(b => b.Contains(ctr))) { c.gameObject.SetActive(false); DirectOff++; }
            }
            if (Kit.LootTemplate == null) yield break;
            Physics.SyncTransforms();
            foreach (var t in units)
            {
                var b0 = RB(t); if (b0 == null) continue; var b = b0.Value; DirectUnits++;
                string bn = DName(t); float fy = room.position.y;
                var r = new System.Random((int)(b.center.x * 97f) ^ (int)(b.center.z * 131f) ^ 6151);
                // 候補：上から下へ順に当たる、この物の水平な面（棚板・箱の上・床）。上に 20 cm の空きがあり、部屋から見えて手が届く所だけ
                int rOwn = 0, rFlat = 0, rClear = 0, rHigh = 0, rBlock = 0, rReach = 0; string other = "";
                var cand = new List<Vector3>(); float step = 0.07f;
                for (float x = b.min.x + 0.08f; x <= b.max.x - 0.08f; x += step)
                    for (float z = b.min.z + 0.08f; z <= b.max.z - 0.08f; z += step)
                    {
                        yield return null;
                        float y = b.max.y + 0.03f, lastY = b.max.y + 0.6f;
                        for (int it = 0; it < 9 && y > fy + 0.05f; it++)
                        {
                            if (!Physics.Raycast(new Vector3(x, y, z), Vector3.down, out var h, y - fy + 0.05f, ~0, QueryTriggerInteraction.Ignore)) break;
                            float clear = lastY - h.point.y; lastY = h.point.y; y = h.point.y - 0.03f;
                            if (!h.transform.IsChildOf(t)) { rOwn++; if (other == "") other = h.transform.name; } else if (h.normal.y < 0.95f) rFlat++; else if (clear < 0.2f) rClear++; else if (h.point.y > fy + 1.75f) rHigh++;
                            if (!h.transform.IsChildOf(t) || h.normal.y < 0.95f || clear < 0.2f || h.point.y < fy + 0.05f || h.point.y > fy + 1.75f) continue;
                            var p = h.point + Vector3.up * 0.03f;
                            if (Physics.CheckSphere(p + Vector3.up * 0.09f, 0.045f, ~0, QueryTriggerInteraction.Ignore)) { rBlock++; continue; }
                            if (Reach(p, fy, room)) cand.Add(p); else rReach++;
                        }
                    }
                int want = bn.Contains("02") ? 2 + r.Next(2) : r.Next(4) == 0 ? 2 : 1, placed = 0; var at = room.GetComponentsInChildren<LootSpawnPoint>(false).Select(l => l.transform.position).ToList();
                foreach (var p in cand.OrderBy(_ => r.Next()))
                {
                    if (placed >= want) break; if (at.Any(q => (q - p).sqrMagnitude < 0.09f)) continue;
                    var x = Object.Instantiate(Kit.LootTemplate, t); x.name = LootLayout.LootName + " locker";
                    x.transform.position = p; x.transform.rotation = Quaternion.Euler(0f, (float)r.NextDouble() * 360f, 0f);
                    var lp = x.GetComponent<LootSpawnPoint>(); if (lp != null) lp.loot = LootLayout.Mix(room.name.Replace("(Clone)", "").Trim(), p) ?? LootBoost.Vanilla("DefaultLootList") ?? lp.loot;
                    at.Add(p); placed++; DirectLoot++; yield return null;
                }
                DirectNote[t.GetInstanceID()] = $"placed {placed} of {want}, candidates {cand.Count}";
                if (placed == 0) { DirectEmpty++; if (DirectLogged++ < 40) Main.Log($"[play6] no place for loot in {room.name}/{t.name} (candidates {cand.Count}, colliders {string.Join(",", t.GetComponentsInChildren<Collider>(false).Select(c => c.GetIl2CppType().Name).Distinct())}, size {b.size:0.00}; rejected: other {rOwn} ({other}) slope {rFlat} low {rClear} high {rHigh} blocked {rBlock} reach {rReach}; boxes {string.Join(" ", t.GetComponentsInChildren<BoxCollider>(false).Select(c => c.name + c.bounds.size.ToString("0.00")))})"); }
            }
        }
        internal static string DName(Transform t) { var n = Base(t); return n.StartsWith("loot ") ? n.Substring(5) : n; }
        internal static readonly Dictionary<int, string> DirectNote = new();
        static int DirectLogged;
        // 前 0.9 m の、立った目の高さ・しゃがんだ高さのどちらかから、間に何も無く見える
        public static bool Reach(Vector3 p, float fy, Transform room)
        {
            var q = p + Vector3.up * 0.08f;
            for (int a = 0; a < 8; a++)
                foreach (float eye in new[] { 1.6f, 1.0f })
                {
                    var e = new Vector3(p.x, fy + eye, p.z) + Quaternion.Euler(0f, a * 45f, 0f) * Vector3.forward * 0.9f;
                    if (Clear(q, e) && Clear(e, q) && !Physics.CheckSphere(new Vector3(e.x, fy + 0.6f, e.z), 0.2f, ~0, QueryTriggerInteraction.Ignore)) return true;
                }
            return false;
        }
        // 間に何も無い（湧いた物そのものと、人は数えない）
        static bool Clear(Vector3 a, Vector3 b)
        {
            var d = b - a;
            foreach (var h in Physics.RaycastAll(a, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
                if (!IsLoot(h.transform) && h.transform.GetComponentInParent<LootableItem>() == null && h.transform.GetComponentInParent<CharacterController>() == null) return false;
            return true;
        }
        public static int Pushed;
        // 物の面が巾木・腰壁・化粧板の面と同じ平面（5 mm 以内）にある
        static bool Flush(Transform t, Transform room)
        {
            var tb = RB(t); if (tb == null) return false; var b = tb.Value;
            foreach (var r in room.GetComponentsInChildren<Renderer>(false))
            {
                var rn = r.name; if (!(rn.Contains("skirt") || rn.Contains("wainscot") || rn.Contains("clad") || rn.Contains("plinth") || rn == "bay back")) continue; if (r.transform.IsChildOf(t)) continue;
                var rb = r.bounds; var e = rb; e.Expand(0.012f); if (!e.Intersects(b)) continue;
                for (int ax = 0; ax < 3; ax += 2) { if (Mathf.Abs(b.max[ax] - rb.max[ax]) < 0.005f || Mathf.Abs(b.min[ax] - rb.min[ax]) < 0.005f) return true; }
            }
            return false;
        }
        // 棚・ロッカーなどが壁の化粧板と面を揃えていた（同じ平面でちらついた）→ 部屋の内側へ 1 cm
        static readonly string[] FlushKinds = { "Rack", "Shelf", "Metal_Shelf", "Locker", "Cupboard", "FileCabinet", "VendingMachine", "ATM", "cupboard" };
        static System.Collections.IEnumerator Unflush(Transform room)
        {
            foreach (var t in Units(room))
            {
                var n = Base(t); if (!FlushKinds.Any(w => n.StartsWith(w))) continue; yield return null; if (!Flush(t, room)) continue;
                var c = room.InverseTransformPoint(t.position); var inward = Mathf.Abs(c.x) > Mathf.Abs(c.z) ? -room.right * Mathf.Sign(c.x) : -room.forward * Mathf.Sign(c.z);
                (t.parent != null && (t.parent.name.Contains("pair") || t.parent.name.Contains("island") || t.parent.name == "gondola") ? t.parent : t).position += inward * 0.012f; Unflushed++;
            }
        }
        public static int Unflushed;
        // 同じ物が同じ所に 2 つ（重なった照明・箱・植物：同じ面がちらついた play2 4）→ 後の方を消す
        static System.Collections.IEnumerator Dedupe(Transform room)
        {
            int nD = 0; var seen = new List<(string n, Vector3 p, Quaternion q, Transform t)>();
            foreach (var t in room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith("prop ") || t.name.StartsWith("cc0 ") || t.name.StartsWith("model ")).ToList())
            {
                if (++nD % 25 == 0) yield return null; if (t == null || !t.gameObject.activeInHierarchy) continue; var n = Base(t); var b = RB(t); if (b == null) continue; var c = b.Value.center;
                bool dup = false;
                foreach (var x in seen) if (x.n == n && x.t != null && x.t.gameObject.activeInHierarchy && !t.IsChildOf(x.t) && !x.t.IsChildOf(t) && (x.p - c).sqrMagnitude < 0.05f * 0.05f && Quaternion.Angle(x.q, t.rotation) < 10f) { dup = true; break; }
                if (dup) { t.gameObject.SetActive(false); Dupes++; continue; }
                seen.Add((n, c, t.rotation, t));
            }
        }
        static bool Hits(Transform t, Transform room)
        {
            foreach (var ca in t.GetComponentsInChildren<Collider>(false))
            {
                if (!ca.enabled || ca.isTrigger || ca.name.StartsWith(LootLayout.SearchName)) continue;
                foreach (var cb in Physics.OverlapBox(ca.bounds.center, ca.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (cb.transform.IsChildOf(t) || !cb.transform.IsChildOf(room) || cb.name.StartsWith(LootLayout.SearchName) || IsLoot(cb.transform)) continue;
                    if (cb is MeshCollider mc && !mc.convex && ca is MeshCollider ma && !ma.convex) continue;
                    if (Physics.ComputePenetration(ca, ca.transform.position, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out _, out var d) && d > 0.015f) return true;
                }
            }
            return false;
        }
        // 試験用：壁ぎわ（1 m 以内）で正面が壁の反対を向いていない機械・棚の数
        public static int WrongFacing(Transform room, List<string> what)
        {
            int n = 0;
            foreach (var t in room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith("prop ") && FrontAxis.ContainsKey(Base(t))))
            {
                bool work = Working.Contains(Base(t));
                if (!NearWall(t, room, out var bd, out var gap) || gap > 1.0f) continue;
                float dt = Vector3.Dot(t.rotation * FrontAxis[Base(t)], -bd);
                // 機械と、壁から 35 cm 以内の棚は正面が壁の反対向き。1 m 以内で正面が壁を向く物は全部だめ（通路の端に横向きの棚は普通なので可）
                if ((work || gap <= 0.35f) ? dt < 0.9f : dt < -0.5f) { n++; what.Add($"{Base(t)} in {room.name} at {room.InverseTransformPoint(t.position)}"); }
            }
            return n;
        }
        static System.Collections.IEnumerator Face(Transform room)
        {
            foreach (var t in room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith("prop ") && FrontAxis.ContainsKey(Base(t))).ToList())
            {
                yield return null; bool work = Working.Contains(Base(t));
                if (!NearWall(t, room, out var bd, out var gap) || gap > 1.0f) continue;
                var fl = FrontAxis[Base(t)];
                if (!work && gap > 0.35f && Vector3.Dot(t.rotation * fl, -bd) >= -0.5f) continue;
                var want = Quaternion.LookRotation(-bd, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(fl, Vector3.up));
                var old = t.rotation; var oldP = t.position; bool hit0 = Hits(t, room);
                if (Quaternion.Angle(t.rotation, want) > 5f) { t.rotation = want; Faced++; }
                Physics.SyncTransforms();
                yield return null; // 背面を壁から 3 cm に
                // 背面から壁ぎわの物（巾木・腰壁を含む、置いた物でない当たり）までを測って 1 cm に
                { var bb = RB(t); if (bb != null) { var bv = bb.Value; foreach (var cc in t.GetComponentsInChildren<Collider>(false)) if (cc.enabled && !cc.isTrigger && !cc.name.StartsWith(LootLayout.SearchName)) bv.Encapsulate(cc.bounds); bb = bv; float ext = Mathf.Abs(Vector3.Dot(bb.Value.extents, new Vector3(Mathf.Abs(bd.x), 0f, Mathf.Abs(bd.z)))); float g2 = 9f;
                    foreach (var y in new[] { 0.02f, 0.06f, 0.15f, 0.5f, 1.2f }) foreach (var h in Physics.RaycastAll(new Vector3(bb.Value.center.x, bb.Value.min.y + y, bb.Value.center.z), bd, ext + 1.2f, ~0, QueryTriggerInteraction.Ignore))
                        if (!h.transform.IsChildOf(t) && !IsLoot(h.transform) && h.transform.IsChildOf(room) && !IsUnit(h.transform, room)) g2 = Mathf.Min(g2, h.distance - ext);
                    float move = g2 - 0.02f; if (g2 < 9f && Mathf.Abs(move) > 0.005f && Mathf.Abs(move) < (work ? 1.0f : 0.4f)) t.position += bd * move; } }
                Physics.SyncTransforms();
                // 当たりの無い巾木・腰壁・壁の化粧板（描画だけ）に入り込んだら、その分だけ戻す
                { var tb = RB(t); if (tb != null) { float back = 0f;
                    foreach (var r in room.GetComponentsInChildren<Renderer>(false))
                    {
                        var rn = r.name; if (!(rn.Contains("skirt") || rn.Contains("wainscot") || rn.Contains("clad") || rn.Contains("plinth") || rn == "bay back")) continue; if (r.transform.IsChildOf(t)) continue;
                        var rb = r.bounds; var b = tb.Value; if (!rb.Intersects(b)) continue;
                        float ov = bd.x > 0.5f ? b.max.x - rb.min.x : bd.x < -0.5f ? rb.max.x - b.min.x : bd.z > 0.5f ? b.max.z - rb.min.z : rb.max.z - b.min.z;
                        if (ov > -0.005f && ov < 0.3f) back = Mathf.Max(back, Mathf.Max(ov, 0f));
                    }
                    if (back > 0f || Flush(t, room)) t.position -= bd * (back + 0.01f); } }
                Physics.SyncTransforms();
                // 向き・位置を変えて他の物にめり込むなら元に戻す
                if (!hit0 && Hits(t, room))
                {
                    t.rotation = old; t.position = oldP; Physics.SyncTransforms(); Reverted++;
                    // play4 4：戻した結果、壁ぎわで正面が壁や横を向いたままの機械（ATM の向きがおかしい）→ 置かない
                    if (Vector3.Dot(t.rotation * fl, -bd) < 0.9f) { t.gameObject.SetActive(false); Cleared++; Main.Log($"[play4] wrong-facing {Base(t)} in {room.name} could not be turned (would overlap) -> removed"); }
                }
            }
        }

        // ---- 家具のない所の「漁る」を外す。自販機と ATM は本編の働きにするので漁る対象から外す ----
        static System.Collections.IEnumerator Spots(Transform room)
        {
            foreach (var t in room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith(LootLayout.SearchName + " ") && !t.name.StartsWith(LootLayout.SearchName + " unify")).ToList())
            {
                yield return null; var go = t.gameObject;
                if (go.name.EndsWith(" vending") || go.name.EndsWith(" atm")) { go.SetActive(false); SpotsOff++; continue; }
                if (!Supported(go, room)) { go.SetActive(false); SpotsOff++; }
            }
        }
        public static bool Supported(GameObject go, Transform room)
        {
            var bc = go.GetComponent<BoxCollider>(); if (bc == null) return true;
            foreach (var o in Physics.OverlapBox(go.transform.TransformPoint(bc.center), Vector3.Scale(bc.size, go.transform.lossyScale) / 2f + Vector3.one * 0.03f, go.transform.rotation, ~0, QueryTriggerInteraction.Ignore))
            {
                if (o.transform.IsChildOf(go.transform) || IsLoot(o.transform) || !o.transform.IsChildOf(room)) continue;
                if (o.GetComponentInParent<CharacterController>() != null) continue;
                return true;
            }
            return false;
        }

        // ---- 漁れる家具（play2 3 と、ユーザー指示「漁れるオブジェクトはもっと色々なものにして、量は大量で良い」） ----
        //   同じ見た目の物は必ず全部漁れる。種類ごとに表示名と本編の戦利品の表を決める（kind, 表示名, 表）
        static readonly (string w, string ja, string en, string tbl)[] Kinds =
        {
            ("FileCabinet", "書類棚", "Cabinet", "DefaultLootList"), ("Cabinet_1", "書類棚", "Cabinet", "DefaultLootList"), ("file cabinets", "書類棚", "Cabinet", "DefaultLootList"),
            ("SM_Office_Drawer", "引き出し", "Drawer", "DefaultLootList"), ("stock_drawers", "引き出し", "Drawer", "DefaultLootList"),
            ("safe sketchfab", "金庫", "Safe", "Safe"),
            ("SM_Refrigerator", "冷蔵庫", "Fridge", "Health"), ("SM_Water_cooler", "給水機", "Water cooler", "Health"),
            ("ReceptionTable", "カウンター", "Counter", "DefaultLootList"), ("cash_desk", "レジ台", "Checkout", "DefaultLootList"), ("checkout", "レジ台", "Checkout", "DefaultLootList"), ("kiosk", "売店の棚", "Kiosk", "Health"), ("food_stall", "屋台", "Food stall", "Health"),
            ("SteelTankerDesk", "机", "Desk", "PC"), ("Table_ControlPanel", "操作卓", "Control desk", "PC"), ("Table_CCTV", "監視卓", "CCTV desk", "PC"), ("ph_metal_office_desk", "机", "Desk", "PC"), ("MeetingTable", "机", "Desk", "DefaultLootList"), ("TableWork", "作業台", "Workbench", "PC"),
            ("SM_Server_Case", "サーバー", "Server", "PC"), ("PrinterPro", "複合機", "Printer", "PC"), ("av_cabinet", "AV ラック", "AV cabinet", "PC"),
            ("UtilitiesBox", "設備の箱", "Utility box", "PC"), ("ElectricBox", "配電盤", "Electric box", "PC"), ("Relaybox", "設備の箱", "Utility box", "PC"), ("ControlPanel_01", "制御盤", "Control panel", "PC"),
            ("Wooden_Crate", "木箱", "Crate", "Ammo"),
            ("Cardboard_Box", "段ボール", "Box", "DefaultLootList"), ("pallet stack", "段ボールの山", "Box pile", "DefaultLootList"), ("palletstack", "段ボールの山", "Box pile", "DefaultLootList"),
            ("Trashcan", "ごみ箱", "Bin", "DefaultLootList"), ("TrashBin", "ごみ箱", "Bin", "DefaultLootList"), ("model bins", "ごみ箱", "Bin", "DefaultLootList"), ("Dumpster", "ごみ収集箱", "Dumpster", "DefaultLootList"),
            ("Barrel", "ドラム缶", "Drum", "Ammo"), ("Toolbox", "工具箱", "Toolbox", "Ammo"), ("Generator", "発電機", "Generator", "PC"),
        };
        static System.Collections.IEnumerator Unify(Transform room)
        {
            var tplC = Kit.ChanceTemplates.Count > 0 ? Kit.ChanceTemplates[0].GetComponent<LootableChanceItems>() : null; if (tplC == null) yield break;
            // 漁れる物：本編の探す家具（FPMall search ...）と、固定配置の「漁る」面（名前で見る。監査の複製では部品が外してあるため）
            var have = room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith("FPMall search ") || t.GetComponent<LootableChanceItems>() != null)
                .Select(t => t.GetComponent<BoxCollider>() is BoxCollider bc0 && t.name.StartsWith(LootLayout.SearchName) ? bc0.bounds : (RB(t) ?? new Bounds(t.position, Vector3.zero))).ToList();
            // 拾える物の湧き位置（家具の上の物を漁る箱で隠さない）
            var loot = room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith(LootLayout.LootName) && !t.name.EndsWith(" group")).Select(t => t.position).ToList();
            bool arm = Armory(room.name), pharm = room.name.StartsWith("Shop_Pharmacy"); int k = 0;
            var cands = room.GetComponentsInChildren<Transform>(false).Where(t => (t.name.StartsWith("prop ") || t.name.StartsWith("model ") || t.name.StartsWith("cc0 ")) && !Working.Contains(Base(t))).ToList();
            foreach (var t in cands)
            {
                var bn = Base(t); var kd = Kinds.FirstOrDefault(x => bn.StartsWith(x.w) || bn.Contains(x.w)); if (kd.w == null) continue; yield return null;
                // 入れ子の物（組の中の部品）は、組が漁れる種類なら組の方で
                bool inner = false; for (var p = t.parent; p != null && p != room; p = p.parent) if ((p.name.StartsWith("model ") || p.name.StartsWith("prop ")) && Kinds.Any(x => Base(p).Contains(x.w))) { inner = true; break; }
                if (inner) continue;
                // play3：棚に並べた品物（rack stock）・中が見える家具の中の物は漁れない（棚の上に直に湧く物と見分けにくく、漁れすぎた）
                bool onShelf = false; for (var p = t.parent; p != null && p != room; p = p.parent) if (p.name == "rack stock" || p.name == "gondola" || ((p.name.StartsWith("prop ") || p.name.StartsWith("model ") || p.name.StartsWith("cc0 ")) && IsOpen(Base(p)))) { onShelf = true; break; }
                if (onShelf) continue;
                if (t.GetComponentInChildren<LootableChanceItems>(false) != null) continue;
                var b0 = RB(t); if (b0 == null) continue; var b = b0.Value; if (b.size.y < 0.35f || Mathf.Max(b.size.x, b.size.z) < 0.3f || Mathf.Max(b.size.x, b.size.z) > 8f || b.min.y > room.position.y + 2.5f) continue;
                var bx = b; bx.Expand(0.1f);
                if (have.Any(h => h.Intersects(bx))) continue;
                // 上に拾える物があれば、箱はその下まで（物を拾えるように）
                float top = b.max.y + 0.01f;
                foreach (var lp in loot) if (lp.x > b.min.x - 0.05f && lp.x < b.max.x + 0.05f && lp.z > b.min.z - 0.05f && lp.z < b.max.z + 0.05f && lp.y > b.min.y && lp.y < b.max.y + 0.3f) top = Mathf.Min(top, lp.y - 0.08f);
                if (top - b.min.y < 0.3f) continue;
                var x = new GameObject(LootLayout.SearchName + " unify " + bn); x.SetActive(false); x.layer = tplC.gameObject.layer; x.transform.SetParent(t, true);
                x.transform.position = new Vector3(b.center.x, (b.min.y + top) / 2f, b.center.z); x.transform.rotation = Quaternion.identity;
                var col = x.AddComponent<BoxCollider>(); var ls = x.transform.lossyScale; col.size = new Vector3((b.size.x + 0.04f) / Mathf.Max(Mathf.Abs(ls.x), 1e-4f), (top - b.min.y) / Mathf.Max(Mathf.Abs(ls.y), 1e-4f), (b.size.z + 0.04f) / Mathf.Max(Mathf.Abs(ls.z), 1e-4f));
                var c = x.AddComponent<LootableChanceItems>(); c.InteractionAudio = tplC.InteractionAudio;
                string tbl = kd.tbl;
                if (arm && (bn.StartsWith("Locker") || bn.StartsWith("LockerRooms") || bn.StartsWith("Cupboard") || bn.StartsWith("Metal_Shelf") || bn.StartsWith("Shelf_"))) tbl = new[] { "Ammo", "Health", "Mags", "Ammo", "Armor", "Health" }[k++ % 6];
                else if (pharm && tbl == "DefaultLootList") tbl = "Health";
                c.loot = LootBoost.Vanilla(tbl) ?? tplC.loot; c.Name = FPModOption.Core.T(kd.ja, kd.en);
                x.SetActive(true); Unified++; have.Add(b);
            }
        }

        // ---- 載せる面のない戦利品の湧き位置を、真下の面へ下ろす（play2 5・11） ----
        static System.Collections.IEnumerator DropLoot(Transform room)
        { int nG = 0;
            foreach (var t in room.GetComponentsInChildren<Transform>(false).Where(t => t.name.StartsWith(LootLayout.LootName) && !t.name.EndsWith(" group")).ToList())
            {
                if (++nG % 4 == 0) yield return null; var gap = Gap(t, room, out var y);
                if (gap < -1f) { t.gameObject.SetActive(false); LootOff++; continue; }
                if (gap >= -1f && gap <= 0.06f && y < room.position.y + 0.1f && !Audit.NearProp(t.position)) { t.gameObject.SetActive(false); LootOff++; continue; }   // 何も無い床の上（play2 監査）
                if (gap > 0.06f) { if (y < room.position.y + 0.1f) { t.gameObject.SetActive(false); LootOff++; continue; } t.position = new Vector3(t.position.x, y + 0.03f, t.position.z); Dropped++; }   // 床まで落ちる物は置かない（床に直に置いた戦利品は検査の決まりで不可）
            }
        }
        // 湧き位置の真下の面までの高さ（何も無ければ -9）
        public static float Gap(Transform t, Transform room, out float y)
        {
            var p = t.position; y = 0f; float bd = 99f; bool got = false;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 0.2f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (IsLoot(h.transform) || h.transform.GetComponentInParent<CharacterController>() != null || !h.transform.IsChildOf(room)) continue;
                if (h.distance < bd) { bd = h.distance; y = h.point.y; got = true; }
            }
            return got ? p.y - y : -9f;
        }

        // ---- 敵：特殊部隊（ユーザー指示。本編の階でも多くの湧き位置が特殊部隊） ----
        static System.Collections.IEnumerator Foes(Transform room)
        {
            foreach (var s in room.GetComponentsInChildren<EnemySpawner>(true))
            {
                if (s.EnemyData == null || s.EnemyData.enemies == null) continue;
                bool has = false; foreach (var e in s.EnemyData.enemies) if (e != null && e.type == Enemy.EnemyType.SpecialForces && e.prefabs != null && e.prefabs.Count > 0) { has = true; break; }
                if (has && s.Type != Enemy.EnemyType.SpecialForces) { s.Type = Enemy.EnemyType.SpecialForces; Enemies++; }
            }
            yield break;
        }
    }
}
