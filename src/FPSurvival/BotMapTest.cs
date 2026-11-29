using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // 地図ごとのボット戦の確認（autotest -Dev -Scenario botmaps、FP_BOTMAPS=office,prison,...）：
    // 端末で地図を選んで開始 → 階の作り直し（扉・壁抜き・ふさぎ・遮蔽物）→ 真上の写真（出現地点・設計の印）→ しばらく戦わせる
    // （キルが出るか・動けなくなったボットがいないか）→ 出現地点からの眺め → 終了画面 → 拠点へ
    public static class BotMapTest
    {
        public static void Register() { TestMode.ExternalScenarios["botmaps"] = Steps; }
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Log(string m) => Core.Log("[botmaps] " + m);
        static void Shot(string n) { Directory.CreateDirectory(Path.Combine(Core.Dir, "shots")); ScreenCapture.CaptureScreenshot(Path.Combine(Core.Dir, "shots", "botmap_" + n + ".png")); }

        static readonly Dictionary<int, (Vector3 p, int still)> _moves = new();
        static int _killsAt;
        static bool _roomOk;

        static List<(string, Action)> Steps()
        {
            BotMatch.PrepSeconds = 3f;
            var maps = (Environment.GetEnvironmentVariable("FP_BOTMAPS") ?? "office,prison,gallery,parking").Split(',', StringSplitOptions.RemoveEmptyEntries);
            var s = new List<(string, Action)>();
            void W(int n, string name, Action a = null) { for (int i = 0; i < n; i++) s.Add((name, a ?? (() => { }))); }
            W(2, "wait hub");
            foreach (var id in maps)
            {
                var m = id;
                s.Add(("focus tablet", () => { try { Tablet.TabletForTest?.Interact(); } catch { } }));
                s.Add(("pick " + m, () => { Tablet.SetPage(1); Tablet.SetPage(2); Tablet.ChooseSkillForTest(int.TryParse(Environment.GetEnvironmentVariable("FP_BOTSKILL"), out var sk) ? sk : 1); Tablet.ChooseMapForTest(m); }));
                s.Add(("tablet shot", () => { Shot(m + "_tablet"); Check($"{m}: tablet shows the map ({BotMaps.All[Tablet.MapPicked].Id})", BotMaps.All[Tablet.MapPicked].Id == m); }));
                s.Add(("start " + m, () => Object.FindObjectOfType<ButtonStartEndlessMode>()?.StartEndlessRun()));
                W(16, "wait load");
                W(50, "wait match", () => { if (BotMatch.Now == BotMatch.State.Live) TestMode.SkipWaitsForTest(); });
                s.Add(("check " + m, () =>
                {
                    var bots = BotMatch.BotsForTest;
                    Log($"{m}: state {BotMatch.Now}, bots {bots.Count}, doors {BotDungeon.DoorsOpened}, openings {BotDungeon.OpeningsMade}, blocks {BotDungeon.BlocksMade}, props {BotArena.PropsPlaced}, block props {BotArena.FencesPlaced}, spots {BotArena.Spots.Count}, enemies removed {BotDungeon.EnemiesRemoved}");
                    Check($"{m}: the match is live on the chosen map ({BotMaps.Current.Id}, {BotMatch.Now})", BotMaps.Current.Id == m && BotMatch.Now == BotMatch.State.Live);
                    Check($"{m}: all bots built ({bots.Count})", bots.Count == BotMatch.Allies + BotMatch.Enemies);
                    var lay = BotKit.Built ? null : BotLayouts.For(m);
                    if (BotKit.Built)
                    {
                        Log($"{m}: kit walls {BotKit.Walls}, lights {BotKit.Lights}, props {BotKit.PropsPlaced}/{BotKit.PropsWanted}, materials {BotKit.MaterialsUsed}, path {BotDungeon.PathStatus}");
                        Check($"{m}: map built from the plan (props {BotKit.PropsPlaced}/{BotKit.PropsWanted}, cover spots {BotArena.Spots.Count}, path {BotDungeon.PathStatus})",
                            BotKit.PropsPlaced >= BotKit.PropsWanted * 2 / 3 && BotArena.Spots.Count >= 30 && BotDungeon.PathStatus.StartsWith("PathComplete"));
                    }
                    else Check($"{m}: layout applied (openings {BotDungeon.OpeningsMade}/{lay?.Openings.Count}, cover {BotArena.PropsPlaced}/{lay?.Cover.Count}, cover spots {BotArena.Spots.Count})",
                        lay != null && BotDungeon.OpeningsMade >= lay.Openings.Count - 1 && BotArena.PropsPlaced >= lay.Cover.Count * 2 / 3 && BotArena.Spots.Count >= 30);
                    if (lay != null)
                        foreach (var o in lay.Openings)
                        {
                            var c = new Vector3(o.At.x, BotDungeon.FloorY, o.At.z);
                            var d = o.AlongX ? Vector3.right : Vector3.forward;
                            var a1 = BotDungeon.OnFloor(c - d * 1.5f, 1.2f); var a2 = BotDungeon.OnFloor(c + d * 1.5f, 1.2f);
                            var path = new UnityEngine.AI.NavMeshPath();
                            string ps = a1.HasValue && a2.HasValue && UnityEngine.AI.NavMesh.CalculatePath(a1.Value, a2.Value, UnityEngine.AI.NavMesh.AllAreas, path) ? path.status.ToString() : "no ends";
                            var near = Physics.OverlapBox(c + Vector3.up * 1.2f, new Vector3(1.6f, 1.0f, 1.6f), Quaternion.identity, ~0, QueryTriggerInteraction.Collide).Where(h => h != null && h.enabled).Select(h => $"{h.name}{(h.isTrigger ? "(trigger)" : "")} {h.bounds.size:F1}@{h.bounds.center:F1} L{h.gameObject.layer}");
                            var obs = Object.FindObjectsOfType<UnityEngine.AI.NavMeshObstacle>().Where(ob => ob.enabled && Vector3.Distance(ob.transform.position, c) < 3f).Select(ob => ob.name);
                            Log($"{m}: opening {o.Name}: ends {a1?.ToString("F1")} {a2?.ToString("F1")} path {ps}; colliders [{string.Join("; ", near)}]; obstacles [{string.Join(", ", obs)}]");
                        }
                    float dist = Vector3.Distance(BotDungeon.AllySpawn, BotDungeon.EnemySpawn);
                    Check($"{m}: spawns are apart ({dist:0}m)", dist > 20f);
                    _moves.Clear(); _killsAt = BotMatch.Score[0] + BotMatch.Score[1];
                    foreach (var b in bots) _moves[b.Index] = (b.Pos, 0);
                    // 真上から：出現地点（緑・赤）、壁を抜いた所（橙）、ふさいだ所（紫）
                    var y = BotDungeon.FloorY;
                    MapSurvey.TopCamera(BotArena.MinX, BotArena.MaxX, BotArena.MinZ, BotArena.MaxZ, y);
                    MapSurvey.Mark(new Vector3(BotDungeon.AllySpawn.x, y + 1.6f, BotDungeon.AllySpawn.z), Color.green, 1.6f);
                    MapSurvey.Mark(new Vector3(BotDungeon.EnemySpawn.x, y + 1.6f, BotDungeon.EnemySpawn.z), Color.red, 1.6f);
                    if (lay != null)
                    {
                        foreach (var o in lay.Openings) MapSurvey.Mark(new Vector3(o.At.x, y + 1.65f, o.At.z), new Color(1f, 0.5f, 0f), 1.0f);
                        foreach (var (a, b) in lay.Blocks) for (float t = 0f; t <= 1f; t += 0.1f) MapSurvey.Mark(Vector3.Lerp(a, b, t) + Vector3.up * (y + 1.65f), Color.magenta, 0.5f);
                    }
                    for (float gx = Mathf.Ceil(BotArena.MinX / 10f) * 10f; gx <= BotArena.MaxX; gx += 10f)
                        for (float gz = Mathf.Ceil(BotArena.MinZ / 10f) * 10f; gz <= BotArena.MaxZ; gz += 10f) MapSurvey.Mark(new Vector3(gx, y + 1.6f, gz), Color.white, 0.4f);
                }));
                s.Add(("top shot", () => Shot(m + "_top")));
                s.Add(("full", () =>
                {
                    MapSurvey.ClearMarks();
                    var all = BotDungeon.FloorPoints(Vector3.zero);
                    if (all.Count == 0) return;
                    var y = BotDungeon.FloorY;
                    MapSurvey.TopCamera(all.Min(p => p.x), all.Max(p => p.x), all.Min(p => p.z), all.Max(p => p.z), y);
                    MapSurvey.Mark(new Vector3(BotDungeon.AllySpawn.x, y + 1.6f, BotDungeon.AllySpawn.z), Color.green, 1.6f);
                    MapSurvey.Mark(new Vector3(BotDungeon.EnemySpawn.x, y + 1.6f, BotDungeon.EnemySpawn.z), Color.red, 1.6f);
                    for (float gx = Mathf.Ceil(all.Min(p => p.x) / 10f) * 10f; gx <= all.Max(p => p.x); gx += 10f)
                        for (float gz = Mathf.Ceil(all.Min(p => p.z) / 10f) * 10f; gz <= all.Max(p => p.z); gz += 10f) MapSurvey.Mark(new Vector3(gx, y + 1.6f, gz), Color.white, 0.5f);
                }));
                s.Add(("full shot", () => Shot(m + "_full")));
                s.Add(("unmark", MapSurvey.ClearMarks));
                // 戦わせる（プレイヤーは撃たれない）
                s.Add(("invincible", () => { var phm = Object.FindObjectOfType<PlayerHealthManager>(); if (phm != null) phm.invincible = true; }));
                W(45, "fight", () =>
                {
                    foreach (var b in BotMatch.BotsForTest)
                    {
                        if (!_moves.TryGetValue(b.Index, out var mv)) continue;
                        if (!b.Alive) { _moves[b.Index] = (b.Pos, 0); continue; }
                        _moves[b.Index] = Vector3.Distance(mv.p, b.Pos) < 0.3f && b.Target == null ? (mv.p, mv.still + 1) : (b.Pos, 0);
                        if (_moves[b.Index].still == 8) Log($"{m}: STUCK? {b.Describe()}");
                    }
                });
                s.Add(("fight check", () =>
                {
                    int kills = BotMatch.Score[0] + BotMatch.Score[1] - _killsAt;
                    int stuck = _moves.Values.Count(v => v.still >= 8);
                    Log($"{m}: kills while fighting {kills}, score {BotMatch.Score[0]}-{BotMatch.Score[1]}");
                    var bs = BotMatch.BotsForTest;
                    Log($"{m}: play style ({BotMatch.SkillEn[BotMatch.Skill]}): flanks {bs.Sum(b => b.Flanks)}, holds {bs.Sum(b => b.Holds)}, stops {bs.Sum(b => b.Stops)}, retreats {bs.Sum(b => b.Retreats)}, relocates {bs.Sum(b => b.Relocates)}, cover moves {bs.Sum(b => b.CoverMoves)}, peeks {bs.Sum(b => b.Peeks)}, slides {bs.Sum(b => b.Slides)}, shots {bs.Sum(b => b.Shots)}");
                    { var pc = BotMatch.PartCounts; Log($"{m}: bot hits by part: head {pc[0]}, torso {pc[1]}, arm/leg {pc[2]}, missed body {pc[3]}"); Array.Clear(pc, 0, pc.Length); }
                    { Log($"{m}: aim while fighting: pitch off by {Bot.AimPitchErrSum / Math.Max(1, Bot.AimSamples):0.0} deg on average, more than 8 deg high {100f * Bot.AimHigh / Math.Max(1, Bot.AimSamples):0}% ({Bot.AimSamples} samples)"); Bot.AimSamples = Bot.AimHigh = 0; Bot.AimPitchErrSum = 0; }
                    foreach (var b in BotMatch.BotsForTest) Log("  " + b.Describe());
                    Check($"{m}: bots find each other and fight ({kills} kills)", kills >= 1);
                    Check($"{m}: no bot stuck standing still without a target ({stuck})", stuck <= 1);
                    // 味方の出現地点から敵の側を見る
                    MapSurvey.ClearMarks();
                    var at = BotMatch.SpawnPoint(0);
                    Arena.Teleport(at, BotDungeon.EnemySpawn - at);
                }));
                s.Add(("spawn shot", () => Shot(m + "_spawn")));
                s.Add(("mid", () => { var mid = BotDungeon.OnFloor((BotDungeon.AllySpawn + BotDungeon.EnemySpawn) / 2f, 6f); if (mid.HasValue) Arena.Teleport(mid.Value, BotDungeon.EnemySpawn - mid.Value); }));
                s.Add(("mid shot", () => Shot(m + "_mid")));
                // 壁の飾りの向きを見る：飾りの正面 3m から
                s.Add(("decor view", () =>
                {
                    if (BotDecor.HungForTest.Count == 0) return;
                    var (at, dir, name) = BotDecor.HungForTest[BotDecor.HungForTest.Count / 2];
                    var p = BotDungeon.OnFloor(at - dir * 3f, 2f) ?? at - dir * 3f;
                    Arena.Teleport(p, dir);
                    Log($"{m}: decor view at {name}");
                    try { MapSurvey.Lighting("kit " + m, new Bounds(BotKit.Origin + new Vector3(27f, 2f, -19.5f), new Vector3(60f, 12f, 45f))); } catch (Exception e) { Log("lighting failed " + e.Message); }
                }));
                s.Add(("decor shot", () => Shot(m + "_decor")));
                // 部屋の種類ごとに、部屋の隅から真ん中を見る（西半分だけ）
                foreach (var zc in "SCOVMKQLPXHBGYDT")
                {
                    char z = zc;
                    s.Add(($"room {z}", () =>
                    {
                        _roomOk = false;
                        var zs = BotPlans.ZonesFor(m); var plan = BotKit.Plan;
                        if (zs == null || plan == null || !BotKit.Built) return;
                        var cells = new List<Vector3>();
                        for (int r = 0; r < plan.Length; r++) for (int c = 0; c < plan[r].Length / 2; c++) if (zs[r][c] == z && plan[r][c] == '.') cells.Add(BotKit.CellPos(c, r));
                        if (cells.Count < 4) return;
                        var ctr = cells.Aggregate(Vector3.zero, (acc, v) => acc + v) / cells.Count;
                        var from = cells.OrderByDescending(v => (v - ctr).sqrMagnitude).First();
                        Arena.Teleport(from, ctr - from);
                        _roomOk = true;
                    }));
                    s.Add(($"room {z} shot", () => { if (_roomOk) Shot(m + "_room" + z); }));
                }
                s.Add(("end", () => { BotMatch.ResultSeconds = 10f; BotMatch.TimeLimit = 1f; }));
                W(1, "wait board");
                s.Add(("board shot", () => { Shot(m + "_board"); Check($"{m}: end screen shown (banner {BotBoard.BannerForTest}, mvp {BotBoard.MvpForTest}, rows {BotBoard.RowsForTest})", BotBoard.Shown && BotBoard.RowsForTest == BotMatch.Allies + BotMatch.Enemies + 1); }));
                W(5, "wait over");
                s.Add(("restore", () => { BotMatch.TimeLimit = 600f; BotMatch.ResultSeconds = 8f; }));
                W(24, "wait hub", () => { if (Main.Scene == Core.HubScene && Stash.Pending == null) TestMode.SkipWaitsForTest(); });
                s.Add(("back at hub", () => Check($"{m}: back at the hub, items returned", Main.Scene == Core.HubScene && Stash.Pending == null)));
                W(2, "settle");
            }
            return s;
        }
    }
}
