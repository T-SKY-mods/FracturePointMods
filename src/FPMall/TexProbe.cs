using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FPMall
{
    // 試験用（FP_MALL_TEXPROBE=1）：材質の鍵の組み合わせが本編にあるか、つやが本編とそろっているかを調べ、直した場合の見え方も撮る。配布物の動きは変えない
    internal static class TexProbe
    {
        static void Log(string m) => Main.Log("[tex] " + m);
        static readonly string[] Keep = { "_ALPHATEST_ON", "_EMISSION", "_METALLICSPECGLOSSMAP", "_NORMALMAP", "_OCCLUSIONMAP", "_SPECULAR_SETUP", "_SURFACE_TYPE_TRANSPARENT", "_ALPHAPREMULTIPLY_ON", "_DETAIL_MULX2", "_DETAIL_SCALED", "_PARALLAXMAP" };
        static string Kw(Material m) => string.Join(",", m.shaderKeywords.Where(k => Keep.Contains(k)).OrderBy(k => k));
        static float F(Material m, string n) => m.HasProperty(n) ? m.GetFloat(n) : -1f;
        static bool Ours(Material m) => m.name.StartsWith("FPMall") || m.name.Contains(" bounce") || m.name.Contains(" dim");
        public static void Dump()
        {
            var all = Resources.FindObjectsOfTypeAll<Material>().Where(m => m != null && m.shader != null && m.shader.name == "Universal Render Pipeline/Lit").ToList();
            var van = new Dictionary<string, string>(); foreach (var m in all.Where(m => !Ours(m))) van.TryAdd(Kw(m), m.name);
            Log($"lit materials {all.Count}, vanilla keyword sets {van.Count}");
            foreach (var kv in van) Log($"vanilla set [{kv.Key}] e.g. {kv.Value}");
            foreach (var g in all.Where(Ours).GroupBy(Kw)) Log($"ours [{g.Key}] {(van.ContainsKey(g.Key) ? "in vanilla" : "NOT IN VANILLA")} x{g.Count()}: {string.Join("; ", g.Select(m => m.name).Distinct().Take(10))}");
            var rs = UnityEngine.Object.FindObjectsOfType<MeshRenderer>().Where(r => r.enabled && r.sharedMaterial != null && r.bounds.size.x * r.bounds.size.z > 2f || r.name.ToLowerInvariant().Contains("ceiling")).ToList();
            var seen = new HashSet<string>();
            foreach (var r in rs) foreach (var m in r.sharedMaterials) if (m != null && seen.Add(m.name)) Log($"big {(Ours(m) ? "ours" : "vanilla")} {r.name} | {m.name} smooth {F(m, "_Smoothness"):0.00} metal {F(m, "_Metallic"):0.00} flow {F(m, "_WorkflowMode"):0} spec {(m.HasProperty("_SpecColor") ? m.GetColor("_SpecColor").r : -1f):0.00} glossmap {(m.HasProperty("_MetallicGlossMap") && m.GetTexture("_MetallicGlossMap") != null ? 1 : 0)} kw [{Kw(m)}]");
        }
        // 光る材質：本編にある鍵の組（型の材質の全部入り）に合わせ、絵は中立にする
        public static void TryGlow()
        {
            int n = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || !m.name.StartsWith("FPMall") || m.shader == null || m.shader.name != "Universal Render Pipeline/Lit" || !m.IsKeywordEnabled("_EMISSION") || !m.IsKeywordEnabled("_SPECULAR_SETUP")) continue;
                foreach (var k in new[] { "_METALLICSPECGLOSSMAP", "_NORMALMAP", "_OCCLUSIONMAP", "_SPECGLOSSMAP" }) m.EnableKeyword(k);
                m.SetTexture("_SpecGlossMap", Texture2D.blackTexture); n++;
            }
            Log($"glow materials changed {n}");
        }
        public static void TryCeiling()
        {
            var done = new HashSet<string>();
            foreach (var r in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
            {
                var n = r.name.ToLowerInvariant(); if (!n.StartsWith("ceiling") && !n.Contains("ceiling_grid")) continue;
                foreach (var m in r.sharedMaterials) if (m != null && Ours(m) && done.Add(m.name)) { m.SetFloat("_Smoothness", 0.05f); }
            }
            Log("ceiling materials changed: " + string.Join("; ", done));
        }
        public static List<Transform> VanillaRooms()
        {
            var l = new List<Transform>(); var lp = PlayTest.Start?.levelParent; if (lp == null) return l;
            for (int i = 0; i < lp.childCount; i++) { var c = lp.GetChild(i); if (c.gameObject.activeInHierarchy && !Floor.IsMall(c.name) && !c.name.Contains("Elevator")) l.Add(c); }
            return l;
        }
    }
}
