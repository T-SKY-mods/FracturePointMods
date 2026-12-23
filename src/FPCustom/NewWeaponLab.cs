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
    // 調査用（autotest -Dev -Scenario custsurvey23）。Update 23（build 27479962）で増えた武器（id 30〜37）の
    //   ・描画物の一覧（隠れている物も。範囲・頂点数・材質・動くメッシュか）
    //   ・ゲームのアタッチメントの枠（銃口・グリップ・サイト。照準点の位置）
    //   ・弾の出る所（PhysicalBulletSpawnPoint）・火の位置・銃口の先（横からの画で弾の高さの一番前）
    //   ・横（右・左）・上・前・後ろから撮った画（目盛り付き）：shots/new23_<id>_<向き>.png
    //   を書き出す。アタッチメントの位置（Fits・Optics・Grips・RifleStocks・AssetParts）を決める材料
    public static class NewWeaponLab
    {
        public static int[] Ids = { 30, 31, 32, 33, 34, 35, 36, 37 };

        public static void Register()
        {
            TestMode.ExternalScenarios["custsurvey23"] = Steps;
            TestMode.ExternalScenarios["cust23"] = FitSteps;   // 見た目の確認（FP_CUST23=30,36 で武器を選ぶ）
        }

        // ---- cust23：手に持った武器に部品を 1 つずつ付けて、横・上から撮り（shots/n23_<id>_<部品>_{side,zoom,top}.png）、構えた画面も撮る（n23_<id>_<部品>_ads.png）----
        static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
        static void ResetAll(int id) { foreach (var c in Catalog.RifleCats) Store.SetForTest(id, c, null); }

        static void LineShot(int id, string cfg)
        {
            var dw = Active(); var cam = Camera.main; var bh = Il2CppBallistics.BulletHandler.instance; if (dw == null || cam == null || bh == null) return;
            Refs.Fps.consumeAmmo = true; Refs.Fps.inSafeZone = false; var m = dw.SelectedMag; if (m != null && m.AmmoCount < 3) m.AmmoCount = m.MaxAmmoCount;
            var ct = cam.transform; Vector3 cp = ct.position, cf = ct.forward; var ci = Quaternion.Inverse(ct.rotation); var sp = Optics.Ballistic(dw.gameObject)?.PhysicalBulletSpawnPoint;
            string At(Vector3 p, Vector3 d) { var q = ci * (p - cp); var e = ci * d.normalized; return string.Join(" ", new[] { 15f, 50f, 100f }.Select(z => { var h = q + e * ((z - q.z) / e.z); return $"{z:0}m:({h.x * 100f:0.0},{h.y * 100f:0.0})cm"; })); }
            string ret = "-"; if (Optics.ReticleById.TryGetValue(id, out var rr) && cfg != "vanilla") { var q = ci * (dw.transform.TransformPoint(rr) - cp); ret = $"({Mathf.Atan2(q.x, q.z) * Mathf.Rad2Deg:0.00},{Mathf.Atan2(q.y, q.z) * Mathf.Rad2Deg:0.00})deg"; }
            var before = bh.Bullets.ToArray().Where(b => b != null).Select(b => b.Pointer).ToHashSet();
            var g = Quaternion.Inverse(Mount.Frame(id)); Main.Log($"[line] [{id}] {cfg} eye={V(g * dw.transform.InverseTransformPoint(cp))} look={V(g * dw.transform.InverseTransformDirection(cf))} mark={ret} muzzle-line {(sp == null ? "-" : At(sp.position, sp.forward))}");
            try { dw.OnFirePressed(); dw.OnFireReleased(); } catch (Exception e) { Main.Log("[line] fire " + e.Message); }
            var n = bh.Bullets.ToArray().Where(b => b != null && !before.Contains(b.Pointer)).ToList();
            Main.Log($"[line] [{id}] {cfg} bullets {n.Count} " + string.Join(" | ", n.Select(b => At(b.bulletPos, b.bulletDir))));
        }

        static List<(string, Action)> FitSteps()
        {
            var ids = (Environment.GetEnvironmentVariable("FP_CUST23") ?? "30,36,37").Split(',').Select(int.Parse).ToArray();
            var s = new List<(string, Action)> { ("setup", () => { var d = Path.Combine(Main.Dir, "shots"); Directory.CreateDirectory(d); foreach (var f in Directory.GetFiles(d, "n23_*.png")) File.Delete(f); }) };
            bool exportOnly = Environment.GetEnvironmentVariable("FP_CUST_EXPORT_ONLY") == "1";   // 書き出しだけ（撮影・構えなし。速い）
            foreach (var id0 in ids)
            {
                int id = id0;
                if (Tracker.ItemById(id) == null) continue;
                var cfgs = new List<(string Name, (Cat, string)[] Set)> { ("vanilla", new (Cat, string)[0]) };
                foreach (var c in Catalog.CatsFor(id))
                {
                    if (c == Cat.Mag) continue;
                    if (c == Cat.Sight && Sights.HasFactorySight(id) && Catalog.CanRemove(id, c)) cfgs.Add(("iron", new[] { (c, "") }));
                    // 最初から付いている部品（グリップ・銃口）を外した形
                    if (c != Cat.Sight && Catalog.For(id, c).Any(a => Catalog.IsFactory(a, id) && a.Look == null)) cfgs.Add(("no_" + c.ToString().ToLower(), new[] { (c, "") }));
                    foreach (var a in Catalog.For(id, c)) if (!Catalog.IsFactory(a, id) && a.Look == null) cfgs.Add((a.Id, new[] { (c, a.Id) }));
                }
                // FP_CUST23_ATT=bipod,laser：その部品の構成（と何も付けない形）だけ
                var onlyAtt = (Environment.GetEnvironmentVariable("FP_CUST23_ATT") ?? "").Split(',').Where(x => x.Length > 0).ToHashSet();
                if (onlyAtt.Count > 0) cfgs = cfgs.Where(x => x.Name == "vanilla" || onlyAtt.Contains(x.Name)).ToList();
                // PK-Prime：ストックと銃口・バイポッド無しの組み合わせ（同じ動くメッシュを削る）と、外して元に戻した形
                if (id == 30 && onlyAtt.Contains("stock_combo"))
                {
                    cfgs.Add(("stock_combo", new[] { (Cat.Stock, "stock_prs"), (Cat.Muzzle, "suppressor"), (Cat.Grip, "vertical_grip") }));
                    cfgs.Add(("vanilla_again", new (Cat, string)[0]));
                }
                Main.Log($"[n23] [{id}] {Tracker.NameOf(id)} cats={string.Join(",", Catalog.CatsFor(id))} configs={string.Join(",", cfgs.Select(x => x.Name))}");
                s.Add(($"add {id}", () =>
                {
                    ResetAll(id);
                    if (Tracker.Held.Any(h => h.Roll.WeaponId == id)) return;
                    bool small = Catalog.IsPistol(id);
                    var same = Tracker.Held.Where(h => Catalog.IsPistol(h.Roll.WeaponId) == small).ToList();
                    if (same.Count >= (small ? 1 : 2)) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(same[0].Roll.WeaponId));
                    Main.Log($"[n23] AddWeapon {id} -> {Tracker.Inv.AddWeapon(Tracker.ItemById(id))}");
                }));
                s.Add(("wait", () => { }));
                s.Add(($"equip {id}", () =>
                {
                    var pn = Tracker.ItemById(id).Weapon.gameObject.name;
                    var inst = Refs.Fps.InstantiatedWeapons;
                    for (int i = 0; i < inst.Count; i++)
                        if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); return; }
                    Main.Log($"[n23] {id} not in hands");
                }));
                s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                foreach (var cf in cfgs)
                {
                    var c = cf;
                    s.Add(($"set {id} {c.Name}", () => { ResetAll(id); foreach (var (cat, att) in c.Set) Store.SetForTest(id, cat, att); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { }));
                    if (exportOnly)
                    {
                        // 持ち替え・付け替えの途中だと銃の模型が出ていない：持っている物と銃の模型を確かめて、だめなら次の待ちでやり直す（3 回まで）
                        bool ok = false;
                        for (int t = 0; t < 4; t++)
                        {
                            int tt = t;
                            s.Add(($"export {id} {c.Name} try {tt}", () =>
                            {
                                if (ok) return;
                                var dw = Active(); var pn = Tracker.ItemById(id).Weapon.gameObject.name;
                                int shown = dw == null ? 0 : dw.GetComponentsInChildren<Renderer>(false).Count(r => r.enabled && r.TryCast<LineRenderer>() == null && r.TryCast<ParticleSystemRenderer>() == null);
                                if (dw == null || !dw.gameObject.name.Contains(pn) || shown < 2) { Main.Log($"[export] [{id}] {c.Name} not ready: held={dw?.gameObject.name} shown={shown}"); return; }
                                try { Export(id, c.Name, dw); ok = true; } catch (Exception e) { Main.Log($"[export] [{id}] {c.Name} failed: {e.Message}"); }
                            }));
                            if (t < 3) s.Add(("wait", () => { }));
                        }
                        continue;
                    }
                    s.Add(($"shot {id} {c.Name}", () => FitShot(id, c.Name)));
                    s.Add(("aim", () => { try { Active()?.OnAimPressed(); } catch (Exception e) { Main.Log("[n23] aim failed " + e.Message); } }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(($"ads {id} {c.Name}", () =>
                    {
                        ScreenCapture.CaptureScreenshot(Path.Combine(Main.Dir, "shots", $"n23_{id}_{c.Name}_ads.png"));
                        var dw = Active();
                        // 構えたカメラの位置・向き（Mount.YForward の武器は Canon の座標）。サイトの模様の位置（Optics.ReticleById）と比べる
                        if (dw != null && Camera.main is { } cm)
                        {
                            var fi = Quaternion.Inverse(Mount.Frame(id));
                            var cp = fi * dw.transform.InverseTransformPoint(cm.transform.position); var cf = fi * dw.transform.InverseTransformDirection(cm.transform.forward);
                            string ret = Optics.ReticleById.TryGetValue(id, out var rr) ? V(fi * rr) : "-";
                            Main.Log($"[n23] [{id}] {c.Name} cam={V(cp)} fwd={V(cf)} reticle={ret}");
                        }
                        Main.Log($"[n23] [{id}] {c.Name} ads: held={dw?.gameObject.name} lens={(dw?._screenLens == null ? "none" : dw._screenLens._active.ToString())} {Store.Describe(id)}");
                    }));
                    // FP_CUST23_SHOT=1：目の線と弾の線のずれ。1 発撃ち、出た直後の弾の位置・向きを画面の中央の線と比べる
                    if (Environment.GetEnvironmentVariable("FP_CUST23_SHOT") == "1")
                    {
                        for (int k = 0; k < 2; k++) { s.Add(($"line {id} {c.Name}", () => LineShot(id, c.Name))); s.Add(("wait", () => { })); }
                        if (c.Name == "vanilla" && id > 90000)
                        {
                            s.Add(("reload", () => { try { Active()?.OnAimReleased(); var m = Active()?.SelectedMag; if (m != null) m.AmmoCount = 0; Tracker.Inv.AddMag(id); foreach (var sm in Tracker.Inv.MagStored.ToArray()) if (sm != null && sm.Index == id) sm.AmmoCount = sm.MaxAmmoCount; Refs.Fps.OnReload(); } catch (Exception e) { Main.Log("[line] reload " + e.Message); } })); for (int k = 0; k < 5; k++) s.Add(("wait", () => { }));
                            s.Add(("aim", () => { try { Active()?.OnAimPressed(); } catch { } })); for (int k = 0; k < 3; k++) s.Add(("wait", () => { }));
                            s.Add(($"line {id} after a reload", () => { Main.Log($"[line] [{id}] rounds after the reload {Active()?.SelectedMag?.AmmoCount}"); LineShot(id, "after_reload"); })); s.Add(("wait", () => { }));
                        }
                    }
                    s.Add(("release", () => { try { Active()?.OnAimReleased(); } catch { } }));
                    s.Add(("wait", () => { }));
                }
                s.Add(($"cleanup {id}", () => { ResetAll(id); Tracker.ApplyAll(); }));
                s.Add(("wait", () => { }));
            }
            return s;
        }

        static void FitShot(int id, string cfg)
        {
            var dw = Active();
            if (dw == null || !dw.gameObject.name.Contains(Tracker.ItemById(id).Weapon.gameObject.name)) { Main.Log($"[n23] [{id}] {cfg}: not held ({dw?.gameObject.name})"); return; }
            try { Export(id, cfg, dw); } catch (Exception e) { Main.Log($"[export] [{id}] {cfg} failed: {e.Message}"); }
            // 左手首の位置（持ち方の確認。武器の根元の座標）
            {
                var root = dw.transform;
                string Bn(string n) { var t = Refs.Fps.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == n); return t == null ? "-" : V(root.InverseTransformPoint(t.position)); }
                Main.Log($"[n23] [{id}] {cfg} hand L={Bn("Left_Hand")} Lmid={Bn("Left_Middle")} R={Bn("Right_Hand")} grip={Store.Equipped(id, Cat.Grip)?.Id ?? "-"} cutBones={MuzzleCut.HiddenBonesForTest}");
                // 左手首とグリップの模型（上面の中心）の差（Canon の座標：右・上・前）。AK 型の持ち方は手首が上面の 8.5cm 下・前後はグリップの中心あたり
                var fi = Quaternion.Inverse(Mount.Frame(id));
                var lh = Refs.Fps.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "Left_Hand");
                var gm = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == Mount.Prefix + "vgrip" || x.name == Mount.Prefix + "agrip");
                if (lh != null && gm != null)
                {
                    var b = Lab.MeshBounds(gm, root);
                    Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f;
                    for (int k = 0; k < 8; k++)
                    {
                        var cpt = fi * (b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)));
                        mn = Vector3.Min(mn, cpt); mx = Vector3.Max(mx, cpt);
                    }
                    var top = new Vector3((mn.x + mx.x) / 2f, mx.y, (mn.z + mx.z) / 2f);
                    var hand = fi * root.InverseTransformPoint(lh.position);
                    Main.Log($"[n23] [{id}] {cfg} gripTop={V(top)} handCanon={V(hand)} hand-gripTop={V(hand - top)}");
                }
            }
            var go = SightLab.CloneStatic(dw.gameObject, out var holder);
            holder.SetActive(true);
            // 銃身が +Y の武器（Mount.YForward）：前＝+Z・上＝+Y の向き（Canon）に回した入れ物の中で撮る・測る（数値はその座標）
            var view = go;
            if (Mount.YForward.Contains(id))
            {
                view = new GameObject("FPR_canon");
                view.transform.SetParent(holder.transform, false);
                go.transform.SetParent(view.transform, false);
                go.transform.localRotation = Quaternion.Inverse(Mount.Frame(id));
            }
            try
            {
                Lab.HideNonMesh(go);
                if (cfg is "vanilla" or "no_grip")
                {
                    // 銃の下面の高さ（1cm ごと。グリップ・バイポッドの位置合わせ用）
                    var lo = SightLab.RenderSide(view, 0.45f, new Vector3(0f, -0.05f, 0.30f));
                    var sb = new StringBuilder();
                    for (float z = -0.10f; z <= 0.75f; z += 0.01f)
                    {
                        var col = lo.Tex.GetPixels(lo.PxOfZ(z), 0, 1, SightLab.H);
                        float y = float.NaN;
                        for (int py = Mathf.Max(0, lo.PyOfY(-0.30f)); py < SightLab.H; py++) if (!SightLab.IsBg(col[py])) { y = lo.YAt(py); break; }
                        sb.Append($" {z:F2}:{(float.IsNaN(y) ? "-" : y.ToString("F4"))}");
                    }
                    Main.Log($"[n23] [{id}] {cfg} LOW{sb}");
                    // 上面の高さ（サイトのレールの位置合わせ用）
                    sb.Clear();
                    for (float z = -0.10f; z <= 0.75f; z += 0.01f)
                    {
                        var col = lo.Tex.GetPixels(lo.PxOfZ(z), 0, 1, SightLab.H);
                        float y = float.NaN;
                        for (int py = Mathf.Min(SightLab.H - 1, lo.PyOfY(0.20f)); py >= 0; py--) if (!SightLab.IsBg(col[py])) { y = lo.YAt(py); break; }
                        sb.Append($" {z:F2}:{(float.IsNaN(y) ? "-" : y.ToString("F4"))}");
                    }
                    lo.Dispose();
                    Main.Log($"[n23] [{id}] {cfg} TOP{sb}");
                }
                var all = SightLab.VisibleBounds(view);
                var side = SightLab.RenderSide(view, Mathf.Max(all.extents.z / 2f, all.extents.y) * 1.1f, all.center);
                SightLab.SaveWithGrid(side, $"n23_{id}_{cfg}_side"); side.Dispose();
                // 付けた部品（FPC_）のまわりを拡大
                Bounds pb = default; bool any = false;
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith(Mount.Prefix) || t.parent == null || t.parent.name.StartsWith(Mount.Prefix)) continue;
                    var b = Lab.MeshBounds(t, view.transform);
                    if (b.size == Vector3.zero) continue;
                    if (!any) { pb = b; any = true; } else pb.Encapsulate(b);
                    Main.Log($"[n23] [{id}] {cfg} part {t.name} min={V(b.min)} max={V(b.max)}");
                }
                if (any)
                {
                    float h = Mathf.Max(pb.extents.z, pb.extents.y * 2f) * 1.6f + 0.02f;
                    var z = SightLab.RenderSide(view, h, pb.center);
                    SightLab.SaveWithGrid(z, $"n23_{id}_{cfg}_zoom"); z.Dispose();
                    var top = SightLab.RenderTop(view, h, pb.center);
                    SightLab.Save(top, $"n23_{id}_{cfg}_top"); UnityEngine.Object.Destroy(top);
                    var front = SightLab.RenderFront(view, h, pb.center);
                    SightLab.SaveWithGrid(front, $"n23_{id}_{cfg}_front"); front.Dispose();
                }
            }
            catch (Exception e) { Main.Log($"[n23] [{id}] {cfg} shot failed: {e}"); }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)> { ("setup", () => Directory.CreateDirectory(Path.Combine(Main.Dir, "shots"))) };
            foreach (var id0 in Ids)
            {
                int id = id0;
                s.Add(($"survey {id}", () => Survey(id)));
            }
            return s;
        }

        // ---- Unity で見るための書き出し（FP_CUST_EXPORT=<フォルダ> のときだけ）：手に持った武器・付けた部品・腕を、今の形のまま Canon の座標で OBJ に ----
        //   有料アセット（KkPack の模型）は形を書かず、箱（8 つの角）だけ。テクスチャは書かない。書き出した物は手元だけ（公開しない）
        static void Export(int id, string cfg, DemoWeapon dw)
        {
            var dir = Environment.GetEnvironmentVariable("FP_CUST_EXPORT");
            if (string.IsNullOrEmpty(dir)) return;
            dir = Path.Combine(dir, id.ToString()); Directory.CreateDirectory(dir);
            var root = dw.transform; var fi = Quaternion.Inverse(Mount.Frame(id));
            var obj = new StringBuilder(); var meta = new StringBuilder(); int vbase = 1, nParts = 0, nBoxes = 0, nExt = 0, nGroup = 0;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            void Emit(string group, Mesh m, Matrix4x4 toWorld)
            {
                var vs = m.vertices; obj.Append("g ").Append(group).Append('\n');
                foreach (var v in vs) { var c = fi * root.InverseTransformPoint(toWorld.MultiplyPoint3x4(v)); obj.Append(string.Format(inv, "v {0:F5} {1:F5} {2:F5}\n", c.x, c.y, c.z)); }
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    var t = m.GetTriangles(sm);
                    for (int k = 0; k + 2 < t.Length; k += 3) obj.Append("f ").Append(t[k] + vbase).Append(' ').Append(t[k + 1] + vbase).Append(' ').Append(t[k + 2] + vbase).Append('\n');
                }
                vbase += vs.Length;
            }
            void Box(string group, Bounds b, Matrix4x4 toWorld)
            {
                var m = new Mesh(); var vs = new Vector3[8];
                for (int k = 0; k < 8; k++) vs[k] = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                m.vertices = vs; m.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
                Emit(group, m, toWorld); nBoxes++;
            }
            string Clean(string n) => new string(n.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_').ToArray());
            // 銃そのものの形を置き換えた物（銃口・ストックを除いた形など）は銃として書く
            string[] body = { "cut_b", "bone_", "skin_", "tiled_", "cap_" };
            string PartOf(Transform t) { for (var x = t; x != null && x != root; x = x.parent) if (x.name.StartsWith(Mount.Prefix) && !body.Any(b => x.name.StartsWith(Mount.Prefix + b))) return x.name; return null; }
            // 武器と部品
            if (Environment.GetEnvironmentVariable("FP_CUST_EXPORT_DIAG") == "1")
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var q = r.TryCast<SkinnedMeshRenderer>(); var mesh = q != null ? q.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                    Main.Log($"[export] [{id}] {cfg} r '{SightLab.RelPath(r.transform, root)}' {r.GetType().Name} active={r.gameObject.activeInHierarchy} enabled={r.enabled} forceOff={r.forceRenderingOff} mesh={mesh?.name} readable={mesh?.isReadable} v={mesh?.vertexCount}");
                }
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r.TryCast<LineRenderer>() != null || r.TryCast<ParticleSystemRenderer>() != null || r.TryCast<TrailRenderer>() != null) continue;
                Mesh m = null; var toWorld = r.transform.localToWorldMatrix;
                var sk = r.TryCast<SkinnedMeshRenderer>();   // IL2CPP：is では型が分からないことがある（Renderer のまま）
                if (sk != null) { if (sk.sharedMesh == null) continue; if (sk.sharedMesh.isReadable) { m = new Mesh(); sk.BakeMesh(m, true); toWorld = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one); } else m = sk.sharedMesh; }
                else { var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; m = mf.sharedMesh; }
                var part = PartOf(r.transform);
                string group = (part != null ? "part_" + Clean(part.Substring(Mount.Prefix.Length)) + "__" : "gun__") + Clean(r.gameObject.name) + "_" + (nGroup++);
                var src = sk != null ? sk.sharedMesh : m;
                if (ModelLoader.IsRestricted(src)) { Box(group + "__box", m.bounds, toWorld); meta.AppendLine($"box {group}"); }
                else if (sk != null && !sk.sharedMesh.isReadable)
                {
                    // 読めない骨つきメッシュ：骨ごとの置き方（Canon）を書いて、後でゲームのデータファイルの bindpose・重みで形を作る
                    var bs = sk.bones; var sm = sk.sharedMesh;
                    var subs = string.Join(",", Enumerable.Range(0, sm.subMeshCount).Where(k => k < r.sharedMaterials.Length));
                    meta.Append($"extskin {group} {sm.vertexCount} {subs} {bs.Length} ");
                    for (int b = 0; b < bs.Length; b++)
                    {
                        var bm = bs[b] == null ? Matrix4x4.zero : Matrix4x4.Rotate(fi) * root.worldToLocalMatrix * bs[b].localToWorldMatrix;
                        for (int k = 0; k < 16; k++) meta.Append(bm[k / 4, k % 4].ToString("R", inv)).Append(' ');
                    }
                    meta.AppendLine(sm.name.Replace(' ', '\u00a0'));
                    nExt++; if (part != null) nParts++;
                }
                else if (!m.isReadable)
                {
                    // 読めないメッシュ（ゲームの物）：名前と置き方だけ書いて、後でゲームのデータファイルから読む（tools/fit_fill.py。ゲームのファイルは変えない）
                    var mm = Matrix4x4.Rotate(fi) * root.worldToLocalMatrix * toWorld;
                    var subs = string.Join(",", Enumerable.Range(0, m.subMeshCount).Where(k => k < r.sharedMaterials.Length));
                    meta.Append($"ext {group} {m.vertexCount} {subs} ");
                    for (int k = 0; k < 16; k++) meta.Append(mm[k / 4, k % 4].ToString("R", inv)).Append(' ');
                    meta.AppendLine(m.name.Replace(' ', '\u00a0'));
                    nExt++; if (part != null) nParts++;
                }
                else { Emit(group, m, toWorld); if (part != null) nParts++; }
            }
            // 腕（今の構えの形）：手の骨で動く物だけ（手袋・袖。頭・服・靴は書かない）
            foreach (var sk in Refs.Fps.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!sk.enabled || sk.sharedMesh == null || sk.transform.IsChildOf(root)) continue;
                var bones = sk.bones; bool arm = false;
                for (int k = 0; bones != null && k < bones.Length && !arm; k++) arm = bones[k] != null && (bones[k].name == "Left_Hand" || bones[k].name == "Right_Hand");
                if (!arm) continue;
                var m = new Mesh(); sk.BakeMesh(m, true);
                Emit("hand__" + Clean(sk.gameObject.name), m, sk.transform.localToWorldMatrix);
            }
            // 目安の点：照準点・弾の発射点・左手首
            var g = dw.scopeGroups; var ap = g != null && g.Count > 0 && g[0]?.attachments?.Count > 0 ? g[0].attachments[0]?.aimPoint : null;
            if (ap != null) meta.AppendLine("aim " + V(fi * root.InverseTransformPoint(ap.position)));
            var pap = g != null && g.Count > 1 && g[1]?.attachments?.Count > 0 ? g[1].attachments[0]?.aimPoint : null;
            if (pap != null) meta.AppendLine("point " + V(fi * root.InverseTransformPoint(pap.position)));
            var bsp = root.GetComponentInChildren<Il2CppBallistics.Weapon>(true)?.PhysicalBulletSpawnPoint;
            if (bsp != null) meta.AppendLine("bore " + V(fi * root.InverseTransformPoint(bsp.position)) + " dir " + V(fi * root.InverseTransformDirection(bsp.forward)));
            var lh = Refs.Fps.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "Left_Hand");
            if (lh != null) meta.AppendLine("lhand " + V(fi * root.InverseTransformPoint(lh.position)));
            meta.AppendLine("equipped " + Store.Describe(id));
            File.WriteAllText(Path.Combine(dir, cfg + ".obj"), obj.ToString());
            File.WriteAllText(Path.Combine(dir, cfg + ".txt"), meta.ToString());
            Main.Log($"[export] [{id}] {cfg}: {vbase - 1} vertices, parts {nParts}, boxes {nBoxes}, from game files {nExt}");
        }

        static string V(Vector3 v) => $"({v.x:F4},{v.y:F4},{v.z:F4})";

        static bool Shown(Transform t, Transform root)
        {
            for (; t != null; t = t.parent) { if (!t.gameObject.activeSelf) return false; if (t == root) break; }
            return true;
        }

        static void Survey(int id)
        {
            var wi = Tracker.ItemById(id);
            var prefab = wi?.Weapon?.gameObject;
            if (prefab == null) { Main.Log($"[new23] [{id}] no prefab"); return; }
            var sb = new StringBuilder();
            var root = prefab.transform;
            sb.AppendLine($"[new23] ===== [{id}] {wi.GetName()} type={wi.Type} prefab='{prefab.name}' ergo={wi.Ergonomic}");
            var dw = prefab.GetComponent<DemoWeapon>();
            var bw = prefab.GetComponentInChildren<Il2CppBallistics.Weapon>(true);
            if (dw != null)
            {
                sb.AppendLine($"[new23]   auto={dw.supportsAuto} burst={dw.supportsBurst} rpm={dw.fireRate} boltAction={TryGet(() => dw.boltAction.ToString())} reloadClip={dw.ReloadClip?.name} particlePos={(dw.FireParticlePosition != null ? V(root.InverseTransformPoint(dw.FireParticlePosition.position)) + " '" + SightLab.RelPath(dw.FireParticlePosition, root) + "'" : "-")}");
                Group(sb, "barrel", dw.barrelAttachments?.attachments, root);
                Group(sb, "grip", dw.gripAttachments?.attachments, root, dw.gripAttachments?._activeIndex ?? -1);
                var sg = dw.scopeGroups;
                for (int g = 0; sg != null && g < sg.Count; g++)
                {
                    var l = sg[g]?.attachments;
                    sb.AppendLine($"[new23]   scope{g}: {l?.Count ?? 0}");
                    for (int k = 0; l != null && k < l.Count; k++)
                    {
                        var a = l[k];
                        if (a == null) { sb.AppendLine($"[new23]     [{k}] null"); continue; }
                        var ap = a.aimPoint;
                        sb.AppendLine($"[new23]     [{k}] '{SightLab.RelPath(a.transform, root)}' shown={Shown(a.transform, root)} aim={(ap != null ? V(root.InverseTransformPoint(ap.position)) + " rot=" + V((Quaternion.Inverse(root.rotation) * ap.rotation).eulerAngles) : "-")}");
                    }
                }
            }
            if (bw != null)
            {
                var sp = bw.PhysicalBulletSpawnPoint;
                sb.AppendLine($"[new23]   ballistics dmg={bw.MuzzleDamage} pellets={bw.firePellets}/{bw.pelletCount} spawn={(sp != null ? V(root.InverseTransformPoint(sp.position)) + " fwd=" + V(root.InverseTransformDirection(sp.forward)) + " '" + SightLab.RelPath(sp, root) + "'" : "-")}");
            }
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                if (!SightLab.IsMesh(r)) continue;
                var b = SightLab.LocalBounds(r, root);
                var sk = r.TryCast<SkinnedMeshRenderer>();
                var mesh = sk != null ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                var mats = string.Join(",", r.sharedMaterials.Where(m => m != null).Select(m => m.name + (m.mainTexture != null ? ":" + m.mainTexture.name : "")));
                sb.AppendLine($"[new23]   mesh {(Shown(r.transform, root) && r.enabled ? "ON " : "off")} '{SightLab.RelPath(r.transform, root)}' {(sk != null ? $"SKIN bones={sk.bones.Length} root='{sk.rootBone?.name}'" : "MR")} verts={mesh?.vertexCount ?? -1} subs={mesh?.subMeshCount ?? 0} readable={mesh?.isReadable} min={V(b.min)} max={V(b.max)} mats=[{mats}]");
            }
            foreach (var m in Tracker.Inv.MagData.Mags) if (m != null && m.WeaponName == wi.GetName())
                    sb.AppendLine($"[new23]   mag '{m.GetName()}' size={m.MagSize} max={m.MaxAmmoCount} cal={m.Caliber}");
            Main.Log(sb.ToString());
            Shots(id, prefab, bw);
        }

        static string TryGet(Func<string> f) { try { return f(); } catch { return "?"; } }

        static void Group<T>(StringBuilder sb, string name, Il2CppSystem.Collections.Generic.List<T> l, Transform root, int active = -1) where T : Il2CppDemo.Scripts.Runtime.AttachmentSystem.BaseAttachment
        {
            if (l == null) { sb.AppendLine($"[new23]   {name}: -"); return; }
            sb.AppendLine($"[new23]   {name}: {l.Count} active={active}");
            for (int k = 0; k < l.Count; k++)
            {
                var a = l[k];
                if (a == null) { sb.AppendLine($"[new23]     [{k}] null"); continue; }
                bool inside = a.transform.IsChildOf(root);
                var pos = inside ? V(root.InverseTransformPoint(a.transform.position)) : "(outside the weapon)";
                var bounds = "";
                var mf = a.GetComponent<MeshFilter>();
                if (inside && mf?.sharedMesh != null) bounds = " mount=" + V(Lab.MeshBounds(a.transform, root).min) + ".." + V(Lab.MeshBounds(a.transform, root).max);
                sb.AppendLine($"[new23]     [{k}] '{(inside ? SightLab.RelPath(a.transform, root) : a.gameObject.name)}' shown={(inside && Shown(a.transform, root))} pos={pos}{bounds} layers={a.attachmentLayerSettings?.Count ?? 0} renderers=[{string.Join(",", a.GetComponentsInChildren<Renderer>(true).Select(r => r.name))}]");
            }
        }

        static void Shots(int id, GameObject prefab, Il2CppBallistics.Weapon pbw)
        {
            var go = SightLab.CloneStatic(prefab, out var holder);
            holder.SetActive(true);
            try
            {
                Lab.HideNonMesh(go);
                var all = SightLab.VisibleBounds(go);
                Main.Log($"[new23] [{id}] visible bounds min={V(all.min)} max={V(all.max)}");
                float half = Mathf.Max(all.extents.z / 2f, all.extents.y) * 1.1f;
                var side = SightLab.RenderSide(go, half, all.center);
                // 銃口の先：弾の出る高さの横の行で、一番前の描画
                if (pbw?.PhysicalBulletSpawnPoint is { } sp)
                {
                    var spl = prefab.transform.InverseTransformPoint(sp.position);
                    int py = side.PyOfY(spl.y);
                    float tip = float.NaN;
                    if (py >= 0 && py < SightLab.H)
                    {
                        var row = side.Tex.GetPixels(0, py, SightLab.W, 1);
                        for (int px = SightLab.W - 1; px >= 0; px--) if (!SightLab.IsBg(row[px])) { tip = side.ZAt(px); break; }
                    }
                    Main.Log($"[new23] [{id}] muzzle tip at bullet height y={spl.y:F4}: z={tip:F4} (spawn z={spl.z:F4})");
                    // 銃口のまわりの拡大（横・正面）
                    var ms = SightLab.RenderSide(go, 0.05f, new Vector3(0f, spl.y, (float.IsNaN(tip) ? spl.z : tip) - 0.04f));
                    SightLab.SaveWithGrid(ms, $"new23_{id:00}_muzzle"); ms.Dispose();
                    var mf = SightLab.RenderFront(go, 0.04f, new Vector3(0f, spl.y, 0f));
                    SightLab.SaveWithGrid(mf, $"new23_{id:00}_front"); mf.Dispose();
                }
                SightLab.SaveWithGrid(side, $"new23_{id:00}_right"); side.Dispose();
                var left = SightLab.RenderSide(go, half, all.center, true);
                SightLab.Save(left.Tex, $"new23_{id:00}_left"); left.Dispose();
                var top = SightLab.RenderTop(go, half, all.center);
                SightLab.Save(top, $"new23_{id:00}_top"); UnityEngine.Object.Destroy(top);
                var back = SightLab.RenderBack(go, Mathf.Max(all.extents.x, all.extents.y) * 1.2f, all.center);
                SightLab.Save(back, $"new23_{id:00}_back"); UnityEngine.Object.Destroy(back);
                // 下半分（グリップ・ハンドガードの下面）・上半分（レール）を大きく
                var up = SightLab.RenderSide(go, half / 2f, new Vector3(0f, all.max.y - half / 2f, all.center.z));
                SightLab.SaveWithGrid(up, $"new23_{id:00}_upper"); up.Dispose();
                var lo = SightLab.RenderSide(go, half / 2f, new Vector3(0f, all.min.y + half / 2f, all.center.z));
                SightLab.SaveWithGrid(lo, $"new23_{id:00}_lower"); lo.Dispose();
            }
            catch (Exception e) { Main.Log($"[new23] [{id}] shots failed: {e}"); }
            UnityEngine.Object.DestroyImmediate(holder);
        }
    }
}
