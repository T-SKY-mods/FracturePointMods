using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPModOption
{
    // リロードの動きが、Mod の時刻表を作ったときと同じか（ゲームの更新への備え。2026-12-31）。
    //   長さだけでなく、音の長さ・手の曲線・銃の部品の動く量も比べるので、長さが同じまま中身だけ変わっても気づける。
    //   確認済みのビルドでは何もしない（全部「同じ」）。初めてのビルドでだけ、拠点で 1 丁ずつ調べる。
    //   違った武器は、時刻に頼る処理（残弾リロードの切り上げ・新武器の手の直し）だけを止めて、ゲームのリロードのまま動かす。
    //   表（ReloadShapeTable.cs）は tools/reload_table.py がテストのログから作る
    public static class ReloadShape
    {
        public const int Own = -1;                                     // 動きを全部自分で作っている新武器（FAMS・PM40・RFV）
        public static readonly Dictionary<int, int> Donor = new();     // 新武器 → 動きを借りている武器（FPNewWeapon が書く）
        static readonly Dictionary<int, bool> _same = new();
        static readonly HashSet<string> _sim = new((Environment.GetEnvironmentVariable("FP_SIM_RELOAD") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries));
        static bool On => GameVersion.Untested && !GameVersion.Disabled;

        public static bool Same(int id, DemoWeapon source = null)
        {
            if (!On) return true;
            if (Donor.TryGetValue(id, out var d)) id = d;
            if (id == Own || !ReloadShapeTable.Of.TryGetValue(id, out var want)) return true;
            if (_same.TryGetValue(id, out var ok)) return ok;
            var w = source ?? Weapons.ItemById(id)?.Weapon; if (w == null) return true;   // 武器の一覧がまだ無い：後で調べる
            string why;
            try { var now = Measure(w, out _); why = now == null ? "no reload found" : Differs(want, now); }
            catch (Exception e) { why = "can't be read: " + e.Message.Split('\n')[0]; }
            if (TestMode.Active && _sim.Contains(id.ToString())) why = "simulated change";
            _same[id] = why == null;
            if (why != null) { var s = $"reload changed: [{id}] {Weapons.NameOf(id)} ({why}): the game's own reload is used"; Core.Log("[shape] " + s); GameVersion.Note(s); }
            return why == null;
        }

        // 自分で作った動き（元の長さ len 秒）を、いまの元のリロードの長さに合わせる速さ。0 = 違いすぎて使えない
        public static float Rate(AnimationClip clip, float len)
        {
            float l = clip?.length ?? 0f; if (Mathf.Abs(l - len) <= 0.05f) return 1f; if (l < len * 0.55f || l > len * 1.8f) return 0f;
            Core.Log($"[shape] own reload {len:0.00}s fitted to the donor's new length {l:0.00}s"); return len / l;
        }

        static readonly string[] Labels = { "arm length", "empty length", "sound length", "hand curves", "gun clips" };
        static string Differs(float[] a, float[] b)
        {
            if (a.Length != b.Length) return "layout";
            for (int i = 0; i < a.Length; i++) if (Mathf.Abs(a[i] - b[i]) > Mathf.Max(0.003f, Mathf.Abs(a[i]) * 0.02f)) return $"{(i < Labels.Length ? Labels[i] : "gun parts")} {a[i]:0.###} -> {b[i]:0.###}";
            return null;
        }

        // 腕の長さ・空のときの長さ（別の動きが無ければ 0）・音の長さ・手の曲線の鍵の合計・銃の動きの長さの合計・銃の部品が動いた量（8 つの時刻）
        public static float[] Measure(DemoWeapon w, out string names)
        {
            names = ""; var clip = w?.reloadClip?.clip; if (clip == null) return null;
            var empty = w.reloadEmptyClip?.clip; var v = new List<float> { clip.length, empty == null || empty.Pointer == clip.Pointer ? 0f : empty.length, w.ReloadClip == null ? 0f : w.ReloadClip.length };
            float keys = 0f; var cs = w.reloadClip.curves; for (int i = 0; cs != null && i < cs.Count; i++) if (cs[i].curve != null) foreach (var k in cs[i].curve.keys) keys += k.time + k.value;
            v.Add(keys);
            names = $"{clip.name} / {empty?.name} / {w.ReloadClip?.name}";
            // 銃の動き：武器によって入っている場所も名前も違うので、全部の Animator から、リロードの名前か、腕と近い長さの物を集める
            float total = 0f; var moved = new float[8]; var seen = new HashSet<IntPtr>(); var used = new List<string>();
            foreach (var an in w.GetComponentsInChildren<Animator>(true))
            {
                if (an.runtimeAnimatorController == null) continue;
                var gun = an.runtimeAnimatorController.animationClips.Where(c => c != null && c.length > 1f && (c.name.Contains("eload", StringComparison.OrdinalIgnoreCase) || Mathf.Abs(c.length - clip.length) < 0.35f) && seen.Add(c.Pointer)).OrderBy(c => c.name, StringComparer.Ordinal).ThenBy(c => c.length).ToList();
                if (gun.Count == 0) continue; total += gun.Sum(c => c.length); used.AddRange(gun.Select(c => c.name)); var copy = Bones(an.transform, null);
                try
                {
                    copy.AddComponent<Animator>().enabled = false; var ts = copy.GetComponentsInChildren<Transform>(true).Where(t => t.Pointer != copy.transform.Pointer).ToArray();
                    foreach (var c in gun)
                    {
                        c.SampleAnimation(copy, 0f); var p0 = ts.Select(t => t.localPosition).ToArray(); var r0 = ts.Select(t => t.localRotation).ToArray();
                        for (int k = 0; k < moved.Length; k++)
                        {
                            c.SampleAnimation(copy, c.length * (k + 1) / (moved.Length + 1f));
                            for (int i = 0; i < ts.Length; i++) moved[k] += (ts[i].localPosition - p0[i]).magnitude + Quaternion.Angle(ts[i].localRotation, r0[i]) * 0.002f;
                        }
                    }
                }
                finally { UnityEngine.Object.Destroy(copy); }
            }
            v.Add(total); names += " / " + string.Join(" + ", used); v.AddRange(moved); return v.ToArray();
        }
        static GameObject Bones(Transform src, Transform parent)
        {
            var g = new GameObject(src.name) { hideFlags = HideFlags.HideAndDontSave }; var t = g.transform; t.SetParent(parent, false); t.localPosition = src.localPosition; t.localRotation = src.localRotation; t.localScale = src.localScale;
            for (int i = 0; i < src.childCount; i++) Bones(src.GetChild(i), t); return g;
        }

        // 初めてのビルド：拠点に入ってから、数コマに 1 丁ずつ調べておく（遊んでいる間に調べて止まらないように）
        static List<int> _todo; static bool _done;
        public static void Tick()
        {
            if (_done || !On || Core.Scene != Core.HubScene || Time.frameCount % 5 != 0 || Weapons.Inv == null) return;
            _todo ??= ReloadShapeTable.Of.Keys.ToList();
            if (_todo.Count > 0) { Same(_todo[^1]); _todo.RemoveAt(_todo.Count - 1); return; }
            _done = true; var bad = _same.Where(x => !x.Value).Select(x => x.Key).ToList(); Core.Log($"[shape] reloads checked: {_same.Count}, changed {bad.Count}");
            if (bad.Count > 0) GameVersion.AddDegraded("リロードの動き");
        }

        // 表の元になる行（テスト reloadshape）
        public static void DumpForTest()
        {
            foreach (var wi in Weapons.All()) if (wi.Id < 90000)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); var v = Measure(wi.Weapon, out var n);
                Core.Log($"[shapedump] {wi.Id}\t{wi.GetName()}\t{n}\t{(v == null ? "" : string.Join(",", v.Select(x => x.ToString("0.####", CultureInfo.InvariantCulture))))}\t{sw.Elapsed.TotalMilliseconds:0.0}ms");
            }
        }
        public static (int Checked, int Changed, bool Done) StateForTest => (_same.Count, _same.Count(x => !x.Value), _done);
    }
}
