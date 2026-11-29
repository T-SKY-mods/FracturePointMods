using System;
using System.Linq;
using FPModOption;
using Il2CppTMPro;
using UnityEngine;

namespace FPSurvival
{
    // mod の文字（ボット戦の表示・得点表・端末の選択肢）はシンプルで読みやすい書体にそろえる。
    //   ゲームに入っている書体から、飾りの少ないものを選ぶ（日本語はゲームの予備の書体で出る）。見つからなければ元のまま
    public static class UiFont
    {
        static readonly string[] Prefer = { "Roboto-Regular SDF", "RobotoCondensed-Regular SDF", "LiberationSans SDF" };
        static TMP_FontAsset _font; static float _lookedAt = -99f;
        public static string Name => _font != null ? _font.name : null;

        static TMP_FontAsset Font()
        {
            if (_font != null) return _font;
            if (Time.realtimeSinceStartup - _lookedAt < 5f) return null;
            _lookedAt = Time.realtimeSinceStartup;
            try
            {
                var all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().Where(f => f != null).ToList();
                foreach (var n in Prefer) { _font = all.FirstOrDefault(f => f.name == n); if (_font != null) break; }
                Main.Log(_font != null ? $"[font] using {_font.name}" : "[font] no simple font found; keeping the game font");
            }
            catch (Exception e) { Main.Log("[font] look failed: " + e.Message); }
            return _font;
        }

        public static void Apply(TMP_Text t)
        {
            if (t == null) return;
            var f = Font();
            if (f == null) return;
            try
            {
                // 日本語が出せるか（出せなければ、元の書体の予備の書体を借りる。それでも駄目なら元のまま）
                var old = t.font;
                if (Main.Ja && !f.HasCharacter('あ', true, true))
                {
                    if (old?.fallbackFontAssetTable != null)
                    {
                        if (f.fallbackFontAssetTable == null) f.fallbackFontAssetTable = new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
                        foreach (var fb in old.fallbackFontAssetTable) if (fb != null && !f.fallbackFontAssetTable.Contains(fb)) f.fallbackFontAssetTable.Add(fb);
                    }
                    if (!f.HasCharacter('あ', true, true)) { Core.LogOnce("fontja", "[font] no Japanese in " + f.name + "; keeping the game font"); return; }
                }
                t.font = f; t.fontSharedMaterial = f.material;
            }
            catch (Exception e) { Main.Log("[font] apply failed: " + e.Message); }
        }
    }
}
