using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦の屋上の見取り図（autotest -Dev -Scenario botmap）：真上から撮り、出現地点・ナビメッシュの広さを非常口からの座標（外向き・横）で記録する
    public static class BotMapProbe
    {
        public static void Register() { TestMode.ExternalScenarios["botmap"] = Steps; }
        static void Log(string m) => Core.Log("[botmap] " + m);
        static readonly List<GameObject> _marks = new();
        static Camera _cam;

        // 世界の座標（建物は世界の軸に沿っている）：o = x、s = z
        static (float o, float s) Frame(Vector3 p) => (p.x, p.z);

        static void Mark(Vector3 p, Color c, float size)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(g.GetComponent<Collider>());
            g.transform.position = p + Vector3.up * 3f; g.transform.localScale = new Vector3(size, 0.2f, size);
            var r = g.GetComponent<Renderer>();
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (sh != null) r.material = new Material(sh);
            r.material.color = c;
            try { r.material.SetColor("_BaseColor", c); } catch { }
            _marks.Add(g);
        }

        static void Survey()
        {
                var phm = Object.FindObjectOfType<PlayerHealthManager>(); if (phm != null) phm.invincible = true;
                float y = Arena.DoorPosForTest.y;
                // ナビメッシュの広さ：非常口から外向き -10〜100m、横 ±60m を 2m ごとに調べる
                var vs = new List<Vector3>();
                {
                    for (float oo = -30f; oo <= 90f; oo += 2f) for (float ss = -70f; ss <= 70f; ss += 2f)
                    {
                        var q0 = new Vector3(oo, y, ss);
                        if (NavMesh.SamplePosition(q0, out var nh, 0.8f, NavMesh.AllAreas) && Mathf.Abs(nh.position.y - y) < 1.5f) vs.Add(nh.position);
                    }
                }
                float oMin = vs.Min(v => Frame(v).o), oMax = vs.Max(v => Frame(v).o), sMin = vs.Min(v => Frame(v).s), sMax = vs.Max(v => Frame(v).s);
                Log($"door {Arena.DoorPosForTest:F1} inward {Arena.InwardForTest:F2} navmesh roof verts {vs.Count}: out {oMin:0.0}..{oMax:0.0} side {sMin:0.0}..{sMax:0.0}");
                // 外向きの距離ごとの、横の広がり（ナビメッシュの頂点）
                for (float o = Mathf.Floor(oMin / 5f) * 5f; o <= oMax; o += 5f)
                {
                    var row = vs.Where(v => Frame(v).o >= o && Frame(v).o < o + 5f).Select(v => Frame(v).s).ToList();
                    if (row.Count > 0) Log($"  out {o,5:0}..{o + 5,3:0}: side {row.Min():0.0}..{row.Max():0.0} ({row.Count})");
                }
                var sp = Arena.SpawnPointsForTest;
                Log($"spawn points {sp.Count}: out {sp.Min(p => Frame(p).o):0.0}..{sp.Max(p => Frame(p).o):0.0} side {sp.Min(p => Frame(p).s):0.0}..{sp.Max(p => Frame(p).s):0.0}");
                foreach (var q in sp) Mark(q, new Color(1f, 1f, 0f), 0.6f);
                Mark(Arena.DoorPosForTest, Color.green, 2f);
                Mark(Arena.RoofStartForTest, Color.cyan, 1.5f);
                // 目盛り：外向き 10m ごとに白、横 10m ごとに灰
                var outward = Vector3.right; var side = Vector3.forward;
                for (int o = -20; o <= 80; o += 10) for (int k = -60; k <= 60; k += 10) Mark(new Vector3(o, y, k), o == 0 || k == 0 ? Color.white : new Color(0.6f, 0.6f, 0.6f), o == 0 && k == 0 ? 2f : 0.9f);
                // 真上のカメラ（画面の上が外向き）
                if (BotArena.Active) { oMin = BotArena.MinX; oMax = BotArena.MaxX; sMin = BotArena.MinZ; sMax = BotArena.MaxZ; }   // 遊べる範囲だけ
                for (float gx = Mathf.Ceil(oMin / 5f) * 5f; gx <= oMax; gx += 5f) for (float gz = Mathf.Ceil(sMin / 5f) * 5f; gz <= sMax; gz += 5f) Mark(new Vector3(gx, y, gz), new Color(0.3f, 0.8f, 1f), 0.35f);
                var center = new Vector3((oMin + oMax) / 2f, y, (sMin + sMax) / 2f);
                var go = new GameObject("botmap cam");
                _cam = go.AddComponent<Camera>();
                _cam.orthographic = true;
                _cam.orthographicSize = Mathf.Max((oMax - oMin) / 2f, (sMax - sMin) / 2f / _cam.aspect) + 1.5f;
                _cam.depth = 100f;
                _cam.farClipPlane = 300f;
                go.transform.position = center + Vector3.up * 80f;
                go.transform.rotation = Quaternion.LookRotation(Vector3.down, outward);
                Log($"camera at {center:F1} size {_cam.orthographicSize:0.0}");
        }

        // 0.5m ごとの見取り図（行 = z、上が +z。列 = x、左が小さい x）
        //   # 低い所も高い所もふさがる（立っても隠れる）、o 低い所だけ（しゃがむと隠れる）、^ 高い所だけ、. 歩ける、空白 歩けない
        static void Grid()
        {
            try
            {
                float y = Arena.DoorPosForTest.y;
                int mask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Player", "Enemy", "Ignore Raycast", "UI");
                float x0 = BotArena.MinX, x1 = BotArena.MaxX, z0 = BotArena.MinZ, z1 = BotArena.MaxZ;
                Log($"grid x {x0:0.0}..{x1:0.0} z {z0:0.0}..{z1:0.0} step 0.5 floor y {y:0.00}");
                var head = new System.Text.StringBuilder("        ");
                for (float x = x0; x <= x1; x += 0.5f) head.Append(Mathf.Abs(x - Mathf.Round(x / 5f) * 5f) < 0.26f ? "|" : " ");
                Log(head.ToString());
                for (float z = z1; z >= z0; z -= 0.5f)
                {
                    var row = new System.Text.StringBuilder($"{z,6:0.0}  ");
                    for (float x = x0; x <= x1; x += 0.5f)
                    {
                        var c = new Vector3(x, y, z);
                        bool lo = Physics.CheckBox(c + Vector3.up * 0.55f, new Vector3(0.24f, 0.35f, 0.24f), Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                        bool hi = Physics.CheckBox(c + Vector3.up * 1.5f, new Vector3(0.24f, 0.35f, 0.24f), Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                        bool nav = NavMesh.SamplePosition(c, out var nh, 0.35f, NavMesh.AllAreas) && Mathf.Abs(nh.position.y - y) < 0.6f;
                        row.Append(lo && hi ? '#' : lo ? 'o' : hi ? '^' : nav ? '.' : ' ');
                    }
                    Log(row.ToString());
                }
                int blocked = 0, all = 0;
                foreach (var p in Arena.SpawnPointsForTest) { all++; if (BotMatch.Blocked(p)) blocked++; }
                Log($"spawn points blocked {blocked}/{all}");
            }
            catch (Exception e) { Log("grid failed: " + e); }
        }

        // 頭の当たりと、見た目の頭（首より上で、頭の骨の近くの頂点）のずれ。ずれ（m）と説明
        public static (float err, string desc) HeadCheck(Bot b)
        {
            var bones = b.BonesForTest();
            if (!bones.TryGetValue("head", out var hb)) return (99f, "no head bone");
            bones.TryGetValue("neck", out var nb);
            var verts = new List<Vector3>();
            foreach (var smr in b.Go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || !smr.enabled) continue;
                var m = new Mesh(); smr.BakeMesh(m, true);
                var mx = smr.transform.localToWorldMatrix;
                foreach (var v in m.vertices) { var w = mx.MultiplyPoint3x4(v); if (Vector3.Distance(w, hb.position) < 0.3f && w.y > (nb != null ? nb.position.y + 0.03f : hb.position.y - 0.05f)) verts.Add(w); }
                Object.Destroy(m);
            }
            var hc = b.PartsForTest.FirstOrDefault(p => p.name == "head").col as SphereCollider;
            var tc = b.PartsForTest.FirstOrDefault(p => p.name == "torso").col as CapsuleCollider;
            if (hc == null || verts.Count < 20) return (99f, $"head sphere {hc != null} verts {verts.Count}");
            var vmin = new Vector3(verts.Min(v => v.x), verts.Min(v => v.y), verts.Min(v => v.z));
            var vmax = new Vector3(verts.Max(v => v.x), verts.Max(v => v.y), verts.Max(v => v.z));
            var vc = (vmin + vmax) / 2f;
            float err = Vector3.Distance(hc.bounds.center, vc);
            return (err, $"{b.Name}: root {b.Go.transform.position:F2} head bone {hb.position:F2} neck {nb?.position:F2} sphere {hc.bounds.center:F2} r {hc.radius * hc.transform.lossyScale.x:0.00} torso top {(tc != null ? tc.bounds.max.y : 0f):0.00} head mesh {vc:F2} size {(vmax - vmin):F2} ({verts.Count} verts) off {err:0.00}m");
        }
        static void Head()
        {
            try { foreach (var b in BotMatch.BotsForTest.Take(2)) if (b.Go != null) Log(HeadCheck(b).desc); }
            catch (Exception e) { Log("head failed: " + e); }
        }

        static List<(string, System.Action)> Steps()
        {
            BotMatch.PrepSeconds = 9999f;
            var s = new List<(string, System.Action)>
            {
                ("focus tablet", () => { try { Tablet.TabletForTest?.Interact(); } catch { } }),
                ("page 3", () => Tablet.ChooseSkillForTest(1)),
                ("start", () => Object.FindObjectOfType<ButtonStartEndlessMode>()?.StartEndlessRun()),
            };
            for (int i = 0; i < 16; i++) s.Add(("wait load", () => { }));
            for (int i = 0; i < 24; i++) s.Add(("wait match", () => { if (BotMatch.Now == BotMatch.State.Prep && BotMatch.BotsForTest.Count > 0) TestMode.SkipWaitsForTest(); }));
            s.Add(("survey", Survey));
            s.Add(("shot", () => { Directory.CreateDirectory(Path.Combine(Core.Dir, "shots")); ScreenCapture.CaptureScreenshot(Path.Combine(Core.Dir, "shots", "botmap_top.png")); }));
            s.Add(("wait", () => { }));
            s.Add(("grid", Grid));
            s.Add(("head", Head));
            s.Add(("objects", () =>
            {
                // 屋上の物（高さ 0.6m 以上、床に立つ物）の一覧：外向き・横の位置と大きさ
                float y = Arena.DoorPosForTest.y;
                var seen = new HashSet<string>();
                foreach (var c in Object.FindObjectsOfType<Collider>())
                {
                    if (c == null || c.isTrigger || !c.enabled) continue;
                    var b = c.bounds;
                    if (b.size.y < 0.6f || b.min.y > y + 1f || b.max.y < y + 0.3f || b.size.x > 60f || b.size.z > 60f) continue;
                    var (o, sd) = Frame(b.center);
                    if (o < -30f || o > 90f || Math.Abs(sd) > 70f) continue;
                    var key = $"{c.gameObject.name}|{o:0}|{sd:0}";
                    if (!seen.Add(key)) continue;
                    Log($"  obj '{c.gameObject.name}' parent '{c.transform.parent?.name}' layer {LayerMask.LayerToName(c.gameObject.layer)} out {o:0.0} side {sd:0.0} size {b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0}");
                }
                if (_cam != null) Object.Destroy(_cam.gameObject);
                foreach (var g in _marks) Object.Destroy(g);
            }));
            return s;
        }
    }
}
