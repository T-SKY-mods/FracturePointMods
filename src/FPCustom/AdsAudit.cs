using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using FPModOption;

namespace FPCustom
{
    // ADS の画像による判定（docs/attach_fix.md「ADS の画像の判定」）。
    //   プレイヤーのカメラ（ゲームの画面と同じ解像度・画角）で、構えが止まってから撮る：
    //     adsa_<id>_<cfg>.png        画面そのもの（判定者が見る絵）
    //     adsa_<id>_<cfg>_mask.png   同じ瞬間・同じカメラで、部品ごとに色を塗った絵（赤＝サイト、青＝武器の本体と台、緑＝照準の模様）
    //   測るのは tools/ads_audit.py。撮る瞬間はゲームの時間を止める（画面と塗り分けの絵を同じ姿勢にする）
    //   左手の持ち方（アングルフォアグリップ）：handprobe で手の骨の位置を記録し、横からの絵を撮る
    public static class AdsAudit
    {
        static string ShotDir => Path.Combine(Main.Dir, "shots");
        static void L(string m) => Main.Log("[adsa] " + m);
        static DemoWeapon Active() => Refs.Fps?.GetActiveItem()?.gameObject?.GetComponent<DemoWeapon>();
        const int LSight = 31, LBase = 30, LRet = 29;

        public static void Register()
        {
            TestMode.ExternalScenarios["adsaudit"] = () => { var s = HandSteps(HandIds()); s.AddRange(Steps(Ids())); return s; };
            TestMode.ExternalScenarios["railfix"] = () => RailFixSteps(new[] { 32, 33 });
            TestMode.ExternalScenarios["levelcheck"] = () => LevelSteps(new[] { 32, 33 });
            TestMode.ExternalScenarios["mp9stock"] = () => { var s = AttachAudit.CatShotSteps(new[] { 32 }, Cat.Stock); s.AddRange(DumpSteps(new int[0])); s.AddRange(Equip(32, "stock")); s.Add(("none", () => { AdsLab.ResetAll(32); Tracker.ApplyAll(); })); s.Add(("wait", () => { })); s.Add(("check none", () => { var dw = Active(); var sk = dw?.transform.Find("weapon/Body.001")?.GetComponent<SkinnedMeshRenderer>(); int parts = dw == null ? -1 : dw.GetComponentsInChildren<Transform>(true).Count(t => t.name.StartsWith(Mount.Prefix)); L($"[32] NOSTOCK body enabled={sk?.enabled} fpcParts={parts} stockVisible={dw?.transform.Find("weapon/Stock")?.gameObject.activeInHierarchy}"); })); s.Add(Cleanup(32)); return s; };
            TestMode.ExternalScenarios["vertdump"] = () => DumpSteps(new[] { 32, 33, 10 });
            TestMode.ExternalScenarios["tiltprobe"] = () => TiltSteps(new[] { 32, 33 });
            TestMode.ExternalScenarios["afghand"] = AfgSteps;   // アングルフォアグリップの握り方を既存の武器と比べる（2026-12-22）
            TestMode.ExternalScenarios["handprobe"] = () => HandSteps(HandIds());
            // 短い確認（2026-12-19）：左手 30・36、MP-9C・PP-41 の ADS と横・後ろの絵
            TestMode.ExternalScenarios["fixcheck"] = () => { var s = HandSteps(new HashSet<int> { 30, 36 }); s.AddRange(Steps(new HashSet<int> { 32, 33 })); s.AddRange(AttachAudit.SightShotSteps(new[] { 32, 33 })); return s; };
        }

        static HashSet<int> Parse(string env, int[] def)
        {
            var e = Environment.GetEnvironmentVariable(env);
            return string.IsNullOrEmpty(e) ? new HashSet<int>(def) : new HashSet<int>(e.Split(',').Select(int.Parse));
        }
        static HashSet<int> Ids() => Parse("FP_ADSA_IDS", new[] { 0, 2, 15, 30, 32, 33, 34, 35, 36, 37 });
        static HashSet<int> HandIds() => Parse("FP_HAND_IDS", new[] { 0, 10, 15, 21, 30, 36 });

        internal static List<(string, Action)> Equip(int id, string tag)
        {
            var name = Tracker.NameOf(id);
            return new List<(string, Action)>
            {
                ($"add {id}", () =>
                {
                    AdsLab.ResetAll(id);
                    if (Tracker.Held.Any(h => h.Roll.WeaponId == id)) return;
                    while (Tracker.Held.Count >= 3) Refs.Bag.MoveWeaponToStash(Tracker.ItemById(Tracker.Held.First(h => h.Roll.WeaponId != id).Roll.WeaponId));
                    L($"{tag} AddWeapon {name} -> {Tracker.Inv.AddWeapon(Tracker.ItemById(id))}");
                }),
                ("wait", () => { }),
                ($"equip {id}", () =>
                {
                    var pn = Tracker.ItemById(id).Weapon.gameObject.name;
                    var inst = Refs.Fps.InstantiatedWeapons;
                    for (int i = 0; i < inst.Count; i++)
                        if (inst[i] != null && inst[i].gameObject.name.Replace("(Clone)", "").Trim() == pn) { Refs.Fps.StartWeaponChange(i); return; }
                    L($"{name} not in hands");
                }),
                ("wait", () => { }), ("wait", () => { }), ("wait", () => { }),
            };
        }
        internal static (string, Action) Cleanup(int id) => ($"cleanup {id}", () => { AdsLab.ResetAll(id); Tracker.ApplyAll(); Refs.Bag.MoveWeaponToStash(Tracker.ItemById(id)); });

        // ---------- 構えが止まるのを待つ ----------
        static Vector3 _lastP; static Quaternion _lastR; static float _stillSince, _settleStart; static bool _settling;
        internal static void StartSettle()
        {
            _settling = true; _settleStart = Time.unscaledTime; _stillSince = -1f;
            TestMode.Hold = () =>
            {
                if (!_settling) return false;
                var dw = Active(); var cam = Camera.main;
                if (dw == null || cam == null) { _settling = false; return false; }
                var p = dw.transform.InverseTransformPoint(cam.transform.position);
                var r = Quaternion.Inverse(dw.transform.rotation) * cam.transform.rotation;
                bool still = (p - _lastP).magnitude < 0.0002f && Quaternion.Angle(r, _lastR) < 0.05f;
                _lastP = p; _lastR = r;
                float now = Time.unscaledTime;
                if (!still) _stillSince = -1f; else if (_stillSince < 0f) _stillSince = now;
                if ((_stillSince > 0f && now - _stillSince > 1.4f) || now - _settleStart > 4f)
                {
                    L($"settled={_stillSince > 0f} after {now - _settleStart:F1}s");
                    _settling = false; return false;
                }
                return true;
            };
        }

        // ---------- ADS ----------
        static List<(string, Action)> Steps(HashSet<int> ids)
        {
            var s = new List<(string, Action)> { ("setup", () => { Directory.CreateDirectory(ShotDir); foreach (var f in Directory.GetFiles(ShotDir, "adsa_*.png")) File.Delete(f); LogCameras(); }) };
            foreach (var wi in Tracker.Inv.WeaponData.Weapons.ToArray())
            {
                var w = wi;
                if (!Catalog.Eligible(w) || !ids.Contains(w.Id)) continue;
                int id = w.Id;
                s.AddRange(Equip(id, "ads"));
                foreach (var cf in AdsLab.Configs(id))
                {
                    var c = cf;
                    if (c.Name == "stock") continue;
                    s.Add(($"set {id} {c.Name}", () => { AdsLab.ResetAll(id); foreach (var (cat, att) in c.Set) Store.SetForTest(id, cat, att); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { }));
                    s.Add(("aim", () => { try { Active()?.OnAimPressed(); } catch (Exception e) { L("aim failed " + e.Message); } }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(("aim check", () => { var f = Refs.Fps; int st = (int)f._aimState; if (st != 2 && st != 3) { Active()?.OnAimReleased(); Active()?.OnAimPressed(); L($"[{id}] not aiming: pressed again"); } }));
                    s.Add(("wait", () => { }));
                    s.Add(($"settle {id} {c.Name}", StartSettle));
                    s.Add(($"freeze {id} {c.Name}", () => { Time.timeScale = 0f; Shot(id, c.Name); }));
                    s.Add(($"mask {id} {c.Name}", () => { try { Mask(id, c.Name); } finally { Time.timeScale = 1f; } }));
                    s.Add(("release", () => { try { Active()?.OnAimReleased(); } catch { } }));
                    s.Add(("wait", () => { }));
                }
                s.Add(Cleanup(id));
                s.Add(("wait", () => { }));
            }
            return s;
        }

        static Vector3 _shotCamP; static Quaternion _shotCamR;
        static void Shot(int id, string cfg)
        {
            var dw = Active(); var cam = Camera.main;
            if (dw != null && cam != null) { _shotCamP = dw.transform.InverseTransformPoint(cam.transform.position); _shotCamR = Quaternion.Inverse(dw.transform.rotation) * cam.transform.rotation; }
            ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, $"adsa_{id:00}_{cfg}.png"));
            L($"[{id}] {cfg}: shot aimState={Refs.Fps._aimState} W={Screen.width} H={Screen.height}");
        }

        static void LogCameras()
        {
            foreach (var c in Camera.allCameras)
                L($"camera '{c.name}' enabled={c.enabled} depth={c.depth} fov={c.fieldOfView:F1} mask={c.cullingMask} main={c == Camera.main} target={(c.targetTexture == null ? "screen" : c.targetTexture.name)}");
        }

        // 武器を描くカメラ（ゲームの画面に出るもの）：武器の層を描く有効なカメラのうち、画面へ出るもの。Camera.main が描けばそれ
        static Camera WeaponCam(int layer)
        {
            var m = Camera.main;
            if (m != null && (m.cullingMask & (1 << layer)) != 0) return m;
            return Camera.allCameras.Where(c => c.enabled && c.targetTexture == null && (c.cullingMask & (1 << layer)) != 0).OrderByDescending(c => c.depth).FirstOrDefault() ?? m;
        }

        static void Mask(int id, string cfg)
        {
            var dw = Active();
            if (dw == null) { L($"[{id}] {cfg}: no weapon"); return; }
            var root = dw.transform;
            var att = Store.Equipped(id, Cat.Sight);
            var o = Optics.Get(att);
            string retName = o?.LensGlass ?? o?.Reticle;
            var rends = root.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer) && !(r is LineRenderer) && !(r is TrailRenderer)).ToList();
            var saved = new Dictionary<Renderer, int>();
            int wl = rends.Count > 0 ? rends[0].gameObject.layer : 0;
            var src = WeaponCam(wl);
            int nS = 0, nB = 0, nR = 0;
            foreach (var r in rends)
            {
                saved[r] = r.gameObject.layer;
                bool inOptic = r.GetComponentsInParent<Transform>(true).Any(t => t.name.StartsWith(Mount.Prefix + "optic_"));
                // バニラのサイト（ゲームが最初から付けている物）：照準点の組（scopeGroups）の部品をサイトとして塗る
                bool ret = retName != null && r.gameObject.name == retName && (inOptic || att == null);
                if (ret) { r.gameObject.layer = LRet; nR++; }
                else if (inOptic) { r.gameObject.layer = LSight; nS++; }
                else { r.gameObject.layer = LBase; nB++; }
            }
            var dwCam = Camera.main;
            var camP = root.InverseTransformPoint(dwCam.transform.position);
            float moved = (camP - _shotCamP).magnitude * 1000f;
            try
            {
                int W = Screen.width, H = Screen.height;
                var go = new GameObject("FPC_adsaMask"); var c = go.AddComponent<Camera>(); c.enabled = false;
                c.CopyFrom(src);
                c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(1f, 0f, 1f);   // 背景はマゼンタ（黒い部品の画素を落とさない）
                var rt = new RenderTexture(W, H, 24);
                c.targetTexture = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                var outPx = new Color32[W * H];
                foreach (var (layer, col) in new[] { (LBase, new Color32(0, 0, 255, 255)), (LSight, new Color32(255, 0, 0, 255)), (LRet, new Color32(0, 255, 0, 255)) })
                {
                    c.cullingMask = 1 << layer; c.Render();
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null;
                    var px = tex.GetPixels32();
                    for (int i = 0; i < px.Length; i++) if (!(px[i].r > 250 && px[i].g < 5 && px[i].b > 250)) outPx[i] = col;
                }
                tex.SetPixels32(outPx); tex.Apply();
                File.WriteAllBytes(Path.Combine(ShotDir, $"adsa_{id:00}_{cfg}_mask.png"), ImageConversion.EncodeToPNG(tex));
                c.targetTexture = null; rt.Release(); UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(tex); UnityEngine.Object.Destroy(go);
                L($"[{id}] {cfg}: mask cam='{src.name}' fov={src.fieldOfView:F1} sight={nS} base={nB} reticle={nR}('{retName}') camMovedSinceShot={moved:F3}mm aimState={Refs.Fps._aimState}");
            }
            catch (Exception e) { L($"[{id}] {cfg}: mask failed {e.Message}"); }
            finally { foreach (var kv in saved) if (kv.Key != null) kv.Key.gameObject.layer = kv.Value; }
        }

        // ---------- 構えたときの銃の傾き（画面の上下に対する銃の上の向き） ----------
        static void Tilt(int id, string tag)
        {
            var dw = Active(); var cam = Camera.main;
            if (dw == null || cam == null) { L($"[{id}] tilt {tag}: none"); return; }
            var fr = dw.transform.rotation * Mount.Frame(id);
            var up = cam.transform.InverseTransformDirection(fr * Vector3.up);
            var fw = cam.transform.InverseTransformDirection(fr * Vector3.forward);
            var ap = Optics.AimPointOf(dw);
            string apS = ap == null ? "-" : $"{Vector3.SignedAngle(cam.transform.up, ap.up, cam.transform.forward):F2}/{Vector3.SignedAngle(cam.transform.up, ap.forward, cam.transform.forward):F2}";
            L($"[{id}] TILT {tag}: gunUpOnScreen={Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg:F2}deg gunFwdYaw={Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg:F2} pitch={Mathf.Atan2(fw.y, fw.z) * Mathf.Rad2Deg:F2} camRollWorld={cam.transform.eulerAngles.z:F2} apUpVsCam={apS} aim={Refs.Fps._aimState}");
        }
        // レールの上面の点（武器の模型を焼いた頂点。サイトの台の前後 ±4cm、左右は中心 ±12mm、上から 1.5mm）
        static List<Vector3> RailTop(int id, DemoWeapon dw, float z, float midX)
        {
            var root = dw.transform; var fi = Quaternion.Inverse(Mount.Frame(id));
            var pts = new List<(Vector3 w, Vector3 c)>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (r.GetComponentsInParent<Transform>(true).Any(t => t.name.StartsWith(Mount.Prefix))) continue;
                Mesh m = null; bool baked = false;
                if (r is SkinnedMeshRenderer smr) { m = new Mesh(); smr.BakeMesh(m, true); baked = true; }
                else m = r.GetComponent<MeshFilter>()?.sharedMesh;
                if (m == null || !m.isReadable) continue;
                foreach (var v in m.vertices)
                {
                    var w = r.transform.TransformPoint(v);
                    if (baked) w = r.transform.position + r.transform.rotation * v;
                    var c = fi * root.InverseTransformPoint(w);
                    if (Mathf.Abs(c.z - z) < 0.04f && Mathf.Abs(c.x - midX) < 0.012f) pts.Add((w, c));
                }
                if (baked) UnityEngine.Object.Destroy(m);
            }
            if (pts.Count == 0) return new List<Vector3>();
            float top = pts.Max(p => p.c.y);
            return pts.Where(p => p.c.y > top - 0.0015f).Select(p => p.w).ToList();
        }
        static float Slope(List<Vector2> p)
        {
            float mx = p.Average(q => q.x), my = p.Average(q => q.y), sxx = p.Sum(q => (q.x - mx) * (q.x - mx)), sxy = p.Sum(q => (q.x - mx) * (q.y - my));
            return sxx > 1e-12f ? sxy / sxx : 0f;
        }
        static readonly Dictionary<int, (float z, float x)> RailAt = new() { [32] = (0.208f, 0.0606f), [33] = (0.250f, 0.0506f) };
        // 構えた状態で：レールの画面での傾き（銃の上が右へ傾くと +）・Canon でのレールの傾き。PP-41 は丸い放熱筒でレールが無いので、銃の上の向きで
        static (float screen, float canon, int n) RailTilt(int id)
        {
            var dw = Active(); var cam = Camera.main;
            if (dw == null || cam == null) return (float.NaN, float.NaN, 0);
            var fr = dw.transform.rotation * Mount.Frame(id);
            var up = cam.transform.InverseTransformDirection(fr * Vector3.up);
            float gunUp = Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg;
            if (id != 32) return (gunUp, 0f, 0);
            var ra = RailAt[id];
            var pts = RailTop(id, dw, ra.z, ra.x);
            if (pts.Count < 20) return (gunUp, 0f, pts.Count);
            var fi = Quaternion.Inverse(Mount.Frame(id));
            float canon = Mathf.Atan(Slope(pts.Select(w => { var c = fi * dw.transform.InverseTransformPoint(w); return new Vector2(c.x, c.y); }).ToList())) * Mathf.Rad2Deg;
            float scr = -Mathf.Atan(Slope(pts.Select(w => { var c = cam.transform.InverseTransformPoint(w); return new Vector2(c.x / c.z, c.y / c.z); }).ToList())) * Mathf.Rad2Deg;
            L($"[{id}] rail pts={pts.Count} canon={canon:F2} screen={scr:F2} gunUp={gunUp:F2}");
            return (scr, canon, pts.Count);
        }
        static List<(string, Action)> RailFixSteps(int[] ids)
        {
            var s = new List<(string, Action)> { ("setup", () => { Directory.CreateDirectory(ShotDir); foreach (var f in Directory.GetFiles(ShotDir, "adsa_*.png")) File.Delete(f); }) };
            foreach (var id0 in ids)
            {
                int id = id0;
                s.AddRange(Equip(id, "rail"));
                for (int it = 0; it < 4; it++)
                {
                    int k = it;
                    s.Add(($"rail apply {id} {k}", () => { AdsLab.ResetAll(id); Store.SetForTest(id, Cat.Sight, "holo"); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { }));
                    s.Add(("aim", () => { try { Active()?.OnAimPressed(); } catch { } }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(("settle", StartSettle));
                    s.Add(($"rail measure {id} {k}", () =>
                    {
                        var (scr, canon, n) = RailTilt(id);
                        float ap0 = Optics.ApRoll.TryGetValue(id, out var a0) ? a0 : 0f;
                        L($"[{id}] RAILFIX it={k} apRoll={ap0:F2} sightRoll={(Optics.RailRoll.TryGetValue(id, out var r0) ? r0 : 0f):F2} railScreen={scr:F2} railCanon={canon:F2} n={n}");
                        if (k < 3 && !float.IsNaN(scr)) { Optics.ApRoll[id] = ap0 - scr; if (id == 32 && n >= 20) Optics.RailRoll[id] = canon; }
                    }));
                    s.Add(("release", () => { try { Active()?.OnAimReleased(); } catch { } }));
                    s.Add(("wait", () => { }));
                }
                s.Add(($"rail final {id}", () => L($"[{id}] RAILFINAL apRoll={(Optics.ApRoll.TryGetValue(id, out var a) ? a : 0f):F3} sightRoll={(Optics.RailRoll.TryGetValue(id, out var r) ? r : 0f):F3}")));
                foreach (var att0 in new[] { "holo", "ace_sight", "sr20_scope" })
                {
                    var att = att0;
                    s.Add(($"set {id} {att}", () => { AdsLab.ResetAll(id); Store.SetForTest(id, Cat.Sight, att); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { }));
                    s.Add(("aim", () => { try { Active()?.OnAimPressed(); } catch { } }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(("settle", StartSettle));
                    s.Add(($"check {id} {att}", () => { var (scr, canon, n) = RailTilt(id); L($"[{id}] RAILCHECK {att} railScreen={scr:F2} railCanon={canon:F2}"); }));
                    s.Add(($"freeze {id} {att}", () => { Time.timeScale = 0f; Shot(id, att); }));
                    s.Add(($"mask {id} {att}", () => { try { Mask(id, att); } finally { Time.timeScale = 1f; } }));
                    s.Add(("release", () => { try { Active()?.OnAimReleased(); } catch { } }));
                    s.Add(("wait", () => { }));
                }
                s.Add(Cleanup(id));
            }
            s.AddRange(AttachAudit.SightShotSteps(ids));
            return s;
        }
        // 構えた状態の武器の模型の頂点（カメラの座標、m）を書き出す（research 用。tools で左右対称の面を求めて画面での傾きを測る）
        static void Dump(int id, string tag)
        {
            var dw = Active(); var cam = Camera.main;
            if (dw == null || cam == null) { L($"[{id}] dump {tag}: none"); return; }
            var dir = Path.Combine(Main.Dir, "vdump"); Directory.CreateDirectory(dir);
            var sb = new System.Text.StringBuilder();
            var fr = dw.transform.rotation * Mount.Frame(id);
            var cx = cam.transform.InverseTransformDirection(fr * Vector3.right); var cy = cam.transform.InverseTransformDirection(fr * Vector3.up); var cz = cam.transform.InverseTransformDirection(fr * Vector3.forward);
            var co = cam.transform.InverseTransformPoint(dw.transform.position);
            sb.AppendLine($"canon {cx.x} {cx.y} {cx.z} {cy.x} {cy.y} {cy.z} {cz.x} {cz.y} {cz.z} {co.x} {co.y} {co.z} fov {cam.fieldOfView} W {Screen.width} H {Screen.height}");
            int tot = 0;
            foreach (var r in dw.transform.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                bool mod = r.GetComponentsInParent<Transform>(true).Any(t => t.name.StartsWith(Mount.Prefix));
                Mesh m; bool baked = false;
                if (r is SkinnedMeshRenderer smr) { m = new Mesh(); smr.BakeMesh(m, true); baked = true; }
                else m = r.GetComponent<MeshFilter>()?.sharedMesh;
                int n = 0;
                if (m != null && (baked || m.isReadable))
                {
                    var vs = m.vertices;
                    sb.AppendLine($"r {(mod ? "mod" : "gun")} {r.gameObject.name.Replace(' ', '_')} {vs.Length} skinned={baked}");
                    foreach (var v in vs)
                    {
                        var w = baked ? r.transform.position + r.transform.rotation * v : r.transform.TransformPoint(v);
                        var c = cam.transform.InverseTransformPoint(w);
                        sb.Append(c.x.ToString("F5")).Append(' ').Append(c.y.ToString("F5")).Append(' ').AppendLine(c.z.ToString("F5"));
                    }
                    n = vs.Length;
                }
                else sb.AppendLine($"r {(mod ? "mod" : "gun")} {r.gameObject.name.Replace(' ', '_')} 0 unreadable");
                tot += n;
                if (baked) UnityEngine.Object.Destroy(m);
            }
            File.WriteAllText(Path.Combine(dir, $"v_{id:00}_{tag}.txt"), sb.ToString());
            L($"[{id}] dump {tag}: {tot} vertices");
        }
        static List<(string, Action)> LevelSteps(int[] ids)
        {
            var s = new List<(string, Action)> { ("setup", () => { Directory.CreateDirectory(ShotDir); foreach (var f in Directory.GetFiles(ShotDir, "adsa_*.png")) File.Delete(f); }) };
            foreach (var id0 in ids)
            {
                int id = id0;
                s.AddRange(Equip(id, "level"));
                foreach (var att0 in new string[] { null, "holo", "ace_sight", "sr20_scope" })
                {
                    var att = att0; var tag = att ?? "vanilla";
                    s.Add(($"set {id} {tag}", () => { AdsLab.ResetAll(id); Store.SetForTest(id, Cat.Sight, att); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { }));
                    s.Add(("aim", () => { try { Active()?.OnAimPressed(); } catch { } }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(("settle", StartSettle));
                    s.Add(($"level {id} {tag}", () =>
                    {
                        var dw = Active(); var cam = Camera.main;
                        if (dw == null || cam == null) return;
                        var up = cam.transform.InverseTransformDirection(dw.transform.rotation * Mount.Frame(id) * Vector3.up);
                        float canonUp = Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg;
                        L($"[{id}] LEVEL {tag}: canonUp={canonUp:F2} modelTilt={canonUp - Optics.ModelRoll[id]:F2}deg (0 = level; + = top leans right)");
                        Time.timeScale = 0f; Shot(id, tag);
                    }));
                    s.Add(($"mask {id} {tag}", () => { try { Mask(id, tag); } finally { Time.timeScale = 1f; } }));
                    s.Add(("release", () => { try { Active()?.OnAimReleased(); } catch { } }));
                    s.Add(("wait", () => { }));
                }
                s.Add(Cleanup(id));
            }
            s.AddRange(AttachAudit.SightShotSteps(ids));
            return s;
        }
        static List<(string, Action)> DumpSteps(int[] ids)
        {
            var s = new List<(string, Action)>();
            foreach (var id0 in ids)
            {
                int id = id0;
                s.AddRange(Equip(id, "dump"));
                foreach (var att0 in new string[] { null, "holo" })
                {
                    var att = att0; var tag = att ?? "vanilla";
                    s.Add(($"set {id} {tag}", () => { AdsLab.ResetAll(id); Store.SetForTest(id, Cat.Sight, att); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { }));
                    s.Add(("aim", () => { try { Active()?.OnAimPressed(); } catch { } }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(("settle", StartSettle));
                    s.Add(($"dump {id} {tag}", () => { Time.timeScale = 0f; try { Dump(id, tag); Shot(id, tag); } finally { } }));
                    s.Add(($"mask {id} {tag}", () => { try { Mask(id, tag); } finally { Time.timeScale = 1f; } }));
                    s.Add(("release", () => { try { Active()?.OnAimReleased(); } catch { } }));
                    s.Add(("wait", () => { }));
                }
                s.Add(Cleanup(id));
            }
            return s;
        }
        static List<(string, Action)> TiltSteps(int[] ids)
        {
            var s = new List<(string, Action)>();
            foreach (var id0 in ids)
            {
                int id = id0;
                s.AddRange(Equip(id, "tilt"));
                foreach (var (att, roll) in new (string, float)[] { (null, float.NaN), ("holo", float.NaN), ("holo", 0f), ("holo", -5f), ("holo", 5f) })
                {
                    var a = att; var r = roll; var tag = $"{a ?? "vanilla"} ap{r}";
                    s.Add(($"tilt set {id} {tag}", () => { Optics.ApRollTest = r; AdsLab.ResetAll(id); Store.SetForTest(id, Cat.Sight, a); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { }));
                    s.Add(("hip", () => Tilt(id, tag + " hip")));
                    s.Add(("aim", () => { try { Active()?.OnAimPressed(); } catch { } }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(("settle", StartSettle));
                    s.Add(($"tilt {id} {tag}", () => Tilt(id, tag + " ads")));
                    s.Add(("release", () => { try { Active()?.OnAimReleased(); } catch { } }));
                    s.Add(("wait", () => { }));
                }
                s.Add(("reset", () => Optics.ApRollTest = 0f));
                s.Add(Cleanup(id));
            }
            return s;
        }

        // ---------- 左手（アングルフォアグリップ） ----------
        // ---------- アングルフォアグリップの左手：既存の武器と同じ「手首とグリップの位置関係」に合わせる ----------
        //   FP_AFG_REF=0,10（手本） FP_AFG_TRY=30:0,36:2:0/-10/20（武器:手本[:足し分 mm]）
        static readonly Dictionary<int, (Vector3 p, Quaternion r)> _afgRel = new();
        static readonly Dictionary<int, (int, Vector3)> _afgKeep = Grips.AfgDonor.ToDictionary(k => k.Key, k => k.Value);
        static bool AfgRel(int id, out Vector3 p, out Quaternion r)
        {
            p = default; r = Quaternion.identity; var dw = Active(); if (dw == null) return false;
            var root = dw.transform; var lh = Refs.Fps.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Left_Hand");
            var ag = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == Mount.Prefix + "agrip"); if (lh == null || ag == null) return false;
            var b = Lab.MeshBounds(ag, root); var fi = Quaternion.Inverse(Mount.Frame(id)); var c = fi * b.center; float top = Mathf.Max((fi * b.min).y, (fi * b.max).y); p = fi * root.InverseTransformPoint(lh.position) - new Vector3(c.x, top, c.z); r = Quaternion.Inverse(root.rotation) * lh.rotation; return true;
        }
        internal static List<(string, Action)> AfgSteps()
        {
            var s = new List<(string, Action)> { ("afg setup", () => Directory.CreateDirectory(ShotDir)) };
            void Set(int id, bool equip) { s.Add(("afg set " + id, () => { AdsLab.ResetAll(id); Store.SetForTest(id, Cat.Grip, "angled_grip"); Tracker.ApplyAll(); })); s.Add(("wait", () => { })); s.Add(("wait", () => { })); s.Add(("settle", StartSettle)); }
            foreach (var id0 in Parse("FP_AFG_REF", new[] { 0, 10 }).OrderBy(x => x))
            {
                int id = id0; if (!Catalog.For(id, Cat.Grip).Any(x => x.Id == "angled_grip")) continue;
                s.AddRange(Equip(id, "afg")); Set(id, true);
                s.Add(($"afg ref {id}", () => { if (AfgRel(id, out var p, out var r)) { _afgRel[id] = (p, r); L($"[{id}] AFGREF wrist-grip={V(p)} rot={r.eulerAngles}"); } Hand(id, "ref"); ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, $"hand_{id:00}_ref_fp.png")); }));
                s.Add(("wait", () => { })); s.Add(Cleanup(id)); s.Add(("wait", () => { }));
            }
            foreach (var g in (Environment.GetEnvironmentVariable("FP_AFG_TRY") ?? "30:0,30:10,36:0,36:10").Split(',').Select(x => x.Split(':')).GroupBy(x => int.Parse(x[0])))
            {
                int id = g.Key; s.AddRange(Equip(id, "afg")); Set(id, true);
                s.Add(($"afg now {id}", () => { if (AfgRel(id, out var p, out var r)) L($"[{id}] AFGNOW wrist-grip={V(p)} rot={r.eulerAngles}"); Hand(id, "now"); ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, $"hand_{id:00}_now_fp.png")); }));
                s.Add(("wait", () => { }));
                foreach (var d0 in g)
                {
                    int d = int.Parse(d0[1]); var extra = Vector3.zero; string tag = "from" + d;
                    if (d0.Length > 2) { var v = d0[2].Split('/').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); extra = new Vector3(v[0], v[1], v[2]) / 1000f; tag += "_" + string.Join("_", d0[2].Split('/')); }
                    bool abs = d0.Length > 3;
                    for (int k = 0; k < 2; k++)
                    {
                        int kk = k;
                        s.Add(($"afg try {id}<-{d} {k}", () =>
                        {
                            if (kk == 0) Grips.AfgDonor[id] = (d, Vector3.zero);
                            else if (AfgRel(id, out var p, out _) && (_afgRel.TryGetValue(d, out var t) || abs)) { var e = Mount.Frame(id) * ((abs ? Vector3.zero : t.p) + extra - p); Grips.AfgDonor[id] = (d, Grips.AfgDonor[id].adj + e); L($"[{id}<-{d}] AFGTRY {kk}: off by {V(e)} -> adj {V(Grips.AfgDonor[id].adj)}"); }
                            Tracker.ApplyAll();
                        }));
                        s.Add(("wait", () => { })); s.Add(("settle", StartSettle));
                    }
                    s.Add(($"afg shot {id}<-{d}", () => { if (AfgRel(id, out var p, out var r)) L($"[{id}<-{d}] AFGDONE {tag} wrist-grip={V(p)} rot={r.eulerAngles} adj={V(Grips.AfgDonor[id].adj)}"); Hand(id, tag); ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, $"hand_{id:00}_{tag}_fp.png")); }));
                    s.Add(("wait", () => { }));
                }
                s.Add(("afg off", () => { if (_afgKeep.TryGetValue(id, out var kp)) Grips.AfgDonor[id] = kp; else Grips.AfgDonor.Remove(id); })); s.Add(Cleanup(id)); s.Add(("wait", () => { }));
            }
            return s;
        }

        static List<(string, Action)> HandSteps(HashSet<int> ids)
        {
            var s = new List<(string, Action)> { ("hand setup", () => Directory.CreateDirectory(ShotDir)) };
            foreach (var wi in Tracker.Inv.WeaponData.Weapons.ToArray())
            {
                var w = wi;
                if (!Catalog.Eligible(w) || !ids.Contains(w.Id)) continue;
                int id = w.Id;
                if (!Catalog.For(id, Cat.Grip).Any(a => a.Id == "angled_grip")) continue;
                s.AddRange(Equip(id, "hand"));
                foreach (var g in new[] { "angled_grip" })
                {
                    var gg = g;
                    s.Add(($"hand set {id} {gg}", () => { AdsLab.ResetAll(id); Store.SetForTest(id, Cat.Grip, gg == "" ? null : gg); Tracker.ApplyAll(); }));
                    s.Add(("wait", () => { })); s.Add(("wait", () => { }));
                    s.Add(($"hand settle {id}", StartSettle));
                    s.Add(($"hand {id} {gg}", () => Hand(id, gg == "" ? "none" : gg)));
                }
                s.Add(Cleanup(id));
                s.Add(("wait", () => { }));
            }
            return s;
        }

        static string V(Vector3 v) => $"({v.x * 1000f:F1},{v.y * 1000f:F1},{v.z * 1000f:F1})";
        internal static void Hand(int id, string grip)
        {
            var dw = Active();
            if (dw == null) { L($"[{id}] hand: no weapon"); return; }
            var root = dw.transform; var fi = Quaternion.Inverse(Mount.Frame(id));
            Vector3 C(Vector3 world) => fi * root.InverseTransformPoint(world);
            var lh = Refs.Fps.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Left_Hand");
            if (lh == null) { L($"[{id}] hand: no Left_Hand"); return; }
            var ag = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == Mount.Prefix + "agrip");
            string agS = "-";
            if (ag != null)
            {
                var b = Lab.MeshBounds(ag, root);
                var mn = fi * b.min; var mx = fi * b.max;
                var lo = Vector3.Min(mn, mx); var hi = Vector3.Max(mn, mx);
                agS = $"agrip min={V(lo)} max={V(hi)}";
            }
            float ax = Fits.Muzzles.TryGetValue(id, out var m) ? m.Axis : float.NaN, bx = Fits.Muzzles.TryGetValue(id, out var m2) ? m2.X : 0f;
            var bones = lh.GetComponentsInChildren<Transform>(true);
            var tips = bones.Where(t => t.childCount == 0).Select(t => (t.name, p: C(t.position))).ToList();
            float topY = tips.Count > 0 ? tips.Max(t => t.p.y) : float.NaN;
            L($"[{id}] hand {grip}: wrist={V(C(lh.position))} {agS} boreY={ax * 1000f:F1} boreX={bx * 1000f:F1} tipsMaxY={topY * 1000f:F1} tips={string.Join(" ", tips.Select(t => t.name + V(t.p)))}");
            // 横からの絵（手と武器。武器の左側から）
            try
            {
                var camGo = new GameObject("FPC_handShot"); var c = camGo.AddComponent<Camera>(); c.enabled = false;
                var lightGo = new GameObject("FPC_handLight"); var lt = lightGo.AddComponent<Light>(); lt.type = LightType.Directional; lt.intensity = 2f;
                var fr = root.rotation * Mount.Frame(id);
                var center = lh.position;
                var dir = fr * Vector3.left;
                camGo.transform.position = center + dir * 1.5f; camGo.transform.rotation = Quaternion.LookRotation(-dir, fr * Vector3.up);
                lightGo.transform.rotation = Quaternion.LookRotation(-dir - fr * Vector3.up * 0.5f, fr * Vector3.up);
                c.orthographic = true; c.orthographicSize = 0.12f; c.nearClipPlane = 0.5f; c.farClipPlane = 3f;
                c.cullingMask = 0; foreach (var r in Refs.Fps.GetComponentsInChildren<Renderer>(false)) c.cullingMask |= 1 << r.gameObject.layer;
                c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
                foreach (var (view, d2) in new[] { ("side", Vector3.left), ("under", Vector3.down), ("right", Vector3.right), ("front", (Vector3.forward + Vector3.left * 0.5f + Vector3.down * 0.35f).normalized) })
                {
                    var dd = fr * d2;
                    lightGo.transform.rotation = Quaternion.LookRotation(-dd - fr * Vector3.right * 0.2f, fr * Vector3.up); camGo.transform.position = center + dd * 1.5f; camGo.transform.rotation = Quaternion.LookRotation(-dd, d2 == Vector3.down ? fr * Vector3.forward : fr * Vector3.up);
                    var rt = new RenderTexture(600, 600, 24); c.targetTexture = rt; c.Render();
                    RenderTexture.active = rt; var tex = new Texture2D(600, 600, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 600, 600), 0, 0); tex.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(ShotDir, $"hand_{id:00}_{grip}_{view}.png"), ImageConversion.EncodeToPNG(tex));
                    c.targetTexture = null; rt.Release(); UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(tex);
                }
                UnityEngine.Object.Destroy(camGo); UnityEngine.Object.Destroy(lightGo);
            }
            catch (Exception e) { L($"[{id}] hand shot failed {e.Message}"); }
        }
    }
}
