using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 部屋パターンの手直し（追加依頼 2-3）：エディタで実物を見て決めた直しを config/room_fixes.json から部屋の元に当てる。見つからない物は記録に出す（黙って外れない）
    public static class RoomFix
    {
        static JsonDocument _doc; static bool _tried; public static int Done, Missed;
        public static void Apply(GameObject g)
        {
            if (Environment.GetEnvironmentVariable("FP_MALL_ROOMFIX") == "0") return;
            if (!_tried) { _tried = true; try { using var s = typeof(RoomFix).Assembly.GetManifestResourceStream("FPMall.room_fixes.json"); if (s != null) _doc = JsonDocument.Parse(s); } catch (Exception e) { Main.Log("[roomfix] " + e.Message); } }
            if (_doc == null || !_doc.RootElement.GetProperty("rooms").TryGetProperty(g.name, out var list)) return;
            foreach (var f in list.EnumerateArray())
            {
                if (f.TryGetProperty("add", out var add))
                {
                    var ap = f.GetProperty("at"); if (Kit.FixAdd(g, add.GetString(), ap[0].GetSingle(), ap[1].GetSingle(), f.TryGetProperty("yaw", out var ay) ? ay.GetSingle() : 0f, f.TryGetProperty("print", out var pr) ? pr.GetInt32() : 0)) Done++; else { Missed++; Main.Log($"[roomfix] {g.name}: could not add {add.GetString()}"); }
                    continue;
                }
                var n = f.GetProperty("n").GetString(); var at = f.GetProperty("at"); float x = at[0].GetSingle(), z = at[1].GetSingle();
                Transform best = null; float bd = 0.8f;
                foreach (var t in g.GetComponentsInChildren<Transform>(true))
                {
                    if (t == null || t == g.transform || !t.name.StartsWith(n)) continue;
                    var p = g.transform.InverseTransformPoint(t.position); float d = Mathf.Sqrt((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z)); if (d < bd) { bd = d; best = t; }
                }
                if (best == null) { Missed++; Main.Log($"[roomfix] {g.name}: '{n}' at ({x},{z}) not found"); continue; }
                Done++;
                if (f.TryGetProperty("del", out var del) && del.GetBoolean()) { Object.DestroyImmediate(best.gameObject); continue; }
                if (f.TryGetProperty("move", out var m)) best.position += g.transform.TransformVector(new Vector3(m[0].GetSingle(), m[1].GetSingle(), m[2].GetSingle()));
                if (f.TryGetProperty("yaw", out var y)) best.Rotate(0f, y.GetSingle(), 0f, Space.World);
            }
        }
    }
}
