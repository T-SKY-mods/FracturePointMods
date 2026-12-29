using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using UnityEngine;

namespace FPCustom
{
    // autotest -Dev -Scenario attlook（2026-12-28）：アタッチメントだけを近くから撮る（横・斜め前）。本編の部品も同じ照明で撮って見比べる
    //   FP_AL_OUT＝絵を書くフォルダ（絶対パス）、FP_AL_ONLY＝撮る部品（, 区切り。無ければ全部）、FP_AL_GUNS＝主武器の番号（, 区切り）
    public static class AttLook
    {
        const int S = 700; static readonly Vector3 Origin = new(0f, -2000f, 0f);
        static readonly string[] Main_ = { "suppressor", "arrowhead", "flash_cone", "flash_hider", "vr05t", "choke", "muzzle_brake", "pd90_supp", "vertical_grip", "angled_grip", "kac_grip", "stubby_grip", "shift_grip", "rk6_grip", "bcm_grip", "bipod", "stock_mcx", "stock_prs", "stock_sba3", "stock_moe", "stock_glcore", "laser" };
        static readonly string[] Pist = { "p_suppressor", "p_pd90_supp", "p_compensator", "p_arrowhead", "p_linear_comp", "p_flash_hider", "p_tjs", "p_stock", "p_poly_stock", "p_wood_stock", "p_frame_stock", "p_flux_stock", "p_laser" };
        static int[] Ints(string n, string d) => (Environment.GetEnvironmentVariable(n) ?? d).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        public static void Register() => TestMode.ExternalScenarios["attlook"] = Steps;
        static List<(string, Action)> Steps()
        {
            string dir = Environment.GetEnvironmentVariable("FP_AL_OUT") ?? Path.Combine(Main.Dir, "shots"); var only = (Environment.GetEnvironmentVariable("FP_AL_ONLY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            var s = new List<(string, Action)> { ("dir", () => Directory.CreateDirectory(dir)) }; int n = 0;
            void Add(string a, int[] guns)
            {
                if (only.Length > 0 && !only.Contains(a)) return; var at = Catalog.Get(a);
                foreach (int g0 in guns) { int id = g0; if (!Catalog.For(id, at.Cat).Any(x => x.Id == a)) continue; s.Add(($"look {id} {a}", () => { if (Shot(id, at, dir)) n++; })); }
            }
            foreach (var a in Main_) Add(a, a == "choke" ? new[] { 18 } : Ints("FP_AL_GUNS", "0,36"));
            foreach (var a in Pist) Add(a, a == "p_poly_stock" ? Ints("FP_AL_VP70", "9") : Ints("FP_AL_PISTOLS", "9,1"));
            s.Add(("report", () => Main.Log($"[test] CHECK attachment close-ups written ({n}): {(n > 0 ? "PASS" : "FAIL")}"))); return s;
        }

        // FP_AL_TONE=1：銃の全体を撮り、部品だけの画素と銃の画素の 明るさ・色味・つや を比べる（部品だけ浮いていないか）
        static readonly bool Tone = Environment.GetEnvironmentVariable("FP_AL_TONE") == "1";
        static Color32[] Grab(Camera cam, RenderTexture rt, string file)
        {
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; const int Q = 640; var small = RenderTexture.GetTemporary(Q, Q, 0); Graphics.Blit(rt, small); var prev = RenderTexture.active; RenderTexture.active = small;
            var t = new Texture2D(Q, Q, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, Q, Q), 0, 0); t.Apply(); RenderTexture.active = prev; RenderTexture.ReleaseTemporary(small);
            Color32[] px = t.GetPixels32(); if (file != null) File.WriteAllBytes(file, ImageConversion.EncodeToPNG(t)); UnityEngine.Object.Destroy(t); return px;
        }
        static string Stat(List<Color32> p)
        {
            if (p.Count < 30) return "none"; var l = p.Select(c => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b).OrderBy(x => x).ToList();
            return $"{l[l.Count / 2]:0} {l[l.Count / 4]:0} {l[(int)(l.Count * 0.95f)]:0} {p.Average(c => (float)c.r):0.0} {p.Average(c => (float)c.g):0.0} {p.Average(c => (float)c.b):0.0} {p.Count}";
        }
        static void ToneShot(int id, Att a, string dir, Transform h, List<Renderer> nw, Camera cam, RenderTexture rt)
        {
            var all = Shown(h.gameObject); var b = SightLab.LocalBounds(all[0], h); foreach (var r in all.Skip(1)) b.Encapsulate(SightLab.LocalBounds(r, h));
            float R = b.extents.magnitude * 0.95f, D = R / Mathf.Sin(10f * Mathf.Deg2Rad); cam.farClipPlane = D + 5f; var dn = new Vector3(1f, 0.38f, a.Cat == Cat.Stock ? -0.45f : 0.45f).normalized; var ctr = h.TransformPoint(b.center); cam.transform.position = ctr + dn * D; cam.transform.rotation = Quaternion.LookRotation(-dn, Vector3.up);
            var with = Grab(cam, rt, Path.Combine(dir, $"{a.Id}_{id:00}_whole.png")); foreach (var r in nw) r.enabled = false; var gun = Grab(cam, rt, null); foreach (var r in Shown(h.gameObject)) r.enabled = false; var none = Grab(cam, rt, null);
            bool Df(Color32 x, Color32 y) => Math.Abs(x.r - y.r) + Math.Abs(x.g - y.g) + Math.Abs(x.b - y.b) > 6; var P = new List<Color32>(); var G = new List<Color32>();
            for (int i = 0; i < with.Length; i++) { if (Df(with[i], gun[i])) P.Add(with[i]); else if (Df(gun[i], none[i])) G.Add(gun[i]); }
            Main.Log($"[tone] {id} {a.Id} part {Stat(P)} gun {Stat(G)}");
        }

        static GameObject Make(int id, Transform holder)
        {
            var prefab = Tracker.ItemById(id).Weapon.gameObject; var go = UnityEngine.Object.Instantiate(prefab, holder, false); go.transform.localPosition = Vector3.zero;
            Mount.Apply(go, prefab, id);
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(mb);
            foreach (var an in go.GetComponentsInChildren<Animator>(true)) UnityEngine.Object.DestroyImmediate(an);
            Lab.HideNonMesh(go); foreach (var sk in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) sk.updateWhenOffscreen = true;
            go.transform.localRotation = Quaternion.Inverse(Mount.Frame(id)); return go;
        }
        static string Key(Renderer r) { var mf = r.GetComponent<MeshFilter>(); return r.transform.parent?.name + "/" + r.name + "/" + (mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount : 0); }
        static List<Renderer> Shown(GameObject go) => go.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy && SightLab.IsMesh(r)).ToList();

        static bool Shot(int id, Att a, string dir)
        {
            var h0 = new GameObject("FPC_AL0"); h0.SetActive(false); h0.transform.position = Origin + Vector3.right * 50f; var h1 = new GameObject("FPC_AL1"); h1.SetActive(false); h1.transform.position = Origin;
            GameObject cg = null, lg = null; RenderTexture rt = null;
            try
            {
                foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, "");
                var g0 = Make(id, h0.transform); h0.SetActive(true); var had = Shown(g0).Select(Key).ToHashSet(); UnityEngine.Object.DestroyImmediate(h0); h0 = null;
                if (Environment.GetEnvironmentVariable("FP_AL_WITH") is { Length: > 0 } wt && Catalog.Get(wt) is { } wa) Store.SetForTest(id, wa.Cat, wt);   // 一緒に付けておく部品
                Store.SetForTest(id, a.Cat, a.Id); var sw = System.Diagnostics.Stopwatch.StartNew(); var g1 = Make(id, h1.transform); h1.SetActive(true); double ms = sw.Elapsed.TotalMilliseconds;
                var nw = Shown(g1).Where(r => !had.Contains(Key(r)) && !r.name.Contains("beam", StringComparison.OrdinalIgnoreCase)).ToList(); if (nw.Count == 0) { Main.Log($"[al] {id} {a.Id}: nothing new"); return false; }
                var b = SightLab.LocalBounds(nw[0], h1.transform); foreach (var r in nw.Skip(1)) b.Encapsulate(SightLab.LocalBounds(r, h1.transform));
                Main.Log($"[al] {id} {a.Id}: {string.Join(", ", nw.Select(r => $"{r.name}[{string.Join("+", r.sharedMaterials.Where(m => m != null).Select(m => m.name))}]"))} size {b.size.ToString("F3")} attach {ms:0}ms");
                cg = new GameObject("FPC_ALCam"); var cam = cg.AddComponent<Camera>(); cam.nearClipPlane = 0.01f; cam.farClipPlane = 10f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.30f, 0.31f, 0.33f, 1f); cam.aspect = 1f; cam.fieldOfView = 20f;
                lg = new GameObject("FPC_ALLight"); var l = lg.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 2f; l.transform.rotation = Quaternion.LookRotation(new Vector3(-1f, -0.9f, -0.35f));
                rt = new RenderTexture(S * 2, S * 2, 24); rt.Create();
                if (Tone) { ToneShot(id, a, dir, h1.transform, nw, cam, rt); return true; }
                float R = Mathf.Clamp(b.extents.magnitude * 1.05f, 0.025f, 0.25f), D = R / Mathf.Sin(10f * Mathf.Deg2Rad); var ctr = h1.transform.TransformPoint(b.center);
                foreach (var (n, d) in new[] { ("side", new Vector3(1f, 0.05f, 0f)), ("quarter", new Vector3(1f, 0.55f, a.Cat == Cat.Stock ? -0.75f : 0.75f)), ("joint", new Vector3(1f, 0.55f, -0.75f)) })
                {
                    if (n == "joint") { if (a.Cat != Cat.Stock) continue; R = 0.075f; D = R / Mathf.Sin(10f * Mathf.Deg2Rad); var jb = b; var mine = nw.Where(r => r.sharedMaterials.Any(m => m != null && m.name.StartsWith(Mount.Prefix + "own_"))).ToList(); if (mine.Count > 0) { jb = SightLab.LocalBounds(mine[0], h1.transform); foreach (var r in mine.Skip(1)) jb.Encapsulate(SightLab.LocalBounds(r, h1.transform)); }
                        ctr = h1.transform.TransformPoint(new Vector3(jb.center.x, jb.center.y, jb.max.z - 0.03f)); }
                    var dn = d.normalized; cg.transform.position = ctr + dn * D; cg.transform.rotation = Quaternion.LookRotation(-dn, Vector3.up); cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                    var small = RenderTexture.GetTemporary(S, S, 0); Graphics.Blit(rt, small); var prev = RenderTexture.active; RenderTexture.active = small; var t = new Texture2D(S, S, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, S, S), 0, 0); t.Apply(); RenderTexture.active = prev; RenderTexture.ReleaseTemporary(small);
                    File.WriteAllBytes(Path.Combine(dir, $"{a.Id}_{id:00}_{n}.png"), ImageConversion.EncodeToPNG(t)); UnityEngine.Object.Destroy(t);
                }
                return true;
            }
            catch (Exception e) { Main.Log($"[al] {id} {a.Id}: {e}"); return false; }
            finally
            {
                if (Environment.GetEnvironmentVariable("FP_AL_WITH") is { Length: > 0 } wt2 && Catalog.Get(wt2) is { } wb) Store.SetForTest(id, wb.Cat, null); Store.SetForTest(id, a.Cat, null); foreach (var o in new[] { h0, h1, cg, lg }) if (o != null) UnityEngine.Object.DestroyImmediate(o); if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
            }
        }
    }
}
