using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // アタッチメントの取り付けの測定（autotest -Dev -Scenario attaudit。docs/attach_fix.md）。
    //   武器ごと・アタッチメントごとに、プレハブの複製（動かない・地下）に 1 つだけ付けて測る（手に持たないので速い）。
    //   - 接合：付けた部品と、その下（台・武器）の面の距離を、薄い層ごとに撮った絵（高さの地図）から求める。
    //           seat ＝ 部品の面 − 支える面 の最小（正＝隙間、負＝めり込み）。描画の範囲（箱）ではなく見える面そのもの
    //   - 中心：銃身の軸（ゲームの弾の発射点の向き。位置は Fits.Muzzles の銃身の中心）を含む縦の面からの左右のずれ
    //   - 向き：付けた部品の前の向きと銃身の軸の角度
    //   - サイト：照準の模様の中心（光学中心）の左右のずれ・視線（サイトの前の向き）と銃身の角度・照準点（構えたカメラの位置）から見た模様のずれ（角度）
    //   ログ：[audit] R ... の 1 行 ＝ 1 組。tools/attachment_audit.py が表にする
    public static class AttachAudit
    {
        static void L(string s) => Main.Log("[audit] " + s);
        static string _tag;
        static string Tag => _tag ?? Environment.GetEnvironmentVariable("FP_AUDIT_TAG") ?? "now";
        static string ShotDir => Path.Combine(Main.Dir, "shots");
        // 絵を撮る武器（Update 23 の新武器と、ユーザー指摘の ER-15S・Tactic R-15）
        static readonly HashSet<int> ShotIds = new() { 15, 21, 30, 31, 32, 33, 34, 35, 36, 37 };
        const int PartLayer = 31;

        public static void Register()
        {
            TestMode.ExternalScenarios["attaudit"] = Steps;
            TestMode.ExternalScenarios["attrepeat"] = RepeatSteps;
            TestMode.ExternalScenarios["mountsec"] = SecSteps;   // サイトの台座とレールの断面（全武器）
            // 1 回の起動でまとめて：複製での測定＋構えの確認（新武器と ER-15S・R-15 の全サイト）
            TestMode.ExternalScenarios["attall"] = () => { var s = Steps(); s.AddRange(AdsLab.Steps(new HashSet<int> { 15, 21, 30, 32, 33, 34, 35, 36, 37 })); return s; };
            // 修正後：同じ起動で修正前（FitTable を止める）と修正後を測り、構え・付け外し 10 回・保存と読み込み
            TestMode.ExternalScenarios["attfinal"] = () =>
            {
                var s = new List<(string, Action)> { ("before on", () => { _tag = "before"; FitTable.ForceOff = true; }) };
                s.AddRange(Steps());
                s.Add(("after on", () => { _tag = "after"; FitTable.ForceOff = false; }));
                s.AddRange(Steps());
                s.AddRange(AdsLab.Steps(new HashSet<int> { 15, 21, 30, 32, 33, 34, 35, 36, 37 }));
                s.AddRange(RepeatSteps());
                // 動き（撃つ・構え・リロード・走る・持ち替え）を、新武器の全アタッチメントで（AnimLab の付け方）。連続画像も撮る
                s.Add(("frames on", () => AnimLab.Frames = true));
                s.AddRange(AnimLab.Steps(new HashSet<int> { 30, 31, 32, 33, 34, 35, 36, 37 }));
                return s;
            };
        }

        // サイトだけ（短い確認用）
        internal static List<(string, Action)> CatShotSteps(int[] ids, Cat cat)
        {
            var s = new List<(string, Action)> { ("setup", () => Directory.CreateDirectory(ShotDir)) };
            foreach (var id0 in ids)
            {
                int id = id0;
                foreach (var a in Catalog.For(id, cat))
                {
                    if (a == null || Catalog.IsFactory(a, id) || Catalog.ShowsFactory(a, id)) continue;
                    var att = a;
                    s.Add(($"audit {id} {att.Id}", () => { try { Audit(id, cat, att); } catch (Exception e) { L($"[{id}] {att.Id} failed: {e}"); } }));
                }
            }
            return s;
        }
        internal static List<(string, Action)> SightShotSteps(int[] ids)
        {
            var s = new List<(string, Action)> { ("setup", () => Directory.CreateDirectory(ShotDir)) };
            foreach (var id0 in ids)
            {
                int id = id0;
                foreach (var a in Catalog.For(id, Cat.Sight))
                {
                    if (a == null || Catalog.IsFactory(a, id) || Catalog.ShowsFactory(a, id)) continue;
                    var att = a;
                    s.Add(($"audit {id} {att.Id}", () => { try { Audit(id, Cat.Sight, att); } catch (Exception e) { L($"[{id}] {att.Id} failed: {e}"); } }));
                }
            }
            return s;
        }
        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            s.Add(("setup", () => Directory.CreateDirectory(ShotDir)));
            var only = Environment.GetEnvironmentVariable("FP_AUDIT_IDS");
            foreach (var wi in Tracker.Inv.WeaponData.Weapons.ToArray())
            {
                if (!Catalog.Eligible(wi)) continue;
                int id = wi.Id;
                if (only != null && !only.Split(',').Contains(id.ToString())) continue;
                s.Add(($"bore {id}", () => LogBore(id)));
                foreach (var cat in Catalog.CatsFor(id))
                {
                    if (cat == Cat.Mag) continue;
                    foreach (var a in Catalog.For(id, cat))
                    {
                        if (a == null || Catalog.IsFactory(a, id) || Catalog.ShowsFactory(a, id)) continue;   // 最初から付いている部品はゲームのまま（測る対象外）
                        var att = a; var c = cat;
                        s.Add(($"audit {id} {att.Id}", () => { try { Audit(id, c, att); } catch (Exception e) { L($"[{id}] {att.Id} failed: {e}"); } }));
                    }
                }
            }
            s.Add(("done", () => L("done")));
            return s;
        }

        // ---------- 銃身の軸（Canon。Mount.YForward の武器は前＝銃身・上＝-Z の座標） ----------
        public struct BoreLine { public Vector3 P, D; public bool Ok; public string Src; }
        static readonly Dictionary<int, BoreLine> _bore = new();
        public static BoreLine Bore(int id)
        {
            if (_bore.TryGetValue(id, out var c)) return c;
            var prefab = Tracker.ItemById(id)?.Weapon?.gameObject;
            var sp = prefab != null ? Optics.Ballistic(prefab)?.PhysicalBulletSpawnPoint : null;
            if (sp == null) return new BoreLine();
            var fi = Quaternion.Inverse(Mount.Frame(id));
            var p = fi * prefab.transform.InverseTransformPoint(sp.position);
            // 向き：弾の発射点の向きには照準の補正（ゼロイン、上へ約 0.6°）が入っているので使わない。銃身の形から測る（MeasureBore）。測れなければ Canon の前
            if (Fits.Muzzles.TryGetValue(id, out var m)) p = new Vector3(m.X, m.Axis, m.Tip);
            return new BoreLine { P = p, D = Vector3.forward, Ok = true, Src = "canon" };
        }
        // 銃身の軸を含む縦の面から点までの左右の距離（右が正）
        static float Lateral(BoreLine b, Vector3 c)
        {
            var right = Vector3.Cross(Vector3.up, b.D).normalized;
            return Vector3.Dot(c - b.P, right);
        }
        static float AngleTo(BoreLine b, Vector3 dir, bool either = false)
        {
            float a = Vector3.Angle(b.D, dir);
            return either ? Mathf.Min(a, 180f - a) : a;
        }

        static void LogBore(int id)
        {
            try { MeasureBore(id); } catch (Exception e) { L($"[{id}] bore measure failed: {e.Message}"); }
            var b = Bore(id);
            var prefab = Tracker.ItemById(id).Weapon.gameObject;
            var fi = Quaternion.Inverse(Mount.Frame(id));
            var ap = prefab.GetComponent<DemoWeapon>()?.scopeGroups is { Count: > 0 } g && g[0]?.attachments?.Count > 0 ? g[0].attachments[0]?.aimPoint : null;
            string aim = "-";
            if (ap != null)
            {
                var f = fi * prefab.transform.InverseTransformDirection(ap.forward);
                aim = $"aimFwd={V(f)} angBore(+)={AngleTo(b, f):F3} angBore(-)={AngleTo(b, -f):F3}";
            }
            L($"B id={id} name={Tracker.NameOf(id)} P={V(b.P)} D={V(b.D)} src={b.Src} angCanon={Vector3.Angle(b.D, Vector3.forward):F3} {aim}");
        }

        static string V(Vector3 v) => $"({v.x:F4},{v.y:F4},{v.z:F4})";

        // ---------- 1 組を測る ----------
        static void Audit(int id, Cat cat, Att att)
        {
            var prefab = Tracker.ItemById(id).Weapon.gameObject;
            var holder = new GameObject("FPC_auditHolder"); holder.SetActive(false);
            holder.transform.position = SightLab.Origin + new Vector3(0f, -50f, 0f);
            GameObject go = null;
            try
            {
                go = UnityEngine.Object.Instantiate(prefab, holder.transform, false);
                go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
                Store.Override = new Dictionary<Cat, Att> { [cat] = att };
                try { Mount.Apply(go, prefab, id); } finally { Store.Override = null; }
                var root = go.transform;
                var fq = Mount.Frame(id); var fi = Quaternion.Inverse(fq);
                // 照準点（構えたカメラの位置）。動く部品を消す前に
                var dw = go.GetComponent<DemoWeapon>();
                var ap = dw?.scopeGroups is { Count: > 0 } g && g[0]?.attachments?.Count > 0 ? g[0].attachments[0]?.aimPoint : null;
                Vector3? apC = ap != null ? fi * root.InverseTransformPoint(ap.position) : null;
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(mb);
                foreach (var an in go.GetComponentsInChildren<Animator>(true)) UnityEngine.Object.DestroyImmediate(an);
                Lab.HideNonMesh(go);
                holder.SetActive(true);

                var b = Bore(id);
                var all = go.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && SightLab.IsMesh(r)).ToList();
                bool Under(Renderer r, Func<string, bool> name) { for (var t = r.transform; t != null && t != root; t = t.parent) if (t.name.StartsWith(Mount.Prefix) && name(t.name.Substring(Mount.Prefix.Length))) return true; return false; }
                Func<string, bool> partName = cat switch
                {
                    Cat.Sight => n => n.StartsWith("optic_"),
                    Cat.Grip => n => n == "vgrip" || n == "agrip" || n == "bipod",
                    Cat.Stock => n => n == RifleStocks.Name || n == "stock",
                    Cat.SideRail => n => n == "laser",
                    _ => n => n == att.Id || n == "arbrake" || n == "akbrake" || n == "psup",
                };
                Func<string, bool> mountName = cat switch
                {
                    Cat.Sight => n => n == "riser" || n == "rail" || (n != "sight" && !n.StartsWith("optic_") && false),
                    Cat.Grip => n => n == "guard" || n == "rail" || n == "block",
                    _ => n => false,
                };
                var part = all.Where(r => Under(r, partName)).ToList();
                // サイトの台（Spot.Parts のレール：FPC_sight の直下で、サイトの外）
                var sightParts = cat == Cat.Sight ? all.Where(r => !Under(r, partName) && Under(r, n => n == "sight")).ToList() : new List<Renderer>();
                var mount = all.Where(r => !part.Contains(r) && (Under(r, mountName) || sightParts.Contains(r))).ToList();
                var weapon = all.Where(r => !part.Contains(r) && !mount.Contains(r)).ToList();
                if (part.Count == 0) { L($"R id={id} cat={cat} att={att.Id} tag={Tag} nopart=1"); return; }

                var fr = root.rotation * fq;
                var pb = CanonBounds(part, root, fr);
                Vector3 n = cat switch
                {
                    Cat.Sight => Vector3.up,
                    Cat.Grip => Vector3.down,
                    Cat.Stock => Vector3.back,
                    Cat.SideRail => att.Pistol ? Vector3.down : Vector3.right,
                    _ => Vector3.forward,
                };
                var support = new List<Renderer>(weapon); support.AddRange(mount);
                // 絵はゲームの材質のまま撮る（測るときは両面・単色にする）
                if (ShotIds.Contains(id)) Shots(root, fr, part, pb, n, $"aud_{Tag}_{id:00}_{att.Id}");
                CullOff(go);
                // 帯：レールの中央（銃身の軸の左右 ±4mm）。横のレールのレーザーは部品の高さの中央 ±25%
                Vector3 bandAxis = Vector3.right; float bandC = Lateral0(b, pb.center.z), bandH = 0.004f;
                if (cat == Cat.SideRail && !att.Pistol) { bandAxis = Vector3.up; bandC = pb.center.y; bandH = pb.size.y * 0.25f; }
                if (cat == Cat.Muzzle) bandH = 0f;
                var ct = Contact(root, fr, part, support, n, pb, bandAxis, bandC, bandH);
                var extra = "";
                // 台（ライザー・グリップ用のレール）と武器の接合
                if (mount.Count > 0)
                {
                    var mb2 = CanonBounds(mount, root, fr);
                    var cm = Contact(root, fr, mount, weapon, n, mb2, Vector3.right, Lateral0(b, mb2.center.z), 0.004f);
                    extra += $" mseat={cm.seat * 1000f:F2} mseatAll={cm.seatAll * 1000f:F2} mover={cm.overlap} mlat={Lateral(b, mb2.center) * 1000f:F2}";
                }
                // 中心・向き
                string cen;
                var partRoot = FindRoot(root, partName);
                var fwd = partRoot != null ? fi * root.InverseTransformDirection(partRoot.forward) : Vector3.forward;
                if (cat == Cat.Sight && Optics.ReticleById.TryGetValue(id, out var retRoot))
                {
                    var ret = fi * retRoot;
                    var sightT = FindRoot(root, nn => nn == "sight");
                    var sdir = sightT != null ? fi * root.InverseTransformDirection(sightT.forward) : fwd;
                    var sup = sightT != null ? fi * root.InverseTransformDirection(sightT.up) : Vector3.up;
                    float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.up, sdir), Vector3.ProjectOnPlane(sup, sdir), sdir);
                    // 構えたカメラ（照準点）から模様の中心を見た向きと、サイトの視線の角度（度）。0 ＝ 模様が画面の真ん中
                    string ads = "-";
                    if (apC is Vector3 a0)
                    {
                        var toRet = ret - a0;
                        float adsAng = Vector3.Angle(toRet, sdir);
                        float adsBore = Vector3.Angle(toRet, b.D);
                        ads = $"{adsAng:F4} adsBore={adsBore:F4} eye={V(a0)}";
                    }
                    cen = $"lat={Lateral(b, ret) * 1000f:F2} ang={AngleTo(b, sdir):F3} roll={roll:F2} ret={V(ret)} adsAng={ads}";
                }
                else if (cat == Cat.Muzzle)
                {
                    // 銃口の部品：前後に 2 か所の断面の中心から軸を求め、銃身の軸とのずれ・角度を出す
                    var savedL = new Dictionary<Renderer, int>();
                    foreach (var r in part) { savedL[r] = r.gameObject.layer; r.gameObject.layer = PartLayer; }
                    (float radial, float ang, int n, Vector3 off) ax;
                    try { ax = MuzzleAxis(root, fr, pb, b); } finally { foreach (var kv in savedL) if (kv.Key != null) kv.Key.gameObject.layer = kv.Value; }
                    cen = $"lat={Lateral(b, pb.center) * 1000f:F2} radial={ax.radial * 1000f:F2} offx={ax.off.x * 1000f:F2} offy={ax.off.y * 1000f:F2} ang={ax.ang:F3} axN={ax.n} rootAng={AngleTo(b, fwd, true):F3}";
                }
                else if (cat == Cat.SideRail)
                {
                    var beam = LaserDir(go, fi, root);
                    cen = $"lat={Lateral(b, pb.center) * 1000f:F2} ang={AngleTo(b, fwd, true):F3} beamAng={(beam is Vector3 bd ? AngleTo(b, bd).ToString("F3") : "-")}";
                }
                else
                {
                    // 左右：部品の原点（ストックは取り付け面の中心）と描画の範囲の中心（左右非対称の模型は参考）
                    var rp = partRoot != null ? fi * root.InverseTransformPoint(partRoot.position) : pb.center;
                    cen = $"lat={Lateral(b, rp) * 1000f:F2} boundsLat={Lateral(b, pb.center) * 1000f:F2} ang={AngleTo(b, fwd, true):F3}";
                }
                L($"R id={id} cat={cat} att={att.Id} tag={Tag} seat={ct.seat * 1000f:F2} seatAll={ct.seatAll * 1000f:F2} claw={ct.claw * 1000f:F2} over={ct.overlap} band={ct.band} at={V(ct.at)} {cen}{extra} pmin={V(pb.min)} pmax={V(pb.max)}");
            }
            finally { Store.Override = null; holder.SetActive(false); UnityEngine.Object.DestroyImmediate(holder); FreeMade(); }
        }
        // 銃身の軸の、前後の位置 z での左右（Canon の x）
        static float Lateral0(BoreLine b, float z) => b.P.x + b.D.x / Mathf.Max(0.01f, b.D.z) * (z - b.P.z);

        static Transform FindRoot(Transform root, Func<string, bool> name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith(Mount.Prefix) && name(t.name.Substring(Mount.Prefix.Length))) return t;
            return null;
        }

        static Vector3? LaserDir(GameObject go, Quaternion fi, Transform root)
        {
            var l = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == Mount.Prefix + "laser");
            var lr = l?.GetComponentsInChildren<LineRenderer>(true).FirstOrDefault();
            if (lr == null || lr.positionCount < 2) return null;
            var p0 = lr.GetPosition(0); var p1 = lr.GetPosition(lr.positionCount - 1);
            if (!lr.useWorldSpace) { p0 = lr.transform.TransformPoint(p0); p1 = lr.transform.TransformPoint(p1); }
            return (fi * root.InverseTransformDirection(p1 - p0)).normalized;
        }

        // 描画物の範囲（Canon）。箱の 8 隅を写す
        static Bounds CanonBounds(List<Renderer> rs, Transform root, Quaternion fr)
        {
            var lo = Vector3.one * 99f; var hi = -lo;
            foreach (var r in rs)
            {
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = Quaternion.Inverse(fr) * (new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z) - root.position);
                    lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c);
                }
            }
            var bb = new Bounds(); bb.SetMinMax(lo, hi); return bb;
        }

        // ---------- 台座とレールの断面：FP_SEC_ATT（既定 ace_sight,sr20_scope）× 全武器。1 組 1 枚（断面 3 か所・後ろ斜め・横） ----------
        static List<(string, Action)> SecSteps()
        {
            var s = new List<(string, Action)> { ("setup", () => Directory.CreateDirectory(ShotDir)) };
            var only = Environment.GetEnvironmentVariable("FP_SEC_IDS")?.Split(',');
            foreach (var wi in Tracker.Inv.WeaponData.Weapons.ToArray())
            {
                if (!Catalog.Eligible(wi)) continue;
                int id = wi.Id; if (only != null && !only.Contains(id.ToString())) continue;
                foreach (var an in (Environment.GetEnvironmentVariable("FP_SEC_ATT") ?? "ace_sight,sr20_scope").Split(','))
                {
                    var a = Catalog.For(id, Cat.Sight).Find(x => x != null && x.Id == an); if (a == null) continue;
                    s.Add(($"sec {id} {an}", () => { try { Section(id, a); } catch (Exception e) { L($"[{id}] {a.Id} failed: {e}"); } }));
                }
            }
            s.Add(("done", () => L("sec done")));
            return s;
        }
        static Material Flat(Color c) { var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); m.SetFloat("_Cull", 0f); m.SetColor("_BaseColor", c); return m; }
        static void Section(int id, Att att)
        {
            var prefab = Tracker.ItemById(id).Weapon.gameObject;
            var holder = new GameObject("FPC_secHolder"); holder.SetActive(false); holder.transform.position = SightLab.Origin + new Vector3(0f, -50f, 0f);
            GameObject camGo = null, lightGo = null; RenderTexture rt = null; Texture2D tex = null; var mats = new List<Material>();
            try
            {
                var go = UnityEngine.Object.Instantiate(prefab, holder.transform, false);
                go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
                Store.Override = new Dictionary<Cat, Att> { [Cat.Sight] = att };
                try { Mount.Apply(go, prefab, id); } finally { Store.Override = null; }
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(mb);
                foreach (var an in go.GetComponentsInChildren<Animator>(true)) UnityEngine.Object.DestroyImmediate(an);
                Lab.HideNonMesh(go); holder.SetActive(true);
                var root = go.transform; var fr = root.rotation * Mount.Frame(id);
                var all = go.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && SightLab.IsMesh(r)).ToList();
                var sightT = FindRoot(root, n => n.StartsWith("optic_")); var mountT = FindRoot(root, n => n == "sight");
                bool factory = sightT == null; if (factory) sightT = root.Find(Optics.Get(att)?.Path ?? "-");
                if (sightT == null) { L($"S id={id} att={att.Id} nopart"); return; }
                var part = all.Where(r => r.transform.IsChildOf(sightT)).ToList();
                var mount = all.Where(r => !part.Contains(r) && mountT != null && r.transform.IsChildOf(mountT)).ToList();
                var foot = part.Where(r => r.name.Contains("Mount") || r.name.StartsWith("Cube.001")).ToList(); if (foot.Count == 0) foot = part;
                var fb = CanonBounds(foot, root, fr); var pb = CanonBounds(part, root, fr);
                const int N = 520; rt = new RenderTexture(N, N, 24); tex = new Texture2D(N * 5, N, TextureFormat.RGB24, false);
                camGo = new GameObject("FPC_secCam"); var c = camGo.AddComponent<Camera>(); c.enabled = false; c.orthographic = true; c.targetTexture = rt; c.clearFlags = CameraClearFlags.SolidColor;
                lightGo = new GameObject("FPC_secLight"); var lt = lightGo.AddComponent<Light>(); lt.type = LightType.Directional; lt.intensity = 2f;
                c.cullingMask = 0; foreach (var r in all) c.cullingMask |= 1 << r.gameObject.layer;
                void Snap(int k, Vector3 ctr, Vector3 dir, Vector3 up, float half, float near, float far, Color bg)
                {
                    camGo.transform.position = root.position + fr * (ctr - dir * 1f); camGo.transform.rotation = Quaternion.LookRotation(fr * dir, fr * up);
                    lightGo.transform.rotation = Quaternion.LookRotation(fr * (dir - up * 0.6f + Vector3.right * 0.3f), fr * up);
                    c.orthographicSize = half; c.nearClipPlane = near; c.farClipPlane = far; c.backgroundColor = bg; c.Render();
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, N, N), N * k, 0); RenderTexture.active = null;
                }
                var sky = new Color(0.55f, 0.6f, 0.65f);
                var fc = new Vector3(pb.center.x, fb.min.y + 0.006f, fb.center.z);
                Snap(3, fc, new Vector3(-0.55f, -0.35f, 1f).normalized, Vector3.up, 0.040f, 0.2f, 2f, sky);
                Snap(4, fc, Vector3.left, Vector3.up, Mathf.Max(0.03f, fb.extents.z * 1.25f), 0.2f, 2f, sky);
                var mw = Flat(Color.white); var mg = Flat(Color.green); var mr = Flat(Color.red); mats.Add(mw); mats.Add(mg); mats.Add(mr);
                foreach (var r in all) { var m = part.Contains(r) ? mg : mount.Contains(r) ? mr : mw; var arr = new Material[Math.Max(1, r.sharedMaterials.Length)]; for (int i = 0; i < arr.Length; i++) arr[i] = m; r.sharedMaterials = arr; }
                // 塗られた所＝中身：手前を切った後に見える「裏の面」。表の面は黒い複製で隠す
                foreach (var m in mats) m.SetFloat("_Cull", 1f);
                var mk = Flat(new Color(0.1f, 0.1f, 0.12f)); mk.SetFloat("_Cull", 2f); mats.Add(mk);
                var dup = UnityEngine.Object.Instantiate(go, holder.transform, false);
                foreach (var r in dup.GetComponentsInChildren<Renderer>(false)) { var arr = new Material[Math.Max(1, r.sharedMaterials.Length)]; for (int i = 0; i < arr.Length; i++) arr[i] = mk; r.sharedMaterials = arr; }
                for (int k = 0; k < 3; k++) { var q = fc; q.z = Mathf.Lerp(fb.min.z, fb.max.z, 0.2f + 0.3f * k); Snap(k, q, Vector3.forward, Vector3.up, 0.025f, 1f, 1.4f, new Color(0.1f, 0.1f, 0.12f)); }
                tex.Apply(); File.WriteAllBytes(Path.Combine(ShotDir, $"sec_{id:00}_{att.Id}.png"), ImageConversion.EncodeToPNG(tex));
                L($"S id={id} att={att.Id} factory={factory} foot={V(fb.min)}{V(fb.max)} part={V(pb.min)}{V(pb.max)} centre=({fc.x:F5},{fc.y:F5}) ret={(Optics.ReticleById.TryGetValue(id, out var rr) ? V(Quaternion.Inverse(Mount.Frame(id)) * rr) : "-")}");
            }
            finally
            {
                Store.Override = null; holder.SetActive(false); UnityEngine.Object.DestroyImmediate(holder);
                foreach (var m in mats) UnityEngine.Object.Destroy(m); if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
                if (tex != null) UnityEngine.Object.Destroy(tex); if (camGo != null) UnityEngine.Object.Destroy(camGo); if (lightGo != null) UnityEngine.Object.Destroy(lightGo);
            }
        }

        // ---------- 高さの地図での接合 ----------
        public struct ContactResult { public float seat, seatAll, claw; public int overlap, band; public float level; public Vector3 at; }
        static RenderTexture _rt; static Texture2D _tex;

        // n：部品が支える面のどちら側にあるか（Canon）。部品の面（n と逆向きのいちばん端）と支える面（n 向きのいちばん端）の差の最小
        static ContactResult Contact(Transform root, Quaternion fr, List<Renderer> part, List<Renderer> support, Vector3 n, Bounds pb, Vector3 bandAxis, float bandCenter, float bandHalf)
        {
            var res = new ContactResult { seat = float.NaN, seatAll = float.NaN, claw = float.NaN };
            if (support.Count == 0) return res;
            // 地図の 2 軸（u 右・v 上）
            Vector3 u, v;
            if (Mathf.Abs(n.y) > 0.5f) { u = Vector3.right; v = Vector3.forward; }
            else if (Mathf.Abs(n.z) > 0.5f) { u = Vector3.right; v = Vector3.up; }
            else { u = Vector3.forward; v = Vector3.up; }
            float Dot(Vector3 a, Vector3 b2) => Vector3.Dot(a, b2);
            // 部品の範囲（u・v）と、n の向きの部品の端
            float u0 = 9, u1 = -9, v0 = 9, v1 = -9, c = 9;
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3((i & 1) == 0 ? pb.min.x : pb.max.x, (i & 2) == 0 ? pb.min.y : pb.max.y, (i & 4) == 0 ? pb.min.z : pb.max.z);
                u0 = Mathf.Min(u0, Dot(p, u)); u1 = Mathf.Max(u1, Dot(p, u)); v0 = Mathf.Min(v0, Dot(p, v)); v1 = Mathf.Max(v1, Dot(p, v)); c = Mathf.Min(c, Dot(p, n));
            }
            u0 -= 0.002f; u1 += 0.002f; v0 -= 0.002f; v1 += 0.002f;
            float su = u1 - u0, sv = v1 - v0;
            float px = Mathf.Max(0.0004f, Mathf.Max(su / 160f, sv / 320f));
            int W = Mathf.Clamp(Mathf.CeilToInt(su / px), 8, 160), H = Mathf.Clamp(Mathf.CeilToInt(sv / px), 8, 320);
            const float range = 0.010f, step = 0.0002f;
            int steps = Mathf.RoundToInt(2f * range / step);
            var mid = u * ((u0 + u1) / 2f) + v * ((v0 + v1) / 2f);

            // 部品の層を分ける
            var saved = new Dictionary<Renderer, int>();
            foreach (var r in part) { saved[r] = r.gameObject.layer; r.gameObject.layer = PartLayer; }
            int supMask = 0; foreach (var r in support) if (r.gameObject.layer != PartLayer) supMask |= 1 << r.gameObject.layer;
            var camGo = new GameObject("FPC_auditCam"); var cam = camGo.AddComponent<Camera>();
            cam.enabled = false; cam.orthographic = true; cam.orthographicSize = sv / 2f; cam.aspect = su / sv;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1f, 0f, 1f, 1f);
            if (_rt == null || _rt.width != W || _rt.height != H)
            {
                if (_rt != null) { _rt.Release(); UnityEngine.Object.Destroy(_rt); }
                if (_tex != null) UnityEngine.Object.Destroy(_tex);
                _rt = new RenderTexture(W, H, 24); _tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            }
            cam.targetTexture = _rt;
            var sTop = new float[W * H]; var pBot = new float[W * H];
            for (int i = 0; i < sTop.Length; i++) { sTop[i] = float.NaN; pBot[i] = float.NaN; }
            Vector3 World(Vector3 canon) => root.position + fr * canon;
            try
            {
                // 支える面：n の側から見下ろす。見える範囲 [t, 上] に面があれば塗られる → いちばん高い t が面の高さ
                cam.cullingMask = supMask;
                cam.transform.position = World(mid + n * (c + 0.5f));
                cam.transform.rotation = Quaternion.LookRotation(fr * -n, fr * v);
                cam.nearClipPlane = 0.001f;
                for (int k = 0; k <= steps; k++)
                {
                    float t = c + range - k * step;
                    cam.farClipPlane = (c + 0.5f) - t;
                    Grab(cam, W, H, (x, y) => { int i = y * W + x; if (float.IsNaN(sTop[i])) sTop[i] = t; });
                }
                // 部品の面：反対側から見上げる。見える範囲 [下, t] に面があれば塗られる → いちばん低い t が面の高さ（左右は鏡）
                cam.cullingMask = 1 << PartLayer;
                cam.transform.position = World(mid + n * (c - 0.5f));
                cam.transform.rotation = Quaternion.LookRotation(fr * n, fr * v);
                for (int k = 0; k <= steps; k++)
                {
                    float t = c - range + k * step;
                    cam.farClipPlane = t - (c - 0.5f);
                    Grab(cam, W, H, (x, y) => { int i = y * W + (W - 1 - x); if (float.IsNaN(pBot[i])) pBot[i] = t; });
                }
            }
            finally
            {
                foreach (var kv in saved) if (kv.Key != null) kv.Key.gameObject.layer = kv.Value;
                cam.targetTexture = null; UnityEngine.Object.Destroy(camGo);
            }
            // 帯（レールの中央・取り付け面の中央）の中と外に分ける。帯の外は爪・挟む金具（レールの横に回り込むのが正しい形）
            var camRight = Vector3.Cross(v, -n);
            bool mirror = Vector3.Dot(camRight, u) < 0f;
            Vector3 PixC(int i) { int x = i % W, y = i / W; float fx = (x + 0.5f) / W - 0.5f; if (mirror) fx = -fx; return mid + u * fx * su + v * ((y + 0.5f) / H - 0.5f) * sv; }
            float best = float.PositiveInfinity, all = float.PositiveInfinity, claw = float.PositiveInfinity; int over = 0, inBand = 0, bi = -1;
            for (int i = 0; i < sTop.Length; i++)
            {
                if (float.IsNaN(sTop[i]) || float.IsNaN(pBot[i])) continue;
                over++;
                float d = pBot[i] - sTop[i];
                all = Mathf.Min(all, d);
                bool band = bandHalf <= 0f || Mathf.Abs(Vector3.Dot(PixC(i), bandAxis) - bandCenter) <= bandHalf;
                if (band) { inBand++; if (d < best) { best = d; bi = i; } }
                else claw = Mathf.Min(claw, d);
            }
            res.overlap = over; res.band = inBand;
            if (over > 0) res.seatAll = all;
            if (!float.IsPositiveInfinity(claw)) res.claw = claw;
            if (bi >= 0) { res.seat = best; res.level = sTop[bi]; res.at = PixC(bi) + n * sTop[bi]; }
            return res;
        }

        static void Grab(Camera cam, int W, int H, Action<int, int> hit)
        {
            cam.Render();
            RenderTexture.active = cam.targetTexture;
            _tex.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
            RenderTexture.active = null;
            var a = _tex.GetPixels32(); var px = new Color32[a.Length]; a.AsSpan().CopyTo(px);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var p = px[y * W + x];
                    if (p.r > 240 && p.g < 15 && p.b > 240) continue;
                    hit(x, y);
                }
        }

        // ---------- 測るための描き方：両面・単色（裏の面や開いた形も写す）。複製にだけ使う ----------
        static Material _flat;
        static readonly List<Material> _made = new();
        static void CullOff(GameObject go)
        {
            if (_flat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh != null) { _flat = new Material(sh) { hideFlags = HideFlags.DontUnloadUnusedAsset }; _flat.SetFloat("_Cull", 0f); _flat.SetColor("_BaseColor", Color.gray); }
                L($"flat shader {(sh != null ? "URP/Unlit" : "missing: keep materials, _Cull=0")}");
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (_flat != null) { var n = r.sharedMaterials.Length; var arr = new Material[Math.Max(1, n)]; for (int i = 0; i < arr.Length; i++) arr[i] = _flat; r.sharedMaterials = arr; }
                else foreach (var m in r.materials) { if (m != null && m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); _made.Add(m); }
            }
        }
        static void FreeMade() { foreach (var m in _made) if (m != null) UnityEngine.Object.Destroy(m); _made.Clear(); }

        // 正射影の影絵（塗られた画素）。カメラは center + dir の側から -dir を見る。画素 (x, y) → Canon は ToC
        sealed class Mask
        {
            public bool[] M; public int N; public Vector3 C, R, U; public float Half;
            public bool At(int x, int y) => M[y * N + x];
            public Vector3 ToC(float x, float y) => C + R * ((x + 0.5f) / N - 0.5f) * 2f * Half + U * ((y + 0.5f) / N - 0.5f) * 2f * Half;
            public int Px(Vector3 c, bool alongR) { float d = Vector3.Dot(c - C, alongR ? R : U); return Mathf.FloorToInt((d / (2f * Half) + 0.5f) * N); }
        }
        static Mask Silhouette(Transform root, Quaternion fr, int mask, Vector3 centerC, Vector3 dirC, Vector3 upC, float half, int N)
        {
            var camGo = new GameObject("FPC_auditMask"); var cam = camGo.AddComponent<Camera>();
            cam.enabled = false; cam.orthographic = true; cam.orthographicSize = half; cam.aspect = 1f; cam.cullingMask = mask;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1f, 0f, 1f, 1f);
            cam.nearClipPlane = 0.01f; cam.farClipPlane = 2f;
            cam.transform.position = root.position + fr * (centerC + dirC * 1f);
            cam.transform.rotation = Quaternion.LookRotation(fr * -dirC, fr * upC);
            if (_rt == null || _rt.width != N || _rt.height != N)
            {
                if (_rt != null) { _rt.Release(); UnityEngine.Object.Destroy(_rt); }
                if (_tex != null) UnityEngine.Object.Destroy(_tex);
                _rt = new RenderTexture(N, N, 24); _tex = new Texture2D(N, N, TextureFormat.RGB24, false);
            }
            cam.targetTexture = _rt;
            var m = new Mask { M = new bool[N * N], N = N, C = centerC, R = Vector3.Cross(upC, -dirC), U = upC, Half = half };
            try { Grab(cam, N, N, (x, y) => m.M[y * N + x] = true); }
            finally { cam.targetTexture = null; UnityEngine.Object.Destroy(camGo); }
            return m;
        }
        // 影絵の 1 列（along＝列の向きの軸が R か U か）で、hint に近い塗られた区間の中心と幅
        static (float center, float width, bool ok) RunAt(Mask m, int line, bool lineAlongR, float hint, float maxDist)
        {
            // lineAlongR = true：x を固定して y 方向に区間を探す
            int N = m.N; float best = float.MaxValue; float bc = 0, bw = 0; bool ok = false;
            int start = -1;
            for (int k = 0; k <= N; k++)
            {
                bool on = k < N && (lineAlongR ? m.At(line, k) : m.At(k, line));
                if (on && start < 0) start = k;
                if (!on && start >= 0)
                {
                    float lo = ((start) / (float)N - 0.5f) * 2f * m.Half, hi = ((k) / (float)N - 0.5f) * 2f * m.Half;
                    float c = (lo + hi) / 2f; float d = hint < lo ? lo - hint : hint > hi ? hint - hi : 0f;
                    if (d < best && d <= maxDist) { best = d; bc = c; bw = hi - lo; ok = true; }
                    start = -1;
                }
            }
            return (bc, bw, ok);
        }
        static (float a, float b, int n) Fit(List<(float z, float v)> pts)
        {
            int n = pts.Count; if (n < 2) return (0, 0, n);
            float sz = 0, sv = 0, szz = 0, szv = 0;
            foreach (var (z, v) in pts) { sz += z; sv += v; szz += z * z; szv += z * v; }
            float den = n * szz - sz * sz; if (Mathf.Abs(den) < 1e-12f) return (sv / n, 0, n);
            float b = (n * szv - sz * sv) / den; return ((sv - b * sz) / n, b, n);
        }

        // 銃身の軸を形から測る：銃口の手前（Tip-60mm〜Tip-3mm）を横と上から影絵にし、銃身の太さの区間の中心を直線に合わせる
        static void MeasureBore(int id)
        {
            if (!Fits.Muzzles.TryGetValue(id, out var mz)) { var b0 = Bore(id); b0.Src = "spawn+canon"; _bore[id] = b0; return; }
            float barrel = Fits.Barrel.TryGetValue(id, out var bd) ? bd : 0.016f;
            var prefab = Tracker.ItemById(id).Weapon.gameObject;
            var holder = new GameObject("FPC_auditBore"); holder.SetActive(false); holder.transform.position = SightLab.Origin + new Vector3(0f, -60f, 0f);
            try
            {
                var go = UnityEngine.Object.Instantiate(prefab, holder.transform, false);
                go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
                Store.Override = new Dictionary<Cat, Att>();
                try { Mount.Apply(go, prefab, id); } finally { Store.Override = null; }
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(mb);
                foreach (var an in go.GetComponentsInChildren<Animator>(true)) UnityEngine.Object.DestroyImmediate(an);
                Lab.HideNonMesh(go); CullOff(go);
                holder.SetActive(true);
                var root = go.transform; var fr = root.rotation * Mount.Frame(id);
                int mask = 0; foreach (var r in go.GetComponentsInChildren<Renderer>(false)) mask |= 1 << r.gameObject.layer;
                var c = new Vector3(mz.X, mz.Axis, mz.Tip - 0.03f);
                const int N = 800; const float half = 0.04f;
                var side = Silhouette(root, fr, mask, c, Vector3.right, Vector3.up, half, N);    // R = +Z、U = +Y
                var top = Silhouette(root, fr, mask, c, Vector3.up, Vector3.forward, half, N);   // R = cross(Z, -Y) = +X、U = +Z
                var ys = new List<(float, float)>(); var xs = new List<(float, float)>();
                for (float z = mz.Tip - 0.060f; z <= mz.Tip - 0.003f; z += 0.0005f)
                {
                    int col = side.Px(new Vector3(0, 0, z), true);
                    if (col >= 0 && col < N) { var r1 = RunAt(side, col, true, mz.Axis - c.y, 0.002f); if (r1.ok && Mathf.Abs(r1.width - barrel) < barrel * 0.45f) ys.Add((z, c.y + r1.center)); }
                    int row = top.Px(new Vector3(0, 0, z), false);
                    if (row >= 0 && row < N) { var r2 = RunAt(top, row, false, mz.X - c.x, 0.002f); if (r2.ok && Mathf.Abs(r2.width - barrel) < barrel * 0.45f) xs.Add((z, c.x + r2.center)); }
                }
                var fy = Fit(ys); var fx = Fit(xs);
                var b = Bore(id);
                float Rms(List<(float z, float v)> pts, (float a, float b, int n) fit) { if (pts.Count == 0) return 9f; float e = 0; foreach (var (z, v) in pts) { float r = v - (fit.a + fit.b * z); e += r * r; } return Mathf.Sqrt(e / pts.Count); }
                float ry = Rms(ys, fy), rx = Rms(xs, fx);
                // 銃身の見える区間が十分（各 25 列＝12.5mm 以上）で、まっすぐ（ずれの二乗平均 0.15mm 以下）のときだけ使う
                if (fy.n >= 25 && fx.n >= 25 && ry < 0.00015f && rx < 0.00015f)
                {
                    var d = new Vector3(fx.b, fy.b, 1f).normalized;
                    if (Vector3.Angle(d, Vector3.forward) < 1f)
                    {
                        // 基準は Canon の +Z（銃身の先の点 Fits.Muzzles を通る）。形から測った軸は確かめ用に記録だけする（docs/DECISIONS.md D7）
                        var sp = new Vector3(fx.a + fx.b * mz.Tip, fy.a + fy.b * mz.Tip, mz.Tip);
                        b.Src = $"canon; shape(n={fy.n}/{fx.n}) P={V(sp)} ang={Vector3.Angle(d, Vector3.forward):F3} dx={(sp.x - b.P.x) * 1000f:F2}mm dy={(sp.y - b.P.y) * 1000f:F2}mm";
                    }
                    else b.Src = $"shape-rejected({Vector3.Angle(d, Vector3.forward):F2})";
                }
                else b.Src = $"shape-few({fy.n}/{fx.n} rms {ry * 1000f:F2}/{rx * 1000f:F2})";
                _bore[id] = b;
            }
            finally { Store.Override = null; holder.SetActive(false); UnityEngine.Object.DestroyImmediate(holder); FreeMade(); }
        }

        // 銃口の部品の軸：横と上からの影絵で、部品の長さの 10〜90% の各列の区間の中心を直線に合わせる
        static (float radial, float ang, int n, Vector3 off) MuzzleAxis(Transform root, Quaternion fr, Bounds pb, BoreLine b)
        {
            float half = Mathf.Max(pb.size.z, Mathf.Max(pb.size.x, pb.size.y)) * 0.6f + 0.002f; const int N = 600;
            var side = Silhouette(root, fr, 1 << PartLayer, pb.center, Vector3.right, Vector3.up, half, N);
            var top = Silhouette(root, fr, 1 << PartLayer, pb.center, Vector3.up, Vector3.forward, half, N);
            var ys = new List<(float, float)>(); var xs = new List<(float, float)>();
            for (float f = 0.1f; f <= 0.9f; f += 0.02f)
            {
                float z = Mathf.Lerp(pb.min.z, pb.max.z, f);
                int col = side.Px(new Vector3(0, 0, z), true);
                if (col >= 0 && col < N) { var r1 = RunAt(side, col, true, 0f, 0.5f); if (r1.ok) ys.Add((z, pb.center.y + r1.center)); }
                int row = top.Px(new Vector3(0, 0, z), false);
                if (row >= 0 && row < N) { var r2 = RunAt(top, row, false, 0f, 0.5f); if (r2.ok) xs.Add((z, pb.center.x + r2.center)); }
            }
            var fy = Fit(ys); var fx = Fit(xs);
            if (fy.n < 5 || fx.n < 5) return (float.NaN, float.NaN, Math.Min(fy.n, fx.n), Vector3.zero);
            float zm = pb.center.z;
            var pm = new Vector3(fx.a + fx.b * zm, fy.a + fy.b * zm, zm);
            var off = pm - b.P; off -= b.D * Vector3.Dot(off, b.D);
            var d = new Vector3(fx.b, fy.b, 1f).normalized;
            return (off.magnitude, AngleTo(b, d, true), Math.Min(fy.n, fx.n), off);
        }

        // ---------- 絵：真横・真上・後ろ・接合部の拡大 ----------
        static void Shots(Transform root, Quaternion fr, List<Renderer> part, Bounds pb, Vector3 n, string name)
        {
            float size = Mathf.Max(pb.size.z, Mathf.Max(pb.size.x, pb.size.y)) * 0.8f + 0.015f;
            Ortho(root, fr, pb.center, Vector3.right, Vector3.up, size, name + "_side.png");
            Ortho(root, fr, pb.center, Vector3.up, Vector3.forward, size, name + "_top.png");
            Ortho(root, fr, pb.center, Vector3.back, Vector3.up, Mathf.Max(pb.size.x, pb.size.y) * 0.8f + 0.015f, name + "_rear.png");
            // 接合部：部品の、支える面の側の端の中心（サイトは底面・ストックは前の面…）
            var at = pb.center - Vector3.Scale(n, pb.extents);
            // 接合部の拡大：n に垂直な向きから（上下の接合は横から、前後の接合も横から、左右の接合は後ろから）
            var dir = Mathf.Abs(n.x) > 0.5f ? Vector3.back : Vector3.right;
            Ortho(root, fr, at, dir, Mathf.Abs(n.y) > 0.5f || Mathf.Abs(n.x) > 0.5f ? Vector3.up : Vector3.up, 0.012f, name + "_joint.png");
            // 接合部の断面（前から・接触点で切る）
            if (Mathf.Abs(n.y) > 0.5f) Ortho(root, fr, at, Vector3.forward, Vector3.up, 0.012f, name + "_cut.png", 2f);
        }

        static void Ortho(Transform root, Quaternion fr, Vector3 centerC, Vector3 dirC, Vector3 upC, float size, string file, float near = 1.5f)
        {
            try
            {
                var camGo = new GameObject("FPC_auditShot"); var c = camGo.AddComponent<Camera>(); c.enabled = false;
                var lightGo = new GameObject("FPC_auditLight"); var lt = lightGo.AddComponent<Light>(); lt.type = LightType.Directional; lt.intensity = 2f;
                var center = root.position + fr * centerC; var dir = fr * dirC; var up = fr * upC;
                camGo.transform.position = center + dir * 2f;
                camGo.transform.rotation = Quaternion.LookRotation(-dir, up);
                lightGo.transform.rotation = Quaternion.LookRotation(-dir - up * 0.5f, up);
                c.orthographic = true; c.orthographicSize = size; c.nearClipPlane = near; c.farClipPlane = 3f;
                c.cullingMask = 0; foreach (var r in root.GetComponentsInChildren<Renderer>(false)) c.cullingMask |= 1 << r.gameObject.layer;
                c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
                var rt = new RenderTexture(600, 600, 24); c.targetTexture = rt; c.Render();
                RenderTexture.active = rt; var tex = new Texture2D(600, 600, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 600, 600), 0, 0); tex.Apply(); RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(ShotDir, file), ImageConversion.EncodeToPNG(tex));
                c.targetTexture = null; rt.Release(); UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(tex); UnityEngine.Object.Destroy(camGo); UnityEngine.Object.Destroy(lightGo);
            }
            catch (Exception e) { L("shot failed " + e.Message); }
        }

        // ---------- 付け外し 10 回・保存と読み込み（手に持った武器） ----------
        static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
        static void Check(string what, bool ok) => Main.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");

        static Dictionary<string, Matrix4x4> Snapshot()
        {
            var d = new Dictionary<string, Matrix4x4>();
            var dw = Active(); if (dw == null) return d;
            var root = dw.transform;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith(Mount.Prefix))
                {
                    var k = SightLab.RelPath(t, root);
                    if (!d.ContainsKey(k)) d[k] = root.worldToLocalMatrix * t.localToWorldMatrix;
                }
            return d;
        }
        static float Diff(Dictionary<string, Matrix4x4> a, Dictionary<string, Matrix4x4> b)
        {
            if (a.Count != b.Count) return 99f;
            float m = 0f;
            foreach (var kv in a)
            {
                if (!b.TryGetValue(kv.Key, out var o)) return 99f;
                m = Mathf.Max(m, ((Vector3)(kv.Value.GetColumn(3) - o.GetColumn(3))).magnitude);
                m = Mathf.Max(m, Quaternion.Angle(kv.Value.rotation, o.rotation) * 0.001f);   // 1° = 1mm として合わせて見る
            }
            return m;
        }

        static List<(string, Action)> RepeatSteps()
        {
            var s = new List<(string, Action)>();
            var sets = new (int id, (Cat, string)[] set)[]
            {
                (32, new[] { (Cat.Sight, "sr20_scope"), (Cat.Stock, "stock_prs"), (Cat.Muzzle, "flash_hider"), (Cat.SideRail, "laser") }),
                (36, new[] { (Cat.Sight, "holo"), (Cat.Grip, "angled_grip"), (Cat.Stock, "stock_mcx"), (Cat.SideRail, "laser_green") }),
                (21, new[] { (Cat.Sight, "sr20_scope"), (Cat.Stock, "stock_sba3") }),
                (35, new[] { (Cat.Sight, "holo"), (Cat.Grip, "bipod"), (Cat.Muzzle, "suppressor") }),
            };
            foreach (var (id0, set0) in sets)
            {
                int id = id0; var set = set0.Where(x => Catalog.Get(x.Item2) is { } a && Catalog.For(id, x.Item1).Contains(a)).ToArray();
                Dictionary<string, Matrix4x4> first = null; float worst = 0f;
                s.Add(($"add {id}", () =>
                {
                    foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null);
                    if (!Tracker.Held.Any(h => h.Roll.WeaponId == id))
                    {
                        while (Tracker.Held.Count >= 3) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First(h => h.Roll.WeaponId != id).Roll.WeaponId));
                        Tracker.Inv.AddWeapon(Tracker.ItemById(id));
                    }
                    L($"repeat [{id}] set={string.Join(",", set.Select(x => x.Item2))}");
                }));
                s.Add(("wait", () => { }));
                s.Add(($"equip {id}", () =>
                {
                    var pn = Tracker.ItemById(id).Weapon.gameObject.name; var inst = Refs.Fps.InstantiatedWeapons;
                    for (int i = 0; i < inst.Count; i++) if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); return; }
                }));
                for (int w = 0; w < 4; w++) s.Add(("wait", () => { }));
                for (int k = 0; k < 10; k++)
                {
                    int kk = k;
                    s.Add(($"attach {id} #{kk}", () => { foreach (var (c, a) in set) Store.SetForTest(id, c, a); Tracker.ApplyAll(); }));
                    s.Add(($"snap {id} #{kk}", () =>
                    {
                        var snap = Snapshot();
                        if (first == null) { first = snap; L($"repeat [{id}] parts={snap.Count}"); }
                        else worst = Mathf.Max(worst, Diff(first, snap));
                    }));
                    s.Add(($"detach {id} #{kk}", () => { foreach (var (c, _) in set) Store.SetForTest(id, c, ""); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { }));
                }
                s.Add(($"repeat result {id}", () => { L($"repeat [{id}] worst={worst * 1000f:F3}mm"); Check($"[{id}] attach/detach x10 same place", first != null && first.Count > 0 && worst < 0.0001f); }));
                // 保存と読み込み：付けた状態を保存 → 覚えを消して読み込み直す → 同じ部品・同じ位置
                s.Add(($"save {id}", () => { foreach (var (c, a) in set) Store.SetForTest(id, c, a); Store.SaveForTest(); Tracker.ApplyAll(); }));
                s.Add(("wait", () => { }));
                Dictionary<string, Matrix4x4> saved = null; string desc = null;
                s.Add(($"snap saved {id}", () => { saved = Snapshot(); desc = Store.Describe(id); foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, ""); Tracker.ApplyAll(); }));
                s.Add(("wait", () => { }));
                s.Add(($"load {id}", () => { Store.Load(); Tracker.ApplyAll(); }));
                s.Add(("wait", () => { }));
                s.Add(($"check load {id}", () =>
                {
                    var now = Snapshot(); var d2 = Store.Describe(id);
                    L($"repeat [{id}] saved='{desc}' loaded='{d2}' diff={Diff(saved, now) * 1000f:F3}mm");
                    Check($"[{id}] save/load keeps attachments", d2 == desc && saved.Count > 0 && Diff(saved, now) < 0.0001f);
                }));
                s.Add(($"cleanup {id}", () => { foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null); Store.SaveForTest(); Tracker.ApplyAll(); try { Refs.Bag.MoveWeaponToStash(Tracker.ItemById(id)); } catch { } }));
                s.Add(("wait", () => { }));
            }
            return s;
        }
    }
}
