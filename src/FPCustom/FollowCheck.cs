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
    // 確認用（autotest -Dev -Scenario followcheck、FP_FC_IDS=30,31…）：付けられる部品を全部順に付けて、
    //   武器の動き（リロード・空のリロード・撃つ・ボルト）を 40 等分した姿勢ごとに、部品が銃の本体からずれないかを測る
    public static class FollowCheck
    {
        public static void Register() => TestMode.ExternalScenarios["followcheck"] = Steps;
        static readonly StringBuilder _out = new();
        static List<(string, Action)> Steps()
        {
            var ids = (Environment.GetEnvironmentVariable("FP_FC_IDS") ?? "30,31,32,33,34,35,36,37").Split(',').Select(int.Parse).ToList();
            var s = new List<(string, Action)>();
            foreach (var id in ids)
            {
                s.Add(($"add {id}", () =>
                {
                    if (Tracker.Held.Any(h => h.Roll.WeaponId == id)) return;
                    var type = Tracker.ItemById(id).Type; var same = Tracker.Held.Where(h => Tracker.ItemById(h.Roll.WeaponId).Type == type).ToList();
                    if (same.Count >= (type == Il2Cpp.WeaponItem.SlotType.Big ? 2 : 1)) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(same[0].Roll.WeaponId));
                    Tracker.Inv.AddWeapon(Tracker.ItemById(id));
                }));
                s.Add(("wait", () => { }));
                s.Add(($"equip {id}", () => TacReloadTest.Equip(id)));
                s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                s.Add(($"measure {id}", () => Measure(id)));
            }
            s.Add(("write", () => { Directory.CreateDirectory(Path.Combine(Main.Dir, "shots")); File.WriteAllText(Path.Combine(Main.Dir, "shots", "followcheck.txt"), _out.ToString()); }));
            return s;
        }

        static void Measure(int id)
        {
            var w = Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
            if (w == null || Weapons.IdOf(w) != id) { TestMode.Check($"[{id}] in hands", false); return; }
            var name = $"[{id}] {Tracker.NameOf(id)}"; var root = w.transform; var an = w._weaponAnimator;
            var states = new[] { "Reload", "ReloadEmpty", "Fire", "FireLast", "BoltCycle", "Bolt", "Equip", "UnEquip" }.Where(x => an.HasState(0, Animator.StringToHash(x))).ToList();
            BodyFollow.Bones.TryGetValue(id, out var bp); var bone = bp != null ? root.Find(bp) : null;
            _out.AppendLine($"== {name} states {string.Join(",", states)} bone {(bone != null ? bp : bp ?? "-")}");
            if (bp != null) TestMode.Check($"{name}: body bone found", bone != null);
            var start = an.GetCurrentAnimatorStateInfo(0); int h0 = start.fullPathHash; float n0 = start.normalizedTime;
            void Pose(string st, float n) { an.Play(st, 0, n); an.Update(0f); BodyFollow.LateTick(); }
            // 動く骨（描画物を持つ骨の先祖）：本体が動く武器の見落としが無いか
            var ts = an.GetComponentsInChildren<Transform>(false).ToList(); var p0 = ts.Select(t => t.localPosition).ToList(); var r0 = ts.Select(t => t.localRotation).ToList(); var mm = new float[ts.Count]; var dg = new float[ts.Count];
            foreach (var st in states)
            {
                for (int k = 0; k <= 40; k++)
                {
                    Pose(st, k / 40f * 0.999f);
                    if (k == 0) for (int i = 0; i < ts.Count; i++) { p0[i] = ts[i].localPosition; r0[i] = ts[i].localRotation; }
                    for (int i = 0; i < ts.Count; i++) { mm[i] = Mathf.Max(mm[i], (ts[i].localPosition - p0[i]).magnitude * (ts[i].parent != null ? ts[i].parent.lossyScale.x : 1f) * 1000f); dg[i] = Mathf.Max(dg[i], Quaternion.Angle(ts[i].localRotation, r0[i])); }
                }
                _out.AppendLine($"   {st}: " + string.Join(" ", Enumerable.Range(0, ts.Count).Where(i => mm[i] > 2f || dg[i] > 2f).Select(i => $"{ts[i].name}({mm[i]:0}mm,{dg[i]:0}d)")));
                Array.Clear(mm, 0, mm.Length); Array.Clear(dg, 0, dg.Length);
            }
            var lds = AnimLab.Loadouts(id); lds.Insert(0, new List<(Cat, string)>());
            float worstOff = 0f, worstOn = 0f, rest = 0f; int parts = 0; string wo = "";
            foreach (var ld in lds)
            {
                foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null);
                foreach (var (c, a) in ld) Store.SetForTest(id, c, a);
                Pose("Reload", 0.999f);
                Tracker.ApplyAll();
                var list = new List<(Transform t, Transform host)>();
                foreach (var t in root.GetComponentsInChildren<Transform>(false))
                {
                    if (!t.name.StartsWith(Mount.Prefix)) continue;
                    var n = t.name.Substring(Mount.Prefix.Length);
                    if (n.StartsWith("slot_") || n.StartsWith("bone_") || t.GetComponentInChildren<Renderer>() == null) continue;
                    if (t.GetComponent<SkinnedMeshRenderer>() != null) { _out.AppendLine($"   {t.name} skinned"); continue; }
                    list.Add((t, t.parent));
                }
                foreach (bool off in new[] { true, false })
                {
                    BodyFollow.OffForTest = off;
                    // 基準：プレハブの姿勢での、本体の骨から見た位置（組み付けはこの姿勢で合わせている）＝ 動きの始めの骨の位置で
                    foreach (var (t, host) in list)
                    {
                        if (host != root) { if (!off) _out.AppendLine($"   {t.name} is on '{host.name}'"); continue; }
                        if (bone == null) continue;
                        Vector3 b0 = default, b1 = default; Quaternion q0 = default; float worst = 0f, ang = 0f; string at = "";
                        foreach (var st in states)
                            for (int k = 0; k <= 40; k += 2)
                            {
                                Pose(st, k / 40f * 0.999f);
                                var p = bone.InverseTransformPoint(t.position); var q = Quaternion.Inverse(bone.rotation) * t.rotation;
                                if (st == states[0] && k == 0) { b0 = p; q0 = q; b1 = root.InverseTransformPoint(t.position); }
                                float d = Vector3.Scale(p - b0, bone.lossyScale).magnitude * 1000f; ang = Mathf.Max(ang, Quaternion.Angle(q, q0));
                                if (d > worst) { worst = d; at = $"{st} {k / 40f:0.00}"; }
                            }
                        _out.AppendLine($"   {(off ? "before" : "after ")} {t.name} [{string.Join("+", ld.Select(x => x.Item2))}]: {worst:0.0}mm {ang:0.0}deg at {at} rest {b1.ToString("F4")}");
                        if (off) worstOff = Mathf.Max(worstOff, worst); else { parts++; if (worst > worstOn) { worstOn = worst; wo = t.name; } if (_off.TryGetValue(t.Pointer, out var o)) rest = Mathf.Max(rest, (b1 - o).magnitude * 1000f); }
                        if (off) _off[t.Pointer] = b1;
                    }
                }
                _off.Clear();
            }
            BodyFollow.OffForTest = false;
            foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null);
            Tracker.ApplyAll(); an.Play(h0, 0, n0); an.Update(0f);
            if (bone != null) TestMode.Check($"{name}: {parts} parts in {lds.Count} loadouts stay on the body (before {worstOff:0.0}mm -> after {worstOn:0.0}mm {wo}), rest pose moved {rest:0.0}mm", worstOn < 0.5f && rest < 1f);
        }
        static readonly Dictionary<IntPtr, Vector3> _off = new();
    }
}
