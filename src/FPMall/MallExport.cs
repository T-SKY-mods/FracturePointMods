#if MALLEXPORT
// 作業用：組み上がった部屋を Unity エディタ（unity_mall、手元だけ）へ渡す。配布版には入らない（csproj の MallExport=true のときだけ）
//   形は .fpm、画像は png、部屋は room.json（親子・位置・材質・当たり・光・湧き位置）
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FPMall
{
    public static class MallExport
    {
        static string _out; static readonly Dictionary<IntPtr, string> _mesh = new(); static readonly Dictionary<IntPtr, string> _tex = new();
        static int _failMesh, _gpuMesh; static readonly HashSet<string> _failNames = new();
        static string F(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => $"[{F(v.x)},{F(v.y)},{F(v.z)}]";
        static string C(Color v) => $"[{F(v.r)},{F(v.g)},{F(v.b)},{F(v.a)}]";
        static string Q(string s) => "\"" + (s ?? "").Replace("\\", "/").Replace("\"", "'").Replace("\n", " ") + "\"";

        public static void Run(string dir, IEnumerable<GameObject> rooms)
        {
            _out = dir; Directory.CreateDirectory(Path.Combine(dir, "mesh")); Directory.CreateDirectory(Path.Combine(dir, "tex")); Directory.CreateDirectory(Path.Combine(dir, "rooms"));
            int n = 0;
            foreach (var r in rooms)
            {
                try { File.WriteAllText(Path.Combine(dir, "rooms", r.name + ".json"), Room(r.transform)); n++; }
                catch (Exception e) { Main.Log("[export] " + r.name + ": " + e); }
            }
            Main.Log($"[export] rooms {n}, meshes {_mesh.Count} (read back from the GPU {_gpuMesh}, failed {_failMesh}: {string.Join(", ", _failNames.Take(8))}), textures {_tex.Count}");
        }

        static string Room(Transform root)
        {
            var inf = Kit.InfoOf(root.name); var sb = new StringBuilder();
            sb.Append("{\"name\":" + Q(root.name) + ",\"zone\":" + Q(Compose.ZoneOf(root.name)));
            if (inf != null) sb.Append($",\"sx\":{F(inf.SX)},\"sz\":{F(inf.SZ)},\"h\":{F(inf.H)},\"doors\":[" + string.Join(",", inf.Cons.Select(c => $"{{\"side\":\"{c.side}\",\"off\":{F(c.off)}}}")) + "]");
            sb.Append(",\"nodes\":[");
            var list = new List<(Transform t, int parent)>(); Walk(root, -1, list);
            for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(",\n"); Node(sb, list[i].t, list[i].parent, i == 0); }
            return sb.Append("]}").ToString();
        }
        static void Walk(Transform t, int parent, List<(Transform, int)> l)
        {
            if (parent >= 0 && !t.gameObject.activeSelf) return;
            int me = l.Count; l.Add((t, parent)); for (int i = 0; i < t.childCount; i++) Walk(t.GetChild(i), me, l);
        }
        static void Node(StringBuilder sb, Transform t, int parent, bool isRoot)
        {
            sb.Append($"{{\"n\":{Q(t.name)},\"p\":{parent},\"pos\":{(isRoot ? "[0,0,0]" : V(t.localPosition))},\"rot\":[{F(t.localRotation.x)},{F(t.localRotation.y)},{F(t.localRotation.z)},{F(t.localRotation.w)}],\"scl\":{V(t.localScale)}");
            var mr = t.GetComponent<MeshRenderer>(); var mf = t.GetComponent<MeshFilter>();
            if (mr != null && mf != null && mr.enabled && mf.sharedMesh != null)
            {
                bool show = true; var lod = t.GetComponentInParent<LODGroup>();
                if (lod != null) { var ls = lod.GetLODs(); bool inAny = false, in0 = false; for (int i = 0; i < ls.Length; i++) foreach (var r in ls[i].renderers) if (r != null && r.Pointer == mr.Pointer) { inAny = true; if (i == 0) in0 = true; } if (inAny && !in0) show = false; }
                var id = show ? MeshId(mf.sharedMesh) : null;
                if (id != null) { sb.Append($",\"mesh\":{Q(id)},\"mats\":[" + string.Join(",", mr.sharedMaterials.Select(Mat)) + "]"); }
            }
            var cols = t.GetComponents<Collider>(); var cs = new List<string>();
            foreach (var c in cols)
            {
                if (!c.enabled) continue; string tr = c.isTrigger ? "true" : "false";
                if (c.TryCast<BoxCollider>() is BoxCollider b) cs.Add($"{{\"k\":\"box\",\"c\":{V(b.center)},\"s\":{V(b.size)},\"t\":{tr}}}");
                else if (c.TryCast<SphereCollider>() is SphereCollider s) cs.Add($"{{\"k\":\"sphere\",\"c\":{V(s.center)},\"s\":[{F(s.radius)},0,0],\"t\":{tr}}}");
                else if (c.TryCast<CapsuleCollider>() is CapsuleCollider cp) cs.Add($"{{\"k\":\"capsule\",\"c\":{V(cp.center)},\"s\":[{F(cp.radius)},{F(cp.height)},{cp.direction}],\"t\":{tr}}}");
                else if (c.TryCast<MeshCollider>() is MeshCollider m && m.sharedMesh != null) { var id = MeshId(m.sharedMesh); if (id != null) cs.Add($"{{\"k\":\"mesh\",\"m\":{Q(id)},\"x\":{(m.convex ? "true" : "false")},\"t\":{tr}}}"); }
            }
            if (cs.Count > 0) sb.Append(",\"cols\":[" + string.Join(",", cs) + "]");
            var li = t.GetComponent<Light>();
            if (li != null && li.enabled) sb.Append($",\"light\":{{\"k\":{(int)li.type},\"col\":{C(li.color)},\"i\":{F(li.intensity)},\"r\":{F(li.range)},\"a\":{F(li.spotAngle)},\"sh\":{(li.shadows != LightShadows.None ? "true" : "false")}}}");
            string mark = t.name.StartsWith("FPMall loot") ? "loot" : t.name.StartsWith("FPMall search") ? "search" : t.name.StartsWith("FPMall spawner") ? "enemy" : t.name.StartsWith("FPMall elevator") ? "elevator" : null;
            if (mark != null) sb.Append($",\"mark\":\"{mark}\"");
            sb.Append('}');
        }

        static string Mat(Material m)
        {
            if (m == null) return "null";
            Texture bt = null; foreach (var p in new[] { "_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo" }) if (m.HasProperty(p)) { bt = m.GetTexture(p); if (bt != null) break; }
            var col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            var em = m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_EMISSION") ? m.GetColor("_EmissionColor") : Color.black;
            var st = m.HasProperty("_BaseMap") ? m.GetTextureScale("_BaseMap") : Vector2.one; var so = m.HasProperty("_BaseMap") ? m.GetTextureOffset("_BaseMap") : Vector2.zero;
            string mode = m.renderQueue >= 2950 ? "blend" : m.IsKeywordEnabled("_ALPHATEST_ON") || m.renderQueue >= 2440 ? "cut" : "opaque";
            float sm = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0.2f;
            return $"{{\"n\":{Q(m.name)},\"sh\":{Q(m.shader != null ? m.shader.name : "")},\"tex\":{(bt != null ? Q(TexId(bt)) : "null")},\"col\":{C(col)},\"em\":{C(em)},\"st\":[{F(st.x)},{F(st.y)},{F(so.x)},{F(so.y)}],\"mode\":\"{mode}\",\"sm\":{F(sm)}}}";
        }
        static string TexId(Texture t)
        {
            if (_tex.TryGetValue(t.Pointer, out var id)) return id;
            id = null;
            try
            {
                int w = Mathf.Min(1024, t.width), h = Mathf.Max(1, Mathf.RoundToInt(w * (float)t.height / t.width));
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(t, rt);
                var prev = RenderTexture.active; RenderTexture.active = rt; var rd = new Texture2D(w, h, TextureFormat.RGBA32, false); rd.ReadPixels(new Rect(0, 0, w, h), 0, 0); rd.Apply(); RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                id = "t" + _tex.Count; File.WriteAllBytes(Path.Combine(_out, "tex", id + ".png"), ImageConversion.EncodeToPNG(rd)); Object.DestroyImmediate(rd);
            }
            catch (Exception e) { Main.Log("[export] tex " + t.name + ": " + e.Message); id = null; }
            _tex[t.Pointer] = id; return id;
        }

        static string MeshId(Mesh m)
        {
            if (_mesh.TryGetValue(m.Pointer, out var id)) return id;
            id = null;
            try
            {
                Vector3[] v, n; Vector2[] uv; var subs = new List<int[]>();
                if (m.isReadable)
                {
                    v = m.vertices; n = m.normals; uv = m.uv; for (int s = 0; s < m.subMeshCount; s++) subs.Add(m.GetTriangles(s));
                }
                else try { Gpu(m, out v, out n, out uv, subs); _gpuMesh++; }
                    catch (Exception e)
                    {   // 読めない形（本編の 4 種類）：同じ大きさの箱で代わりにする
                        if (_failNames.Add(m.name)) Main.Log("[export] mesh " + m.name + " exported as its bounding box: " + e.Message); _failMesh++; subs.Clear();
                        var bc = m.bounds.center; var bx = m.bounds.extents; v = new Vector3[8]; for (int i = 0; i < 8; i++) v[i] = bc + new Vector3((i & 1) == 0 ? -bx.x : bx.x, (i & 2) == 0 ? -bx.y : bx.y, (i & 4) == 0 ? -bx.z : bx.z); n = null; uv = null;
                        subs.Add(new[] { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5 }); for (int s = 1; s < m.subMeshCount; s++) subs.Add(Array.Empty<int>());
                    }
                id = "m" + _mesh.Count;
                using var w = new BinaryWriter(File.Create(Path.Combine(_out, "mesh", id + ".fpm")));
                bool hn = n != null && n.Length == v.Length, hu = uv != null && uv.Length == v.Length;
                w.Write(new[] { (byte)'F', (byte)'P', (byte)'M', (byte)'1' }); w.Write(v.Length); w.Write((hn ? 1 : 0) | (hu ? 2 : 0)); w.Write(subs.Count); foreach (var s in subs) w.Write(s.Length);
                foreach (var p in v) { w.Write(p.x); w.Write(p.y); w.Write(p.z); }
                if (hn) foreach (var p in n) { w.Write(p.x); w.Write(p.y); w.Write(p.z); }
                if (hu) foreach (var p in uv) { w.Write(p.x); w.Write(p.y); }
                foreach (var s in subs) foreach (var i in s) w.Write(i);
            }
            catch (Exception e) { _failMesh++; if (_failNames.Add(m.name) && _failNames.Count <= 3) Main.Log("[export] mesh " + m.name + ": " + e); id = null; }
            _mesh[m.Pointer] = id; return id;
        }
        static byte[] Read(GraphicsBuffer b)
        {
            var a = new Il2CppStructArray<byte>(b.count * b.stride); b.GetData(new Il2CppSystem.Array(a.Pointer)); b.Dispose(); return a;
        }
        static void Gpu(Mesh m, out Vector3[] v, out Vector3[] n, out Vector2[] uv, List<int[]> subs)
        {
            int vc = m.vertexCount; var bufs = new Dictionary<int, byte[]>();
            byte[] B(int s) { if (!bufs.TryGetValue(s, out var x)) bufs[s] = x = Read(m.GetVertexBuffer(s)); return x; }
            float[] Attr(VertexAttribute a, int want)
            {
                if (!m.HasVertexAttribute(a)) return null;
                int s = m.GetVertexAttributeStream(a), off = m.GetVertexAttributeOffset(a), dim = m.GetVertexAttributeDimension(a), st = m.GetVertexBufferStride(s); var f = m.GetVertexAttributeFormat(a); var b = B(s);
                var r = new float[vc * want];
                for (int i = 0; i < vc; i++) for (int k = 0; k < want && k < dim; k++)
                    {
                        int o = i * st + off;
                        r[i * want + k] = f == VertexAttributeFormat.Float32 ? BitConverter.ToSingle(b, o + k * 4) : f == VertexAttributeFormat.Float16 ? (float)BitConverter.ToHalf(b, o + k * 2) : f == VertexAttributeFormat.SNorm8 ? (sbyte)b[o + k] / 127f : f == VertexAttributeFormat.SNorm16 ? BitConverter.ToInt16(b, o + k * 2) / 32767f : f == VertexAttributeFormat.UNorm16 ? BitConverter.ToUInt16(b, o + k * 2) / 65535f : f == VertexAttributeFormat.UNorm8 ? b[o + k] / 255f : throw new Exception("format " + f);
                    }
                return r;
            }
            var p = Attr(VertexAttribute.Position, 3); var nn = Attr(VertexAttribute.Normal, 3); var uu = Attr(VertexAttribute.TexCoord0, 2);
            v = new Vector3[vc]; for (int i = 0; i < vc; i++) v[i] = new Vector3(p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);
            n = null; if (nn != null) { n = new Vector3[vc]; for (int i = 0; i < vc; i++) n[i] = new Vector3(nn[i * 3], nn[i * 3 + 1], nn[i * 3 + 2]); }
            uv = null; if (uu != null) { uv = new Vector2[vc]; for (int i = 0; i < vc; i++) uv[i] = new Vector2(uu[i * 2], uu[i * 2 + 1]); }
            bool i16 = m.indexFormat == IndexFormat.UInt16; var ib = Read(m.GetIndexBuffer());
            for (int s = 0; s < m.subMeshCount; s++)
            {
                int st = (int)m.GetIndexStart(s), ct = (int)m.GetIndexCount(s), bv = (int)m.GetBaseVertex(s); var l = new int[ct];
                for (int i = 0; i < ct; i++) l[i] = bv + (i16 ? BitConverter.ToUInt16(ib, (st + i) * 2) : BitConverter.ToInt32(ib, (st + i) * 4));
                subs.Add(m.GetTopology(s) == MeshTopology.Triangles ? l : Array.Empty<int>());
            }
        }
    }
}
#endif
