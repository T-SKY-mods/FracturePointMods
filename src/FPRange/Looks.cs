using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FPModOption;
using UnityEngine;

namespace FPRange
{
    // 敵の見た目：遊ぶ人の PC のゲームのファイルから別スレッドで読み（GameFile）、1 フレームに 1 つずつ組み立てる
    public static class Looks
    {
        static Task<GameFile.Look> _task; static GameFile.Look _look; static List<string> _texLeft;
        static readonly Dictionary<string, Texture2D> _tex = new(); static readonly Dictionary<string, Material> _mat = new(); static readonly Dictionary<string, Mesh[]> _mesh = new();
        static double _worst, _sum;
        public static bool Failed { get; private set; }
        public static bool Ready => _look != null;
        public static bool Has(Kind k) => _look != null && _look.Parts.ContainsKey(k.Id);

        public static void Begin()
        {
            if (Failed || _look != null) return;
            if (_task == null) { var dir = Application.dataPath; _task = Task.Run(() => GameFile.Load(dir)); return; }
            if (_task.IsFaulted) { Failed = true; Core.Log("[range] the enemy looks could not be read from the game files: " + _task.Exception?.InnerException?.Message); return; }
            if (!_task.IsCompletedSuccessfully) return;
            _look = _task.Result; _task = null; _texLeft = new List<string>(_look.Tex.Keys);
            foreach (var p in _look.Problems) Core.Log("[range] " + p);
        }

        // 1 フレームぶん進める。part = 次に付ける部品の番号。すべて付いたら true。組み立てたメッシュと画像は残し、次に拠点へ戻ったときに使う
        public static bool Step(Kind k, Transform root, ref int part)
        {
            if (part >= k.Parts.Length) return true;
            var w = System.Diagnostics.Stopwatch.StartNew();
            if (_texLeft.Count > 0)
            {
                var name = _texLeft[^1]; _texLeft.RemoveAt(_texLeft.Count - 1); var t = _look.Tex[name];
                bool color = false; foreach (var q in Kinds.All) foreach (var m in q.Mats.Values) if (m.Base == name) color = true;
                var x = new Texture2D(t.W, t.H, (TextureFormat)t.Format, t.Mips, !color) { name = "FPRange_" + name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4, hideFlags = HideFlags.DontUnloadUnusedAsset };
                x.LoadRawTextureData(t.Data); x.Apply(false, true); _tex[name] = x; t.Data = null;
            }
            else
            {
                int i = part++;
                if (!_mesh.TryGetValue(k.Id, out var ms)) _mesh[k.Id] = ms = new Mesh[k.Parts.Length];
                var src = _look.Parts[k.Id];
                if (ms[i] == null) { ms[i] = MakeMesh(src[i].Geo); src[i] = (null, src[i].Mats); }
                var go = new GameObject(k.Parts[i].Mesh); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = ms[i];
                var mr = go.AddComponent<MeshRenderer>(); mr.enabled = false; mr.sharedMaterials = Array.ConvertAll(src[i].Mats, n => Mat(k, n));
            }
            _sum += w.Elapsed.TotalMilliseconds; _worst = Math.Max(_worst, w.Elapsed.TotalMilliseconds);
            if (part >= k.Parts.Length) Core.Log($"[range] look '{k.Id}' built ({_sum:0} ms over the frames so far, worst frame {_worst:0.0} ms)");
            return part >= k.Parts.Length;
        }

        static Mesh MakeMesh(GameFile.Geo g)
        {
            int n = g.Count; var v = new Vector3[n]; var nr = new Vector3[n]; var tg = new Vector4[n]; var uv = new Vector2[n];
            for (int i = 0; i < n; i++) { v[i] = new Vector3(g.Pos[i * 3], g.Pos[i * 3 + 1], g.Pos[i * 3 + 2]); nr[i] = new Vector3(g.Nrm[i * 3], g.Nrm[i * 3 + 1], g.Nrm[i * 3 + 2]); tg[i] = new Vector4(g.Tan[i * 4], g.Tan[i * 4 + 1], g.Tan[i * 4 + 2], g.Tan[i * 4 + 3]); uv[i] = new Vector2(g.Uv[i * 2], g.Uv[i * 2 + 1]); }
            var m = new Mesh { name = "FPRange_" + g.Name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            m.vertices = v; m.normals = nr; m.tangents = tg; m.uv = uv; m.subMeshCount = g.Tris.Length;
            for (int s = 0; s < g.Tris.Length; s++) m.SetTriangles(g.Tris[s], s);
            m.RecalculateBounds(); m.UploadMeshData(true); return m;
        }

        static Material _stand;
        public static Material StandMat()
        {
            if (_stand != null) return _stand;
            _stand = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "FPRange_Stand", hideFlags = HideFlags.DontUnloadUnusedAsset };
            _stand.SetColor("_BaseColor", new Color(0.16f, 0.16f, 0.17f, 1f)); _stand.SetFloat("_Metallic", 0.6f); _stand.SetFloat("_Smoothness", 0.45f); return _stand;
        }

        static Material Mat(Kind k, string name)
        {
            if (_mat.TryGetValue(k.Id + "/" + name, out var m) && m != null) return m;
            var d = k.Mats[name]; var auto = d.Auto ? Shader.Find("Universal Render Pipeline/Autodesk Interactive/AutodeskInteractive") : null;
            if (d.Auto && auto == null) Core.LogOnce("range-auto", "[range] Autodesk Interactive shader not loaded: plain Lit is used");
            m = new Material(auto != null ? auto : Shader.Find("Universal Render Pipeline/Lit")) { name = "FPRange_" + name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            void Tex(string prop, string tex, string kw) { if (tex == null) return; m.SetTexture(prop, _tex[tex]); if (kw != null) m.EnableKeyword(kw); }
            if (auto != null)
            {
                Tex("_MainTex", d.Base, null); m.SetColor("_Color", Color.white);
                Tex("_MetallicGlossMap", d.Mask, "_METALLICGLOSSMAP"); Tex("_SpecGlossMap", d.Rough, "_SPECGLOSSMAP"); Tex("_BumpMap", d.Normal, "_NORMALMAP"); Tex("_OcclusionMap", d.Occ, null);
                m.SetFloat("_Metallic", 0f);
            }
            else
            {
                Tex("_BaseMap", d.Base, null); m.SetColor("_BaseColor", new Color(d.Color.x, d.Color.y, d.Color.z, 1f)); m.SetTextureScale("_BaseMap", new Vector2(d.St.x, d.St.y)); m.SetTextureOffset("_BaseMap", new Vector2(d.St.z, d.St.w));
                Tex("_MetallicGlossMap", d.Auto ? null : d.Mask, "_METALLICSPECGLOSSMAP"); Tex("_BumpMap", d.Normal, "_NORMALMAP"); Tex("_OcclusionMap", d.Occ, "_OCCLUSIONMAP");
                m.SetFloat("_Smoothness", d.Auto ? 0.25f : d.Smb.x); m.SetFloat("_Metallic", Mathf.Clamp01(d.Smb.y)); m.SetFloat("_BumpScale", d.Smb.z);
            }
            return _mat[k.Id + "/" + name] = m;
        }
    }
}
