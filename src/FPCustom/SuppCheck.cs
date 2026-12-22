using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // サプレッサーが筒の内側だけ見えて透ける（2026-12-20 ユーザー指摘：PK-Prime）。
    //   autotest -Dev -Scenario suppcheck（FP_SUPP_IDS=30 で武器をしぼる）
    //   メイン武器ごとにサプレッサーだけを付けて、部品の描画物について
    //   ・変換の向き（行列式。負なら鏡写し）・材質のシェーダーと面の描き方（_Cull）
    //   ・三角形の向き：筒の外側の面のうち、外を向いている割合（1 = 正しい、0 = 裏返し）
    //   を記録し、腰だめの絵（銃口の付近を拡大）を撮る
    public static class SuppCheck
    {
        static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
        static void L(string s) => Main.Log("[supp] " + s);
        public static void Register() => TestMode.ExternalScenarios["suppcheck"] = Steps;

        static bool Under(Transform t, string prefix) { for (; t != null; t = t.parent) if (t.name.StartsWith(prefix)) return true; return false; }

        static void Measure(int id)
        {
            var dw = Active();
            if (dw == null || !dw.gameObject.name.Contains(Tracker.ItemById(id).Weapon.gameObject.name)) { L($"[{id}] not held ({dw?.name})"); return; }
            var root = dw.transform;
            L($"[{id}] {Tracker.NameOf(id)} root lossyScale {root.lossyScale}");
            int parts = 0; bool allOk = true; int meshes = 0, clipped = 0, kk = 0;
            foreach (var r in dw.GetComponentsInChildren<Renderer>(true))
            {
                if (!Under(r.transform, Mount.Prefix + "muzzle") && !Under(r.transform, Mount.Prefix + (Att == "suppressor" ? "suppressor" : "pd90supp")) && !(r.name.Contains("qdss") || r.transform.parent != null && r.transform.parent.name.Contains("qdss"))) continue;
                Mesh mesh = r is SkinnedMeshRenderer sm ? sm.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                var mat = r.sharedMaterial;
                var lw = r.transform.localToWorldMatrix; float det = Vector3.Dot(Vector3.Cross(new Vector3(lw.m00, lw.m10, lw.m20), new Vector3(lw.m01, lw.m11, lw.m21)), new Vector3(lw.m02, lw.m12, lw.m22));   // Matrix4x4.determinant は使えない（invalid program）
                string cull = mat != null && mat.HasProperty("_Cull") ? mat.GetFloat("_Cull").ToString("0") : "-";
                bool clip = mat != null && (mat.IsKeywordEnabled("_ALPHATEST_ON") || mat.HasProperty("_AlphaClip") && mat.GetFloat("_AlphaClip") > 0.5f || mat.HasProperty("_Surface") && mat.GetFloat("_Surface") > 0.5f);
                if (r.enabled && r.gameObject.activeInHierarchy && !r.name.Contains("rearcap")) { meshes++; if (clip) clipped++; if (mesh != null && mesh.vertexCount > 1500) kk++; }
                string info = $"clip/transparent={clip} verts={mesh?.vertexCount} '{PathOf(r.transform, root)}' enabled={r.enabled && r.gameObject.activeInHierarchy} det={det:+0.000000;-0.000000} shader={mat?.shader?.name} cull={cull} mat='{mat?.name}'";
                if (mesh != null && mesh.isReadable && !r.name.Contains("rearcap"))
                {
                    // 筒の軸 = 模型の描画の範囲の一番長い辺。各三角形の面の向き（巻き方）と、軸から外への向きを比べる
                    var v = mesh.vertices; var t = mesh.triangles; var b = mesh.bounds;
                    int ax = b.size.z >= b.size.x && b.size.z >= b.size.y ? 2 : b.size.x >= b.size.y ? 0 : 1;
                    int outN = 0, inN = 0;
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        var a = v[t[i]]; var c1 = v[t[i + 1]]; var c2 = v[t[i + 2]];
                        var n = Vector3.Cross(c1 - a, c2 - a); if (n.sqrMagnitude < 1e-14f) continue;
                        var m = (a + c1 + c2) / 3f; var rad = m - b.center; rad[ax] = 0f;
                        if (rad.magnitude < Mathf.Min(b.size[(ax + 1) % 3], b.size[(ax + 2) % 3]) * 0.4f) continue;   // 外の壁の面だけ
                        var nn = n; nn[ax] = 0f; if (nn.sqrMagnitude < n.sqrMagnitude * 0.5f) continue;
                        // Unity は時計回り（左手系）が表。Cross(c1-a, c2-a) は表の向きの反対ではなく表の向き
                        if (Vector3.Dot(nn, rad) > 0f) outN++; else inN++;
                    }
                    float frac = outN + inN > 0 ? (float)outN / (outN + inN) : -1f;
                    // 鏡写しの変換（行列式が負）なら、描くときに表と裏が入れ替わる
                    float eff = det < 0f ? 1f - frac : frac;
                    info += $" outer-wall tris {outN + inN}: facing out {frac:P0} (after transform {eff:P0})";
                    parts++;
                    if (eff < 0.5f) allOk = false;
                }
                L($"[{id}] {info}");
            }
            Main.Log($"[test] CHECK supp {Tracker.NameOf(id)}: KK suppressor shown, opaque ({meshes} meshes, KK {kk}, see-through {clipped}): {(meshes > 0 && kk > 0 && clipped == 0 ? "PASS" : "FAIL")}");
            try { Neck(id, root); } catch (Exception e) { L($"[{id}] neck failed {e.Message}"); }
            ScreenCapture.CaptureScreenshot(Path.Combine(Main.Dir, "shots", $"supp_{id:00}.png"));
        }

        // くびれ（2026-12-20 ユーザー指摘：ACE-31・Swiss 751・PK-Prime）：サプレッサーの後ろの端のすぐ後ろで、銃身が細く（ねじの所）見えるか。
        //   銃の描画物（サプレッサー以外）の頂点のうち、サプレッサーの軸から 15mm 以内のものを、軸に沿って 1mm ごとに区切り、各区切りの軸からの最大の距離（太さ）を出す。
        //   後ろの端から 4cm 後ろの太さ（銃身の太さ）の 85% より細い所が、後ろの端からどこまで続くか（thin）を記録する。thin だけ後ろへずらせばくびれは隠れる
        static void Neck(int id, Transform root)
        {
            var supp = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == Mount.Prefix + (Att == "suppressor" ? "suppressor" : "pd90supp"));
            if (supp == null) { L($"[{id}] neck: no suppressor"); return; }
            var w2r = root.worldToLocalMatrix;
            float rear = float.MaxValue; Vector2 axis = Vector2.zero; int an = 0; float neckR = 0f;
            var sv = new List<Vector3>();
            foreach (var mf in supp.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.sharedMesh.isReadable || mf.name.Contains("rearcap")) continue;
                var m = w2r * mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices) { var p = m.MultiplyPoint3x4(v); sv.Add(p); rear = Mathf.Min(rear, p.z); }
            }
            foreach (var p in sv) { axis += new Vector2(p.x, p.y); an++; }
            axis /= Math.Max(1, an);
            foreach (var p in sv) if (p.z < rear + 0.003f) neckR = Mathf.Max(neckR, (new Vector2(p.x, p.y) - axis).magnitude);
            const int Bins = 60; var prof = new float[Bins];   // 後ろの端から 0..60mm 後ろ
            var tmp = new Mesh();
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (Under(r.transform, Mount.Prefix + (Att == "suppressor" ? "suppressor" : "pd90supp")) || !r.enabled) continue;
                Mesh mesh; Matrix4x4 m;
                if (r is SkinnedMeshRenderer sk) { if (sk.sharedMesh == null) continue; sk.BakeMesh(tmp); mesh = tmp; m = w2r * Matrix4x4.TRS(sk.transform.position, sk.transform.rotation, Vector3.one); }
                else { var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; mesh = mf.sharedMesh; m = w2r * r.transform.localToWorldMatrix; }
                if (!mesh.isReadable) continue;
                // 三角形の辺を 1mm ごとの輪切りの面で切って、切り口の点の軸からの距離を見る（銃身の筒は両端にしか頂点が無いので、頂点だけでは足りない）
                var vs = mesh.vertices; var ps = new Vector3[vs.Length]; for (int i = 0; i < vs.Length; i++) ps[i] = m.MultiplyPoint3x4(vs[i]);
                var tri = mesh.triangles;
                void Edge(Vector3 a, Vector3 b)
                {
                    float ba = rear - a.z, bb = rear - b.z;   // 後ろの端からどれだけ後ろか
                    float lo = Mathf.Min(ba, bb), hi = Mathf.Max(ba, bb);
                    if (hi < 0f || lo >= Bins * 0.001f) return;
                    for (int k = Math.Max(0, (int)Mathf.Ceil(lo * 1000f)); k < Bins && k * 0.001f <= hi; k++)
                    {
                        float bz = k * 0.001f + 0.0005f; if (bz < lo || bz > hi) continue;
                        float t = Mathf.Abs(bb - ba) < 1e-7f ? 0f : (bz - ba) / (bb - ba);
                        var q = Vector3.Lerp(a, b, t);
                        float rr = (new Vector2(q.x, q.y) - axis).magnitude; if (rr > 0.015f) continue;
                        prof[k] = Mathf.Max(prof[k], rr);
                    }
                }
                for (int i = 0; i + 2 < tri.Length; i += 3) { var a = ps[tri[i]]; var b = ps[tri[i + 1]]; var c = ps[tri[i + 2]]; Edge(a, b); Edge(b, c); Edge(c, a); }
            }
            float barrel = 0f; for (int k = 35; k < 45; k++) barrel = Mathf.Max(barrel, prof[k]);
            int thin = 0; while (thin < Bins && prof[thin] < barrel * 0.85f) thin++;
            L($"[{id}] {Tracker.NameOf(id)} neck: rear z={rear:F4} axis=({axis.x:F4},{axis.y:F4}) supp neck r={neckR * 1000f:F1}mm barrel r={barrel * 1000f:F1}mm thin {thin}mm; profile mm: " + string.Join(" ", prof.Take(45).Select(x => (x * 1000f).ToString("F1"))));
        }

        static string PathOf(Transform t, Transform root) { var s = t.name; for (var p = t.parent; p != null && p != root; p = p.parent) s = p.name + "/" + s; return s; }

        static readonly string Att = Environment.GetEnvironmentVariable("FP_SUPP_ATT") ?? "suppressor";   // pd90_supp：PD-90 サプレッサー
        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            void W(int n = 1) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
            s.Add(("setup", () => { Directory.CreateDirectory(Path.Combine(Main.Dir, "shots")); foreach (var f in Directory.GetFiles(Path.Combine(Main.Dir, "shots"), "supp_*.png")) File.Delete(f); }));
            var onlyIds = Environment.GetEnvironmentVariable("FP_SUPP_IDS")?.Split(',').Select(int.Parse).ToHashSet();
            for (int id0 = 0; id0 <= 37; id0++)
            {
                int id = id0;
                if (Tracker.ItemById(id)?.Weapon == null || (Catalog.IsPistol(id) && Att == "suppressor") || (onlyIds != null && !onlyIds.Contains(id))) continue;
                if (!Catalog.CatsFor(id).Contains(Cat.Muzzle) || !Catalog.For(id, Cat.Muzzle).Any(a => a != null && a.Id.EndsWith(Att))) continue;
                s.Add(($"add {id}", () =>
                {
                    foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null);
                    if (!Tracker.Held.Any(h => h.Roll.WeaponId == id))
                    {
                        while (Tracker.Held.Count >= 3) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First(h => h.Roll.WeaponId != id).Roll.WeaponId));
                        Tracker.Inv.AddWeapon(Tracker.ItemById(id));
                    }
                    Store.SetForTest(id, Cat.Muzzle, Catalog.IsPistol(id) ? "p_" + Att : Att);
                    Tracker.ApplyAll();
                }));
                W();
                s.Add(($"equip {id}", () =>
                {
                    var pn = Tracker.ItemById(id).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons;
                    for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); return; }
                }));
                W(2);
                s.Add(($"measure {id}", () => Measure(id)));
                W();
                s.Add(($"cleanup {id}", () => { foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null); Tracker.ApplyAll(); try { Refs.Bag.MoveWeaponToStash(Tracker.ItemById(id)); } catch { } }));
                W();
            }
            return s;
        }
    }
}
