using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using Stat = FPModOption.WeaponStat;

namespace FPCustom
{
    // autotest -Dev：2026-12-26 の追加（Fortis SHIFT・RK-6・BCM・VR-05T・TJ's comp・チョーク）
    //   newatt1226 ：全武器の横の絵（na6_*）と効果の確認（拠点）
    //   griphand   ：左手の握りを 4 方向から（FP_GH_IDS、FP_GH_ATT）
    public static class NewAtt1226
    {
        static readonly string[] Grip = { "shift_grip", "rk6_grip", "bcm_grip" };
        public static void Register() { TestMode.ExternalScenarios["newatt1226"] = Steps; TestMode.ExternalScenarios["griphand"] = HandSteps; TestMode.ExternalScenarios["srarrow"] = SrArrow; TestMode.ExternalScenarios["griplook"] = GripLook; TestMode.ExternalScenarios["attui"] = UiSteps; TestMode.ExternalScenarios["srlook"] = () => SrLook(); }
        static void Check(string what, bool ok) => Main.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
        static Il2CppBallistics.Weapon Bw => Active()?.GetComponentInChildren<Il2CppBallistics.Weapon>(true);
        static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.004f * Mathf.Max(0.05f, Mathf.Abs(b));
        static string Shots => Path.Combine(Main.Dir, "shots");

        // attui：カスタマイズ画面で、全武器の全アタッチメントを 1 つずつ選び、一覧・名前・効果が画面に出ているか（日本語・英語）
        static List<(string, Action)> UiSteps()
        {
            bool quick = Environment.GetEnvironmentVariable("FP_AUI_QUICK") == "1";   // スクロールと絵だけ（日本語）
            string lang0 = null; var s = new List<(string, Action)> { ("setup", () => { lang0 = Il2CppGameLocalization.LocManager.Code; Directory.CreateDirectory(Shots); }) };
            void W() => s.Add(("wait", () => { }));
            foreach (var l0 in quick ? new[] { "ja" } : new[] { "ja", "en" })
            {
                var l = l0; bool ja = l == "ja"; int n = 0, w = 0; var bad = new List<string>(); int most = 0; string mostAt = "";
                s.Add(("language " + l, () => Il2CppGameLocalization.LocManager.SetLanguage(l))); W();
                s.Add(("open stash", () => { if (!CustomUi.IsOpen) Refs.Bag.Interact(); })); W();
                s.Add(("customize", () => CustomUi.OpenButtonForTest?.GetComponent<UnityEngine.UI.Button>()?.onClick.Invoke())); W();
                for (int part0 = 0; part0 < (quick ? 0 : 6); part0++)
                {
                    int part = part0;
                    s.Add(($"all parts {l} {part}", () =>
                    {
                        var ids = CustomUi.CardIdsForTest.ToList();
                        foreach (var id in ids.Where((_, i) => i % 6 == part))
                        {
                            w++; CustomUi.SelectForTest(id);
                            var cats = Catalog.CatsFor(id);
                            for (int r = 0; r < cats.Length; r++) foreach (var a in Catalog.For(id, cats[r]))
                            {
                                CustomUi.BrowseToForTest(r, a.Id); n++;
                                var (texts, count, lb) = CustomUi.ListForTest(); string at = $"{Tracker.NameOf(id)}/{a.Id}";
                                if (count > most) { most = count; mostAt = at; }
                                if (texts.Count != count) bad.Add($"{at}: list shows {texts.Count} of {count}");
                                if (!texts.Any(t => t.StartsWith(a.Name(ja)))) bad.Add($"{at}: name not in the list");
                                if (lb.Length > 0) bad.Add($"{at}: {lb}");
                                var e = CustomUi.EffectsForTest; int cut = e.IndexOf(" sum='"); var top = cut > 0 ? e.Substring(0, cut) : e;
                                if (!top.Contains(a.Name(ja))) bad.Add($"{at}: name not in the header");
                                foreach (var nt in Effects.Notes(a, id)) if (!top.Contains(ja ? nt.Ja : nt.En)) bad.Add($"{at}: missing '{nt.Ja}'");
                                foreach (var g in Effects.Stats(a, id).GroupBy(x => x.Stat)) { float v = g.Sum(x => x.Value); if (Mathf.Abs(v) > 0.001f && !top.Contains($"{(v > 0 ? "+" : "-")}{Mathf.Abs(v):0.#}")) bad.Add($"{at}: missing {g.Key} {v}"); }
                                var lp = CustomUi.LayoutProblemsForTest(17f); if (lp.Length > 0) bad.Add($"{at}: {lp}");
                            }
                        }
                    }));
                }
                if (!quick) s.Add(("report " + l, () =>
                {
                    foreach (var b in bad.Distinct().Take(40)) Main.Log($"[aui] {l} {b}");
                    Check($"{l}: every part and effect shown ({w} weapons, {n} parts, longest list {most} at {mostAt}, problems {bad.Distinct().Count()})", n > 300 && bad.Count == 0);
                }));
                foreach (var (i0, a0) in new[] { (0, "vr05t"), (0, "rk6_grip"), (0, "shift_grip"), (0, "bcm_grip"), (1, "p_tjs"), (18, "choke"), (35, "arrowhead") })
                {
                    int i = i0; string a = a0;
                    s.Add(("select " + a, () => { CustomUi.SelectForTest(i); CustomUi.BrowseToForTest(Array.IndexOf(Catalog.CatsFor(i), Catalog.Get(a).Cat), a); })); W();
                    s.Add(("shot " + a, () => ScreenCapture.CaptureScreenshot(Path.Combine(Shots, $"aui_{l}_{a}.png")))); W();
                }
                if (ja)
                {
                    // スクロール：8 行（棒なし）・9 行・20 行に水増し
                    s.Add(("scroll 8", () => { CustomUi.SelectForTest(0); CustomUi.BrowseToForTest(0, "suppressor"); })); W();
                    s.Add(("scroll 8 check", () => { var a = CustomUi.WheelForTest(-3); Check($"8 rows: nothing to scroll, no bar ({a})", a.Y < 0.1f && !a.Bar && a.Seen == 8); CustomUi.BrowseToForTest(1, "vertical_grip"); })); W();
                    s.Add(("scroll 9 check", () => { var a = CustomUi.WheelForTest(-3); Check($"9 rows: wheel reaches the end, bar shown ({a})", a.Hits && a.Bar && Mathf.Abs(a.Y - 30f) < 0.5f && a.Seen == 8); CustomUi.PadForTest = 20; CustomUi.SelectForTest(0); CustomUi.BrowseToForTest(1, "vertical_grip"); })); W();
                    s.Add(("scroll 20 check", () =>
                    {
                        var a = CustomUi.WheelForTest(-2); var b = CustomUi.WheelForTest(-20); var c = CustomUi.WheelForTest(20); var d = CustomUi.WheelForTest(-3);
                        Check($"20 rows: wheel 2 notches {a}, end {b}, back to the top {c}", a.Hits && Mathf.Abs(a.Y - 180f) < 0.5f && Mathf.Abs(b.Y - 360f) < 0.5f && c.Y < 0.5f && a.Seen == 8 && a.Bar);
                        CustomUi.BrowseForTest(1, 0); var e = CustomUi.WheelForTest(0); Check($"refresh keeps the scrolled place ({d.Y} -> {e.Y})", Mathf.Abs(d.Y - e.Y) < 0.5f);
                    })); W();
                    bool sent = false;
                    s.Add(("real wheel", () => { CustomUi.WheelForTest(20); CustomUi.PointAtListForTest(); sent = CustomUi.RealWheelForTest(-1); })); W(); W();
                    s.Add(("real wheel check", () => { if (!sent) Main.Log("[aui] real wheel skipped: the game is not in front"); else Check($"one real wheel notch moves 3 rows ({CustomUi.WheelInfoForTest})", Mathf.Abs(CustomUi.ScrollYForTest - 90f) < 0.5f); CustomUi.PointBackForTest(true); sent = CustomUi.RealWheelForTest(-1); })); W(); W();
                    s.Add(("real wheel outside", () => { if (sent) Check($"the wheel outside the list does nothing ({CustomUi.WheelInfoForTest})", Mathf.Abs(CustomUi.ScrollYForTest - 90f) < 0.5f); CustomUi.PointBackForTest(false); }));
                    s.Add(("shot scroll", () => ScreenCapture.CaptureScreenshot(Path.Combine(Shots, "aui_scroll20.png")))); W();
                    s.Add(("scroll end", () => { CustomUi.BrowseForTest(1, -2); var (t, n2, lb) = CustomUi.ListForTest(); Check($"choosing a part outside the view brings it in ({n2} rows, {lb})", n2 == 20 && lb.Length == 0); CustomUi.PadForTest = 0; CustomUi.SelectForTest(0); })); W();
                }
                s.Add(("close", () => { Refs.Bag.ClosePage(); Refs.Bag.ClosePage(); })); W();
            }
            s.Add(("language back", () => Il2CppGameLocalization.LocManager.SetLanguage(string.IsNullOrEmpty(lang0) ? "ja" : lang0)));
            return s;
        }

        // griplook：グリップの絵（1 つずつ別のコマで）。バーティカルグリップ・KAC は比べる相手
        static List<(string, Action)> GripLook()
        {
            var s = new List<(string, Action)> { ("dir", () => Directory.CreateDirectory(Shots)) };
            foreach (int i0 in new[] { 0, 18, 21, 36, 90001 }) foreach (var a0 in new[] { "vertical_grip", "kac_grip", "shift_grip", "rk6_grip", "bcm_grip" })
            {
                int i = i0; var a = a0; if (!Catalog.For(i, Cat.Grip).Any(x => x.Id == a)) continue;
                s.Add(($"grip {i} {a}", () => { Store.SetForTest(i, Cat.Grip, a); Preview.Render(i); Preview.Save(Path.Combine(Shots, $"gl_{i:00}_{a}.png")); Store.SetForTest(i, Cat.Grip, null); }));
            }
            return s;
        }

        // srlook：SR-20S のマズル全部と自作のマズルの絵（1 つずつ別のコマで。同じコマで続けて撮ると前の部品が重なって写る）
        static List<(string, Action)> SrLook()
        {
            var s = new List<(string, Action)> { ("dir", () => Directory.CreateDirectory(Shots)) };
            foreach (var (i0, a0) in new[] { (35, ""), (35, "arrowhead"), (35, "muzzle_brake"), (35, "vr05t"), (35, "flash_hider"), (35, "suppressor"), (35, "pd90_supp"), (1, "p_tjs"), (18, "choke") })
            {
                int i = i0; string a = a0;
                s.Add(($"look {i} {a}", () => { Store.SetForTest(i, Cat.Muzzle, a); Preview.Render(i); Preview.Save(Path.Combine(Shots, $"na6_{a}_{i:00}.png")); Store.SetForTest(i, Cat.Muzzle, null); }));
            }
            return s;
        }

        // srarrow：SR-20S のアローヘッドブレーキ。エンドレスの本物の敵に当たりを起こし、部位ごとのダメージを付ける前後で比べる
        static List<(string, Action)> SrArrow()
        {
            const int Sr = 35;
            var s = new List<(string, Action)>
            {
                ("offer", () => { Check("arrowhead brake offered on SR-20S", Catalog.For(Sr, Cat.Muzzle).Any(a => a.Id == "arrowhead"));
                    foreach (var i in new[] { Sr, 0 }) Main.Log($"[sra] notes {Tracker.NameOf(i)}: " + string.Join(" / ", Effects.Notes(Catalog.Get("arrowhead"), i).Select(n => (n.Plus ? "+" : "-") + n.Ja + "=" + n.En))); }),
                ("give", () => { while (Tracker.Held.Count >= 2) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First().Roll.WeaponId)); if (!Tracker.Held.Any(h => h.Roll.WeaponId == Sr)) Tracker.Inv.AddWeapon(Tracker.ItemById(Sr)); }),
                ("start endless run", () => Core.FindAll<Il2Cpp.ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun()),
            };
            for (int i = 0; i < 18; i++) s.Add(("wait load", () => { }));
            s.Add(("spawn", () =>
            {
                RapidHit.Invincible();
                foreach (var e in UnityEngine.Object.FindObjectsOfType<Il2CppEnemyAI.EnemyHealth>()) { RapidHit.Freeze(e); e.transform.position += Vector3.down * 200f; }
                GameObject pf = null; var seen = new HashSet<string>();
                foreach (var d in Resources.FindObjectsOfTypeAll<Il2Cpp.EnemyData>()) foreach (var e in d.enemies) if (e?.prefabs != null) foreach (var p in e.prefabs)
                {
                    if (p == null || !seen.Add(p.name)) continue; if (p.name == "NVG_enemy") pf = p;
                    Main.Log($"[sra] {p.name}: " + string.Join(", ", p.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true).Select(c => $"{c.gameObject.name}:{c.DamageMultiplier:0.##}")));
                }
                RapidHit._pick = UnityEngine.Object.Instantiate(pf).GetComponentInChildren<Il2CppEnemyAI.EnemyHealth>(); RapidHit.Place();
                var pn = Tracker.ItemById(Sr).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons;
                for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); break; }
            }));
            for (int i = 0; i < 3; i++) s.Add(("wait", () => { }));
            var got = new Dictionary<string, float>();
            foreach (var on0 in new[] { false, true })
            {
                var on = on0;
                s.Add(("set", () => { Store.SetForTest(Sr, Cat.Muzzle, on ? "arrowhead" : ""); Tracker.ApplyAll(); })); s.Add(("wait", () => { }));
                s.Add(("hit", () =>
                {
                    var en = RapidHit._enemy; var bw = Bw; Main.Log($"[sra] held {Active()?.name} brake {on}");
                    foreach (var part in new[] { "head", "spine_02", "upperarm_l", "lowerarm_r", "hand_l", "thigh_l" })
                    {
                        var c = en.transform.root.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true).FirstOrDefault(x => x.gameObject.name.ToLowerInvariant() == part);
                        if (c == null) { Main.Log($"[sra] no part {part}"); continue; }
                        float m0 = c.DamageMultiplier; en.health = 1e5f;   // 敵側の体力だけ（当たり判定側を触ると敵側に写って倒れる）
                        TestMode.BulletHit(bw, c, Vector3.forward, bw.MaxBulletSpeed);
                        got[part + on] = 1e5f - en.health; Main.Log($"[sra] brake {on} {part} x{m0:0.##} (after {c.DamageMultiplier:0.##}): damage {got[part + on]:0.0}");
                        Check($"{part}: multiplier restored after the hit", c.DamageMultiplier == m0);
                    }
                }));
            }
            s.Add(("report", () =>
            {
                // 全種類の敵：胸 → 同じ体の頭の倍率（骨組みが 2 組の敵も）
                int all = 0, ok = 0; var pairs = new HashSet<string>(); var seen = new HashSet<string>();
                foreach (var d in Resources.FindObjectsOfTypeAll<Il2Cpp.EnemyData>()) foreach (var e in d.enemies) if (e?.prefabs != null) foreach (var p in e.prefabs)
                {
                    if (p == null || !seen.Add(p.name)) continue;
                    foreach (var c in p.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true).Where(x => x.gameObject.name == "spine_02"))
                    {
                        var h = c.transform.GetComponentsInChildren<Il2CppBallistics.LivingEntityCollider>(true).FirstOrDefault(x => x.gameObject.name == "head");
                        float now = c.DamageMultiplier * Effects.PartMultForTest(c, Bw); all++; if (h != null && Mathf.Abs(now - h.DamageMultiplier) < 0.01f) ok++;
                        pairs.Add($"chest {c.DamageMultiplier:0.##}->{now:0.##} (head {h?.DamageMultiplier:0.##})");
                    }
                }
                Check($"every enemy type: chest = head of the same body ({ok} of {all}; {string.Join(", ", pairs)})", all > 10 && ok == all);
                float G(string k) => got.TryGetValue(k, out var v) ? v : -1f; float one = G("thigh_lFalse");
                bool R(float a, float b) => Mathf.Abs(a - b) <= 0.03f * Mathf.Abs(b) + 0.5f;
                Check($"chest = head with the brake ({G("spine_02True"):0} vs {G("headTrue"):0}; before {G("spine_02False"):0})", G("headTrue") > 0 && R(G("spine_02True"), G("headTrue")) && G("spine_02False") < G("spine_02True"));
                foreach (var a in new[] { "upperarm_l", "lowerarm_r", "hand_l" }) if (got.ContainsKey(a + "True")) Check($"{a} x1 ({G(a + "False"):0} -> {G(a + "True"):0}, one shot {one:0})", R(G(a + "True"), one));
                Check($"leg x{Effects.LegMult} ({G("thigh_lFalse"):0} -> {G("thigh_lTrue"):0})", R(G("thigh_lTrue"), G("thigh_lFalse") * Effects.LegMult));
            }));
            return s;
        }

        struct Rec { public float V, H, Pitch, Yaw, Up, Right, Back; }
        static Rec Now() { var dw = Active(); var p = dw.recoilPatternSettings; var a = dw.recoilData; return new Rec { V = p.verticalRecoil.magnitude, H = p.horizontalRecoil.magnitude, Pitch = a.pitch.magnitude, Yaw = a.yaw.magnitude, Up = a.kickUp.magnitude, Right = a.kickRight.magnitude, Back = a.kickback.magnitude }; }
        static Rec _r0; static float _d0, _f0, _ctl0;

        static readonly int[] Look = Environment.GetEnvironmentVariable("FP_NA6_LOOK")?.Split(',').Select(int.Parse).ToArray();   // 絵だけ（この武器だけ）
        static readonly string[] LookAtt = Environment.GetEnvironmentVariable("FP_NA6_ATT")?.Split(',');   // 絵はこの部品だけ
        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)> { ("setup", () => { Directory.CreateDirectory(Shots); foreach (var f in Directory.GetFiles(Shots, "na6_*.png")) File.Delete(f); }) };
            var count = new Dictionary<string, List<int>>(); foreach (var a in Grip.Concat(new[] { "vr05t", "p_tjs", "choke" })) count[a] = new();
            foreach (var wi in Tracker.Inv.WeaponData.Weapons.ToArray())
            {
                if (!Catalog.Eligible(wi)) continue;
                int id = wi.Id; if (Look != null && !Look.Contains(id)) continue;
                foreach (var att0 in count.Keys.ToArray())
                {
                    var att = att0; var a = Catalog.Get(att);
                    if (!Catalog.CatsFor(id).Contains(a.Cat) || !Catalog.For(id, a.Cat).Contains(a)) continue;
                    count[att].Add(id); if (LookAtt != null && !LookAtt.Contains(att)) continue;
                    s.Add(($"look {att} {id}", () => { Store.SetForTest(id, a.Cat, att); Preview.Render(id); Preview.Save(Path.Combine(Shots, $"na6_{att}_{id:00}.png")); Store.SetForTest(id, a.Cat, null); }));
                }
            }
            if (Look != null) return s;
            s.Add(("offered", () =>
            {
                foreach (var (k, v) in count) Main.Log($"[na6] {k} ({v.Count}): {string.Join(", ", v.Select(Tracker.NameOf))}");
                var ws = Tracker.Inv.WeaponData.Weapons.ToArray().Where(w => Catalog.Eligible(w)).Select(w => w.Id).ToList();
                Check($"choke only on shotguns ({string.Join(",", count["choke"])})", count["choke"].OrderBy(x => x).SequenceEqual(new[] { 18, 19 }));
                var missing = ws.Where(i => Catalog.CatsFor(i).Contains(Cat.Grip) && Catalog.For(i, Cat.Grip).Any(a => a.Id == "stubby_grip") != Grip.All(g => Catalog.For(i, Cat.Grip).Any(a => a.Id == g))).ToList();
                Check($"new grips wherever the stubby grip fits (differs: {string.Join(",", missing)})", missing.Count == 0);
                Check("rifle muzzle never on handguns and the other way round", !count["vr05t"].Any(Catalog.IsPistol) && count["p_tjs"].All(Catalog.IsPistol));
                var no = ws.Where(i => Catalog.CatsFor(i).Contains(Cat.Muzzle) && Catalog.For(i, Cat.Muzzle).Count > 0 && !count["vr05t"].Contains(i) && !count["p_tjs"].Contains(i)).ToList();
                Check($"heavy brake on every weapon with a muzzle slot (missing: {string.Join(",", no)})", no.Count == 0);
                foreach (var a in count.Keys.Select(Catalog.Get)) Main.Log($"[na6] {a.Name(true)} / {a.Name(false)}: {string.Join(", ", a.Effects.Select(e => $"{e.Stat} {e.Value:+0;-0}"))} | {string.Join(" / ", a.Notes.Select(n => (n.Plus ? "+" : "-") + n.Ja + "=" + n.En))}");
            }));
            void Set(int id, params (Cat, string)[] set) { s.Add(($"set {id} {string.Join("+", set.Select(x => x.Item2))}", () => { foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, ""); foreach (var (c, a) in set) Store.SetForTest(id, c, a); Tracker.ApplyAll(); })); s.Add(("wait", () => { })); }
            const int Ak = 2;
            EffectTest.HoldForLab(s, Ak); s.Add(("wait", () => { }));
            Set(Ak); s.Add(("base", () => { _r0 = Now(); _d0 = Bw.MuzzleDamage; _f0 = Active().fireRate; _ctl0 = Link.Recoil(Active())?.Control ?? 0f; Main.Log($"[na6] base V {_r0.V:0.####} H {_r0.H:0.####} dmg {_d0:0.#} rpm {_f0:0} ctl {_ctl0:0.#}"); }));
            void Axis(string att, float v, float h)
            {
                Set(Ak, (Cat.Grip, att));
                s.Add(($"{att} check", () => { var r = Now(); Check($"{att}: vertical x{r.V / _r0.V:0.000}/{r.Pitch / _r0.Pitch:0.000}/{r.Up / Mathf.Max(1e-6f, _r0.Up):0.000}, horizontal x{r.H / _r0.H:0.000}/{r.Yaw / Mathf.Max(1e-6f, _r0.Yaw):0.000}, kickback same {Near(r.Back, _r0.Back)}, ergo {Effects.PointsForTest(Ak, Stat.Ergo) - 6:0}", Near(r.V, _r0.V * v) && Near(r.Pitch, _r0.Pitch * v) && Near(r.H, _r0.H * h) && Near(r.Yaw, _r0.Yaw * h) && Near(r.Back, _r0.Back)); }));
                Set(Ak, (Cat.Grip, att), (Cat.Muzzle, "muzzle_brake"));   // 撃っている間に変わる反動と一緒でも効くか
                s.Add(($"{att} live", () => { var r = Now(); Check($"{att} + muzzle brake: vertical/horizontal ratio x{r.V / r.H / (_r0.V / _r0.H):0.000} (want {v / h:0.000}), live data in use {Effects.LiveUsedForTest(Active(), Ak, out _)}", Near(r.V / r.H, _r0.V / _r0.H * v / h) && Effects.LiveUsedForTest(Active(), Ak, out _)); }));
            }
            Axis("rk6_grip", Effects.AxisCutV, Effects.AxisRise); Axis("bcm_grip", Effects.AxisRise, Effects.AxisCutH);
            Set(Ak, (Cat.Grip, "shift_grip"));
            s.Add(("still", () => Effects.MovingOverrideForTest = false)); s.Add(("wait", () => { }));
            s.Add(("still check", () => { var r = Now(); Check($"SHIFT standing: recoil x{r.V / _r0.V:0.000} (control -3)", Near(r.V / _r0.V, Effects.ScaleForTest(_ctl0 - 3f) / Effects.ScaleForTest(_ctl0))); Effects.MovingOverrideForTest = true; })); s.Add(("wait", () => { }));
            s.Add(("moving check", () => { var r = Now(); Check($"SHIFT moving: recoil x{r.V / _r0.V:0.000} (control +7), live data in use {Effects.LiveUsedForTest(Active(), Ak, out _)}", Near(r.V / _r0.V, Effects.ScaleForTest(_ctl0 + 7f) / Effects.ScaleForTest(_ctl0)) && Effects.LiveUsedForTest(Active(), Ak, out _)); Effects.MovingOverrideForTest = null; }));
            Set(Ak, (Cat.Muzzle, "vr05t"));
            s.Add(("laf check", () => Check($"VR-05T: damage {_d0:0.#} -> {Bw.MuzzleDamage:0.#}, rate {_f0:0} -> {Active().fireRate:0}, shown {Link.DamageShown(Ak, 100f):0.#}/{Link.RpmShown(Ak, 1000f):0}, control {Effects.PointsForTest(Ak, Stat.Control):0}", Near(Bw.MuzzleDamage, _d0 * 1.1f) && Near(Active().fireRate, _f0 * 0.9f) && Near(Link.DamageShown(Ak, 100f), 110f) && Near(Link.RpmShown(Ak, 1000f), 900f) && Near(Effects.PointsForTest(Ak, Stat.Control), -10f))));
            Set(Ak); s.Add(("removed", () => { var r = Now(); Check("all removed: recoil, damage and rate back", Near(r.V, _r0.V) && Near(r.H, _r0.H) && Near(Bw.MuzzleDamage, _d0) && Near(Active().fireRate, _f0)); }));
            const int P = 1;
            EffectTest.HoldForLab(s, P); s.Add(("wait", () => { })); Set(P); s.Add(("base p", () => { _d0 = Bw.MuzzleDamage; _f0 = Active().fireRate; })); Set(P, (Cat.Muzzle, "p_tjs"));
            s.Add(("rrd check", () => Check($"TJ's comp: damage {_d0:0.#} -> {Bw.MuzzleDamage:0.#}, rate {_f0:0} -> {Active().fireRate:0}", Near(Bw.MuzzleDamage, _d0 * 1.1f) && Near(Active().fireRate, _f0))));
            // FLUX ブレース（2026-12-29）：SHIFT グリップと同じ効果（コントロール -3・エルゴ -4、移動中 +10）
            Set(P); s.Add(("base f", () => { _r0 = Now(); _ctl0 = Link.Recoil(Active())?.Control ?? 0f; })); Set(P, (Cat.Stock, "p_flux_stock"));
            s.Add(("flux still", () => Effects.MovingOverrideForTest = false)); s.Add(("wait", () => { }));
            s.Add(("flux still check", () => { var r = Now(); Check($"Flux Brace standing: recoil x{r.V / _r0.V:0.000} (control -3)", Near(r.V / _r0.V, Effects.ScaleForTest(_ctl0 - 3f) / Effects.ScaleForTest(_ctl0))); Effects.MovingOverrideForTest = true; })); s.Add(("wait", () => { }));
            s.Add(("flux moving check", () => { var r = Now(); Check($"Flux Brace moving: recoil x{r.V / _r0.V:0.000} (control +7), live data in use {Effects.LiveUsedForTest(Active(), P, out _)}", Near(r.V / _r0.V, Effects.ScaleForTest(_ctl0 + 7f) / Effects.ScaleForTest(_ctl0))); Effects.MovingOverrideForTest = null;
                string St(string a) => string.Join(",", Effects.Stats(Catalog.Get(a), P).Select(e => $"{e.Stat}{e.Value}")) + "|" + string.Join(",", Catalog.Get(a).Notes.Select(n => n.Ja + n.En)); Check($"Flux Brace: SHIFT grip effects + less sway ({St("p_flux_stock")})", St("p_flux_stock") == St("shift_grip") + ",構え中・射撃時の揺れなしNo sway when aiming or firing,歩行時の視点の揺れ-50%View sway while walking -50%"); }));
            Set(P);
            foreach (int g0 in new[] { 19, 18 })
            {
                int g = g0; EffectTest.HoldForLab(s, g); s.Add(("wait", () => { })); Set(g);
                s.Add(("base sg", () => { _d0 = Bw.MuzzleDamage; Main.Log($"[na6] {Tracker.NameOf(g)} pellets {Bw.pelletCount} spread {Bw.pelletSpreadAngle}"); })); Set(g, (Cat.Muzzle, "choke"));
                s.Add(("choke check", () => Check($"choke on {Tracker.NameOf(g)}: pellets {Bw.pelletCount}, spread {Bw.pelletSpreadAngle}, whole-shot damage {_d0:0.#} -> {Bw.MuzzleDamage:0.#}, control {Effects.PointsForTest(g, Stat.Control):0}", Bw.firePellets && Bw.pelletCount == 1 && Bw.pelletSpreadAngle == 0f && Near(Bw.MuzzleDamage, _d0))));
                Set(g); s.Add(("choke off", () => { var pb = Tracker.ItemById(g).Weapon.GetComponentInChildren<Il2CppBallistics.Weapon>(true); Check($"choke removed from {Tracker.NameOf(g)}: pellets {Bw.pelletCount}, spread {Bw.pelletSpreadAngle}", Bw.pelletCount == pb.pelletCount && Bw.pelletCount > 1 && Near(Bw.pelletSpreadAngle, pb.pelletSpreadAngle)); }));
            }
            return s;
        }

        static List<(string, Action)> HandSteps()
        {
            var s = new List<(string, Action)> { ("setup", () => Directory.CreateDirectory(Path.Combine(Main.Dir, "shots"))) };
            var atts = (Environment.GetEnvironmentVariable("FP_GH_ATT") ?? "shift_grip,rk6_grip,bcm_grip").Split(',');
            foreach (int id0 in (Environment.GetEnvironmentVariable("FP_GH_IDS") ?? "2,0,10,36,90001").Split(',').Select(int.Parse))
            {
                int id = id0; s.AddRange(AdsAudit.Equip(id, "gh"));
                foreach (var g0 in atts)
                {
                    var g = g0; if (!Catalog.For(id, Cat.Grip).Any(a => a.Id == g)) continue;
                    s.Add(($"gh set {id} {g}", () => { AdsLab.ResetAll(id); Store.SetForTest(id, Cat.Grip, g); Tracker.ApplyAll(); })); s.Add(("wait", () => { })); s.Add(("settle", AdsAudit.StartSettle));
                    s.Add(($"gh shot {id} {g}", () => { AdsAudit.Hand(id, g); ScreenCapture.CaptureScreenshot(Path.Combine(Shots, $"hand_{id:00}_{g}_fp.png")); })); s.Add(("wait", () => { }));
                }
                s.Add(AdsAudit.Cleanup(id)); s.Add(("wait", () => { }));
            }
            if (Environment.GetEnvironmentVariable("FP_AFG_TRY") != null) s.AddRange(AdsAudit.AfgSteps());
            return s;
        }
    }
}
