using System;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // play1（2026-12-06）「拾えるアイテムがほぼない。他マップを参考に配置と数を増やして。武器や弾が湧く場所も作る。
    //   武器は確定湧きでなくてよい。雰囲気に合わせた物を運などを加味してランダムに」
    //   本編の 1 階：床の拾える物 約 54・探す家具 17〜41（log_perf_all）。モール：拾える物 21・探す家具 10（g1 census）。
    //   1) 部屋の家具の上（机・台・棚、高さ 0.45〜1.5 m）に本編の湧き位置を足す。無ければ壁ぎわの床
    //   2) 店・裏・工事の部屋に本編の探す家具（引き出し・書類棚）を壁ぎわに 1 つ足す
    //   3) 武器・弾の置き場：警備室（拳銃）、アウトドア店（長物）、銀行（拳銃）、倉庫・搬入口（弾）、吹き抜けの野営（どれでも）。
    //      置き場ごとに 確率 × 運^0.5 で湧く（確定ではない）。中身は本編の表から武器だけ・弾だけを抜き出した表（新しい表の写し。本編の表は変えない）。
    //      等級（レア度）は本編のまま（階の深さ・エンドレス調節の運・レアリティ mod がそのまま効く）
    public static class LootBoost
    {
        public static int Points, Search, Arms, ArmsOn, Rooms;
        static SpawnableLoot _small, _big, _anyGun, _ammo; static bool _init;
        static bool Off => Environment.GetEnvironmentVariable("FP_MALL_LOOTBOOST") == "0";

        static void Init()
        {
            if (_init) return; _init = true;
            try
            {
                var lists = Resources.FindObjectsOfTypeAll<SpawnableLoot>().Where(l => l != null && l.lootDrop != null && !l.name.StartsWith("FPMall")).ToList();
                SpawnableLoot best = null; int bestW = -1;
                foreach (var l in lists)
                {
                    int w = 0, a = 0, m = 0, n = l.lootDrop.Count;
                    for (int i = 0; i < n; i++) { var d = l.lootDrop[i]; if (d == null) continue; int t = (int)d.dropType; if (t == 6) w++; else if (t == 1) a++; else if (t == 8) m++; }
                    Main.Log($"[lootboost] table '{l.name}': drops {n}, weapons {w}, ammo {a}, mags {m}, nothing {l.chanceOfNothing:0.00}, weapon data {(l.WeaponData != null ? l.WeaponData.Weapons?.Count ?? 0 : -1)}");
                    if (l.WeaponData != null && l.LootData != null && (w > bestW || (w == bestW && n > (best?.lootDrop.Count ?? 0)))) { best = l; bestW = w; }
                }
                if (best == null) { Main.Log("[lootboost] no base table"); return; }
                var weps = best.WeaponData.Weapons;
                // 武器の候補：本編の表にある武器の落とし物。無ければ武器の一覧の全部（Id）
                var wIds = new List<int>(); var aDrops = new List<(int t, int i)>();
                foreach (var l in lists.Where(x => x.WeaponData != null && x.WeaponData.Pointer == best.WeaponData.Pointer))
                    for (int i = 0; i < l.lootDrop.Count; i++) { var d = l.lootDrop[i]; if (d == null) continue; int t = (int)d.dropType; if (t == 6 && !wIds.Contains(d.ItemIndex)) wIds.Add(d.ItemIndex); else if ((t == 1 || t == 8) && !aDrops.Contains((t, d.ItemIndex))) aDrops.Add((t, d.ItemIndex)); }
                bool fromAll = wIds.Count == 0;
                if (fromAll && weps != null) for (int i = 0; i < weps.Count; i++) if (weps[i] != null && weps[i].price > 0) wIds.Add(weps[i].Id);
                WeaponItem W(int id) { if (weps == null) return null; for (int i = 0; i < weps.Count; i++) if (weps[i] != null && weps[i].Id == id) return weps[i]; return null; }
                SpawnableLoot Make(string nm, IEnumerable<(int t, int i)> drops)
                {
                    var c = Object.Instantiate(best); c.name = "FPMall " + nm; c.hideFlags = HideFlags.DontUnloadUnusedAsset; c.chanceOfNothing = 0f;
                    var ls = new Il2CppSystem.Collections.Generic.List<LootDrop>();
                    foreach (var (t, i) in drops) { var d = new LootDrop(); d.dropType = (LootDrop.DropType)t; d.ItemIndex = i; ls.Add(d); }
                    c.lootDrop = ls; return c.lootDrop.Count > 0 ? c : null;
                }
                var small = wIds.Where(i => W(i) != null && (int)W(i).Type == 1).ToList(); var big = wIds.Where(i => W(i) != null && (int)W(i).Type == 0).ToList();
                _small = Make("arms small", small.Select(i => (6, i))); _big = Make("arms big", big.Select(i => (6, i))); _anyGun = Make("arms any", wIds.Select(i => (6, i)));
                _ammo = Make("ammo", aDrops);
                Main.Log($"[lootboost] base '{best.name}': weapons {wIds.Count} ({(fromAll ? "from the weapon list" : "from loot tables")}: small {small.Count} big {big.Count}), ammo/mag drops {aDrops.Count}");
            }
            catch (Exception e) { Main.Log("[lootboost] init: " + e); }
        }

        // 固定配置用：武器・弾の表。湧く確率は「何も出ない確率」で表す（UpdateLuck が階ごとに運を掛ける）
        static readonly List<(SpawnableLoot t, float c)> _tables = new();
        public static SpawnableLoot Table(string kind, float chance)
        {
            Init();
            var b = kind == "ammo" ? _ammo : kind == "weapon_small" ? _small ?? _anyGun : kind == "weapon_big" ? _big ?? _anyGun : _anyGun; if (b == null) return null;
            var c = Object.Instantiate(b); c.name = b.name + " " + chance.ToString("0.00"); c.hideFlags = HideFlags.DontUnloadUnusedAsset; c.chanceOfNothing = 100f * (1f - chance); _tables.Add((c, chance)); return c;
        }
        // 本編の表を名前で（棚の種類に合わせる：薬品 Health、電子機器 PC、弾 Ammo、防具 Armor）
        //   2026-12-17：1 回に 18 ミリ秒（本編の全部の物から探す）× 約 1,400 回 = 25 秒かかっていた → 見つけた物を覚える（消えていたら探し直す）
        static readonly Dictionary<string, SpawnableLoot> _vanilla = new();
        public static void ForgetTables() => _vanilla.Clear();
        public static SpawnableLoot Vanilla(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (_vanilla.TryGetValue(name, out var v) && v != null) return v;
            v = null; foreach (var l in Resources.FindObjectsOfTypeAll<SpawnableLoot>()) if (l != null && l.name == name && l.lootDrop != null && l.lootDrop.Count > 0) { v = l; break; }
            if (v != null) _vanilla[name] = v; return v;
        }
        public static void UpdateLuck()
        {
            float k = Mathf.Sqrt(Mathf.Max(0.5f, FPModOption.Link.Luck()));
            foreach (var (t, c) in _tables) if (t != null) t.chanceOfNothing = 100f * (1f - Mathf.Clamp(c * k, 0.05f, 0.9f));   // 本編の表は百分率
        }

        static bool Visible(RaycastHit h)
        {
            for (var t = h.collider.transform; t != null; t = t.parent)
            {
                foreach (var r in t.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled) continue; var b = r.bounds;
                    if (b.max.y > h.point.y - 0.08f && b.max.y < h.point.y + 0.35f && h.point.x > b.min.x - 0.05f && h.point.x < b.max.x + 0.05f && h.point.z > b.min.z - 0.05f && h.point.z < b.max.z + 0.05f) return true;
                }
                if (t.name.Contains("(Clone)") || t.name.StartsWith("set:") || t.name.StartsWith("unit:")) break;
            }
            return false;
        }
        static readonly string[] Bad = { "rubble", "debris", "trash", "garbage", "bag", "tent", "escalator", "ramp", "kayak", "mannequin", "scaffold", "planter", "plant", "stair", "barrier", "pallet stack", "fountain", "soil", "bin", "duct", "cable" };
        static bool BadSurface(Collider c) { int up = 0; for (var t = c.transform; t != null && up < 4; t = t.parent, up++) { var n = t.name.ToLowerInvariant(); if (n.Contains("(clone)")) break; foreach (var w in Bad) if (n.Contains(w)) return true; } return false; }
        static bool Clear(Vector3 p, float r) { foreach (var c in Physics.OverlapSphere(p, r, ~0, QueryTriggerInteraction.Ignore)) { if (c.GetComponentInParent<CharacterController>() != null) continue; return false; } return true; }

        static GameObject MakePoint(Transform room, Vector3 world, SpawnableLoot loot, string name)
        {
            var tpl = Kit.LootTemplate; if (tpl == null) return null;
            var hold = new GameObject("FPMall lootboost hold"); hold.SetActive(false);
            var x = Object.Instantiate(tpl, hold.transform); x.name = name;
            if (loot != null) { var lp = x.GetComponent<LootSpawnPoint>(); if (lp != null) lp.loot = loot; }
            x.transform.SetParent(room, false); x.transform.position = world; x.transform.rotation = room.rotation; x.SetActive(true);
            Object.Destroy(hold); return x;
        }

        // 部屋の局所の点 (x, z) の真上から下へ：家具の上（top=true）か床
        static bool Probe(Transform room, float x, float z, float top, out RaycastHit hit)
        {
            hit = default;
            var from = room.TransformPoint(new Vector3(x, top, z));
            foreach (var h in Physics.RaycastAll(from, Vector3.down, top + 0.5f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            { if (h.collider.GetComponentInParent<CharacterController>() != null) continue; hit = h; return true; }
            return false;
        }

        public static void Run(Transform room, uint seed)
        {
            if (Off || room == null || Kit.LootTemplate == null || LootLayout.Has(room.name)) return;   // 固定配置のある部屋は LootLayout が受け持つ
            Init();
            string mod = room.name.Replace("(Clone)", "").Trim(); var info = Kit.InfoOf(mod); if (info == null) return;
            string zone = Compose.ZoneOf(mod); if (zone == "game" || zone == "elevator") return;
            var rng = new System.Random((int)(seed ^ (uint)mod.GetHashCode() ^ (uint)(room.position.x * 31f) ^ (uint)(room.position.z * 17f)));
            float fy = room.position.y, hx = info.SX / 2f - 0.45f, hz = info.SZ / 2f - 0.45f;
            var have = room.GetComponentsInChildren<LootSpawnPoint>(false).Select(l => l.transform.position).ToList();
            bool FarFromOthers(Vector3 p, float d) => have.All(q => (q - p).sqrMagnitude > d * d);
            // 家具の上と壁ぎわの床の候補
            var tops = new List<Vector3>(); var floor = new List<Vector3>();
            for (int k = 0; k < 260; k++)
            {
                float x = (float)(rng.NextDouble() * 2 - 1) * hx, z = (float)(rng.NextDouble() * 2 - 1) * hz;
                if (!Probe(room, x, z, 1.75f, out var h) || h.normal.y < 0.92f) continue;
                float y = h.point.y - fy;
                if (y > 0.45f && y < 1.5f) { if (!BadSurface(h.collider) && Visible(h) && Clear(h.point + Vector3.up * 0.16f, 0.12f)) tops.Add(h.point + Vector3.up * 0.03f); }
                else if (y < 0.06f && Mathf.Min(hx - Mathf.Abs(x), hz - Mathf.Abs(z)) < 0.9f && !BadSurface(h.collider) && Clear(h.point + Vector3.up * 0.25f, 0.2f)) floor.Add(h.point + Vector3.up * 0.03f);
            }
            float area = info.SX * info.SZ; float mul = zone == "corridor" || zone == "atrium" ? 0.6f : zone == "start" ? 0.4f : zone == "border" ? 0.5f : 1f;
            int want = Mathf.Clamp(Mathf.RoundToInt(area / 34f * mul), 1, 6), added = 0;
            foreach (var p in tops.OrderBy(_ => rng.Next())) { if (added >= want) break; if (!FarFromOthers(p, 2.2f)) continue; if (MakePoint(room, p, null, "FPMall loot extra") != null) { have.Add(p); added++; } }
            foreach (var p in floor.OrderBy(_ => rng.Next())) { if (added >= want) break; if (!FarFromOthers(p, 2.5f)) continue; if (MakePoint(room, p, null, "FPMall loot extra floor") != null) { have.Add(p); added++; } }
            Points += added;
            // 探す家具（本編の引き出し・書類棚）：店・裏・工事の部屋に 1 つ（もう 2 つ以上あれば足さない）
            if (Kit.ChanceTemplates.Count > 0)
            {
                int cap = zone == "shop" || zone == "back" || zone == "works" ? 3 : zone == "start" || zone == "border" ? 1 : 0;
                for (int k = 0; k < 2 && room.GetComponentsInChildren<LootableChanceItems>(false).Length < cap; k++) if (!PlaceSearch(room, info, rng)) break;
            }
            // 武器・弾の置き場
            var arms = new List<(SpawnableLoot loot, float p, string what)>();
            float luck = Mathf.Max(0.5f, FPModOption.Link.Luck()), lk = Mathf.Sqrt(luck);
            bool camp = room.GetComponentsInChildren<Transform>(false).Any(t => t.name.Contains("d:camp"));
            if (mod.StartsWith("Back_Security")) { arms.Add((_small ?? _anyGun, 0.45f, "weapon small")); arms.Add((_ammo, 0.7f, "ammo")); }
            else if (mod.StartsWith("Shop_Outdoor")) { arms.Add((_big ?? _anyGun, 0.35f, "weapon big")); arms.Add((_ammo, 0.6f, "ammo")); }
            else if (mod.StartsWith("Shop_Bank")) arms.Add((_small ?? _anyGun, 0.2f, "weapon small"));
            else if (mod.StartsWith("Back_Storage") || mod.StartsWith("Back_Dock")) arms.Add((_ammo, 0.5f, "ammo"));
            else if (zone == "atrium" && camp) { arms.Add((_anyGun, 0.25f, "weapon camp")); arms.Add((_ammo, 0.45f, "ammo camp")); }
            foreach (var (loot, p0, what) in arms)
            {
                if (loot == null) continue; Arms++;
                float p = Mathf.Clamp(p0 * lk, 0.05f, 0.9f);
                if (rng.NextDouble() >= p) { Main.Log($"[lootboost] {mod}: {what} spot empty (chance {p:0.00}, luck {luck:0.00})"); continue; }
                var spot = tops.Concat(floor).Where(q => FarFromOthers(q, 1.2f)).OrderBy(_ => rng.Next()).FirstOrDefault();
                if (spot == default) { Main.Log($"[lootboost] {mod}: {what} no spot"); continue; }
                if (MakePoint(room, spot, loot, "FPMall loot arms " + what) != null) { have.Add(spot); ArmsOn++; Main.Log($"[lootboost] {mod}: {what} at {room.InverseTransformPoint(spot)} (chance {p:0.00}, luck {luck:0.00})"); }
            }
            Rooms++;
        }

        static bool PlaceSearch(Transform room, Kit.Info info, System.Random rng)
        {
            var sides = new List<Kit.Side> { Kit.Side.N, Kit.Side.S, Kit.Side.E, Kit.Side.W }.OrderBy(_ => rng.Next()).ToList();
            foreach (var sd in sides)
            {
                float half = sd == Kit.Side.N || sd == Kit.Side.S ? info.SX / 2f : info.SZ / 2f;
                for (int k = 0; k < 24; k++)
                {
                    float t = (float)(rng.NextDouble() * 2 - 1) * (half - 1.0f);
                    if (info.Cons.Any(c => c.side == sd && Mathf.Abs(c.off - t) < 2.6f)) continue;   // 口の前は塞がない
                    Vector3 lp; float yaw;
                    switch (sd)
                    {
                        case Kit.Side.N: lp = new Vector3(t, 0f, info.SZ / 2f - 0.45f); yaw = 180f; break;
                        case Kit.Side.S: lp = new Vector3(t, 0f, -info.SZ / 2f + 0.45f); yaw = 0f; break;
                        case Kit.Side.E: lp = new Vector3(info.SX / 2f - 0.45f, 0f, t); yaw = 270f; break;
                        default: lp = new Vector3(-info.SX / 2f + 0.45f, 0f, t); yaw = 90f; break;
                    }
                    var w = room.TransformPoint(lp);
                    if (!Probe(room, lp.x, lp.z, 0.4f, out var fh) || fh.point.y - room.position.y > 0.06f) continue;
                    // 置く箱（0.8 × 1.4 × 0.8）が他の物と重ならないか
                    var hits = Physics.OverlapBox(w + Vector3.up * 0.75f, new Vector3(0.45f, 0.65f, 0.45f), room.rotation * Quaternion.Euler(0f, yaw, 0f), ~0, QueryTriggerInteraction.Ignore);
                    if (hits.Any(c => !c.name.StartsWith("wall") && !c.name.Contains("floor") && c.GetComponentInParent<CharacterController>() == null)) continue;
                    // 前（部屋の側）1.2 m が空いている
                    var fwd = room.rotation * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    if (Physics.CheckSphere(w + fwd * 1.0f + Vector3.up * 0.8f, 0.35f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    var tpl = Kit.ChanceTemplates[rng.Next(Kit.ChanceTemplates.Count)];
                    var x = Object.Instantiate(tpl, room); x.name = "FPMall search extra " + tpl.name; x.SetActive(true);
                    x.transform.position = w; x.transform.rotation = room.rotation * Quaternion.Euler(0f, yaw, 0f);
                    Search++; Physics.SyncTransforms(); return true;
                }
            }
            return false;
        }
    }
}
