using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // 下調べ（autotest -Dev -Scenario probe23b、2026-12-19）：
    //   新しい画面のレンズ（ScreenSpaceLens・bl_ScopePro）を使うサイト（M16 Tactical の ACOG・SR-20S の Burris・PD-90 の ROMEO1）の作り、
    //   照準の拡大（aimFovZoom・スコープのカメラの画角）を、腰だめと構えで調べる
    public static class Probe23
    {
        static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
        static string V(Vector3 v) => $"({v.x:F4},{v.y:F4},{v.z:F4})";
        static void L(string s) => Main.Log("[probe23] " + s);

        public static void Register() { TestMode.ExternalScenarios["probe23b"] = Steps; TestMode.ExternalScenarios["custscope23"] = Scopes; TestMode.ExternalScenarios["lens23"] = LensSteps; TestMode.ExternalScenarios["joint23"] = JointSteps; }

        static List<(string, Action)> JointSteps()
        {
            var s = new List<(string, Action)>();
            void W(int n = 1) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
            s.Add(("setup", () => System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Main.Dir, "shots"))));
            s.Add(("add 32", () => { ResetAll(32); Add(32); Tracker.ApplyAll(); })); W(1);
            s.Add(("equip 32", () => Equip(32))); W(3);
            foreach (var st in new[] { "none", "stock_prs", "stock_mcx", "stock_sba3", "stock_moe" })
            {
                string st2 = st;
                s.Add(($"stock {st2}", () => { ResetAll(32); if (st2 != "none") Store.SetForTest(32, Cat.Stock, st2); Tracker.ApplyAll(); })); W(2);
                s.Add(($"joint {st2}", () => Joint(32, st2)));
                s.Add(($"prev {st2}", () => { Preview.Render(32); Preview.Save(System.IO.Path.Combine(Main.Dir, "shots", $"joint23_prev32_{st2}.png")); }));
            }
            s.Add(("cleanup", () => { ResetAll(32); Tracker.ApplyAll(); try { Refs.Bag.MoveWeaponToStash(Tracker.ItemById(32)); } catch { } })); W(1);
            return s;
        }

        // ---------- 2026-12-19 デバッグプレイ 2 回目の指摘の再現 ----------
        //   ・ほかの武器で Burris を付け外し・構えたあと、SR-20S・M16 Tactical の最初からのスコープのレンズが消えるか
        //   ・M16 Tactical のバーティカルグリップの所の描画物（重なり）
        //   ・SR-20S にフラッシュハイダーを付けたときの見本の範囲（拡大されて見える）
        //   ・MP-9C・PP-41 の銃身の中心（弾の出る所の位置・向き）と照準点の傾き
        static List<(string, Action)> LensSteps()
        {
            var s = new List<(string, Action)>();
            string shots = System.IO.Path.Combine(Main.Dir, "shots");
            void W(int n = 1) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
            void Aim() { s.Add(("aim", () => { try { Active()?.OnAimPressed(); } catch { } })); W(2); }
            void Release() { s.Add(("release", () => { try { Active()?.OnAimReleased(); } catch { } })); W(1); }
            void Shot(string name) => s.Add(($"shot {name}", () => { ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shots, $"lens23_{name}.png")); LogLens(name); }));
            void Setup(int id, params (Cat c, string a)[] cfg) => s.Add(($"set {id}", () => { ResetAll(id); foreach (var (c, a) in cfg) Store.SetForTest(id, c, a); Tracker.ApplyAll(); }));
            void AddEquip(int id)
            {
                s.Add(($"add {id}", () => { Add(id); Tracker.ApplyAll(); })); W(1);
                s.Add(($"equip {id}", () => Equip(id))); W(2);
                s.Add(($"ensure {id}", () => { var pn = Tracker.ItemById(id).Weapon.gameObject.name; if (Active()?.gameObject.name.Replace("(Clone)", "").Trim() != pn) { Main.Log($"[lens23] equip retry {id}"); Equip(id); } })); W(2);
                s.Add(($"check {id}", () => Main.Log($"[lens23] held {id}: {Active()?.gameObject.name}")));
            }
            void Stash(int id) { s.Add(($"stash {id}", () => { try { Refs.Bag.MoveWeaponToStash(Tracker.ItemById(id)); } catch { } })); W(1); }
            s.Add(("setup", () => System.IO.Directory.CreateDirectory(shots)));
            void Scope36(string tag) { Shot($"36_hip{tag}"); Aim(); Shot($"36_ads{tag}"); Release(); }
            void Scope35(string tag) { Shot($"35_hip{tag}"); Aim(); Shot($"35_ads{tag}"); Release(); }
            // 1) 最初：SR-20S・M16 Tactical（ユーザーの装着のまま）
            Setup(35, (Cat.Muzzle, "muzzle_brake"), (Cat.Grip, "bipod"), (Cat.SideRail, "laser"));
            AddEquip(35); Scope35("_a");
            Setup(36, (Cat.Muzzle, "flash_hider"));
            AddEquip(36); Scope36("_a");
            s.Add(("grip 36", () => Under(36, -0.02f, 0.0f, 0.30f)));
            Stash(35); Stash(36);
            // 2) ほかの武器で Burris を付けて構える → ホロに替える → Burris に戻して構える
            Setup(0, (Cat.Sight, "sr20_scope"));
            AddEquip(0);
            Aim(); Shot("00_burris_a"); Release();
            Setup(0, (Cat.Sight, "holo")); W(1); Aim(); Release();
            Setup(0, (Cat.Sight, "sr20_scope")); W(1); Aim(); Shot("00_burris_b"); Release();
            Stash(0);
            // 3) もう一度 SR-20S・M16 Tactical。M16 Tactical はグリップ・サイトを付け替えて戻す
            AddEquip(35); Scope35("_b"); Stash(35);
            AddEquip(36); Scope36("_b");
            Setup(36, (Cat.Muzzle, "flash_hider"), (Cat.Sight, "holo")); W(1); Aim(); Release();
            Setup(36, (Cat.Muzzle, "flash_hider"), (Cat.Grip, "angled_grip")); W(1);
            Setup(36, (Cat.Muzzle, "flash_hider")); W(1);
            Scope36("_c");
            s.Add(("grip 36 after", () => Under(36, -0.02f, 0.0f, 0.30f)));
            Stash(36);
            // 3) 見本の範囲
            foreach (var mz in new[] { "muzzle_brake", "flash_hider" })
            {
                string m = mz;
                s.Add(($"preview 35 {m}", () => { Store.SetForTest(35, Cat.Muzzle, m); Preview.LogForTest = true; Preview.Render(35); Preview.LogForTest = false; Preview.Save(System.IO.Path.Combine(shots, $"lens23_prev35_{m}.png")); }));
            }
            s.Add(("preview 32", () => { ResetAll(32); Store.SetForTest(32, Cat.Stock, "stock_prs"); Store.SetForTest(32, Cat.Sight, "sr20_scope"); Preview.Render(32); Preview.Save(System.IO.Path.Combine(shots, "lens23_prev32.png")); ResetAll(32); }));
            s.Add(("preview 33", () => { ResetAll(33); Store.SetForTest(33, Cat.Sight, "holo"); Preview.Render(33); Preview.Save(System.IO.Path.Combine(shots, "lens23_prev33.png")); ResetAll(33); }));
            s.Add(("preview 36", () => { Preview.LogForTest = true; Preview.Render(36); Preview.LogForTest = false; Preview.Save(System.IO.Path.Combine(shots, "lens23_prev36.png")); }));
            // 4) MP-9C・PP-41 の銃身
            foreach (var id0 in new[] { 32, 33 })
            {
                int id = id0;
                Setup(id, (Cat.Sight, "holo"));
                AddEquip(id);
                s.Add(($"bore {id}", () => Bore(id))); Shot($"{id}_holo_hip");
                Aim(); s.Add(($"bore ads {id}", () => Bore(id))); Shot($"{id}_holo_ads"); Release();
                Stash(id);
            }
            // 5) MP-9C のストックの付け根（横・上からの近写し）
            Setup(32); AddEquip(32);
            foreach (var st in new[] { "none", "stock_prs", "stock_mcx" })
            {
                string st2 = st;
                s.Add(($"stock {st2}", () => { ResetAll(32); if (st2 != "none") Store.SetForTest(32, Cat.Stock, st2); Tracker.ApplyAll(); })); W(2);
                s.Add(($"joint {st2}", () => Joint(32, st2)));
            }
            Stash(32);
            foreach (var id in new[] { 0, 30, 35, 36, 32, 33 }) { int i2 = id; s.Add(($"cleanup {i2}", () => { ResetAll(i2); Tracker.ApplyAll(); try { Refs.Bag.MoveWeaponToStash(Tracker.ItemById(i2)); } catch { } })); }
            W(1);
            return s;
        }

        static void Joint(int id, string tag)
        {
            var dw = Active(); if (dw == null) return;
            var root = dw.transform; var fr = root.rotation * Mount.Frame(id);
            // 機関部の後ろの端あたり（ストックの付く所）。ストックの付く位置（RifleStocks の At）を中心に
            var at = RifleStocks.Fits.TryGetValue(id, out var f) ? f.At : Vector3.zero;
            var center = root.TransformPoint(Mount.Frame(id) * at) + fr * Vector3.forward * 0.06f;
            Rig(root, center, fr * Vector3.right, fr * Vector3.up, 0.09f, $"joint_{id:00}_{tag}_side.png");
            Rig(root, center, fr * Vector3.up, fr * Vector3.forward, 0.09f, $"joint_{id:00}_{tag}_top.png");
            Rig(root, center, fr * -Vector3.right, fr * Vector3.up, 0.09f, $"joint_{id:00}_{tag}_left.png");
            var c2 = root.TransformPoint(Mount.Frame(id) * at) + fr * Vector3.forward * 0.03f;
            Rig(root, c2, fr * Vector3.right, fr * Vector3.up, 0.035f, $"joint_{id:00}_{tag}_close.png");
            Main.Log($"[lens23] joint {id} {tag}: at(root)={at.ToString("F4")} at(canon)={at.ToString("F4")}");
            // 付け根の前後 10cm にある描画物の範囲（Canon・武器の根元から）。機関部の後ろの面とストックの前の面の隙間を測る
            var atC = at;   // RifleStocks.Fits の At は Canon（Mount.Reframe で武器の根元へ）
            var toC = Matrix4x4.Rotate(Quaternion.Inverse(fr)) * Matrix4x4.Translate(-root.position);
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled) continue;
                Vector3 mn = Vector3.one * 9f, mx = -Vector3.one * 9f;
                if (r.TryCast<MeshRenderer>() is { } mr && mr.GetComponent<MeshFilter>()?.sharedMesh is { isReadable: true } mesh)
                {
                    var m = toC * r.transform.localToWorldMatrix;
                    foreach (var v in mesh.vertices) { var c = m.MultiplyPoint3x4(v); if (Mathf.Abs(c.y - atC.y) > 0.03f) continue; mn = Vector3.Min(mn, c); mx = Vector3.Max(mx, c); }
                }
                else
                {
                    var b = r.bounds;
                    for (int i = 0; i < 8; i++) { var c = toC.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z)); mn = Vector3.Min(mn, c); mx = Vector3.Max(mx, c); }
                }
                if (mx.z < atC.z - 0.10f || mn.z > atC.z + 0.30f || mn.x > 8f) continue;
                Main.Log($"[lens23] joint {id} {tag}: '{r.transform.parent?.name}/{r.name}' ({r.GetIl2CppType().Name}) z=[{mn.z:F4}..{mx.z:F4}] y=[{mn.y:F4}..{mx.y:F4}] x=[{mn.x:F4}..{mx.x:F4}]");
            }
        }

        static void LogLens(string name)
        {
            var dw = Active(); if (dw == null) return;
            string lens = dw._screenLens == null ? "none" : $"active={dw._screenLens._active}";
            string glass = dw.screenLensGlass == null ? "-" : $"{dw.screenLensGlass.name} act={dw.screenLensGlass.gameObject.activeInHierarchy} en={dw.screenLensGlass.enabled} mat={dw.screenLensGlass.sharedMaterial?.name}";
            Main.Log($"[lens23] {name}: weapon={dw.gameObject.name} scope={dw._scopeIndex} lens={lens} glass={glass} lensMat={dw.screenLensMaterial?.name} removed={Lens.Removed(dw)} attached={Lens.AttachedForTest}");
            var pf = Tracker.ItemById(36)?.Weapon?.transform;
            foreach (var n in new[] { "WPN_M16/WPN_Optic_Scope", "WPN_M16/WPN_Optic_Scope_lenses", "WPN_M16/WPN_Optic_Scope_reticle", "WPN_M16/scope pro glass (1) (Pro Glass)" })
            {
                var t = dw.transform.Find(n);
                if (t != null && pf != null) Main.Log($"[lens23] {name}:   prefab {n} activeSelf={pf.Find(n)?.gameObject.activeSelf}");
                if (t != null) Main.Log($"[lens23] {name}:   {n} active={t.gameObject.activeInHierarchy} r={t.GetComponent<Renderer>()?.enabled} mat={t.GetComponent<Renderer>()?.sharedMaterial?.name}");
            }
        }

        static void Under(int id, float maxY, float z0, float z1)
        {
            var dw = Active(); if (dw == null) return;
            var root = dw.transform; var fr = root.rotation * Mount.Frame(id);
            var toC = Matrix4x4.Rotate(Quaternion.Inverse(fr)) * Matrix4x4.Translate(-root.position);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                Vector3 mn = Vector3.one * 9f, mx = -Vector3.one * 9f; var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = toC.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    mn = Vector3.Min(mn, c); mx = Vector3.Max(mx, c);
                }
                if (mn.y > maxY || mx.z < z0 || mn.z > z1) continue;
                Main.Log($"[lens23] [{id}] under '{r.transform.parent?.name}/{r.name}' active={r.gameObject.activeInHierarchy} en={r.enabled} min={mn.ToString("F3")} max={mx.ToString("F3")}");
            }
        }

        static void Bore(int id)
        {
            var dw = Active(); if (dw == null) return;
            var root = dw.transform; var fr = root.rotation * Mount.Frame(id);
            Vector3 C(Vector3 w) => Quaternion.Inverse(fr) * (w - root.position);
            Vector3 D(Vector3 w) => Quaternion.Inverse(fr) * w;
            var sp = Optics.Ballistic(dw.gameObject)?.PhysicalBulletSpawnPoint;
            if (sp != null) Main.Log($"[lens23] [{id}] spawn pos={C(sp.position).ToString("F4")} fwd={D(sp.forward).ToString("F4")} up={D(sp.up).ToString("F4")}");
            var ap = dw.scopeGroups != null && dw.scopeGroups.Count > 0 ? dw.scopeGroups[0].attachments[0].aimPoint : null;
            if (ap != null) Main.Log($"[lens23] [{id}] aim pos={C(ap.position).ToString("F4")} fwd={D(ap.forward).ToString("F4")} up={D(ap.up).ToString("F4")}");
            var cam = Camera.main;
            if (cam != null) Main.Log($"[lens23] [{id}] cam pos={C(cam.transform.position).ToString("F4")} fwd={D(cam.transform.forward).ToString("F4")} up={D(cam.transform.up).ToString("F4")}");
            var opt = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith(Mount.Prefix + "optic_"));
            if (opt != null) Main.Log($"[lens23] [{id}] optic up={D(opt.up).ToString("F4")} pos={C(opt.position).ToString("F4")}");
            // 機関部・銃身の描画物（銃口の手前 10cm〜サイトの所）の左右の中心
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (r.name.StartsWith(Mount.Prefix) || r.transform.parent?.name.StartsWith(Mount.Prefix) == true) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf?.sharedMesh == null) continue;
                Vector3 mn = Vector3.one * 9f, mx = -Vector3.one * 9f; var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = C(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    mn = Vector3.Min(mn, c); mx = Vector3.Max(mx, c);
                }
                Main.Log($"[lens23] [{id}] part '{r.transform.parent?.name}/{r.name}' readable={mf.sharedMesh.isReadable} centerX={(mn.x + mx.x) / 2f:F4} min={mn.ToString("F3")} max={mx.ToString("F3")}");
            }
        }

        // ---------- ACOG・Burris を載せた全武器の横・前・上からの近写し（浮き・埋まり・中心）：2026-12-19 ----------
        static List<(string, Action)> Scopes()
        {
            var s = new List<(string, Action)>();
            s.Add(("setup", () => System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Main.Dir, "shots"))));
            var only = Environment.GetEnvironmentVariable("FP_SCOPE_IDS");
            for (int id0 = 0; id0 <= 37; id0++)
            {
                int id = id0;
                if (Tracker.ItemById(id)?.Weapon == null) continue;
                if (only != null && !only.Split(',').Contains(id.ToString())) continue;
                var sights = Catalog.For(id, Cat.Sight).Where(a => a != null).Select(a => a.Id).ToList();
                var want = Environment.GetEnvironmentVariable("FP_SCOPE_ALL") == "1" ? sights.ToArray() : new[] { "m16t_scope", "sr20_scope" };
                var atts = want.Where(n => sights.Contains(n) && Catalog.Get(n) is { } a && Optics.Supported(id, a) && !Catalog.IsFactory(a, id)).ToArray();
                if (atts.Length == 0) continue;
                s.Add(($"add {id}", () => { ResetAll(id); Add(id); Tracker.ApplyAll(); }));
                s.Add(("wait", () => { }));
                s.Add(($"equip {id}", () => Equip(id)));
                s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                foreach (var at in atts)
                {
                    string att = at;
                    s.Add(($"set {id} {att}", () => { ResetAll(id); Store.SetForTest(id, Cat.Sight, att); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(($"shoot {id} {att}", () => ScopeShots(id, att)));
                }
                s.Add(($"cleanup {id}", () => { ResetAll(id); Tracker.ApplyAll(); Refs.Bag.MoveWeaponToStash(Tracker.ItemById(id)); }));
                s.Add(("wait", () => { }));
            }
            return s;
        }

        internal static void ScopeShots(int id, string att, string tag = "")
        {
            var dw = Active(); if (dw == null) { Main.Log($"[scope23] [{id}] no weapon"); return; }
            var root = dw.transform;
            var opt = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == Mount.Prefix + "optic_" + att);
            if (opt == null) { Main.Log($"[scope23] [{id}] {att}: optic not found"); return; }
            var fr = root.rotation * Mount.Frame(id);
            // 銃の座標（前 +Z・上 +Y）でのスコープの外形
            var toC = Matrix4x4.Rotate(Quaternion.Inverse(fr)) * Matrix4x4.Translate(-root.position);
            Vector3 mn = Vector3.one * 9f, mx = -Vector3.one * 9f;
            foreach (var r in opt.GetComponentsInChildren<MeshRenderer>(true))
            {
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = toC.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    mn = Vector3.Min(mn, c); mx = Vector3.Max(mx, c);
                }
            }
            Main.Log($"[scope23] [{id}] {att}: optic min={mn.ToString("F4")} max={mx.ToString("F4")} centerX={(mn.x + mx.x) / 2f:F4}");
            // 下にある部品（レール・台座・機関部）の上面：スコープの前後の範囲で、スコープの外の描画物
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (r.transform.IsChildOf(opt)) continue;
                Vector3 rn = Vector3.one * 9f, rx = -Vector3.one * 9f; var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = toC.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    rn = Vector3.Min(rn, c); rx = Vector3.Max(rx, c);
                }
                if (rx.z < mn.z || rn.z > mx.z || rx.y < mn.y - 0.03f || rn.y > mx.y) continue;
                Main.Log($"[scope23] [{id}] {att}:   under '{r.transform.parent?.name}/{r.name}' min={rn.ToString("F4")} max={rx.ToString("F4")}");
            }
            var center = root.position + fr * ((mn + mx) / 2f);
            float size = Mathf.Max(0.06f, (mx.z - mn.z) * 0.75f);
            Rig(root, center, fr * Vector3.right, fr * Vector3.up, size, $"scope23_{id:00}_{att}{tag}_side.png");
            Rig(root, center, fr * Vector3.forward, fr * Vector3.up, 0.06f, $"scope23_{id:00}_{att}{tag}_front.png");
            Rig(root, center, fr * -Vector3.forward, fr * Vector3.up, 0.06f, $"scope23_{id:00}_{att}{tag}_rear.png");
            // 台座（爪）とレールの近写し：横（前半・後半）と斜め前下から
            var baseC = root.position + fr * new Vector3((mn.x + mx.x) / 2f, mn.y + 0.006f, (mn.z + mx.z) / 2f);
            var half = fr * Vector3.forward * ((mx.z - mn.z) * 0.25f);
            Rig(root, baseC + half, fr * Vector3.right, fr * Vector3.up, 0.018f, $"scope23_{id:00}_{att}{tag}_baseF.png");
            Rig(root, baseC - half, fr * Vector3.right, fr * Vector3.up, 0.018f, $"scope23_{id:00}_{att}{tag}_baseR.png");
            Rig(root, baseC, (fr * (Vector3.forward + Vector3.right * 0.6f - Vector3.up * 0.35f)).normalized, fr * Vector3.up, 0.03f, $"scope23_{id:00}_{att}{tag}_baseO.png");
            // 色分け（かさ上げの台＝赤、サイト＝緑）。断面で爪とレールの噛み合いを見分ける
            var tinted = new List<Renderer>();
            void Tint(Renderer r, Color col) { var mpb = new MaterialPropertyBlock(); mpb.SetColor("_BaseColor", col); mpb.SetColor("_Color", col); r.SetPropertyBlock(mpb); tinted.Add(r); }
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (r.name.Contains("riser") || r.transform.parent?.name.Contains("riser") == true) Tint(r, new Color(1f, 0.15f, 0.15f));
                else if (r.transform.IsChildOf(opt)) Tint(r, new Color(0.2f, 1f, 0.2f));
            }
            for (int k = -2; k <= 2; k++)
            {
                var cc = baseC + fr * Vector3.forward * ((mx.z - mn.z) * 0.12f * k);
                Rig(root, cc, fr * Vector3.forward, fr * Vector3.up, 0.016f, $"scope23_{id:00}_{att}{tag}_cut{k + 2}.png", 2.0f);
            }
            Rig(root, baseC + half, fr * Vector3.right, fr * Vector3.up, 0.018f, $"scope23_{id:00}_{att}{tag}_tintF.png");
            foreach (var r in tinted) if (r != null) r.SetPropertyBlock(null);
        }

        static void Rig(Transform root, Vector3 center, Vector3 dir, Vector3 up, float size, string file) => Rig(root, center, dir, up, size, file, 1.5f);
        static void Rig(Transform root, Vector3 center, Vector3 dir, Vector3 up, float size, string file, float near)
        {
            try
            {
                var camGo = new GameObject("FPC_ScopeCam"); var c = camGo.AddComponent<Camera>();
                var lightGo = new GameObject("FPC_ScopeLight"); var lt = lightGo.AddComponent<Light>(); lt.type = LightType.Directional; lt.intensity = 2f;
                camGo.transform.position = center + dir * 2f;
                camGo.transform.rotation = Quaternion.LookRotation(-dir, up);
                lightGo.transform.rotation = Quaternion.LookRotation(-dir - up * 0.5f, up);
                c.orthographic = true; c.orthographicSize = size; c.nearClipPlane = near; c.farClipPlane = 2.6f;
                c.cullingMask = 1 << root.gameObject.layer;
                foreach (var r in root.GetComponentsInChildren<Renderer>(false)) c.cullingMask |= 1 << r.gameObject.layer;
                c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
                var rt = new RenderTexture(900, 900, 24); c.targetTexture = rt; c.Render();
                RenderTexture.active = rt; var tex = new Texture2D(900, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 900, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(Main.Dir, "shots", file), ImageConversion.EncodeToPNG(tex));
                c.targetTexture = null; UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(tex); UnityEngine.Object.Destroy(camGo); UnityEngine.Object.Destroy(lightGo);
            }
            catch (Exception e) { Main.Log("[scope23] render failed " + e.Message); }
        }

        static object Get(object o, string n)
        {
            if (o == null) return null;
            var t = o.GetType();
            try { var p = t.GetProperty(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic); if (p != null) return p.GetValue(o); } catch (Exception e) { return "ERR " + e.Message; }
            try { var f = t.GetField(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic); if (f != null) return f.GetValue(o); } catch (Exception e) { return "ERR " + e.Message; }
            return "?";
        }

        static string Path(Transform t, Transform root)
        {
            var s = new List<string>();
            for (var c = t; c != null && c != root; c = c.parent) s.Insert(0, c.name);
            return string.Join("/", s);
        }

        static void DumpPrefab(int id)
        {
            var dw = Tracker.ItemById(id)?.Weapon?.gameObject?.GetComponent<DemoWeapon>();
            if (dw == null) { L($"[{id}] no prefab"); return; }
            var root = dw.transform;
            var sg = dw.scopeGroups;
            for (int g = 0; sg != null && g < sg.Count; g++)
                for (int k = 0; sg[g]?.attachments != null && k < sg[g].attachments.Count; k++)
                {
                    var a = sg[g].attachments[k];
                    if (a == null) { L($"[{id}] scope[{g}][{k}] null"); continue; }
                    L($"[{id}] scope[{g}][{k}] '{Path(a.transform, root)}' zoom={a.aimFovZoom:F2} sens={a.sensitivityMultiplier:F2} aim={(a.aimPoint == null ? "-" : Path(a.aimPoint, root) + " " + V(root.InverseTransformPoint(a.aimPoint.position)))} active={a.gameObject.activeSelf}");
                }
            var glass = Get(dw, "screenLensGlass") as Renderer;
            var mat = Get(dw, "screenLensMaterial") as Material;
            L($"[{id}] lens glass={(glass == null ? "-" : Path(glass.transform, root) + " mats=" + string.Join(",", glass.sharedMaterials.Select(m => m == null ? "null" : m.name + "/" + m.shader?.name)))} lensMat={(mat == null ? "-" : mat.name + "/" + mat.shader?.name)}");
            var occ = Get(dw, "screenLensOccluders") as Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Renderer>;
            if (occ != null) for (int i = 0; i < occ.Length; i++) L($"[{id}] lens occluder {(occ[i] == null ? "null" : Path(occ[i].transform, root))}");
            if (mat != null)
            {
                var sh = mat.shader;
                for (int i = 0; sh != null && i < sh.GetPropertyCount(); i++)
                {
                    var n = sh.GetPropertyName(i); var ty = sh.GetPropertyType(i);
                    string val = ty switch
                    {
                        UnityEngine.Rendering.ShaderPropertyType.Float or UnityEngine.Rendering.ShaderPropertyType.Range => mat.GetFloat(n).ToString("F3"),
                        UnityEngine.Rendering.ShaderPropertyType.Color => mat.GetColor(n).ToString(),
                        UnityEngine.Rendering.ShaderPropertyType.Vector => mat.GetVector(n).ToString(),
                        UnityEngine.Rendering.ShaderPropertyType.Texture => mat.GetTexture(n)?.name ?? "null",
                        _ => "",
                    };
                    L($"[{id}] lensMat {n} {ty} = {val}");
                }
            }
            foreach (var sp in root.GetComponentsInChildren<Il2Cpp.bl_ScopePro>(true))
                L($"[{id}] scopePro '{Path(sp.transform, root)}' mode={sp.scopeProShowMode} normal={(sp.normalScopeGlass == null ? "-" : Path(sp.normalScopeGlass.transform, root))} pro={(sp.proScopeGlass == null ? "-" : Path(sp.proScopeGlass.transform, root))} cam={(sp.scopeCamera == null ? "-" : Path(sp.scopeCamera.transform, root) + " fov=" + sp.scopeCamera.fieldOfView.ToString("F2"))} view={(sp.viewReference == null ? "-" : Path(sp.viewReference, root))}");
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var p = Path(r.transform, root);
                if (!(p.Contains("Scope") || p.Contains("scope") || p.Contains("Optic") || p.Contains("Burris") || p.Contains("Sight") || p.Contains("sight") || p.Contains("lens") || p.Contains("Lens") || p.Contains("glass") || p.Contains("Glass") || p.Contains("dot") || p.Contains("Dot"))) continue;
                var mf = r.GetComponent<MeshFilter>();
                L($"[{id}] r '{p}' {r.GetIl2CppType().Name} en={r.enabled} act={r.gameObject.activeInHierarchy} layer={r.gameObject.layer} mesh={mf?.sharedMesh?.name} v={mf?.sharedMesh?.vertexCount} mats={string.Join(",", r.sharedMaterials.Select(m => m == null ? "null" : m.name + "/" + m.shader?.name))} b={V(root.InverseTransformPoint(r.bounds.center))}");
            }
        }

        static void Cams(int id, string tag)
        {
            var dw = Active();
            string zoom = "-";
            try
            {
                var m = typeof(DemoWeapon).GetMethod("TryGetOpticZoom", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (m != null && dw != null) { var args = new object[] { 0f, 0f }; var ok = m.Invoke(dw, args); zoom = $"{ok} {args[0]} {args[1]}"; }
                else zoom = "no method";
            }
            catch (Exception e) { zoom = "ERR " + e.Message; }
            L($"[{id}] {tag}: held={dw?.name} scope={dw?._scopeIndex} aimState={(int)Refs.Fps._aimState} opticZoom={zoom} lensLook={Get(dw, "LensLookScale")} hint={Get(dw, "ShowMagnificationHint")} lens={(Get(dw, "_screenLens") != null)}");
            foreach (var c in Camera.allCameras) L($"[{id}] {tag}: cam '{c.name}' fov={c.fieldOfView:F2} depth={c.depth} en={c.enabled}");
            if (dw != null) foreach (var sp in dw.GetComponentsInChildren<Il2Cpp.bl_ScopePro>(true)) L($"[{id}] {tag}: scopePro cam fov={(sp.scopeCamera == null ? -1 : sp.scopeCamera.fieldOfView):F2} camEn={sp.scopeCamera?.enabled}");
        }

        static void Add(int id)
        {
            if (Tracker.Held.Any(h => h.Roll.WeaponId == id)) return;
            while (Tracker.Held.Count >= 3) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First(h => h.Roll.WeaponId != id).Roll.WeaponId));
            Tracker.Inv.AddWeapon(Tracker.ItemById(id));
        }
        static void Equip(int id)
        {
            var pn = Tracker.ItemById(id).Weapon.gameObject.name;
            var inst = Refs.Fps.InstantiatedWeapons;
            for (int i = 0; i < inst.Count; i++)
                if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); return; }
        }
        static void ResetAll(int id) { foreach (var c in Catalog.CatsFor(id)) Store.SetForTest(id, c, null); }

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            s.Add(("prefabs", () => { System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Main.Dir, "shots")); if (Environment.GetEnvironmentVariable("FP_PROBE_MZ") == "1") return; foreach (var id in new[] { 34, 35, 36, 0, 30 }) DumpPrefab(id); }));
            foreach (var id0 in Environment.GetEnvironmentVariable("FP_PROBE_MZ") == "1" ? Array.Empty<int>() : new[] { 34, 36, 35, 0, 32 })
            {
                int id = id0;
                s.Add(($"add {id}", () => { ResetAll(id); Add(id); Tracker.ApplyAll(); }));
                s.Add(("wait", () => { }));
                s.Add(($"equip {id}", () => Equip(id)));
                s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                s.Add(($"hip {id}", () => Cams(id, "hip")));
                s.Add(("aim", () => { try { Active()?.OnAimPressed(); } catch { } }));
                s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                s.Add(($"ads {id}", () => Cams(id, "ads")));
                if (id == 34)
                {
                    // 別のサイト（ホロ）に替えて構えたまま
                    s.Add(("holo", () => { Store.SetForTest(id, Cat.Sight, "holo"); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(("aim again", () => { try { Active()?.OnAimReleased(); Active()?.OnAimPressed(); } catch { } }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(($"ads holo {id}", () => Cams(id, "ads-holo")));
                }
                s.Add(("release", () => { try { Active()?.OnAimReleased(); } catch { } }));
                s.Add(("wait", () => { }));
                s.Add(($"cleanup {id}", () => { ResetAll(id); Tracker.ApplyAll(); Refs.Bag.MoveWeaponToStash(Tracker.ItemById(id)); }));
                s.Add(("wait", () => { }));
            }
            // 銃口の部品（SR-20S・M16 Tactical）：腰だめの画面と、銃口のまわりの横・前・上からの絵
            foreach (var id0 in new[] { 35, 36 })
            {
                int id = id0;
                s.Add(($"add {id}", () => { ResetAll(id); Add(id); Tracker.ApplyAll(); }));
                s.Add(("wait", () => { }));
                s.Add(($"equip {id}", () => Equip(id)));
                s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                foreach (var mz0 in new[] { "vanilla", "suppressor", "muzzle_brake", "flash_hider", "arrowhead", "flash_cone" })
                {
                    var mz = mz0;
                    if (mz != "vanilla" && !Catalog.For(id, Cat.Muzzle).Any(a => a.Id == mz)) continue;
                    s.Add(($"set {id} {mz}", () => { ResetAll(id); if (mz != "vanilla") Store.SetForTest(id, Cat.Muzzle, mz); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(($"shot {id} {mz}", () =>
                    {
                        Environment.SetEnvironmentVariable("FP_RIG_SIZE", "0.12");
                        Environment.SetEnvironmentVariable("FP_RIG_Z", id == 35 ? "0.80" : "0.62");
                        HandLab.MeasureForTest(id, "mz_" + mz, extra: true);
                        Environment.SetEnvironmentVariable("FP_RIG_SIZE", null); Environment.SetEnvironmentVariable("FP_RIG_Z", null);
                        var dw = Active();
                        if (dw != null) foreach (var r in dw.GetComponentsInChildren<Renderer>(true))
                            if (r.enabled && r.gameObject.activeInHierarchy && dw.transform.InverseTransformPoint(r.bounds.center).magnitude > 0.45f)
                                L($"[{id}] {mz}: far renderer '{Path(r.transform, dw.transform)}' center={V(dw.transform.InverseTransformPoint(r.bounds.center))} size={V(r.bounds.size)}");
                    }));
                }
                s.Add(($"cleanup {id}", () => { ResetAll(id); Tracker.ApplyAll(); Refs.Bag.MoveWeaponToStash(Tracker.ItemById(id)); }));
                s.Add(("wait", () => { }));
            }
            return s;
        }
    }
}
