using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // 確認用（autotest -Dev -Scenario tacreload）：弾が残っているときのリロードの、部品・手の動き、終わりの時刻、音。
    //   FP_TR_IDS=0,10（無ければ対象の全武器）、FP_TR_MODES=v,t,e,f,s（v=バニラ t=残弾あり e=空 f=速い s=遅い）、FP_TR_SHOT=1 で画面を連続で撮る
    public static class TacReloadTest
    {
        static string ShotDir => Path.Combine(Main.Dir, "shots");
        public static void Register() => TestMode.ExternalScenarios["tacreload"] = Steps;
        static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
        static Rec _rec;
        static readonly StringBuilder _out = new();
        static float _mult = 1f;
        static Func<DemoWeapon, float> _extra0, _base0;

        sealed class Rec
        {
            public DemoWeapon W; public int Id; public string Mode; public float T0, End = -1f, Next, FireAt = -1f, Fire2 = -1f; public int Ammo2, Ammo3 = -1; public int Shot;
            public List<(Transform t, Vector3 pos, Quaternion rot, float mm, float last, float jump, Vector3 prev)> Parts = new();
            public Transform L, R, Body; public Vector3 L0, R0, LPrev; public float LJump, LJumpAt; public List<(float t, float l, float r)> Hand = new();
            public List<string> Names; public Vector3 Cam0, E0, E0R; public readonly List<string> Final = new(), Tilt = new(); public Quaternion Q0; public Vector3 C0; public readonly List<float> Gun = new(), Clip = new(); public readonly List<Vector3> Pos = new(); public float HoldMm, OpenMm; public readonly Dictionary<int, Vector3> Held0 = new(), HeldW = new(); public string Cam = "";
        }

        static List<(string, Action)> Steps()
        {
            var env = Environment.GetEnvironmentVariable("FP_TR_IDS");
            var ids = string.IsNullOrEmpty(env) ? TacReload.Of.Keys.OrderBy(x => x).ToList() : env.Split(',').Select(int.Parse).ToList();
            var modes = (Environment.GetEnvironmentVariable("FP_TR_MODES") ?? "t").Split(',');
            var s = new List<(string, Action)> { ("setup", () => {
                Directory.CreateDirectory(ShotDir); foreach (var f in Directory.GetFiles(ShotDir, "tac_*.png")) File.Delete(f);
                _extra0 = ReloadSpeed.ExtraMult; _base0 = ReloadSpeed.BaseMult; ReloadSpeed.BaseMult = null; ReloadSpeed.ExtraMult = w => _mult; }) };
            foreach (var id in ids)
            {
                s.Add(($"add {id}", () =>
                {
                    if (!Tracker.Held.Any(h => h.Roll.WeaponId == id))
                    {
                        // 同じ枠（メイン 2・サブ 1）が埋まっていると持てない
                        var type = Tracker.ItemById(id).Type; bool big = type == Il2Cpp.WeaponItem.SlotType.Big;
                        var same = Tracker.Held.Where(h => Tracker.ItemById(h.Roll.WeaponId).Type == type).ToList();
                        if (same.Count >= (big ? 2 : 1)) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(same[0].Roll.WeaponId));
                        Tracker.Inv.AddWeapon(Tracker.ItemById(id));
                    }
                    for (int k = 0; k < 2; k++) Tracker.Inv.AddMag(id);
                    ReloadProbe.FillMags();
                }));
                s.Add(("wait", () => { }));
                s.Add(($"equip {id}", () => Equip(id)));
                s.Add(("wait", () => { }));
                s.Add(($"equip again {id}", () => Equip(id)));
                s.Add(("wait", () => { }));
                foreach (var mode in modes)
                {
                    s.Add(($"reload {id} {mode}", () => Begin(id, mode)));
                    int n = mode == "s" ? 3 : mode is "v" or "e" ? 3 : 2;
                    n = (int)Math.Ceiling(n / Slow);
                    for (int j = 0; j < n; j++) s.Add(("wait", () => { }));
                    s.Add(($"report {id} {mode}", Report));
                }
            }
            s.Add(("write", () => { ReloadSpeed.ExtraMult = _extra0; ReloadSpeed.BaseMult = _base0; _mult = 1f; TacReload.OffForTest = false; ReloadSpeed.NoStillForTest = false; File.WriteAllText(Path.Combine(ShotDir, "tacreload.txt"), _out.ToString()); }));
            return s;
        }

        public static void Equip(int id)
        {
            if (Weapons.IdOf(Active()) == id) return;
            var pn = Tracker.ItemById(id).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons; var names = new List<string>();
            for (int i = 0; i < inst.Count; i++)
            {
                if (inst[i] == null) continue; names.Add(inst[i].gameObject.name);
                if (inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Main.Log($"[tac] change to {i} {pn}"); Refs.Fps.StartWeaponChange(i); return; }
            }
            Main.Log($"[tac] {pn} not in hands: {string.Join(",", names)}");
        }

        static void Begin(int id, string mode)
        {
            _rec = null;
            var w = Active();
            if (w == null || Weapons.IdOf(w) != id) { TestMode.Check($"[{id}] in hands", false); return; }
            ReloadProbe.FillMags();
            TacReload.OffForTest = mode is "v" or "y"; ReloadSpeed.NoStillForTest = mode == "o"; if (TacReload.Of.TryGetValue(id, out var gp) && gp.Name == "ar") { gp.P.Tail = mode == "p" ? 0f : 2.36f; gp.P.Blend = mode == "p" ? 0.65f : 0.45f; }   // p：直す前の M16 系
            _mult = Fast > 0f && mode is "f" or "e" && Fast > 0f ? Fast : mode == "f" ? 1.35f : mode == "s" ? 0.75f : 1f;
            var r = new Rec { W = w, Id = id, Mode = mode };
            var hold = TacReload.Of.TryGetValue(id, out var g) ? g.P.Hold : Array.Empty<string>();
            foreach (var t in w._weaponAnimator.GetComponentsInChildren<Transform>(true)) r.Parts.Add((t, t.localPosition, t.localRotation, 0f, 0f, 0f, t.localPosition));
            PickHands(r);
            r.T0 = -1f;   // 構えの姿勢は、アニメーションの後（LateTick）で覚えてから始める
            _rec = r;
        }

        static bool _listed;
        static Transform _gunBody;
        static void PickHands(Rec r)
        {
            var cam = Camera.main; float best = float.MaxValue; string log = "";
            foreach (var sm in Refs.Fps.transform.root.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!sm.enabled || sm.bones == null || sm.bones.Length < 10) continue;
                Transform l = null, rr = null;
                foreach (var b in sm.bones) { if (b == null) continue; var n = b.name.ToLowerInvariant().Replace("_", "").Replace(" ", "").Replace(".", ""); if (n is "handl" or "lefthand" or "lhand" or "bip001lhand" || n.EndsWith("lefthand")) l = b; if (n is "handr" or "righthand" or "rhand" or "bip001rhand" || n.EndsWith("righthand")) rr = b; }
                if (l == null || rr == null) continue;
                float d = (rr.position - r.W.transform.position).magnitude; log += $" {sm.name}:{l.name} layer {sm.gameObject.layer} shadow {sm.shadowCastingMode} vis {sm.isVisible} d {d:0.00};";
                if (sm.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                if (d < best) { best = d; r.L = l; r.R = rr; }
            }
            r.Body = BodyFollow.Bones.TryGetValue(r.Id, out var bp) ? r.W.transform.Find(bp) ?? r.W.transform : r.W.transform;
            if (!_listed) { _listed = true; Main.Log("[tac] arms:" + log); }
        }
        static Vector3 InCam(Transform t) { var c = Camera.main.transform; return Quaternion.Inverse(c.rotation) * (t.position + t.forward * 0.3f - c.position); }
        static Vector3 InBody(Rec r, Transform t) => Quaternion.Inverse(r.Body.rotation) * (t.position - r.Body.position);

        // 描画の直前の姿勢を見る（Main の LateUpdate の最後）
        public static void LateTick()
        {
            var r = _rec; if (r == null || r.W == null) return;
            if (r.T0 < 0f)
            {
                if (r.Mode is "x" or "y" && r.FireAt >= 0f && Time.time - r.FireAt < 0.06f) return;
                if (r.FireAt < 0f) for (int i = 0; i < r.Parts.Count; i++) { var p = r.Parts[i]; p.pos = p.prev = p.t.localPosition; p.rot = p.t.localRotation; r.Parts[i] = p; r.HeldW[i] = r.W.transform.InverseTransformPoint(p.t.position); }
                if (r.L != null) { r.L0 = r.LPrev = InBody(r, r.L); r.R0 = InBody(r, r.R); r.Cam0 = InCam(r.Body); }
                var m = r.W.SelectedMag; if (m != null) m.AmmoCount = r.Mode == "e" ? 0 : 3;
                if (r.Mode is "x" or "y" && r.FireAt < 0f) { r.FireAt = Time.time; r.W.OnFirePressed(); r.W.OnFireReleased(); return; }   // x：撃った直後（スライドが動いている間）にリロード
                r.T0 = Time.time; if (Slow < 1f) Time.captureFramerate = 30;
                var ms = Tracker.Inv?.MagStored; var ml = new List<string>(); if (ms != null) for (int i = 0; i < ms.Count; i++) if (ms[i] != null) ml.Add($"{ms[i].WeaponName}:{ms[i].AmmoCount}/{ms[i].MaxAmmoCount}");
                Main.Log($"[tac] before reload: state {Refs.Fps._actionState} rounds {m?.AmmoCount}/{m?.MaxAmmoCount} {Store.Describe(r.Id)} mags [{string.Join(", ", ml)}]");
                Refs.Fps.OnReload();
                Main.Log($"[tac] after reload call: state {Refs.Fps._actionState} started {ReloadSpeed.StartedAt - Time.time:0.00}s");
                return;
            }
            float t = Time.time - r.T0;
            if (r.End < 0f && ReloadSpeed.EndedAt >= r.T0) r.End = ReloadSpeed.EndedAt - r.T0;
            var hold = TacReload.Of.TryGetValue(r.Id, out var g) ? g.P.Hold : Array.Empty<string>();
            if (r.Id == 90005 && r.W.transform.Find("FAMS_handle") is { } fh) r.HoldMm = Mathf.Max(r.HoldMm, fh.localPosition.magnitude * 1000f);   // FAMS：ボルトの代わりにレバー
            for (int i = 0; i < r.Parts.Count; i++)
            {
                var p = r.Parts[i]; if (p.t == null) continue;
                float sc = p.t.parent != null ? p.t.parent.lossyScale.x * 1000f : 1000f;
                float d = (p.t.localPosition - p.pos).magnitude * sc + Quaternion.Angle(p.t.localRotation, p.rot) * 0.2f, step = (p.t.localPosition - p.prev).magnitude * sc;
                p.mm = Mathf.Max(p.mm, d); if (step > 0.3f) p.last = t; p.jump = Mathf.Max(p.jump, step / Mathf.Max(Time.deltaTime, 0.001f)); p.prev = p.t.localPosition; r.Parts[i] = p;
                if (!hold.Contains(p.t.name)) continue;
                // 留める部品：最初のコマで閉じた位置にあるか（武器の座標で）と、そのあと構えに戻り始めるまで動かないか
                if (!r.Held0.TryGetValue(i, out var h0)) { r.Held0[i] = h0 = p.t.localPosition; r.OpenMm = Mathf.Max(r.OpenMm, (r.W.transform.InverseTransformPoint(p.t.position) - r.HeldW[i]).magnitude * 1000f); }
                if (r.Mode is "v" or "e" || t < (g.P.Cut - g.P.Start) / _mult - 0.02f) r.HoldMm = Mathf.Max(r.HoldMm, (p.t.localPosition - h0).magnitude * sc);
            }
            if (r.Mode is "x" or "y" && r.End > 0f)   // リロードが終わった直後（0.05 秒後）に撃てるか
            {
                if (r.Fire2 < 0f && t > r.End + 0.05f) { r.Fire2 = t; r.Ammo2 = r.W.SelectedMag.AmmoCount; r.W.OnFirePressed(); }
                else if (r.Fire2 > 0f && t > r.Fire2 + 0.08f && r.Ammo3 < 0) { r.W.OnFireReleased(); r.Ammo3 = r.W.SelectedMag.AmmoCount; TestMode.Check($"[{r.Id}] {r.Mode}: fires right after the reload ({r.Ammo2} -> {r.Ammo3})", r.Ammo3 < r.Ammo2); }
            }
            if (r.L != null)
            {
                var l = InBody(r, r.L); float v = (l - r.LPrev).magnitude / Mathf.Max(Time.deltaTime, 0.001f);
                if (v > r.LJump) { r.LJump = v; r.LJumpAt = t; }
                r.LPrev = l; r.Hand.Add((t, (l - r.L0).magnitude * 1000f, (InBody(r, r.R) - r.R0).magnitude * 1000f)); r.Gun.Add((InCam(r.Body) - r.Cam0).magnitude * 1000f); r.Pos.Add(l); r.Clip.Add(ClipTime(r.W));
            }
            if (Environment.GetEnvironmentVariable("FP_TR_SHOT") == "1" && t >= Mathf.Max(r.Next, From(r)) && r.Shot < 40) { r.Next = Mathf.Max(r.Next, From(r)) + Step; ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, $"tac_{r.Id:00}_{r.Mode}_{r.Shot++:00}.png")); }
        }

        static readonly float Fast = float.TryParse(Environment.GetEnvironmentVariable("FP_TR_FAST"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fv) ? fv : 0f;   // f・e（空）の速さ
        static readonly float Slow = float.TryParse(Environment.GetEnvironmentVariable("FP_TR_SLOW"), out var sl) ? sl : 1f;   // 撮る間の時間の速さ（撮影の重さで動きが飛ばないように）
        static float ClipTime(DemoWeapon w) { try { return w._playablesController.TryCast<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController>()._slotMixer.GetPlayingTime(); } catch { return -1f; } }
        static readonly float Step = float.TryParse(Environment.GetEnvironmentVariable("FP_TR_STEP"), out var st) ? st : 0.2f;   // 撮る間隔
        static readonly bool FromCut = Environment.GetEnvironmentVariable("FP_TR_FROMCUT") == "1";   // マガジンが入る少し前から撮る
        static float From(Rec r) => FromCut && TacReload.Of.TryGetValue(r.Id, out var g) ? (g.P.Cut - (r.Mode is "v" or "e" or "y" ? 0f : g.P.Start)) / _mult - 0.1f : 0f;
        // 次のコマの始め：前のコマで実際に描かれた姿勢（ゲームの手の貼り付けなど、LateUpdate の後の分も入る）
        public static void Tick()
        {
            var r = _rec; if (r == null || r.W == null || r.L == null) return;
            if (r.T0 < 0f && r.Names == null) Curves(r);
            if (r.T0 < 0f) { r.E0 = InBody(r, r.L); r.E0R = InBody(r, r.R); return; }
            { var q = Quaternion.Inverse(Camera.main.transform.rotation) * r.Body.rotation; if (r.T0 >= 0f) { var cr = Camera.main.transform.eulerAngles; if (r.Tilt.Count == 0) { r.Q0 = q; r.C0 = cr; } var e = (Quaternion.Inverse(r.Q0) * q).eulerAngles; float A(float a) => Mathf.DeltaAngle(0f, a); r.Tilt.Add($"{Time.time - Time.deltaTime - r.T0:0.00}:{A(e.x):0.0}/{A(e.y):0.0}/{A(e.z):0.0}/{Mathf.DeltaAngle(r.C0.x, cr.x):0.0}/{Mathf.DeltaAngle(r.C0.z, cr.z):0.0}/{ClipTime(r.W):0.00}"); } }
            float fb = -1f, wt = -1f; string cv = "";
            try { var pc = r.W._playablesController.TryCast<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSPlayablesController>(); foreach (var n in r.Names) cv += $",{pc.GetCurveValue(n, false):0.00}"; var mx = pc._slotMixer; cv += $"|{mx.BlendInWeight:0.00},{mx.BlendOutWeight:0.00}"; } catch { }
            r.Final.Add($"{Time.time - Time.deltaTime - r.T0:0.00}:{(InBody(r, r.L) - r.E0).magnitude * 1000f:0}/{(InBody(r, r.R) - r.E0R).magnitude * 1000f:0}{cv}");
        }

        static void Curves(Rec r)
        {
            r.Names = new List<string>(); var a = r.W.reloadClip; var sb = new StringBuilder();
            for (int i = 0; i < (a.curves?.Count ?? 0); i++) { var c = a.curves[i]; r.Names.Add(c.name); sb.Append($" {c.name}:["); for (int k = 0; k < c.curve.length; k++) sb.Append($"{c.curve[k].time:0.00}={c.curve[k].value:0.00} "); sb.Append("]"); }
            Main.Log($"[tac] {r.Id} curves{sb}");
            foreach (var st in Resources.FindObjectsOfTypeAll<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.AttachHandLayer.AttachHandLayerSettings>())
            { var q = new StringBuilder(); for (int i = 0; i < st.curveBlending.Count; i++) { var b = st.curveBlending[i]; q.Append($" {b.name}/{b.mode}/{b.source}/{b.clampMin}"); } if (_seen.Add(q.ToString())) Main.Log($"[tac] attach {st.name} alpha {st.alpha}:{q}"); }
        }
        static readonly HashSet<string> _seen = new();

        static void Report()
        {
            var r = _rec; _rec = null; Time.captureFramerate = 0; if (r == null) return;
            var name = $"[{r.Id}] {Tracker.NameOf(r.Id)} {r.Mode}"; var g = TacReload.Of.TryGetValue(r.Id, out var gg) ? gg : null;
            _out.AppendLine($"== {name} end={r.End:0.000} len={r.W.reloadClip.clip.length:0.000} rate={r.W.reloadClip.blendTime.rateScale} in={r.W.reloadClip.blendTime.blendInTime} out={r.W.reloadClip.blendTime.blendOutTime} open={r.OpenMm:0.0}mm hold={r.HoldMm:0.0}mm handMaxSpeed={r.LJump:0.0}m/s@{r.LJumpAt:0.00} frames={r.Hand.Count}");
            _out.AppendLine($"   sound {ReloadSound.LastForTest} on: {ReloadSound.LastOnsets} ({ReloadSound.LastBuildMs:0.0}ms)");
            string H(Func<(float t, float l, float r), float> f) { float next = 0f; var sb = new StringBuilder(); foreach (var h in r.Hand) if (h.t >= next) { sb.Append($"{h.t:0.0}:{f(h):0} "); next = h.t + 0.095f; } return sb.ToString(); }
            _out.AppendLine("   left  " + H(h => h.l)); _out.AppendLine("   right " + H(h => h.r));
            { float next = 0f; var sb = new StringBuilder("   fine  "); for (int i = 0; i < r.Hand.Count && r.Hand[i].t < 5f; i++) if (r.Hand[i].t >= next) { next = r.Hand[i].t + 0.045f; int j = Math.Max(0, i - 5); float dt = r.Hand[i].t - r.Hand[j].t; float sp = dt > 0f ? (r.Pos[i] - r.Pos[j]).magnitude / dt : 0f; sb.Append($"{r.Hand[i].t:0.00}({r.Clip[i]:0.00}):{r.Hand[i].l:0}/{r.Hand[i].r:0}/g{r.Gun[i]:0}/v{sp:0.0} "); } _out.AppendLine(sb.ToString()); }
            _out.AppendLine("   final " + string.Join(" ", r.Final)); _out.AppendLine("   tilt " + string.Join(" ", r.Tilt));
            foreach (var p in r.Parts.Where(p => p.t != null && p.mm > 1f)) _out.AppendLine($"   part {p.t.name}: max {p.mm:0}mm last {p.last:0.00} maxspeed {p.jump / 1000f:0.0}m/s final {(p.t.localPosition - p.pos).magnitude * (p.t.parent != null ? p.t.parent.lossyScale.x : 1f) * 1000f:0.0}mm");
            if (r.Mode is "t" or "f" or "s" or "x" && g != null)
            {
                float want = (g.P.Done - g.P.Start) / (_mult * (ReloadSpeed.GunMult?.Invoke(r.W) ?? 1f));
                TestMode.Check($"{name}: ends at {r.End:0.00}s (plan {want:0.00}s)", Mathf.Abs(r.End - want) < 0.08f);
                TestMode.Check($"{name}: bolt/slide stays closed (start {r.OpenMm:0.0}mm, moves {r.HoldMm:0.0}mm)", (r.Id == 33 || r.HoldMm < 0.5f && r.OpenMm < 4f));
                var off = r.Parts.Where((p, i) => p.t != null && (r.W.transform.InverseTransformPoint(p.t.position) - r.HeldW[i]).magnitude > 0.005f && !(r.Id == 33 && p.t.IsChildOf(r.Parts.First(q => q.t.name == "slide").t))).Select(p => p.t.name).ToList();
                TestMode.Check($"{name}: parts back in place ({string.Join(",", off.Take(5))})", off.Count == 0);
                TestMode.Check($"{name}: left hand back on the gun ({(r.Hand.Count > 0 ? r.Hand[^1].l : -1f):0}mm)", r.Hand.Count > 0 && r.Hand[^1].l < 25f);
                { var e = r.Tilt[^1].Split(':')[1].Split('/').Take(3).Select(float.Parse).ToArray(); TestMode.Check($"{name}: the gun is back at its angle ({e[0]:0.0}/{e[1]:0.0}/{e[2]:0.0} deg)", e.All(x => Mathf.Abs(x) < 3f)); }
                TestMode.Check($"{name}: ammo loaded ({r.W.SelectedMag?.AmmoCount})", r.W.SelectedMag != null && r.W.SelectedMag.AmmoCount > 3);
            }
            if (r.Mode == "e") TestMode.Check($"{name}: empty reload still works the bolt ({r.HoldMm:0}mm)", r.HoldMm > 10f);
        }
    }
}
