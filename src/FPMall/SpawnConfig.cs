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
    // 戦利品・敵の湧きの設定（UserData/FPMall/loot_tables.json・loot_fixed.json・enemy_spawns.json）。依頼者がコードを触らず変えられる。
    //   中身（どのアイテムが出るか）と敵の種類・波はゲームの表と仕組みのまま（DECISIONS D-09）。ここで決めるのは「どこに・いくつ・どの確率で」
    //   階ができた後（Floor.Validate、埋まった湧き位置を直した後）に、部屋ごとに間引く・足す
    public static class SpawnConfig
    {
        public class Zone { public float point_chance = 1f, search_chance = 1f; public int max_points_per_room = 99, max_search_per_room = 99; }
        public class Fixed { public string room, kind = "loot", fallback_zone; public float[] pos; public float chance = 1f; }
        public static readonly Dictionary<string, Zone> Loot = new();
        public static readonly Dictionary<string, float> StateScale = new() { ["open"] = 1f, ["closed"] = 0.8f, ["demo"] = 0.6f };
        public static readonly List<Fixed> FixedSpawns = new();
        public static readonly Dictionary<string, float> EnemyChance = new();
        public static readonly Dictionary<string, int> EnemyMax = new();
        public static float MinFromStart = 20f, MinFromExit = 12f;
        public static string Status = "defaults";

        static string P(string f) => Path.Combine(Config.Dir, f);
        public static void Load()
        {
            var notes = new List<string>();
            try
            {
                if (File.Exists(P("loot_tables.json")))
                {
                    using var d = JsonDocument.Parse(File.ReadAllText(P("loot_tables.json")), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                    if (d.RootElement.TryGetProperty("zones", out var zs))
                        foreach (var z in zs.EnumerateObject())
                        {
                            var o = new Zone();
                            if (z.Value.TryGetProperty("point_chance", out var v)) o.point_chance = Mathf.Clamp01(v.GetSingle());
                            if (z.Value.TryGetProperty("search_chance", out v)) o.search_chance = Mathf.Clamp01(v.GetSingle());
                            if (z.Value.TryGetProperty("max_points_per_room", out v)) o.max_points_per_room = Math.Max(0, v.GetInt32());
                            if (z.Value.TryGetProperty("max_search_per_room", out v)) o.max_search_per_room = Math.Max(0, v.GetInt32());
                            Loot[z.Name] = o;
                        }
                    if (d.RootElement.TryGetProperty("shop_state_scale", out var ss))
                        foreach (var s in ss.EnumerateObject()) StateScale[s.Name] = Mathf.Clamp01(s.Value.GetSingle());
                    notes.Add($"loot zones {Loot.Count}");
                }
                if (File.Exists(P("loot_fixed.json")))
                {
                    using var d = JsonDocument.Parse(File.ReadAllText(P("loot_fixed.json")), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                    if (d.RootElement.TryGetProperty("fixed", out var fs))
                        foreach (var f in fs.EnumerateArray())
                        {
                            var o = new Fixed();
                            if (f.TryGetProperty("room", out var v)) o.room = v.GetString();
                            if (f.TryGetProperty("kind", out v)) o.kind = v.GetString();
                            if (f.TryGetProperty("fallback_zone", out v) && v.ValueKind == JsonValueKind.String) o.fallback_zone = v.GetString();
                            if (f.TryGetProperty("chance", out v)) o.chance = Mathf.Clamp01(v.GetSingle());
                            if (f.TryGetProperty("pos", out v)) o.pos = v.EnumerateArray().Select(x => x.GetSingle()).ToArray();
                            if (o.room != null && o.pos != null && o.pos.Length == 3) FixedSpawns.Add(o);
                        }
                    notes.Add($"fixed {FixedSpawns.Count}");
                }
                if (File.Exists(P("enemy_spawns.json")))
                {
                    using var d = JsonDocument.Parse(File.ReadAllText(P("enemy_spawns.json")), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                    var r = d.RootElement;
                    if (r.TryGetProperty("min_distance_from_start", out var v)) MinFromStart = Mathf.Max(0f, v.GetSingle());
                    if (r.TryGetProperty("min_distance_from_exit", out v)) MinFromExit = Mathf.Max(0f, v.GetSingle());
                    if (r.TryGetProperty("zones", out var zs))
                        foreach (var z in zs.EnumerateObject())
                        {
                            if (z.Value.TryGetProperty("spawner_chance", out var c)) EnemyChance[z.Name] = Mathf.Clamp01(c.GetSingle());
                            if (z.Value.TryGetProperty("max_per_room", out c)) EnemyMax[z.Name] = Math.Max(0, c.GetInt32());
                        }
                    notes.Add($"enemy zones {EnemyChance.Count}");
                }
                Status = notes.Count > 0 ? string.Join(", ", notes) : "no files (defaults: everything kept)";
            }
            catch (Exception e) { Status = "config error, defaults used: " + e.Message; Loot.Clear(); FixedSpawns.Clear(); EnemyChance.Clear(); EnemyMax.Clear(); }
            Main.Log("[spawns] " + Status);
        }

        public static int LootOff, SearchOff, EnemyOff, FixedAdded;
        // 階ができた後に呼ぶ。seed で同じ階は同じ結果
        public static void Apply(Transform lp, uint seed, Func<Transform, bool> skip, Vector3 start, Vector3 exit)
        {
            var r = new System.Random((int)(seed ^ 0x5bd1e995));
            int lo = 0, so = 0, eo = 0, fa = 0;
            var rooms = new List<(Transform m, string zone)>();
            for (int i = 0; i < lp.childCount; i++)
            {
                var m = lp.GetChild(i); if (skip(m)) continue;
                var zone = Compose.ZoneOf(m.name.Replace("(Clone)", "").Trim()); if (zone == "game" || zone == "elevator") continue;
                rooms.Add((m, zone));
            }
            foreach (var (m, zone) in rooms)
            {
                var z = Loot.TryGetValue(zone, out var zz) ? zz : null;
                float st = 1f;
                foreach (var kv in StateScale) if (m.GetComponentsInChildren<Transform>(false).Any(t => t.name == "v:state:" + kv.Key)) { st = kv.Value; break; }
                int kept = 0;
                foreach (var x in m.GetComponentsInChildren<LootSpawnPoint>(false))
                {
                    bool keep = x.name.StartsWith(LootLayout.LootName)   // 固定配置は間引かない（古い設定ファイルの 0.8 倍で通路の 2〜4 割が消えていた）
                        || (z == null ? r.NextDouble() < st || st >= 1f : r.NextDouble() < z.point_chance * st && kept < z.max_points_per_room);
                    if (keep) kept++; else { x.gameObject.SetActive(false); lo++; }
                }
                kept = 0;
                foreach (var x in m.GetComponentsInChildren<LootableChanceItems>(false))
                {
                    bool keep = x.name.StartsWith(LootLayout.SearchName) || (z == null ? (st >= 1f || r.NextDouble() < st) : (r.NextDouble() < z.search_chance * st && kept < z.max_search_per_room));
                    if (keep) kept++; else { x.gameObject.SetActive(false); so++; }
                }
                float ec = EnemyChance.TryGetValue(zone, out var e1) ? e1 : 1f; int em = EnemyMax.TryGetValue(zone, out var e2) ? e2 : 99; kept = 0;
                foreach (var x in m.GetComponentsInChildren<EnemySpawner>(false))
                {
                    var p = x.transform.position;
                    bool near = (MinFromStart > 0f && Vector3.Distance(p, start) < MinFromStart) || (MinFromExit > 0f && Vector3.Distance(p, exit) < MinFromExit);
                    bool keep = !near && r.NextDouble() < ec && kept < em;
                    if (keep) kept++; else { x.gameObject.SetActive(false); eo++; }
                }
            }
            // 固定の湧き：部屋（名前の先頭一致）の中の位置。無ければ fallback_zone の部屋の真ん中付近
            foreach (var f in FixedSpawns)
            {
                if (r.NextDouble() >= f.chance) continue;
                var room = rooms.FirstOrDefault(t => t.m.name.StartsWith(f.room)).m;
                var pos = new Vector3(f.pos[0], f.pos[1], f.pos[2]);
                if (room == null && f.fallback_zone != null) { var alt = rooms.Where(t => t.zone == f.fallback_zone).ToList(); if (alt.Count > 0) { room = alt[r.Next(alt.Count)].m; pos = new Vector3(0f, f.pos[1], 0f); } }
                if (room == null) continue;
                Component tpl = f.kind == "search" ? room.GetComponentInChildren<LootableChanceItems>(true) ?? (Component)lp.GetComponentInChildren<LootableChanceItems>(true)
                                                   : room.GetComponentInChildren<LootSpawnPoint>(true) ?? (Component)lp.GetComponentInChildren<LootSpawnPoint>(true);
                if (tpl == null) continue;
                var g = Object.Instantiate(tpl.gameObject, room); g.name = "FPMall fixed " + f.kind; g.SetActive(true);
                g.transform.localPosition = pos; fa++;
            }
            LootOff += lo; SearchOff += so; EnemyOff += eo; FixedAdded += fa;
            Main.Log($"[spawns] floor: loot points off {lo}, search furniture off {so}, enemy spawners off {eo}, fixed added {fa} ({Status})");
        }
    }
}
