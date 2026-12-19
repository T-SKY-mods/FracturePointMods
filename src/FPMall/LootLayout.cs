using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 戦利品の固定配置（追加依頼 1-3）。部屋パターンごとに、床置きの物の湧き位置と、棚・引き出し・ロッカーなどの「探せる面」を決めておく。
    //   中身は本編の表で抽選する（等級・運の補正はそのまま）。位置は config/loot_layout.json（unity_mall のエディタで決めて目で確かめた物）。DLL に入れ、UserData/FPMall/loot_layout.json があればそちらを使う。
    //   部屋の元（まだ動いていない）に置くので、同じ部屋は必ず同じ位置になる。
    public static class LootLayout
    {
        class Item { public Vector3 P; public float Yaw, C = 1f; public string T = "loot"; }
        class Spot { public Vector3 P, S; public float Yaw; public string N = "shelf", L; }
        class Room { public List<Item> Items = new(); public List<Spot> Search = new(); public List<Vector3> Enemy = new(); }
        static Dictionary<string, Room> _rooms;
        public static int Items, Search, RoomsDone;
        public const string LootName = "FPMall loot layout", SearchName = "FPMall search layout";
        public static bool Off => Environment.GetEnvironmentVariable("FP_MALL_LOOTLAYOUT") == "0";

        static Vector3 V(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle());
        static void Load()
        {
            if (_rooms != null) return; _rooms = new();
            try
            {
                string txt = null; var own = Environment.GetEnvironmentVariable("FP_MALL_LAYOUT"); if (string.IsNullOrEmpty(own)) own = Path.Combine(Config.Dir, "loot_layout.json");
                if (File.Exists(own)) txt = File.ReadAllText(own);
                else { using var s = typeof(LootLayout).Assembly.GetManifestResourceStream("FPMall.loot_layout.json"); if (s != null) txt = new StreamReader(s).ReadToEnd(); }
                if (txt == null) { Main.Log("[lootlayout] no layout"); return; }
                using var d = JsonDocument.Parse(txt);
                foreach (var r in d.RootElement.GetProperty("rooms").EnumerateObject())
                {
                    var o = new Room();
                    foreach (var i in r.Value.GetProperty("items").EnumerateArray()) o.Items.Add(new Item { P = V(i.GetProperty("p")), Yaw = i.TryGetProperty("yaw", out var y) ? y.GetSingle() : 0f, T = i.TryGetProperty("t", out var t) ? t.GetString() : "loot", C = i.TryGetProperty("c", out var c) ? c.GetSingle() : 1f });
                    foreach (var i in r.Value.GetProperty("search").EnumerateArray()) o.Search.Add(new Spot { P = V(i.GetProperty("p")), S = V(i.GetProperty("s")), Yaw = i.GetProperty("yaw").GetSingle(), N = i.GetProperty("n").GetString(), L = i.TryGetProperty("l", out var l) ? l.GetString() : null });
                    if (r.Value.TryGetProperty("enemy", out var en)) foreach (var e in en.EnumerateArray()) o.Enemy.Add(V(e));
                    _rooms[r.Name] = o;
                }
                Main.Log($"[lootlayout] rooms {_rooms.Count}, items {_rooms.Values.Sum(r => r.Items.Count)}, search {_rooms.Values.Sum(r => r.Search.Count)}");
            }
            catch (Exception e) { Main.Log("[lootlayout] " + e.Message); }
        }
        static string Clean(string n) => n.Replace("(Clone)", "").Trim();
        public static bool Has(string room) { if (Off) return false; Load(); return _rooms.ContainsKey(Clean(room)); }

        // 「探す」の表示名（ゲームの言語に合わせる）
        static readonly Dictionary<string, (string ja, string en)> Names = new()
        {
            ["shelf"] = ("商品棚", "Shelf"), ["rack"] = ("ラック", "Rack"), ["counter"] = ("カウンター", "Counter"), ["drawer"] = ("引き出し", "Drawer"), ["cabinet"] = ("書類棚", "Cabinet"), ["locker"] = ("ロッカー", "Locker"),
            ["crate"] = ("木箱", "Crate"), ["box"] = ("段ボール", "Box"), ["case"] = ("陳列ケース", "Display case"), ["gear"] = ("装備ケース", "Gear case"), ["stack"] = ("たたんだ服", "Folded clothes"), ["crates"] = ("コンテナ", "Crates"), ["clothes"] = ("服のラック", "Clothes rack"), ["kiosk"] = ("売店の棚", "Kiosk"), ["vending"] = ("自動販売機", "Vending machine"),
            ["cage"] = ("カゴ台車", "Roll cage"), ["desk"] = ("机", "Desk"), ["safe"] = ("金庫", "Safe"), ["teller"] = ("窓口の引き出し", "Teller drawer"), ["tool"] = ("工具箱", "Toolbox"), ["panel"] = ("設備の箱", "Utility box"), ["bin"] = ("ごみ箱", "Bin"), ["bed"] = ("寝床", "Bedding"), ["atm"] = ("ATM", "ATM"), ["container"] = ("コンテナ", "Container"),
        };

        // 1 階の床の物の下限。抽選の外れが続いた階だけ、空の湧き位置をもう一度抽選する（位置も中身の表も同じ）。小さい階は面積に合わせて下げる
        public const int MinItems = 80; public const float MinPer100 = 2.6f;
        static List<Vector3> Where(List<Transform> rooms) { var o = new List<Vector3>(); foreach (var m in rooms) foreach (var x in m.GetComponentsInChildren<LootableItem>(false)) o.Add(x.transform.position); return o; }
        public static void TopUp(Transform lp, Func<Transform, bool> skip)
        {
            if (Off || lp == null) return;
            var rooms = new List<Transform>(); float area = 0f;
            for (int i = 0; i < lp.childCount; i++)
            {
                var c = lp.GetChild(i); if (skip(c) || !c.gameObject.activeInHierarchy) continue; var inf = Kit.InfoOf(Clean(c.name)); if (inf == null) continue;
                rooms.Add(c); area += inf.SX * inf.SZ + (Clean(c.name) == "Atrium_Skylight" ? inf.SX * 10f : 0f);
            }
            int want = Mathf.Min(MinItems, Mathf.FloorToInt(area / 100f * MinPer100)), before = -1, n = 0, rounds = 0;
            for (; rounds < 8; rounds++)
            {
                var have = Where(rooms); n = have.Count; if (before < 0) before = n; if (n >= want || n == 0) break;
                var empty = new List<(float k, GameObject g)>();
                foreach (var m in rooms) foreach (var x in m.GetComponentsInChildren<LootSpawnPoint>(false))
                    {
                        if (x.name != LootName) continue; var p = x.transform.position; bool full = false;
                        foreach (var h in have) if (Mathf.Abs(h.y - p.y) < 1f && (h.x - p.x) * (h.x - p.x) + (h.z - p.z) * (h.z - p.z) < 0.36f) { full = true; break; }
                        if (!full) empty.Add((Mathf.Abs(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f) * 43758.55f) % 1f, x.gameObject));
                    }
                empty.Sort((u, v) => u.k.CompareTo(v.k));
                if (empty.Count == 0) break;
                for (int e = 0; e < empty.Count && e < Mathf.Max(2, (want - n) * 2); e++) { empty[e].g.SetActive(false); empty[e].g.SetActive(true); }
            }
            if (before < want) Main.Log($"[lootlayout] floor topped up {before} -> {Where(rooms).Count} (want {want}, area {area:0}, rounds {rounds})");
        }

        // play2：床の物の中身の内訳を本編の部屋に合わせる（本編 30 部屋の湧き位置：雑貨 59%・弾 14%・武器 9%・弾倉 7%・回復 5%・電子機器 5%）。
        //   モールは全部が雑貨の表で、弾・回復がほとんど出なかった。青いロッカーの部屋（ロッカー室・警備室）は弾・弾倉・回復・防具・武器の置き場
        public static int MixAmmo, MixMags, MixHeal, MixPC, MixArmor, MixGun;
        internal static SpawnableLoot Mix(string room, Vector3 p)
        {
            float r = Mathf.Abs(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f + p.y * 37.719f) * 43758.55f) % 1f;
            string n = null;
            if (Play2Fix.Armory(Clean(room))) { if (r < 0.30f) n = "Ammo"; else if (r < 0.42f) n = "Mags"; else if (r < 0.68f) n = "Health"; else if (r < 0.78f) n = "Armor"; else { MixGun++; return LootBoost.Table("weapon_any", 0.35f); } }
            else { if (r < 0.14f) n = "Ammo"; else if (r < 0.18f) n = "Mags"; else if (r < 0.24f) n = "Health"; else if (r < 0.29f) n = "PC"; else if (r < 0.30f) { MixGun++; return LootBoost.Table("weapon_any", 0.35f); } }
            if (n == null) return null;
            if (n == "Ammo") MixAmmo++; else if (n == "Mags") MixMags++; else if (n == "Health") MixHeal++; else if (n == "PC") MixPC++; else MixArmor++;
            return LootBoost.Vanilla(n);
        }

        public static void Apply(GameObject g)
        {
            if (Off || !Has(g.name) || Kit.LootTemplate == null) return;
            var r = _rooms[g.name];
            foreach (var l in g.GetComponentsInChildren<LootSpawnPoint>(true).ToList()) if (l != null && !l.name.EndsWith(" shelf")) Object.DestroyImmediate(l.gameObject);   // play3：棚の空きに置いた湧き位置は残す
            var hold = new GameObject(LootName + " group"); hold.transform.SetParent(g.transform, false);
            foreach (var i in r.Items)
            {
                var table = i.T == "loot" ? Mix(g.name, i.P) : LootBoost.Table(i.T, i.C); if (i.T != "loot" && table == null) continue;
                var x = Object.Instantiate(Kit.LootTemplate, hold.transform); x.name = i.T == "loot" ? LootName : LootName + " " + i.T;
                if (table != null) { var lp = x.GetComponent<LootSpawnPoint>(); if (lp != null) lp.loot = table; }
                x.transform.localPosition = i.P; x.transform.localRotation = Quaternion.Euler(0f, i.Yaw, 0f); Items++;
            }
            int ei = 0; for (int k = 0; k < g.transform.childCount; k++) { var c = g.transform.GetChild(k); if (c.name == "FPMall spawner" && ei < r.Enemy.Count) c.localPosition = r.Enemy[ei++]; }   // 敵は入口から見えない物陰
            var tpl = Kit.ChanceTemplates.Count > 0 ? Kit.ChanceTemplates[0].GetComponent<LootableChanceItems>() : null; if (tpl == null) return;
            foreach (var s in r.Search)
            {
                var x = new GameObject(SearchName + " " + s.N); x.SetActive(false); x.layer = tpl.gameObject.layer; x.transform.SetParent(hold.transform, false);
                x.transform.localPosition = s.P; x.transform.localRotation = Quaternion.Euler(0f, s.Yaw, 0f); x.AddComponent<BoxCollider>().size = s.S;
                var c = x.AddComponent<LootableChanceItems>(); c.loot = (Play2Fix.Armory(Clean(g.name)) ? LootBoost.Vanilla(new[] { "Ammo", "Health", "Mags", "Ammo", "Armor" }[Search % 5]) : null) ?? LootBoost.Vanilla(s.L) ?? tpl.loot; c.InteractionAudio = tpl.InteractionAudio;
                var nm = Names.TryGetValue(s.N, out var v) ? v : ("棚", "Shelf"); c.Name = FPModOption.Core.T(nm.Item1, nm.Item2); x.SetActive(true); Search++;
            }
            RoomsDone++;
        }
    }
}
