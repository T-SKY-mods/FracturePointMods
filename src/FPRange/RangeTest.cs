using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using HarmonyLib;
using Il2CppBallistics;
using UnityEngine;
using EnemyHealth = Il2CppEnemyAI.EnemyHealth;
using Object = UnityEngine.Object;

namespace FPRange
{
    // autotest -Scenario range：射撃場での表示と、本物の特殊部隊とのダメージの比べ（同じ姿勢・同じ弾）
    //   rangehub：射撃場だけ（短い）  range：続けてエンドレスで本物と比べる
    public static class RangeTest
    {
        static void Check(string w, bool ok) => TestMode.Check(w, ok);
        static void L(string s) => Core.Log("[rt] " + s);
        static void Shot(string n) { var d = Path.Combine(Core.Dir, "shots"); Directory.CreateDirectory(d); ScreenCapture.CaptureScreenshot(Path.Combine(d, $"range_{n}.png")); }
        static DemoWeaponRef Gun() { var it = Refs.Fps?.GetActiveItem(); return it == null ? null : new DemoWeaponRef { Dw = it.TryCast<Il2CppDemo.Scripts.Runtime.Item.Weapon>() ?? it.GetComponentInChildren<Il2CppDemo.Scripts.Runtime.Item.Weapon>(true), Bw = it.gameObject.GetComponentInChildren<Weapon>(true) }; }
        sealed class DemoWeaponRef { public Il2CppDemo.Scripts.Runtime.Item.Weapon Dw; public Weapon Bw; }

        public static void Register()
        {
            TestMode.ExternalScenarios["rangehub"] = () => HubSteps();
            TestMode.ExternalScenarios["rangecmp"] = () => HubSteps().Take(10).Concat(CompareSteps()).ToList();
            TestMode.ExternalScenarios["rangeeagle"] = EagleSteps;
            TestMode.ExternalScenarios["rangepics"] = PicSteps;
            TestMode.ExternalScenarios["rangebullet"] = BulletSteps;
            TestMode.ExternalScenarios["rangearmor"] = ArmorSteps;
            TestMode.ExternalScenarios["rangeload"] = LoadSteps;
            TestMode.ExternalScenarios["rangesupp"] = SuppSteps;
            TestMode.ExternalScenarios["rangereal"] = () => { var a = ArmorSteps(); int i = a.FindIndex(x => x.Item1 == "shoot"), j = a.FindIndex(x => x.Item1 == "armor report"); a.RemoveRange(i, j - i + 1); return a; };
            TestMode.ExternalScenarios["range"] = () => HubSteps().Concat(CompareSteps()).ToList();
            var h = new HarmonyLib.Harmony("fprange.test");
            if (TestMode.Active && TestMode.Scenario != null && TestMode.Scenario.Contains("range")) { h.Patch(AccessTools.Method(typeof(BulletHandler), "UpdateBullets"), new HarmonyMethod(typeof(RangeTest), nameof(Redirect))); if (TestMode.Scenario is "rangearmor" or "rangereal") h.Patch(AccessTools.Method(typeof(BulletHandler), "BulletHit"), new HarmonyMethod(typeof(RangeTest), nameof(HitLog))); }
        }

        // 次に出た自分の弾を、決めた場所から決めた向きへ、最高の弾速で飛ばす（反動と弾速のばらつきを除く）
        static float _spread; static Vector3 _from, _to; static int _armed; static readonly HashSet<IntPtr> _seen = new();
        static void Redirect(BulletHandler __instance)
        {
            if (_armed <= 0) return;
            foreach (var b in __instance.Bullets.ToArray())
            {
                if (_armed <= 0) break; if (b == null || b.parentWeapon == null || Gun()?.Bw == null || b.parentWeapon.Pointer != Gun().Bw.Pointer || !_seen.Add(b.Pointer)) continue;
                float mag = b.bulletDir.magnitude;
                b.bulletPos = _from; b.LastPos = _from; var to = _to + UnityEngine.Random.insideUnitSphere * _spread; b.bulletDir = (to - _from).normalized * mag; b.Speed = b.StartSpeed = b.parentWeapon.MaxBulletSpeed; b.ySpeed = 0f;
                _armed--;
            }
        }
        static void Fire(Vector3 from, Vector3 to, int pellets = 1)
        {
            var g = Gun(); if (g?.Dw == null) { L("no gun"); return; }
            var m = g.Dw.SelectedMag; if (m != null && m.AmmoCount < 3) m.AmmoCount = m.MaxAmmoCount;
            Refs.Fps.inSafeZone = false; _from = from; _to = to; _armed = pellets; _seen.Clear(); foreach (var b in BulletHandler.instance.Bullets.ToArray()) if (b != null) _seen.Add(b.Pointer);
            g.Dw.OnFirePressed();
        }
        static void Release() { try { Gun()?.Dw?.OnFireReleased(); } catch { } }

        static void Teleport(Vector3 p, Vector3 look)
        {
            var fps = Refs.Fps; var cc = fps.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false; fps.transform.position = p; if (cc != null) cc.enabled = true;
            var f = look - p; f.y = 0; fps.transform.rotation = Quaternion.LookRotation(f);
        }

        // いま試しているマネキン
        static Dummy D;
        static Vector3 Center(string part) { bool face = part == "face"; var n = face ? "head" : part; var c = D.Root.GetComponentsInChildren<Collider>().First(x => x.name == n).bounds.center; return face ? c + Vector3.down * 0.075f : c; }
        static Dummy Find(string id) => Dummies.All.FirstOrDefault(d => d.Kind.Id == id);

        static List<(string, Action)> HubSteps()
        {
            var s = new List<(string, Action)>(); GameObject cam = null;
            for (int i = 0; i < 3; i++) s.Add(("wait look", () => { }));
            s.Add(("find", () =>
            {
                Check($"three mannequins ({string.Join(",", Dummies.All.Select(d => d.Kind.Id))})", Dummies.All.Count == 3);
                Check("right to left: special, gallery, guard", Dummies.All.Count == 3 && Dummies.All[0].Kind.Id == "special" && Dummies.All[1].Kind.Id == "gallery" && Dummies.All[2].Kind.Id == "guard" && Dummies.All[0].Root.transform.position.z < Dummies.All[1].Root.transform.position.z && Dummies.All[1].Root.transform.position.z < Dummies.All[2].Root.transform.position.z);
                Check("looks built", Dummies.All.All(d => d.Built));
                foreach (var d in Dummies.All) { var p = d.Root.transform.position; L($"{d.Kind.Id} at {p} nearest {d.MinX:0.00}"); }
                D = Find("guard"); var q = D.Root.transform.position; Teleport(new Vector3(74.2f, q.y + 0.1f, Find("gallery").Root.transform.position.z), q + new Vector3(0f, 0f, Find("gallery").Root.transform.position.z - q.z));
                foreach (var d in Dummies.All)
                {
                    _x0s[d.Kind.Id] = d.Root.transform.position.x; var z = d.Root.transform.position.z;
                    var b = Object.FindObjectsOfType<Il2Cpp.EventOnInteraction>().Where(e => Mathf.Abs(e.transform.position.x - 76.9f) < 0.3f && Mathf.Abs(e.transform.position.z - z) < 0.5f).OrderBy(e => e.transform.position.z).ToList();
                    if (b.Count > 0) b[Mathf.Min(d.Kind.Id == "guard" ? 1 : d.Kind.Id == "special" ? 0 : 2, b.Count - 1)].Event.Invoke();
                }
            }));
            for (int i = 0; i < 3; i++) s.Add(("wait", () => { }));
            s.Add(("buttons", () =>
            {
                foreach (var d in Dummies.All) Check($"{d.Kind.Id} moves with its lane button ({_x0s[d.Kind.Id]:0.0} -> {d.Root.transform.position.x:0.0})", Mathf.Abs(_x0s[d.Kind.Id] - d.Root.transform.position.x) > 0.3f);
                foreach (var d in Dummies.All) TestMode.Call(d.Follow, "MoveLocal", 12f, 0.2f);
            }));
            s.Add(("wait", () => { }));
            s.Add(("shot lanes", () => Shot("lanes")));
            s.Add(("close camera", () =>
            {
                cam = new GameObject("rtcam"); var c = cam.AddComponent<Camera>(); c.CopyFrom(Camera.main); c.depth = 90; c.fieldOfView = 50; c.useOcclusionCulling = false;
                var p = Find("gallery").Root.transform.position; cam.transform.position = p + new Vector3(-3.6f, 1.3f, 0f); cam.transform.rotation = Quaternion.LookRotation(p + Vector3.up * 0.9f - cam.transform.position);
            }));
            s.Add(("shot close", () => Shot("close")));
            s.Add(("cam off", () => { if (cam != null) Object.Destroy(cam); }));
            foreach (var (id, n, part) in new[] { ("special", "head", "face"), ("special", "chest", "armor (1)"), ("gallery", "head", "face"), ("gallery", "chest", "armor"), ("gallery", "hand", "hand_l"), ("guard", "head", "face"), ("guard", "chest", "spine_02"), ("guard", "leg", "calf_l") })
            {
                string kid = id, nm = n, pt = part;
                s.Add(($"fire {id} {n}", () =>
                {
                    D = Find(kid); var q = D.Root.transform.position; Teleport(new Vector3(76f, q.y + 0.1f, q.z), q);
                }));
                s.Add(($"shoot {id} {n}", () =>
                {
                    Hits.RecordForTest = true; Hits.LogForTest.Clear(); _n0 = Popups.CountForTest; var c = Center(pt);
                    Fire(new Vector3(77.5f, c.y, c.z), c); _shotAt = Time.unscaledTime + 0.12f; _shotName = $"pop_{kid}_{nm}"; _relAt = Time.unscaledTime + 0.05f;
                }));
                s.Add(($"read {id} {n}", () =>
                {
                    Release(); var want = kid == "gallery" && nm == "chest" ? "spine_02+pierced" : pt == "face" ? "head" : pt.StartsWith("armor") ? "armor" : pt; var v = Popups.LastViewForTest;
                    L($"{kid} {nm}: '{Popups.LastForTest}' marker '{Hits.LastMarkerForTest}' view {v} hits {string.Join(" ", Hits.LogForTest.Select(h => $"{h.Part}:{h.Damage:0.0}@{h.Speed:0}"))}");
                    Check($"{kid} {nm}: one number, marker and place right", Popups.CountForTest - _n0 == 1 && Hits.LastMarkerForTest == want && Link.TargetHit != null && Mathf.Abs(v.x - 0.5f) < 0.1f);
                }));
            }
            D0(s);
            return s;
        }
        static readonly Dictionary<string, float> _x0s = new();
        // 連射・散弾銃・貫通（特殊部隊で）
        static void D0(List<(string, Action)> s)
        {
            s.Add(("special again", () => { D = Find("special"); var q = D.Root.transform.position; Teleport(new Vector3(76f, q.y + 0.1f, q.z), q); }));
            // 連射：5 発を続けて
            s.Add(("burst", () => { _n0 = Popups.CountForTest; _burst = 5; _burstAt = 0f; }));
            s.Add(("burst read", () => { Release(); Check($"burst: numbers for separate shots ({Popups.CountForTest - _n0})", Popups.CountForTest - _n0 >= 4); }));
            // 散弾銃（1 射ぶんを 1 つの数字に）と、防具を貫く武器（盾に斜線）
            foreach (var (tag, find, part) in new[] { ("shotgun", "#18", "pelvis"), ("pierce", "Swiss 751", "armor (1)"), ("rifle_head", "Swiss 751", "head") })
            {
                string tg = tag, fd = find, pt = part; Il2Cpp.WeaponItem wi = null;
                s.Add(("give " + tg, () =>
                {
                    wi = fd[0] == '#' ? Weapons.ItemById(int.Parse(fd[1..])) : Refs.Inv.WeaponData.Weapons.ToArray().FirstOrDefault(w => Weapons.NameOf(w.Id).Contains(fd));
                    if (wi == null) { Check("weapon " + fd, false); return; }
                    if (!Refs.Fps.InstantiatedWeapons.ToArray().Any(x => x != null && x.gameObject.name.StartsWith(wi.Weapon.gameObject.name))) { Refs.Inv.AddWeapon(wi); for (int k = 0; k < 2; k++) Refs.Inv.AddMag(wi.Id); }
                }));
                s.Add(("equip " + tg, () => { var inst = Refs.Fps.InstantiatedWeapons; for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == wi.Weapon.gameObject.name) { Refs.Fps.StartWeaponChange(i); return; } Check("equipped " + tg, false); }));
                for (int i = 0; i < 2; i++) s.Add(("wait", () => { }));
                s.Add(("fire " + tg, () =>
                {
                    Hits.RecordForTest = true; Hits.LogForTest.Clear(); _n0 = Popups.CountForTest;
                    var c = Center(pt == "head" ? "face" : pt);
                    _spread = tg == "shotgun" ? 0.05f : 0f; Fire(new Vector3(77.5f, c.y, c.z), c, tg == "shotgun" ? 30 : 1); _shotAt = Time.unscaledTime + 0.12f; _shotName = "pop_" + tg; _relAt = Time.unscaledTime + 0.05f;
                }));
                s.Add(("read " + tg, () =>
                {
                    Release(); _spread = 0f; _armed = 0;
                    L($"{tg} marker '{Hits.LastMarkerForTest}' linked {Link.TargetHit != null}"); if (tg == "pierce") Check("pierce: body marker with the slashed shield", Hits.LastMarkerForTest == "spine_02+pierced");
                    L($"{tg} {Weapons.NameOf(wi.Id)}: '{Popups.LastForTest}' sum {Hits.LogForTest.Sum(h => h.Damage):0.0} hits {string.Join(" ", Hits.LogForTest.Select(h => $"{h.Part}:{h.Damage:0.0}@{h.Speed:0}"))}");
                    Check($"{tg}: one number with the sum of the shot ({Popups.CountForTest - _n0})", Popups.CountForTest - _n0 == 1 && Hits.LogForTest.Count > 0 && Mathf.Abs(float.Parse(Popups.LastForTest) - Hits.LogForTest.Sum(h => h.Damage)) < 1.1f);
                }));
            }
        }
        static float _relAt; static int _n0, _burst; static float _shotAt, _burstAt; static string _shotName;
        public static void Tick()
        {
            if (_shotName != null && Time.unscaledTime >= _shotAt) { Shot(_shotName); _shotName = null; }
            if (_relAt > 0f && Time.unscaledTime >= _relAt) { _relAt = 0f; Release(); }
            if (_burst > 0 && Time.unscaledTime >= _burstAt && D != null)
            {
                Release(); var c = Center("spine_02") + new Vector3(0f, -0.02f * _burst, 0.02f * _burst);
                Fire(new Vector3(77.5f, c.y, c.z), c); _burst--; _burstAt = Time.unscaledTime + 0.18f;
                if (_burst == 0) { _shotName = "pop_burst"; _shotAt = Time.unscaledTime + 0.12f; }
            }
            CompareTick(); EagleTick(); ArmorTick(); SuppTick();
        }

        // イーグル（id 5）のダメージの割合を、直す前・後・ほかの武器で比べる。1 発ずつ、部位ごとに
        static bool _eRun; static readonly List<(int Id, bool Off, string Kid, string Part)> _ep = new(); static int _ei, _ephase; static float _eAt; static readonly Dictionary<(int, bool, string, string), float> _er = new();
        static readonly (string Kid, string Part)[] ESpots = { ("guard", "pelvis"), ("guard", "spine_02"), ("guard", "upperarm_l"), ("guard", "face"), ("special", "armor (1)"), ("gallery", "armor") };
        const int Pst = -1;   // 最初から持っている拳銃（弾速 270）
        static void SetOff(bool off) => AccessTools.Field(AccessTools.TypeByName("FPRarity.BodyDamage"), "OffForTest").SetValue(null, off);
        static List<(string, Action)> EagleSteps()
        {
            var s = HubSteps().Take(4).ToList();
            s.Add(("place", () => { foreach (var d in Dummies.All) { TestMode.Call(d.Follow, "MoveLocal", 12f, 0.2f); } var q = Find("gallery").Root.transform.position; Teleport(new Vector3(76f, q.y + 0.1f, q.z), q); }));
            foreach (var id0 in new[] { Pst, 5, 0 })
            {
                int id = id0;
                if (id != Pst) s.Add(("give " + id, () => { var wi = Weapons.ItemById(id); if (!Refs.Fps.InstantiatedWeapons.ToArray().Any(x => x != null && x.gameObject.name.StartsWith(wi.Weapon.gameObject.name))) { Refs.Inv.AddWeapon(wi); for (int k = 0; k < 2; k++) Refs.Inv.AddMag(wi.Id); } }));
                if (id != Pst) s.Add(("equip " + id, () => { var n = Weapons.ItemById(id).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons; for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == n) Refs.Fps.StartWeaponChange(i); }));
                for (int i = 0; i < 2; i++) s.Add(("wait", () => { }));
                s.Add(("shoot " + id, () => { _ep.Clear(); foreach (var off in id == 5 ? new[] { true, false } : new[] { false }) foreach (var (k, p) in ESpots) _ep.Add((id, off, k, p)); _ei = 0; _ephase = 0; _eRun = true; Hits.RecordForTest = true; Check($"holding {id}", id == Pst || Weapons.IdOf(Weapons.Active()) == id); }));
                for (int i = 0; i < (id == 5 ? 7 : 4); i++) s.Add(("shooting", () => { }));
                s.Add(("done", () => Check($"{id}: all shots", !_eRun)));
            }
            s.Add(("eagle report", () =>
            {
                float V(int id, bool off, string k, string p) => _er.TryGetValue((id, off, k, p), out var v) ? v : -1f;
                foreach (var (k, p) in ESpots) L($"SHARE {k} {p}: eagle before {V(5, true, k, p):0.00} after {V(5, false, k, p):0.00} | pistol {V(Pst, false, k, p):0.00} | AK-74 {V(0, false, k, p):0.00}");
                foreach (var (k, p) in ESpots.Take(4)) Check($"{k} {p}: the eagle lands the same share as the pistol", Mathf.Abs(V(5, false, k, p) - V(Pst, false, k, p)) <= 0.05f * V(Pst, false, k, p) && V(5, true, k, p) < V(5, false, k, p));
                float g = V(5, false, "special", "armor (1)"), a = V(0, false, "special", "armor (1)"); Check($"through the special forces armor: eagle {g:0.00}, AK {a:0.00}", g > 0.3f && g <= a * 1.1f); float v = V(5, false, "gallery", "armor"), w = V(Pst, false, "gallery", "armor"); Check($"through the gallery vest: eagle {v:0.00}, pistol {w:0.00}", v > 1f);
            }));
            return s;
        }
        // 武器ごとの弾（重さ・太さ・弾速・表示のダメージ）を AK-74 に持たせて撃ち、表示のダメージのうち何割が入るかを比べる
        static List<(string, Action)> BulletSteps()
        {
            var all = EagleSteps(); var s = all.Take(all.FindIndex(x => x.Item1 == "give 5")).ToList(); s.RemoveRange(4 + 1, s.Count - 5);
            foreach (var n in new[] { "give 0", "equip 0" }) s.Add(all.First(x => x.Item1 == n)); s.Add(("wait", () => { })); s.Add(("wait", () => { }));
            var ids = new[] { 25, 27, 29, 0, 10, 15, 34, 90001, 90002, 90003, 90004, 90005, 90006 };
            foreach (var id0 in ids)
            {
                int id = id0;
                s.Add(("bullet " + id, () =>
                {
                    var f = Weapons.ItemById(id)?.Weapon?.GetComponentInChildren<Il2CppBallistics.Weapon>(true); var g = Gun(); _ep.Clear(); if (f == null || g == null) { L("no weapon " + id); return; }
                    g.Bw.MuzzleDamage = f.MuzzleDamage; g.Bw.MaxBulletSpeed = f.MaxBulletSpeed; g.Bw.BulletMass = f.BulletMass; g.Bw.Diameter = f.Diameter; g.Bw.DragCoefficient = f.DragCoefficient;
                    L($"BULLET {id} {Weapons.NameOf(id)}: damage {f.MuzzleDamage:0} speed {f.MaxBulletSpeed:0} mass {f.BulletMass} diam {f.Diameter} drag {f.DragCoefficient}");
                    foreach (var (k, p) in ESpots) _ep.Add((id, false, k, p)); _ei = 0; _ephase = 0; _eRun = true; Hits.RecordForTest = true;
                }));
                s.Add(("shooting", () => { })); s.Add(("shooting", () => { })); s.Add(("done", () => Check($"{id}: all shots", !_eRun)));
            }
            s.Add(("bullet report", () => { foreach (var id in ids) L($"SHARE {id} {Weapons.NameOf(id)}: " + string.Join(" | ", ESpots.Select(e => $"{e.Kid} {e.Part} {(_er.TryGetValue((id, false, e.Kid, e.Part), out var v) ? v : -1f):0.00}"))); }));
            return s;
        }
        // イーグルを防具のあらゆる所へ、いろいろな角度で撃ち、ダメージが 0 になる場合を数える
        static bool _aRun; static readonly List<(string Kid, Vector3 To, Vector3 Dir, string Tag)> _ap = new(); static int _ai, _aphase, _aHit, _aZero; static float _aAt;
        static List<(string, Action)> ArmorSteps()
        {
            var s = HubSteps().Take(4).ToList();
            s.Add(("place", () => { foreach (var d in Dummies.All) TestMode.Call(d.Follow, "MoveLocal", 12f, 0.2f); var q = Find("gallery").Root.transform.position; Teleport(new Vector3(76f, q.y + 0.1f, q.z), q); }));
            s.Add(("give", () => { Refs.Inv.AddWeapon(Weapons.ItemById(5)); for (int k = 0; k < 2; k++) Refs.Inv.AddMag(5); }));
            s.Add(("equip", () => { var n = Weapons.ItemById(5).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons; for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == n) Refs.Fps.StartWeaponChange(i); }));
            for (int i = 0; i < 2; i++) s.Add(("wait", () => { }));
            s.Add(("shoot", () =>
            {
                Check("holding the eagle", Weapons.IdOf(Weapons.Active()) == 5); Gun().Bw.MuzzleDamage = 300f; _ap.Clear(); _ai = _aphase = _aHit = _aZero = 0;
                foreach (var kid in new[] { "special", "gallery" })
                {
                    var d = Find(kid); int k = 0;
                    foreach (var c in d.Root.GetComponentsInChildren<Collider>().Where(c => d.Armor.Contains(c.Pointer)))
                    {
                        L($"{kid} plate {k} '{c.name}' at {c.bounds.center - d.Root.transform.position} size {c.bounds.size} mat {c.GetComponent<BallisticObject>()?.MatID}");
                        foreach (var (yaw, pitch) in new[] { (0f, 0f), (35f, 0f), (-60f, 0f), (75f, 0f), (0f, 35f), (180f, 0f) }) _ap.Add((kid, c.bounds.center, Quaternion.Euler(0f, yaw, -pitch) * Vector3.right, $"plate {k} yaw {yaw} pitch {pitch}"));
                        k++;
                    }
                }
                L($"{_ap.Count} shots"); Hits.RecordForTest = true; _aRun = true;
            }));
            for (int i = 0; i < 40; i++) s.Add(("shooting", () => { }));
            s.Add(("armor report", () => { Check("all shots", !_aRun); L($"ARMOR shots {_ap.Count} hit armor {_aHit} zero damage {_aZero}"); Check($"no shot into armor ends with 0 ({_aZero} of {_aHit})", _aZero == 0 && _aHit > 20); }));
            // 本物の敵（特殊部隊・美術館の警備）でも
            s.AddRange(CompareSteps().Take(22));
            s.Add(("equip", () => { var n = Weapons.ItemById(5).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons; for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == n) Refs.Fps.StartWeaponChange(i); }));
            for (int i = 0; i < 2; i++) s.Add(("wait", () => { }));
            s.Add(("shoot real", () =>
            {
                Check("holding the eagle in the run", Weapons.IdOf(Weapons.Active()) == 5); Gun().Bw.MuzzleDamage = 300f; _ap.Clear(); _ai = _aphase = _aHit = _aZero = 0;
                foreach (var id in new[] { "special", "gallery" })
                {
                    var (e, d, at) = _pair[id]; int k = 0;
                    foreach (var c in d.Root.GetComponentsInChildren<Collider>().Where(c => d.Armor.Contains(c.Pointer)))
                    {
                        foreach (var (yaw, pitch) in new[] { (0f, 0f), (35f, 0f), (180f, 0f), (0f, 35f) }) _ap.Add(("real " + id, c.bounds.center - d.Root.transform.position + at, Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-pitch, 0f, 0f) * Vector3.back, $"plate {k} yaw {yaw} pitch {pitch}"));
                        k++;
                    }
                }
                _aRun = true;
            }));
            for (int i = 0; i < 28; i++) s.Add(("shooting", () => { }));
            s.Add(("real report", () => { Check("all shots at real enemies", !_aRun && _ai > 60); L($"REAL shots {_ap.Count} zero damage {_aZero}"); Check($"real enemies: no shot into armor ends with 0 ({_aZero} of {_ap.Count})", _aZero == 0); }));
            return s;
        }
        // イーグルに PD-90 サプレッサーを付けたとき・付けないとき（表示のダメージは 300 → 付けると -15）。各 3 発
        static readonly (string Kid, string Part)[] SSpots = { ("guard", "face"), ("guard", "spine_02"), ("guard", "pelvis"), ("guard", "upperarm_l"), ("guard", "thigh_l"), ("special", "armor (1)"), ("gallery", "armor"), ("special", "armor (6)"), ("special", "armor (7)"), ("gallery", "armor (7)") };
        static bool _sRun; static string _sTag; static int _si, _sphase; static float _sAt; static readonly Dictionary<(string, int), List<float>> _sr = new();
        static List<(string, Action)> SuppSteps()
        {
            var a = ArmorSteps(); var s = a.Take(a.FindIndex(x => x.Item1 == "shoot")).ToList();
            foreach (var att0 in new[] { "p_pd90_supp" })
            {
                string att = att0;
                s.Add(("attach " + att, () =>
                {
                    var st = AccessTools.TypeByName("FPCustom.Store"); var cat = AccessTools.TypeByName("FPCustom.Cat");
                    AccessTools.Method(st, "SetForTest").Invoke(null, new object[] { 5, Enum.Parse(cat, "Muzzle"), att }); Weapons.ApplyAll();
                }));
                s.Add(("wait", () => { }));
                s.Add(("run " + att, () => { var g = Gun(); L($"with '{att}': id {Weapons.IdOf(Weapons.Active())} speed {g.Bw.MaxBulletSpeed:0} own damage {g.Bw.MuzzleDamage:0.0}"); Check(att == "" ? "no suppressor: speed 1300" : "suppressor on: faster bullet", att == "" ? g.Bw.MaxBulletSpeed < 1310f : g.Bw.MaxBulletSpeed > 1500f); g.Bw.MuzzleDamage = att == "" ? 300f : 285f; _sTag = att; _si = _sphase = 0; Hits.RecordForTest = true; _sRun = true; }));
                for (int i = 0; i < 12; i++) s.Add(("shooting", () => { }));
                s.Add(("done", () => Check("all shots", !_sRun)));
            }
            s.Add(("supp report", () => { for (int i = 0; i < SSpots.Length; i++) L($"SUPP {SSpots[i].Kid} {SSpots[i].Part}: with {string.Join("/", _sr[("p_pd90_supp", i)].Select(x => x.ToString("0")))}"); Check("no zero", _sr.Values.All(v => v.All(x => x > 1f))); }));
            return s;
        }
        static void SuppTick()
        {
            if (!_sRun || Time.unscaledTime < _sAt) return;
            if (_si >= SSpots.Length * 3) { _sRun = false; Release(); return; }
            int k = _si / 3; var (kid, part) = SSpots[k]; Release(); D = Find(kid);
            if (_sphase == 0) { Hits.LogForTest.Clear(); var c = Center(part); Fire(new Vector3(c.x - (part == "thigh_l" ? 1f : 5f), c.y, c.z), c); _relAt = Time.unscaledTime + 0.05f; _sphase = 1; _sAt = Time.unscaledTime + 0.25f; return; }
            float sum = Hits.LogForTest.Sum(h => h.Damage); if (!_sr.TryGetValue((_sTag, k), out var l)) _sr[(_sTag, k)] = l = new(); l.Add(sum);
            L($"'{_sTag}' {kid} {part}: {sum:0} ({string.Join(" ", Hits.LogForTest.Select(h => $"{h.Part}:{h.Damage:0}@{h.Speed:0}"))})"); _sphase = 0; _si++; _sAt = Time.unscaledTime + 0.05f;
        }

        // イーグルの修正で加わった処理の時間（1 回あたり・1 フレームの最大）
        static readonly Dictionary<string, List<double>> _tm = new(); static readonly Dictionary<int, double> _tf = new(); static int _tf0; static string _tn = "";
        static void LoadPre(out long __state) => __state = System.Diagnostics.Stopwatch.GetTimestamp();
        static void LoadPost(long __state, System.Reflection.MethodBase __originalMethod)
        {
            double us = (System.Diagnostics.Stopwatch.GetTimestamp() - __state) * 1e6 / System.Diagnostics.Stopwatch.Frequency; var k = _tn + " " + __originalMethod.Name;
            if (!_tm.TryGetValue(k, out var l)) _tm[k] = l = new(); l.Add(us); _tf.TryGetValue(Time.frameCount, out var f); _tf[Time.frameCount] = f + us;
        }
        static List<(string, Action)> LoadSteps()
        {
            var a = ArmorSteps(); int i0 = a.FindIndex(x => x.Item1 == "shoot"); var s = a.Take(i0).ToList(); var shoot = a[i0].Item2;
            s.Add(("timers", () => { var t = AccessTools.TypeByName("FPRarity.BodyDamage"); var h = new HarmonyLib.Harmony("fprange.load"); foreach (var n in new[] { "Pre", "Gone", "Tick" }) h.Patch(AccessTools.Method(t, n), new HarmonyMethod(typeof(RangeTest), nameof(LoadPre)), new HarmonyMethod(typeof(RangeTest), nameof(LoadPost))); }));
            foreach (var id0 in new[] { 5, 0 })
            {
                int id = id0; string nm = id == 5 ? "eagle" : "AK-74";
                if (id != 5) { s.Add(("give", () => { Refs.Inv.AddWeapon(Weapons.ItemById(id)); for (int k = 0; k < 2; k++) Refs.Inv.AddMag(id); })); s.Add(("equip", () => { var n = Weapons.ItemById(id).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons; for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == n) Refs.Fps.StartWeaponChange(i); })); for (int i = 0; i < 2; i++) s.Add(("wait", () => { })); }
                s.Add(("load " + nm, () => { shoot(); L($"load with {Weapons.NameOf(Weapons.IdOf(Weapons.Active()))}"); _ap.RemoveRange(60, _ap.Count - 60); _tn = nm; _tf.Clear(); _tf0 = Time.frameCount; }));
                for (int i = 0; i < 18; i++) s.Add(("shooting", () => { }));
                s.Add(("load report " + nm, () =>
                {
                    int frames = Time.frameCount - _tf0; Check("shots done", !_aRun);
                    foreach (var kv in _tm.Where(x => x.Key.StartsWith(nm))) { var v = kv.Value.OrderBy(x => x).ToList(); L($"LOAD {kv.Key}: {v.Count} calls avg {v.Average():0.0} us median {v[v.Count / 2]:0.0} p99 {v[(int)(v.Count * 0.99)]:0.0} max {v[^1]:0.0}"); }
                    var fr = _tf.Values.OrderBy(x => x).ToList(); L($"LOAD {nm} per frame over {frames} frames: avg {fr.Sum() / frames:0.00} us, worst frame {fr[^1]:0} us, second worst {fr[^2]:0} us"); _tn = "";
                }));
            }
            return s;
        }
        static readonly List<string> _hl = new();
        static void HitLog(BulletData bullet, LivingEntityCollider hitEntity, Vector3 hitPoint)
        {
            if (!_aRun || _hl.Count > 12) return;
            try { if (bullet?.parentWeapon == null || bullet.parentWeapon.Pointer != Gun()?.Bw?.Pointer) return; _hl.Add($"{(hitEntity != null ? hitEntity.name + "<" + hitEntity.transform.root.name : "-")}@{bullet.Speed:0}{hitPoint - _to}"); } catch { }
        }
        static void ArmorTick()
        {
            if (!_aRun || Time.unscaledTime < _aAt) return;
            if (_ai >= _ap.Count) { _aRun = false; Release(); return; }
            var (kid, to, dir, tag) = _ap[_ai]; Release();
            if (kid.StartsWith("real "))
            {
                var id = kid[5..]; var e = _pair[id].E;
                if (_aphase == 0) { Pose(id); foreach (var pv in _pair.Values) { pv.E.health = 90000f; var le = pv.E.livingEntity; if (le != null) { le.StartHealth = 90000f; le.myHealth = 90000f; } } _hl.Clear(); Fire(to - dir * 1.2f, to); _relAt = Time.unscaledTime + 0.05f; _aphase = 1; _aAt = Time.unscaledTime + 0.25f; return; }
                float lost = 90000f - e.health; if (lost < 1f) _aZero++; L($"{(lost < 1f ? "ZERO " : "")}{kid} {tag}: {lost:0} | unfired {_armed} ammo {Gun()?.Dw?.SelectedMag?.AmmoCount} root {e.transform.root.name} active {e.gameObject.activeInHierarchy} | {string.Join(" ", _hl)}"); _aphase = 0; _ai++; _aAt = Time.unscaledTime + 0.05f; return;
            }
            D = Find(kid);
            if (_aphase == 0) { Hits.LogForTest.Clear(); Fire(to - dir * 1.2f, to); _relAt = Time.unscaledTime + 0.05f; _aphase = 1; _aAt = Time.unscaledTime + 0.25f; return; }
            float sum = Hits.LogForTest.Sum(h => h.Damage); bool first = Hits.LogForTest.Count > 0 && Hits.LogForTest[0].Armor;
            if (first) { _aHit++; if (sum < 1f) _aZero++; }
            L($"{(first && sum < 1f ? "ZERO " : "")}{kid} {tag}: {sum:0} ({string.Join(" ", Hits.LogForTest.Select(h => $"{h.Part}:{h.Damage:0}@{h.Speed:0}"))})");
            _aphase = 0; _ai++; _aAt = Time.unscaledTime + 0.05f;
        }

        // 直す前・後の写真：特殊部隊のマネキンの 5 か所（表示のダメージは 300 にそろえる）
        static List<(string, Action)> PicSteps()
        {
            var s = HubSteps().Take(4).ToList();
            s.Add(("near", () => { D = Find("special"); TestMode.Call(D.Follow, "MoveLocal", 2f, 0.2f); }));
            s.Add(("give", () => { var wi = Weapons.ItemById(5); Refs.Inv.AddWeapon(wi); for (int k = 0; k < 2; k++) Refs.Inv.AddMag(5); }));
            s.Add(("equip", () => { var n = Weapons.ItemById(5).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons; for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == n) Refs.Fps.StartWeaponChange(i); }));
            for (int i = 0; i < 2; i++) s.Add(("wait", () => { }));
            s.Add(("stand", () => { D = Find("special"); var q = D.Root.transform.position; Teleport(new Vector3(75.9f, q.y + 0.1f, q.z), q); L($"special at {q}"); Check("holding the eagle", Weapons.IdOf(Weapons.Active()) == 5); }));
            foreach (var off0 in new[] { true, false }) foreach (var (n0, p0) in new[] { ("head", "face"), ("chest", "armor (1)"), ("belly", "pelvis"), ("arm", "upperarm_l"), ("leg", "thigh_l") })
            {
                bool off = off0; string n = n0, pt = p0;
                s.Add(($"fire {n} {off}", () =>
                {
                    SetOff(off); Gun().Bw.MuzzleDamage = 300f; Hits.RecordForTest = true; Hits.LogForTest.Clear(); var c = Center(pt);
                    Fire(new Vector3(c.x - 2f, c.y, c.z), c); _relAt = Time.unscaledTime + 0.05f; _shotAt = Time.unscaledTime + 0.35f; _shotName = $"eagle_{(off ? "before" : "after")}_{n}";
                }));
                s.Add(($"read {n}", () => L($"PIC {(off ? "before" : "after")} {n}: '{Popups.LastForTest}' ({string.Join(" ", Hits.LogForTest.Select(h => $"{h.Part}:{h.Damage:0.0}@{h.Speed:0}"))}) shown {Gun()?.Bw?.MuzzleDamage}")));
            }
            s.Add(("end", () => SetOff(false)));
            return s;
        }
        static void EagleTick()
        {
            if (!_eRun || Time.unscaledTime < _eAt) return;
            if (_ei >= _ep.Count) { _eRun = false; Release(); SetOff(false); return; }
            var (id, off, kid, part) = _ep[_ei]; Release(); D = Find(kid);
            if (_ephase == 0) { SetOff(off); Hits.LogForTest.Clear(); var c = Center(part); Fire(new Vector3(c.x - 5f, c.y, c.z), c); _relAt = Time.unscaledTime + 0.05f; _ephase = 1; _eAt = Time.unscaledTime + 0.35f; return; }
            float mz = Gun()?.Bw?.MuzzleDamage ?? 1f, sum = Hits.LogForTest.Sum(h => h.Damage); _er[(id, off, kid, part)] = sum / mz;
            L($"{Weapons.NameOf(Weapons.IdOf(Weapons.Active()))}{(off ? " (before the fix)" : "")} {kid} {part}: {sum:0.0} of {mz:0.0} = {sum / mz:0.00} ({string.Join(" ", Hits.LogForTest.Select(h => $"{h.Part}:{h.Damage:0.0}@{h.Speed:0}"))})");
            _ephase = 0; _ei++; _eAt = Time.unscaledTime + 0.1f;
        }

        // ---------- 本物の敵との比べ ----------
        static readonly Dictionary<string, (EnemyHealth E, Dummy D, Vector3 At)> _pair = new(); static bool _run; static int _i; static float _nextAt; static int _phase;
        static readonly List<(string id, string part, float dist)> _plan = new(); static readonly List<(string T, float M)> _bad = new(), _legBad = new(); static readonly List<float> _legs = new(); static int _ok; static float _real; static readonly List<float> _rs = new(), _ms = new(); static readonly Dictionary<string, (Transform Real, Transform Prefab)> _pose = new();
        static string Key(Transform t) => (t.parent != null ? t.parent.name : "") + "/" + t.name;
        // 本物を型（prefab）の姿勢に置く。防具の板は出たあとに骨へ付け替わるので、名前で合わせて世界の位置で決める
        static void Pose(string id)
        {
            var (r, p) = _pose[id]; var map = new Dictionary<string, Transform>(); foreach (var t in p.GetComponentsInChildren<Transform>(true)) if (t != p) map.TryAdd(Key(t), t);
            var inv = Quaternion.Inverse(p.rotation); foreach (var t in r.GetComponentsInChildren<Transform>(true)) if (t != r && map.TryGetValue(Key(t), out var q)) { t.position = r.position + r.rotation * (inv * (q.position - p.position)); t.rotation = r.rotation * (inv * q.rotation); }
            Physics.SyncTransforms();
        }

        static List<(string, Action)> CompareSteps()
        {
            var s = new List<(string, Action)>(); GameObject cam = null;
            s.Add(("start endless run", () => Core.FindAll<Il2Cpp.ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun()));
            for (int i = 0; i < 18; i++) s.Add(("wait load", () => { }));
            s.Add(("spawn pairs", () =>
            {
                foreach (var e in Object.FindObjectsOfType<EnemyHealth>()) { var r = e.transform; while (r.parent != null && r.parent.GetComponentsInChildren<EnemyHealth>(true).Count == 1) r = r.parent; r.gameObject.SetActive(false); }
                var pf = new Dictionary<string, GameObject>(); foreach (var d in Resources.FindObjectsOfTypeAll<Il2Cpp.EnemyData>()) foreach (var e in d.enemies) if (e?.prefabs != null) foreach (var p in e.prefabs) if (p != null) pf[p.name] = p;
                var spot = Refs.Fps.transform.position + Vector3.up * 60f; int k = 0;   // 何もない空中で比べる
                foreach (var (id, name) in new[] { ("special", "NVG_enemy"), ("gallery", "enemyEgor"), ("guard", "enemyPistolEgor") })
                {
                    if (!pf.TryGetValue(name, out var p)) { Check("prefab " + name, false); continue; }
                    var at = spot + Vector3.right * (k++ * 3f); var hold = new GameObject("rt_hold"); hold.SetActive(false);
                    var go = Object.Instantiate(p, hold.transform); go.transform.SetPositionAndRotation(at, Quaternion.identity);
                    foreach (var b in go.GetComponentsInChildren<Behaviour>(true)) { if (b == null) continue; var n = b.GetIl2CppType().Name; if (n is "LivingEntity" or "LivingEntityCollider" or "DefaultBallisticObject" or "EnemyHealth") continue; b.enabled = false; }
                    foreach (var r in go.GetComponentsInChildren<Rigidbody>(true)) r.isKinematic = true;
                    foreach (var c in go.GetComponentsInChildren<Collider>(true)) { if (c.gameObject.layer == 12 && c.GetComponent<LivingEntityCollider>() != null) c.gameObject.layer = 24; bool gun = false; for (var t = c.transform; t != null && t != go.transform; t = t.parent) if (t.parent != null && t.parent.name == "hand_r") gun = true; if (gun) c.enabled = false; }
                    go.transform.SetParent(null, true);
                    var kind = Kinds.All.First(x => x.Id == id); var dm = new Dummy(kind, at + Vector3.right * 1.3f, Quaternion.identity); Dummies.All.Add(dm);
                    _pose[id] = (go.transform, p.transform); _pair[id] = (go.GetComponentInChildren<EnemyHealth>(true), dm, at);
                }
            }));
            for (int i = 0; i < 2; i++) s.Add(("wait look", () => { }));
            foreach (var kid in new[] { "special", "gallery", "guard" })
            {
                string id = kid;
                s.Add(("camera " + id, () =>
                {
                    if (cam == null) { cam = new GameObject("rtcam"); var c = cam.AddComponent<Camera>(); c.CopyFrom(Camera.main); c.depth = 90; c.fieldOfView = 42; c.useOcclusionCulling = false; var l = cam.AddComponent<Light>(); l.type = LightType.Spot; l.range = 12f; l.spotAngle = 70f; l.intensity = 12f; }
                    Pose(id); var m = _pair[id].At + new Vector3(0.65f, 0.95f, 0f); cam.transform.position = m + new Vector3(0f, 0.25f, 2.7f); cam.transform.rotation = Quaternion.LookRotation(m - cam.transform.position);
                }));
                s.Add(("shot pair " + id, () => Shot("pair_" + id)));
            }
            s.Add(("cam off", () => { if (cam != null) Object.Destroy(cam); }));
            for (int w = 0; w < 1; w++)
            {
            int wi = w;
            s.Add(($"equip {w}", () => { var inst = Refs.Fps.InstantiatedWeapons; if (wi < inst.Count) Refs.Fps.StartWeaponChange(wi); L("slots " + inst.Count); }));
            s.Add(("wait", () => { })); s.Add(("wait", () => { }));
            s.Add(("run", () =>
            {
                _plan.Clear(); foreach (var kv in _pair) foreach (var d in new[] { 5f, 22f }) foreach (var p in kv.Value.D.Kind.Boxes.Select(b => b.Name).Distinct().Where(n => !n.StartsWith("armor") && (kv.Key == "special" || !(n.StartsWith("upperarm") || n.StartsWith("lowerarm") || n.StartsWith("hand")))).Append("face").Concat(kv.Value.D.Kind.Boxes.Any(b => b.Armor) ? new[] { "armor", "armor (1)", "armor (3)" } : Array.Empty<string>())) if (d < 10f || p is "face" or "spine_02" or "thigh_l" or "armor") _plan.Add((kv.Key, p, d));
                if (wi == 1) _plan.RemoveAll(x => x.dist > 10f); _i = 0; _phase = 0; _rs.Clear(); _ms.Clear(); _run = true; Hits.RecordForTest = true; L($"plan {_plan.Count}, weapon {Gun()?.Dw?.name} speed {Gun()?.Bw?.MaxBulletSpeed} damage {Gun()?.Bw?.MuzzleDamage}");
            }));
            for (int i = 0; i < 34; i++) s.Add(("shooting", () => { }));
            s.Add(("done?", () => Check($"slot {wi}: all shots fired ({_i} of {_plan.Count})", _i >= _plan.Count)));
            }
            s.Add(("report", () =>
            {
                foreach (var b in _legBad) { bool real = _legs.Any(r => Mathf.Abs(r - b.M) <= r * 0.03f); L((real ? "LEG value seen on another real enemy: " : "DIFF ") + b.T); if (real) _ok++; else _bad.Add(b); }   // 足は重なった 2 つの当たり判定のどちらかで値が決まり、本物どうしでも違う
                foreach (var b in _bad) L("DIFF " + b.T);
                Check($"mannequin damage = real enemy damage ({_ok} same, {_bad.Count} different)", _bad.Count == 0 && _ok >= 35);
            }));
            return s;
        }

        // 1 発ずつ：本物 → マネキン（同じ相対の場所・同じ弾速）
        static void CompareTick()
        {
            if (!_run || Time.unscaledTime < _nextAt) return;
            if (_i >= _plan.Count) { _run = false; Release(); return; }
            var (id, part, dist) = _plan[_i]; Release(); var (e, dm, at) = _pair[id]; D = dm; if (_phase == 0) Pose(id); var o = dm.Root.transform.position; var a = Center(part) - o;
            if (_phase == 0) { e.health = 90000f; var le = e.livingEntity; if (le != null) { le.StartHealth = 90000f; le.myHealth = 90000f; } Fire(at + a + Vector3.forward * dist, at + a); _phase = 1; }
            else if (_phase == 1) { _real = 90000f - e.health; Hits.LogForTest.Clear(); Fire(o + a + Vector3.forward * dist, o + a); _phase = 2; }
            else
            {
                float d = Hits.LogForTest.Sum(x => x.Damage); _rs.Add(_real); _ms.Add(d); _phase = 0;
                // 弾が体の中で曲がる・重なった当たり判定のどちらに先に当たるかで値がばらつく。違ったら同じ所をもう一度撃ち、両方に出る値があるかを見る
                bool ok = _rs.Any(r => _ms.Any(m => Mathf.Abs(r - m) <= Mathf.Max(0.5f, r * 0.02f)));
                if (!ok && _rs.Count < 5) { _nextAt = Time.unscaledTime + 0.02f; return; }
                string t = $"{id} {part} {dist}m real {string.Join("/", _rs.Select(x => x.ToString("0.0")))} mannequin {string.Join("/", _ms.Select(x => x.ToString("0.0")))} ({string.Join(" ", Hits.LogForTest.Select(h => $"{h.Part}:{h.Damage:0.0}@{h.Speed:0}"))})";
                L(t); bool leg = part.StartsWith("thigh") || part.StartsWith("calf"); if (leg) _legs.AddRange(_rs); if (ok) _ok++; else (leg ? _legBad : _bad).Add((t, _ms[0])); _rs.Clear(); _ms.Clear();
                _phase = 0; _i++;
            }
            _nextAt = Time.unscaledTime + (_phase == 0 ? 0.02f : 0.26f);
        }
    }
}
