using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace FPMall
{
    // モールの階の空気：霧（埃っぽい空気）と、コントラスト・周辺の暗さ。モールの階にいる間だけ。次の階・場面が変わったら元に戻す
    public static class Air
    {
        static bool _on; public static bool On => _on;
        static bool _fog; static FogMode _mode; static Color _color; static float _density;
        static GameObject _vol;
        public static float Density = 0.016f;

        // 場面が変わった：新しい場面の設定はそのまま（戻さない）
        public static void Forget() { _on = false; _vol = null; }
        public static void OnMallFloor(bool on)
        {
            try
            {
                if (on == _on) { if (on) Apply(); return; }
                _on = on;
                if (on)
                {
                    _fog = RenderSettings.fog; _mode = RenderSettings.fogMode; _color = RenderSettings.fogColor; _density = RenderSettings.fogDensity;
                    Apply();
                }
                else
                {
                    RenderSettings.fog = _fog; RenderSettings.fogMode = _mode; RenderSettings.fogColor = _color; RenderSettings.fogDensity = _density;
                    if (_vol != null) Object.Destroy(_vol); _vol = null;
                }
            }
            catch (Exception e) { Main.Log("air: " + e.Message); }
        }
        static void Apply()
        {
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.16f, 0.155f, 0.14f); RenderSettings.fogDensity = Density;
            if (_vol != null) return;
            try
            {
                _vol = new GameObject("FPMall air");
                var other = Object.FindObjectsOfType<Volume>().FirstOrDefault(v => v != null && v.isGlobal);
                if (other != null) _vol.layer = other.gameObject.layer;
                var v = _vol.AddComponent<Volume>(); v.isGlobal = true; v.priority = 60f; v.weight = 1f;
                var p = ScriptableObject.CreateInstance<VolumeProfile>();
                var ca = ScriptableObject.CreateInstance<ColorAdjustments>(); ca.active = true;
                // 彩度は上書きしない：-30 にしていたためモールだけ色が薄かった（2026-12-15 ユーザー指摘）。本編の画面の調整のままにする
                ca.contrast.overrideState = true; ca.contrast.value = 12f;
                p.components.Add(ca);
                var vg = ScriptableObject.CreateInstance<Vignette>(); vg.active = true;
                vg.intensity.overrideState = true; vg.intensity.value = 0.28f;
                p.components.Add(vg);
                v.sharedProfile = p;
                Main.Log($"air: fog {Density}, volume on layer {_vol.layer} (other global volume '{other?.name}')");
            }
            catch (Exception e) { Main.Log("air volume: " + e.Message); }
        }
    }
}
