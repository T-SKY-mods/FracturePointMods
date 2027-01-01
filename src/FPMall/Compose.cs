using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 作った階の中身を決める（ゲームが戦利品・ナビメッシュを処理する前、OnPostDungeonBuild の前）。
    //   部品の中の "v:<組>:<案>"（"案@重み" で重み）から 1 つを残して他を消す。組は一番近い "unit:" か部品の根の中で 1 つ。
    //   店の区画（"unit:shop" = 店の部品、"unit:bay" = 大通路・吹き抜けの区画）は、種類（v:type）と状態（v:state = open/closed/demo）を
    //   階の構成の条件（店の種類 4 以上・工事 2 以上）を満たすように選ぶ。乱数は階のシードから（同じシードなら同じ階）
    //   荒れの要素 "d:<分類>"（8 分類）を数えて、部屋ごとの荒れの段階（0〜3）を出す
    public static class Compose
    {
        public static readonly string[] ShopTypes = { "Pharmacy", "Electronics", "Outdoor", "Apparel", "Grocery", "FoodCourt", "Bank" };
        public static readonly string[] DecayCats = { "ceiling", "glass", "fallen", "rubble", "water", "combat", "camp", "dust" };

        public class Room
        {
            public string Name, Zone; public int Decay; public HashSet<string> Cats = new(); public int Elements;
        }
        public class Result
        {
            public uint Seed; public int Plugs, Doors, Atriums, Works, Back, Elevators, Shops, Border, Start, Corridors; public List<string> Types = new();
            public List<Room> Rooms = new(); public bool Ok; public string Why = "";
            public override string ToString() => $"seed {Seed}: atrium {Atriums}, works {Works}, back {Back}, elevator rooms {Elevators}, shop units {Shops} types {Types.Count} [{string.Join(",", Types)}], decay≥2 {Rooms.Count(r => r.Decay >= 2)}/{Rooms.Count}{(Ok ? "" : " FAIL " + Why)}";
        }
        public static Result Last;

        public static string ZoneOf(string module)
        {
            if (module.StartsWith("Atrium_")) return "atrium";
            if (module.StartsWith("Mall_")) return "corridor";
            if (module.StartsWith("Start_")) return "start";
            if (module.StartsWith("Shop_")) return "shop";
            if (module.StartsWith("Works_")) return "works";
            if (module.StartsWith("Back_")) return "back";
            if (module.StartsWith("Border_")) return "border";
            if (module.Contains("EndOfFloor")) return "elevator";
            return "game";
        }

        static string Clean(string n) => n.Replace("(Clone)", "").Trim();

        // 2027-01-01：開始エレベーターの箱（本編の部品）のつなぎ目が、裏にある部屋の使っていない開口とたまたま重なると、つながったと間違えて塞ぎを外し、エレベーターの裏が開いていた。
        //   つながる相手は、モールの部屋の開口か、出口の部屋だけ
        static bool Opens(Transform m, Transform c) { string n = Clean(m.name); return (Floor.IsMall(n) || n.Contains("EndOfFloor")) && !c.name.StartsWith("FPMall elevator door"); }
        public static bool OldLinkForTest; public static readonly List<Transform> Backs = new();
        public static bool ForceOpen;   // 一斉採点：店はすべて営業当時の姿で撮る（店ごとの違いを見る）
        public static Result Run(Transform lp, uint seed, bool record = true) { Result r = null; Slice.Drain(Steps(lp, seed, record, x => r = x)); return r; }
        public static System.Collections.IEnumerator Steps(Transform lp, uint seed, bool record, Action<Result> give)
        {
            Kit.FillSeed = seed;
            var rng = new System.Random(unchecked((int)(seed * 2654435761u) ^ 0x4D414C4C));
            var res = new Result { Seed = seed };
            var mods = new List<Transform>();
            for (int i = 0; i < lp.childCount; i++) { var c = lp.GetChild(i); if (record && Floor.OldRooms.Contains(c.gameObject.Pointer)) continue; mods.Add(c); }

            // ---- つながったつなぎ目の塞ぎを外す ----
            Backs.Clear(); var cons = new List<(Transform m, Transform c)>();
            foreach (var m in mods) foreach (var c in m.GetComponentsInChildren<Il2CppDungeonArchitect.Frameworks.Snap.SnapConnection>(true)) cons.Add((m, c.transform));
            foreach (var (m, c) in cons)
            {
                yield return null; var plug = c.Find("plug"); if (plug == null) continue;
                var other = cons.FirstOrDefault(o => o.m != m && (OldLinkForTest || Opens(o.m, o.c)) && (o.c.position - c.position).sqrMagnitude < 0.36f);
                if (other.c == null) { var near = cons.FirstOrDefault(o => o.m != m && (o.c.position - c.position).sqrMagnitude < 0.36f); if (near.c != null) { Backs.Add(c); Main.Log($"opening against the start elevator kept closed: {Clean(m.name)}/{c.name} at {c.position:F1}, next to {Clean(near.m.name)}/{near.c.name}"); } }
                bool linked = other.c != null;
                if (linked) Object.DestroyImmediate(plug.gameObject); else res.Plugs++;
                // 扉：つながったつなぎ目にだけ、両側で 1 枚だけ残す
                var ds = c.Find("doorset"); if (ds == null) continue;
                var ods = linked ? other.c.Find("doorset") : null;
                bool keep = linked && (ods == null || string.CompareOrdinal(m.name, other.m.name) < 0 || (m.name == other.m.name && m.GetInstanceID() < other.m.GetInstanceID()));
                if (!keep) Object.DestroyImmediate(ds.gameObject); else res.Doors++;
            }
            // ---- 店の区画 ----
            var units = new List<(Transform u, bool bay, string fixedType)>();
            foreach (var m in mods) { yield return null;
                foreach (var t in m.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "unit:bay") units.Add((t, true, null));
                    else if (t.name.StartsWith("unit:shop:")) units.Add((t, false, t.name.Substring(10)));
                } }
            int worksModules = mods.Count(m => ZoneOf(Clean(m.name)) == "works");
            // 状態：まずすべて open/closed。解体中（demo）は「工事の部屋 2 以上」に足りない分は必ず、ほかは確率で。
            //   ただし店の種類が 4 未満にならない範囲だけ（種類が重なる店の部品から先に、次に区画）
            var state = new string[units.Count];
            for (int i = 0; i < units.Count; i++) state[i] = ForceOpen ? "open" : rng.NextDouble() < (units[i].bay ? 0.35 : 0.4) ? "open" : "closed";
            int TypesIf()
            {
                var fixedT = new HashSet<string>(); int bays = 0;
                for (int i = 0; i < units.Count; i++) { if (state[i] == "demo") continue; if (units[i].bay) bays++; else fixedT.Add(units[i].fixedType); }
                return Math.Min(ShopTypes.Length, fixedT.Count + bays);
            }
            int need = Math.Max(0, 2 - worksModules), extra = 0;
            foreach (var _ in units) if (!ForceOpen && rng.NextDouble() < 0.08) extra++;   // 解体中の店はどれも同じ間柱に見えた（m1 3/3）→ 少なく
            var cand = Enumerable.Range(0, units.Count).OrderBy(_ => rng.Next())
                .OrderBy(i => units[i].bay ? 1 : (units.Count(o => !o.bay && o.fixedType == units[i].fixedType) > 1 ? 0 : 2)).ToList();
            int demos = 0;
            foreach (var i in cand)
            {
                if (demos >= need + extra) break;
                state[i] = "demo";
                if (TypesIf() < 4) { state[i] = "open"; continue; }
                demos++;
            }
            int works = worksModules + demos;
            // 種類：店の部品は決まっている。区画は、まだ出ていない種類から順に選ぶ
            var type = new string[units.Count];
            var have = new HashSet<string>();
            for (int i = 0; i < units.Count; i++) if (!units[i].bay) { type[i] = units[i].fixedType; if (state[i] != "demo") have.Add(type[i]); }
            var bag = ShopTypes.OrderBy(_ => rng.Next()).ToList();
            for (int i = 0; i < units.Count; i++)
            {
                if (!units[i].bay || state[i] == "demo") continue;
                var pick = bag.FirstOrDefault(t => !have.Contains(t)) ?? bag[rng.Next(bag.Count)];
                type[i] = pick; have.Add(pick);
            }
            for (int i = 0; i < units.Count; i++) if (type[i] == null) type[i] = bag[rng.Next(bag.Count)];
            for (int i = 0; i < units.Count; i++)
            {
                yield return null; Pick(units[i].u, "type", type[i]);
                Pick(units[i].u, "state", state[i]);
            }
            // ---- 残りの組は重みで ----
            foreach (var m in mods) { yield return null; ResolveAll(m, rng); }

            // ---- 数える ----
            foreach (var m in mods)
            {
                yield return null; var n = Clean(m.name); var z = ZoneOf(n);
                switch (z)
                {
                    case "atrium": res.Atriums++; break;
                    case "works": res.Works++; break;
                    case "back": res.Back++; break;
                    case "elevator": res.Elevators++; break;
                    case "shop": break;
                    case "border": res.Border++; break;
                    case "start": res.Start++; break;
                    case "corridor": res.Corridors++; break;
                }
                var room = new Room { Name = n, Zone = z };
                foreach (var t in m.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("d:")) { var c = t.name.Substring(2); int k = c.IndexOf(' '); if (k > 0) c = c.Substring(0, k); room.Cats.Add(c); room.Elements++; }
                bool heavy = m.GetComponentsInChildren<Transform>(true).Any(t => t.name == "chosen decay:3");
                room.Decay = room.Cats.Count >= 6 ? (heavy ? 3 : 2) : room.Cats.Count >= 2 ? 1 : 0;
                res.Rooms.Add(room);
            }
            res.Works += state.Count(s => s == "demo");
            res.Shops = state.Count(s => s != "demo");
            res.Types = have.OrderBy(x => x).ToList();
            var why = new List<string>();
            if (res.Atriums < 1) why.Add("no atrium");
            if (res.Works < 2) why.Add("works < 2");
            if (res.Back < 2) why.Add("backyard < 2");
            if (res.Types.Count < 4) why.Add("shop types < 4");
            if (res.Elevators != 1) why.Add($"elevator rooms {res.Elevators}");
            res.Ok = why.Count == 0; res.Why = string.Join(", ", why);
            if (record) Last = res;
            give(res);
        }

        // 部屋パターン（REBUILD_REQUEST 1）：原型を作る時点で、区画の状態・種類と残りの組を部屋ごとに決まったシードで決める。
        //   実行時の抽選は無くなり、同じ部品は毎回同じ中身になる（本編のプレハブと同じ）
        public static void Bake(GameObject g, uint seed)
        {
            var rng = new System.Random(unchecked((int)(seed * 2654435761u) ^ 0x50415454));
            foreach (var t in g.GetComponentsInChildren<Transform>(true).ToList())
            {
                if (t == null) continue;
                if (t.name == "unit:bay") { Pick(t, "type", ShopTypes[rng.Next(ShopTypes.Length)]); Pick(t, "state", rng.NextDouble() < 0.5 ? "open" : "closed"); }
                else if (t.name.StartsWith("unit:shop:")) Pick(t, "state", "open");   // 採点で撮った開店の姿で固定
            }
            // 照明は、器具が生きていて部屋が見える組を選ぶ（停電の非常灯だけだと天井が真っ黒・部屋が暗すぎた：第 7 回）
            var lo = Options(g.transform, "light").Select(o => o.name.Substring("v:light:".Length).Split('@')[0]).ToList();
            var pref = new[] { "temp", "partial" }.FirstOrDefault(lo.Contains);
            if (pref != null) Pick(g.transform, "light", pref);
            ResolveAll(g.transform, rng);
        }

        // 区画 u の中の組 g を案 opt に決める（他の案を消す）
        static void Pick(Transform u, string g, string opt)
        {
            var pre = "v:" + g + ":";
            foreach (var t in Options(u, g))
            {
                var o = t.name.Substring(pre.Length); int at = o.IndexOf('@'); if (at >= 0) o = o.Substring(0, at);
                if (o == opt) { t.name = "chosen " + g + ":" + o; t.gameObject.SetActive(true); }
                else Object.DestroyImmediate(t.gameObject);
            }
        }
        // u の中の組 g の案（もっと内側の unit の中の物は除く）
        static List<Transform> Options(Transform u, string g)
        {
            var pre = "v:" + g + ":"; var list = new List<Transform>();
            void Walk(Transform t)
            {
                for (int i = 0; i < t.childCount; i++)
                {
                    var c = t.GetChild(i);
                    if (c.name.StartsWith(pre)) { list.Add(c); continue; }
                    if (c.name.StartsWith("unit:")) continue;
                    Walk(c);
                }
            }
            Walk(u); return list;
        }
        static void ResolveAll(Transform root, System.Random rng)
        {
            // 内側の unit から順に、まだ残っている組を重みで決める
            var scopes = root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("unit:")).Reverse().ToList();
            scopes.Add(root);
            foreach (var u in scopes)
            {
                if (u == null) continue;
                while (true)
                {
                    var any = FirstGroup(u); if (any == null) break;
                    var opts = Options(u, any);
                    float total = 0f; var w = new List<float>();
                    foreach (var o in opts) { var nm = o.name; int at = nm.IndexOf('@'); float x = 1f; if (at >= 0) float.TryParse(nm.Substring(at + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x); w.Add(x); total += x; }
                    double r = rng.NextDouble() * total; int pick = 0;
                    for (int i = 0; i < w.Count; i++) { r -= w[i]; if (r <= 0) { pick = i; break; } }
                    var name = opts[pick].name.Substring(("v:" + any + ":").Length); int a2 = name.IndexOf('@'); if (a2 >= 0) name = name.Substring(0, a2);
                    Pick(u, any, name);
                }
            }
        }
        static string FirstGroup(Transform u)
        {
            string found = null;
            void Walk(Transform t)
            {
                for (int i = 0; i < t.childCount && found == null; i++)
                {
                    var c = t.GetChild(i);
                    if (c.name.StartsWith("v:")) { var parts = c.name.Split(':'); if (parts.Length >= 3) { found = parts[1]; return; } }
                    if (c.name.StartsWith("unit:")) continue;
                    Walk(c);
                }
            }
            Walk(u); return found;
        }
    }
}
