using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // 確認用（autotest -Dev -Scenario reloadprobe、FP_RP_IDS=34 など）：空のマガジンからのリロード中に、付けた部品が銃についていくか。
    //   銃を横から撮り（武器と腕だけ）、0.25 秒ごとに、部品と銃の描画物（有効なもの）の位置を記録する。
    //   リロード中に見えている銃の描画物が、元の銃と別の物（差し替え）かも調べる
    public static class ReloadProbe
    {
        static string ShotDir => Path.Combine(Main.Dir, "shots");
        static readonly List<(float at, Action act)> _timed = new();
        public static void Register() => TestMode.ExternalScenarios["reloadprobe"] = Steps;
        public static void Tick()
        {
            for (int i = _timed.Count - 1; i >= 0; i--)
                if (Time.unscaledTime >= _timed[i].at) { var a = _timed[i].act; _timed.RemoveAt(i); try { a(); } catch (Exception e) { Main.Log("[rprobe] timed failed " + e); } }
        }
        // 予備のマガジンに弾を満タンに入れる（空だとゲームはリロードしない）
        public static void FillMags()
        {
            var ms = Tracker.Inv?.MagStored; int n = 0;
            if (ms != null) for (int i = 0; i < ms.Count; i++) if (ms[i] != null && ms[i].AmmoCount < ms[i].MaxAmmoCount) { ms[i].AmmoCount = ms[i].MaxAmmoCount; n++; }
            Main.Log($"[rprobe] filled {n} spare mags");
        }
        static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();

        static List<(string, Action)> Steps()
        {
            var ids = (Environment.GetEnvironmentVariable("FP_RP_IDS") ?? "34").Split(',').Select(int.Parse).ToList();
            var s = new List<(string, Action)> { ("setup", () => { Directory.CreateDirectory(ShotDir); foreach (var f in Directory.GetFiles(ShotDir, "rprobe_*.png")) File.Delete(f); }) };
            foreach (var id in ids)
            {
                s.Add(($"add {id}", () =>
                {
                    if (Tracker.Held.Any(h => h.Roll.WeaponId == id)) return;
                    var type = Tracker.ItemById(id).Type; var same = Tracker.Held.Where(h => Tracker.ItemById(h.Roll.WeaponId).Type == type).ToList();   // 同じ枠（メイン 2・サブ 1）を空ける
                    if (same.Count >= (type == Il2Cpp.WeaponItem.SlotType.Big ? 2 : 1)) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(same[0].Roll.WeaponId));
                    Tracker.Inv.AddWeapon(Tracker.ItemById(id));
                }));
                s.Add(($"mags {id}", () => { for (int k = 0; k < 2; k++) Tracker.Inv.AddMag(id); FillMags(); }));   // 予備のマガジンが無いとリロードしない
                s.Add(("wait", () => { }));
                s.Add(($"equip {id}", () =>
                {
                    var pn = Tracker.ItemById(id).Weapon.gameObject.name;
                    var inst = Refs.Fps.InstantiatedWeapons;
                    for (int i = 0; i < inst.Count; i++)
                        if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); return; }
                }));
                s.Add(("wait", () => { }));
                s.Add(($"parts {id}", () =>
                {
                    foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null);
                    var mz = Catalog.For(id, Cat.Muzzle).FirstOrDefault(a => !Catalog.IsFactory(a, id) && a.Source != Source.StatsOnly);
                    var sr = Catalog.For(id, Cat.SideRail).FirstOrDefault(a => !Catalog.IsFactory(a, id) && a.Source != Source.StatsOnly);
                    var si = Catalog.For(id, Cat.Sight).FirstOrDefault(a => !Catalog.IsFactory(a, id) && a.Source != Source.StatsOnly);
                    if (mz != null) Store.SetForTest(id, Cat.Muzzle, mz.Id);
                    if (sr != null) Store.SetForTest(id, Cat.SideRail, sr.Id);
                    if (si != null) Store.SetForTest(id, Cat.Sight, si.Id);
                    Tracker.ApplyAll();
                }));
                s.Add(("wait", () => { }));
                s.Add(("wait", () => { }));
                s.Add(($"reload {id}", () => Run(id)));
                for (int j = 0; j < 8; j++) s.Add(("wait", () => { }));
            }
            return s;
        }

        static void Run(int id)
        {
            var dw = Active();
            if (dw == null) { Main.Log("[rprobe] no weapon"); return; }
            var root = dw.transform;
            Main.Log($"[rprobe] [{id}] holding {dw.gameObject.name}");
            float t0 = Time.unscaledTime;
            Snap(id, dw, "before", t0);
            _timed.Add((t0 + 0.3f, () => { var m = dw.SelectedMag; if (m != null) m.AmmoCount = Environment.GetEnvironmentVariable("FP_RP_EMPTY") == "1" ? 0 : 1; Refs.Fps.OnReload(); Main.Log($"[rprobe] [{id}] reload started (ammo {m?.AmmoCount})"); }));
            for (int k = 1; k <= 20; k++) { float t = 0.3f + 0.25f * k; int kk = k; _timed.Add((t0 + t, () => Snap(id, dw, $"t{kk:00}", t0))); }
        }

        static void Snap(int id, DemoWeapon dw, string tag, float t0)
        {
            var root = dw.transform;
            var rs = root.GetComponentsInChildren<Renderer>(true);
            int on = rs.Count(r => r.enabled && r.gameObject.activeInHierarchy && !InMod(r.transform, root));
            var lines = new List<string>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith(Mount.Prefix) && !InMod(t.parent, root) && t.GetComponentInChildren<Renderer>() != null)
                    lines.Add($"{t.name}@{V(root.InverseTransformPoint(t.position))} parent={t.parent?.name}");
            // 武器の外の、近くの描画物（差し替えの模型が別にあるか）
            var near = new List<string>();
            foreach (var r in Refs.Fps.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r.transform.IsChildOf(root) || r.TryCast<SkinnedMeshRenderer>() != null) continue;
                if ((r.bounds.center - root.position).magnitude < 0.8f) near.Add(r.gameObject.name);
            }
            var cam0 = Refs.Fps.GetComponentInChildren<Camera>()?.transform;
            var rel = cam0 != null ? cam0.InverseTransformPoint(root.position) : Vector3.zero;
            // 部品と本体（いちばん大きい描画物）の位置関係が、リロード前と変わったか
            if (!_body.TryGetValue(id, out var bd) || tag == "before")
            {
                Renderer big = null; float vol = 0f;
                foreach (var r in rs) { if (!r.enabled || InMod(r.transform, root) || r.TryCast<ParticleSystemRenderer>() != null) continue; var e = r.bounds.extents; if (e.x * e.y * e.z > vol) { vol = e.x * e.y * e.z; big = r; } }
                bd = (big?.transform, new Dictionary<string, Vector3>()); _body[id] = bd; _drift[id] = 0f;
            }
            if (bd.t != null)
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith(Mount.Prefix) && !InMod(t.parent, root) && t.GetComponentInChildren<Renderer>() != null)
                    {
                        var lp = bd.t.InverseTransformPoint(t.position);
                        if (!bd.rest.TryGetValue(t.name, out var r0)) bd.rest[t.name] = lp;
                        else _drift[id] = Mathf.Max(_drift[id], Vector3.Scale(lp - r0, bd.t.lossyScale).magnitude);
                    }
            if (tag == "t20")
            {
                Main.Log($"[rprobe] [{id}] parts vs body '{bd.t?.name}': max {_drift[id] * 1000f:F1}mm during the reload");
                TestMode.Check($"[{id}] {Tracker.NameOf(id)}: parts stay on the gun body during the reload ({_drift[id] * 1000f:F1}mm)", _drift[id] <= 0.002f);
            }
            Main.Log($"[rprobe] [{id}] {tag} +{Time.unscaledTime - t0:F2}s gun@cam {V(rel)} rot {(cam0 != null ? (Quaternion.Inverse(cam0.rotation) * root.rotation).eulerAngles.ToString("F0") : "")} anim gun renderers on={on}/{rs.Length}; parts: {string.Join(" | ", lines)}; other near: {string.Join(",", near.Take(8))}");
            Shot(id, dw, tag);
        }

        static readonly Dictionary<int, (Transform t, Dictionary<string, Vector3> rest)> _body = new();
        static readonly Dictionary<int, float> _drift = new();
        static bool InMod(Transform t, Transform root) { for (; t != null && t != root; t = t.parent) if (t.name.StartsWith(Mount.Prefix)) return true; return false; }
        static string V(Vector3 v) => $"({v.x * 1000f:F0},{v.y * 1000f:F0},{v.z * 1000f:F0})mm";

        // 武器と腕を右横から撮る
        static void Shot(int id, DemoWeapon dw, string tag)
        {
            var root = dw.transform;
            int mask = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(false)) mask |= 1 << r.gameObject.layer;
            foreach (var r in Refs.Fps.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                if (r.enabled && (r.bounds.center - root.position).magnitude < 1.2f) mask |= 1 << r.gameObject.layer;
            var b = new Bounds(root.position, Vector3.zero);
            foreach (var r in root.GetComponentsInChildren<Renderer>(false)) if (r.enabled && r.TryCast<ParticleSystemRenderer>() == null && (r.bounds.center - root.position).magnitude < 1.5f) b.Encapsulate(r.bounds);
            var camGo = new GameObject("FPC_RProbeCam"); var cam = camGo.AddComponent<Camera>();
            var lg = new GameObject("FPC_RProbeLight"); var l = lg.AddComponent<Light>();
            var cfwd = Refs.Fps.GetComponentInChildren<Camera>()?.transform;
            var side = cfwd != null ? cfwd.right : root.right;
            var up = cfwd != null ? cfwd.up : Vector3.up;
            l.type = LightType.Directional; l.intensity = 1.6f; l.cullingMask = mask;
            camGo.transform.position = b.center + side * 0.9f;
            camGo.transform.rotation = Quaternion.LookRotation(-side, up);
            lg.transform.rotation = Quaternion.LookRotation(-side - up * 0.4f, up);
            cam.fieldOfView = 40f; cam.nearClipPlane = 0.5f; cam.farClipPlane = 3f; cam.cullingMask = mask;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
            var rt = new RenderTexture(960, 640, 24); cam.targetTexture = rt; cam.aspect = 960f / 640f;
            cam.Render();
            var tex = new Texture2D(960, 640, TextureFormat.RGB24, false);
            var prev = RenderTexture.active; RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 960, 640), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(ShotDir, $"rprobe_{id:00}_{tag}.png"), ImageConversion.EncodeToPNG(tex));
            UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(tex); UnityEngine.Object.Destroy(camGo); UnityEngine.Object.Destroy(lg);
        }
    }
}
