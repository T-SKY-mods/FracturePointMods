using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 中の見える箱（装備ケース・工具箱・引き出し・機器の棚）に湧いた本物のアイテムを、普通に作った階で撮る（mallplay の中）
    public static class BoxLootShot
    {
        static readonly string[] Boxes = { "bl2_gear_case", "bl2_tool_chest", "bl2_stock_drawers", "bl2_av_cabinet" };
        static readonly List<(string n, Vector3 c, List<LootableItem> items)> _hit = new(); static GameObject _cam; static readonly List<Canvas> _off = new(); static int _n;
        static string Dir => Path.Combine(Config.Dir, "shots");
        public static void AddSteps(List<(string, Action)> s, Action<List<(string, Action)>, int> wait, Func<Transform> level, int max)
        {
            s.Add(("box loot find", () => Find(level())));
            for (int i = 0; i < max; i++) { int k = i; s.Add(("box loot cam", () => Aim(k))); wait(s, 1); s.Add(("box loot shot", () => { if (k < _hit.Count) { Directory.CreateDirectory(Dir); ScreenCapture.CaptureScreenshot(Path.Combine(Dir, $"box_{_n:00}_{_hit[k].n}.png")); _n++; } })); wait(s, 2); }
            s.Add(("box loot end", () => { if (_cam != null) Object.Destroy(_cam); _cam = null; foreach (var c in _off) if (c != null) c.enabled = true; _off.Clear(); foreach (var r in _ren) if (r != null) r.enabled = false; _ren.Clear(); }));
        }
        static readonly List<Renderer> _ren = new List<Renderer>();
        static void Find(Transform lp)
        {
            _hit.Clear(); if (lp == null) return; int boxes = 0;
            var items = lp.GetComponentsInChildren<LootableItem>(false).Where(x => x != null).ToList();
            foreach (var t in lp.GetComponentsInChildren<Transform>(false))
            {
                if (t == null || !t.name.StartsWith("cc0 ")) continue; string b = null; foreach (var x in Boxes) if (t.name.StartsWith("cc0 " + x)) b = x; if (b == null) continue; boxes++;
                var cs = t.GetComponentsInChildren<Collider>(false); if (cs.Length == 0) continue; var bd = cs[0].bounds; foreach (var r in cs) bd.Encapsulate(r.bounds);   // 開いた蓋の描画範囲は後ろの棚まで届く → 当たり判定（本体）の範囲で数える
                var inn = items.Where(x => { var p = x.transform.position; return p.x > bd.min.x && p.x < bd.max.x && p.z > bd.min.z && p.z < bd.max.z && p.y > bd.min.y && p.y < bd.max.y + 0.05f; }).ToList();
                if (inn.Count > 0) _hit.Add((b, bd.center, inn));
            }
            _hit.Sort((u, v) => v.items.Count.CompareTo(u.items.Count));
            var pick = new List<(string n, Vector3 c, List<LootableItem> items)>(); foreach (var h in _hit) if (pick.Count(q => q.n == h.n) < 2) pick.Add(h); int all = _hit.Count; _hit.Clear(); _hit.AddRange(pick);
            Main.Log($"[boxloot] boxes {boxes}, with items {all}: " + string.Join("; ", _hit.Select(h => h.n + " " + string.Join(",", h.items.Select(i => { var rr = i.GetComponentsInChildren<Renderer>(false); var b = rr.Length > 0 ? rr[0].bounds : new Bounds(i.transform.position, Vector3.zero); foreach (var r in rr) b.Encapsulate(r.bounds); return $"{i.name} y{i.transform.position.y - (h.c.y):+0.00;-0.00} r{rr.Count(r => r.enabled)} sz{b.size.x:0.00}x{b.size.y:0.00}x{b.size.z:0.00} top{b.max.y - h.c.y:+0.00;-0.00} act{i.gameObject.activeInHierarchy}"; })))));
        }
        static void Aim(int k)
        {
            if (k >= _hit.Count) return; var main = Camera.main;
            if (_cam == null)
            {
                foreach (var c in Object.FindObjectsOfType<Canvas>()) if (c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay) { c.enabled = false; _off.Add(c); }
                _cam = new GameObject("FPMall box camera"); var cam = _cam.AddComponent<Camera>(); cam.nearClipPlane = 0.03f; cam.farClipPlane = 80f; cam.depth = 100f; cam.fieldOfView = 55f;
                if (main != null) cam.cullingMask = main.cullingMask;
                try { var d = cam.GetUniversalAdditionalCameraData(); d.renderPostProcessing = true; var md = main != null ? main.GetUniversalAdditionalCameraData() : null; if (md != null) { d.volumeLayerMask = md.volumeLayerMask; d.antialiasing = md.antialiasing; } } catch { }
                var l = new GameObject("light").AddComponent<Light>(); l.transform.SetParent(_cam.transform, false); l.transform.localPosition = new Vector3(0.3f, 0.2f, 0f); l.type = LightType.Spot; l.spotAngle = 80f; l.innerSpotAngle = 20f; l.range = 12f; l.intensity = 3f; l.color = new Color(1f, 0.96f, 0.9f);
            }
            var at = _hit[k].c + Vector3.up * 0.1f; Vector3 best = at + new Vector3(0f, 1.1f, -1.3f); float bd = -1f;
            for (int a = 0; a < 16; a++)
            {
                var dir = Quaternion.Euler(0f, a * 22.5f, 0f) * Vector3.forward; var e = at + dir * 1.25f + Vector3.up * 1.0f;
                if (Physics.CheckSphere(e, 0.12f, ~0, QueryTriggerInteraction.Ignore)) continue;
                float free = Physics.Raycast(at + Vector3.up * 0.7f, dir, out var h, 4f, ~0, QueryTriggerInteraction.Ignore) ? h.distance : 4f; int see = 0; foreach (var it in _hit[k].items) { if (it == null) continue; var q = it.transform.position + Vector3.up * 0.04f; if (!Physics.Linecast(e, q, out var hh, ~0, QueryTriggerInteraction.Ignore) || (hh.point - q).magnitude < 0.12f) see++; } free += see * 10f; if (free > bd) { bd = free; best = e; }
            }
            _cam.transform.position = best; _cam.transform.rotation = Quaternion.LookRotation(at - best);
            foreach (var it in _hit[k].items) if (it != null) foreach (var r in it.GetComponentsInChildren<Renderer>(false)) if (!r.enabled) { r.enabled = true; _ren.Add(r); }   // 本編の距離の最適化（FIMSpace）は遠い物の描画を切る：プレイヤーが近づけば出る。写真の間だけ出す
        }
    }
}
