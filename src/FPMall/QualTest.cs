using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace FPMall
{
    // play5（autotest -Dev -Scenario mallqual）：
    //   2・3：画質をポテト以外にすると床の汚れが黒い四角の上に出る／床がちらつく → 画質ごとに同じ場所を撮って比べる（材質の状態も記録）
    //   1：通り道の壁の隙間 → 通り道を入口・奥から撮る
    public static class QualTest
    {
        public static void Register() { TestMode.ExternalScenarios["mallqual"] = Steps; }
        static void Log(string m) => Main.Log("[qual] " + m);
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static string ShotDir => Path.Combine(Config.Dir, "shots");
        internal static void Shot(string n) { Directory.CreateDirectory(ShotDir); ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, n + ".png")); }

        internal static GameObject _cam; internal static readonly List<Canvas> _hidden = new();
        static readonly List<(string name, Vector3 eye, Vector3 at)> _spots = new();
        internal static List<Transform> MallRooms()
        {
            var l = new List<Transform>();
            foreach (var lp in Core.FindAll<LevelElevator>().Where(e => e != null && e.levelParent != null).Select(e => e.levelParent).Distinct())
                for (int i = 0; i < lp.childCount; i++) { var c = lp.GetChild(i); if (c.gameObject.activeInHierarchy && Floor.IsMall(c.name)) l.Add(c); }
            return l;
        }
        internal static void MakeCam()
        {
            foreach (var c in Object.FindObjectsOfType<Canvas>()) if (c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay) { c.enabled = false; _hidden.Add(c); }
            var main = Camera.main;
            _cam = new GameObject("FPMall qual camera"); var cam = _cam.AddComponent<Camera>(); cam.useOcclusionCulling = false;   // 本編のカメラと同じ（切らないと、棚などが写真にだけ写らなかった）
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 120f; cam.depth = 100f; cam.fieldOfView = 70f;
            if (main != null) { cam.cullingMask = main.cullingMask; cam.fieldOfView = main.fieldOfView; }
            try { var d = cam.GetUniversalAdditionalCameraData(); d.renderPostProcessing = true; var md = main != null ? main.GetUniversalAdditionalCameraData() : null; if (md != null) { d.volumeLayerMask = md.volumeLayerMask; d.antialiasing = md.antialiasing; } } catch (Exception e) { Log("camera data: " + e.Message); }
            var fl = new GameObject("FPMall qual flashlight"); fl.transform.SetParent(_cam.transform, false); fl.transform.localPosition = new Vector3(0.25f, -0.2f, 0f);
            var l = fl.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 50f; l.range = 25f; l.intensity = 5f; l.color = new Color(1f, 0.96f, 0.9f); l.shadows = LightShadows.Soft;
        }
        static void Spots()
        {
            _spots.Clear(); var rooms = MallRooms();
            // 床の汚れ（まとめた貼り物のうち床に寝ている物）：面積の大きい順に 5 か所。服の店は床の中心も
            var dec = new List<(Renderer r, Transform room)>();
            foreach (var rm in rooms) foreach (var r in rm.GetComponentsInChildren<MeshRenderer>(false)) if (r.enabled && r.name.StartsWith("decals merged") && r.bounds.size.y < 0.15f && r.bounds.size.x * r.bounds.size.z > 4f) dec.Add((r, rm));
            int k = 0;
            foreach (var (r, rm) in dec.OrderByDescending(x => x.r.bounds.size.x * x.r.bounds.size.z).Take(5))
            {
                var c = r.bounds.center; var eye = c + new Vector3(1.3f, 1.6f, 1.1f);
                _spots.Add(($"floor{k++}_{rm.name.Replace("(Clone)", "")}", eye, c));
                Log($"floor spot {k - 1}: {rm.name} {r.name} size {r.bounds.size} mat {Desc(r.sharedMaterial)}");
            }
            // 切り抜きの貼り物（紙くず・がれき・ガラス片）：まとめる前の 1 枚ずつの位置。部屋ごとに 1 か所、8 部屋まで（真上寄りから見下ろす）
            int cc = 0;
            foreach (var rm in rooms)
            {
                if (cc >= 8) break;
                var q = rm.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.sharedMaterial != null && r.GetComponent<MeshFilter>()?.sharedMesh?.name == "FPMall quad" && Vector3.Dot(r.transform.forward, Vector3.down) > 0.9f
                    && new[] { "gen_d_papers", "gen_d_debris", "gen_d_trash", "gen_d_glass_shards", "gen_d_leaves" }.Any(k => r.sharedMaterial.name.Contains(k)) && r.transform.lossyScale.x > 0.8f);
                if (q == null) continue;
                var c = q.transform.position; _spots.Add(($"cut{cc++}_{rm.name.Replace("(Clone)", "")}", c + new Vector3(0.9f, 1.7f, 0.7f), c));
                Log($"cut spot {cc - 1}: {rm.name} {q.sharedMaterial.name} size {q.transform.lossyScale} mat {Desc(q.sharedMaterial)}");
            }
            foreach (var rm in rooms.Where(r => r.name.StartsWith("Shop_Apparel")).Take(2))
            {
                var c = rm.position + new Vector3(0f, 0f, 0f); _spots.Add(($"apparel_{rm.name.Replace("(Clone)", "")}", c + new Vector3(1.5f, 1.6f, 1.5f), c));
                foreach (var r in rm.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled && r.bounds.size.y < 0.05f && Mathf.Abs(r.bounds.center.y - rm.position.y) < 0.05f).Take(30))
                    Log($"apparel floor-level renderer: {r.name} y {r.bounds.center.y - rm.position.y:0.0000} size {r.bounds.size} mat {Desc(r.sharedMaterial)}");
            }
            // 通り道：通り道の壁の組（部屋の中の座標で x が 3.8 m 離れた同じ z の 2 枚）
            int p = 0;
            foreach (var rm in rooms.Where(r => r.name.StartsWith("Mall_")))
            {
                var pw = rm.GetComponentsInChildren<Transform>(false).Where(t => t.name == "passage wall").Select(t => rm.InverseTransformPoint(t.position)).ToList();
                foreach (var a in pw) foreach (var b in pw)
                {
                    if (!(b.x - a.x > 3.6f && b.x - a.x < 4.0f && Mathf.Abs(a.z - b.z) < 0.05f)) continue;
                    float o = (a.x + b.x) / 2f, sz = Mathf.Sign(a.z), bz = (Kit.InfoOf(rm.name.Replace("(Clone)", ""))?.SZ ?? 17f) / 2f;
                    Vector3 W(float x, float y, float z) => rm.TransformPoint(new Vector3(x, y, z));
                    float zIn = a.z - sz * 2.5f;   // 通り道の手前（歩く所）
                    _spots.Add(($"passage{p}_in", W(o, 1.6f, zIn), W(o, 1.4f, a.z + sz * 3f)));
                    _spots.Add(($"passage{p}_L", W(o + 1.2f, 1.6f, a.z - sz * 0.5f), W(o - 2.1f, 1.5f, a.z - sz * 1.2f)));
                    _spots.Add(($"passage{p}_R", W(o - 1.2f, 1.6f, a.z - sz * 0.5f), W(o + 2.1f, 1.5f, a.z - sz * 1.2f)));
                    // play5 1：通り道の入口の横、正面の壁に沿って立ち、通り道の壁の端（隙間）を斜めに見る
                    var tw = rm.GetComponentsInChildren<Transform>(false).First(t => t.name == "passage wall" && (rm.InverseTransformPoint(t.position) - a).sqrMagnitude < 0.01f);
                    float zF = Mathf.Abs(a.z) - Mathf.Abs(tw.localScale.z) / 2f;   // 通り道の壁の手前の端（歩く所の側）
                    foreach (var e in new[] { -1f, 1f })
                    {
                        _spots.Add(($"passage{p}_hug{(e < 0 ? "L" : "R")}", W(o + e * 2.7f, 1.6f, sz * (zF - 0.35f)), W(o + e * 1.2f, 1.4f, sz * (zF + 1.2f))));
                        _spots.Add(($"passage{p}_in{(e < 0 ? "L" : "R")}", W(o - e * 1.0f, 1.6f, sz * (zF + 0.6f)), W(o + e * 2.0f, 1.3f, sz * (zF + 0.05f))));
                    }
                    _spots.Add(($"passage{p}_back", W(o, 1.6f, sz * (bz - 0.8f)), W(o, 1.4f, a.z - sz * 4f)));
                    Log($"passage {p}: {rm.name} o {o:0.0} side {sz}");
                    p++;
                    if (p >= 8) break;
                }
            }
            Log($"spots {_spots.Count}");
        }
        static string Desc(Material m)
        {
            if (m == null) return "null";
            string f(string n) => m.HasProperty(n) ? m.GetFloat(n).ToString("0.##") : "-";
            return $"{m.name} [{m.shader?.name}] q{m.renderQueue} surf {f("_Surface")} blend {f("_Blend")} src {f("_SrcBlend")} dst {f("_DstBlend")} zw {f("_ZWrite")} clip {f("_AlphaClip")} recvShadow {f("_ReceiveShadows")} kw [{string.Join(",", m.shaderKeywords)}]";
        }
        internal static void Diag(int q)
        {
            var rp = QualitySettings.renderPipeline; var cur = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            string urp = "";
            try { if (cur is UniversalRenderPipelineAsset u) urp = $"hdr {u.supportsHDR} msaa {u.msaaSampleCount} shadowDist {u.shadowDistance} addLights {u.additionalLightsRenderingMode} addShadows {u.supportsAdditionalLightShadows} depthTex {u.supportsCameraDepthTexture} opaqueTex {u.supportsCameraOpaqueTexture} scale {u.renderScale}"; } catch (Exception e) { urp = e.Message; }
            Log($"quality {q} -> level {QualitySettings.GetQualityLevel()} ({QualitySettings.names[QualitySettings.GetQualityLevel()]}), pipeline {(cur != null ? cur.name : "null")}, {urp}, texLimit {QualitySettings.globalTextureMipmapLimit}, shadows {QualitySettings.shadows}");
        }
        internal static void Apply(int q)
        {
            var gm = Object.FindObjectsOfType<Il2CppMichsky.UI.Heat.GraphicsManager>(true).FirstOrDefault();
            try { if (gm != null) { gm.ApplyPreset(q); Log($"ApplyPreset({q}) by the game"); } else { QualitySettings.SetQualityLevel(q, true); Log($"SetQualityLevel({q})"); } }
            catch (Exception e) { Log("apply: " + e.Message); QualitySettings.SetQualityLevel(q, true); }
        }
        static int _q0;
        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>();
            Wait(s, 4);
            s.Add(("start run", () =>
            {
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f;
                Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 18);
            s.Add(("ride up", () => PlayTest.Ride(PlayTest.Start)));
            Wait(s, 20);
            s.Add(("setup", () =>
            {
                G1Test.PickCard(); try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { }
                Check("the floor is the mall", Floor.Active);
                Check($"no long narrow gaps left between walls (left {Play3Fix.WallSlitsLeft})", Play3Fix.WallSlitsLeft == 0);
                { var ct = Lib.CutTemplate(); Check($"cut-out decals use a cut-out material of the game ({(ct != null ? ct.name : "none")})", ct != null); }
                _q0 = QualitySettings.GetQualityLevel(); Log($"quality levels: {string.Join(", ", QualitySettings.names)}; current {_q0}");
                Spots(); MakeCam();
            }));
            int nq = QualitySettings.names.Length; if (nq < 2) nq = 6;
            foreach (int q in new[] { 0, 2, nq - 1 })
            {
                int qq = q;
                s.Add(($"quality {qq}", () => { Apply(qq); }));
                Wait(s, 3);
                s.Add(($"diag {qq}", () => Diag(qq)));
                for (int i = 0; i < 90; i++)
                {
                    int ii = i;
                    s.Add(($"shot q{qq} {ii}", () =>
                    {
                        if (ii >= _spots.Count || _cam == null) return;
                        var sp = _spots[ii]; if (qq != 0 && sp.name.StartsWith("passage")) return;
                        _cam.transform.position = sp.eye; _cam.transform.rotation = Quaternion.LookRotation(sp.at - sp.eye);
                    }));
                    s.Add(($"shot q{qq} {ii} take", () => { if (ii < _spots.Count && !(qq != 0 && _spots[ii].name.StartsWith("passage"))) Shot($"q{qq}_{_spots[ii].name}"); }));
                }
            }
            s.Add(("restore quality", () => { Apply(_q0); foreach (var c in _hidden) if (c != null) c.enabled = true; if (_cam != null) Object.Destroy(_cam); }));
            Wait(s, 2);
            return s;
        }
    }
}
