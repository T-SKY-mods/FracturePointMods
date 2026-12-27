using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace FPRange
{
    // 当たった所のすぐ右に小さく出るダメージの数字。頭 = 黄、体 = 白、倍率が 1 未満の部位 = 青。防具に当たった弾は盾の印（貫いたら斜線）
    public static class Popups
    {
        const int Max = 10; const float Life = 1.1f, Fade = 0.35f, Row = 21f, OffX = 16f, OffY = 5f, Size = 19f;
        static readonly Color White = new(1f, 1f, 1f), Blue = new(0.45f, 0.72f, 1f), Yellow = new(1f, 0.82f, 0.2f), Grey = new(0.78f, 0.8f, 0.83f);

        sealed class Pop
        {
            public GameObject Go; public RectTransform Rt; public TMP_Text Text; public Image Shield, Slash;
            public bool On, Armor, Body, Head, Pellets; public float Damage, Mult, At, Rise, RiseTo; public IntPtr Key; public Vector3 World; public string Shown;
        }
        static readonly List<Pop> _pops = new();
        static GameObject _root; static RectTransform _canvas; static bool _any;
        public static string LastForTest; public static int CountForTest;

        public static void Clear() { foreach (var p in _pops) { p.On = false; p.Key = IntPtr.Zero; if (p.Go != null) p.Go.SetActive(false); } _any = false; }

        public static void Release(IntPtr bullet) { foreach (var p in _pops) if (!p.Pellets && p.Key == bullet) p.Key = IntPtr.Zero; }   // 弾の番地は次の弾に使い回される

        public static void Add(IntPtr key, bool pellets, Vector3 at, float damage, float mult, bool head, bool armor)
        {
            Build();
            float now = Time.unscaledTime;
            // 同じ弾（防具 → 体、腕 → 胴）と、散弾の同じ 1 射は 1 つの数字にまとめる
            Pop p = null;
            foreach (var x in _pops) if (x.On && x.Key == key && x.Pellets == pellets && (!pellets || now - x.At < 0.08f)) { p = x; break; }
            if (p != null && armor && p.Body && !pellets) return;   // 体を抜けて背中側の板に当たった：体の表示のまま
            if (p == null)
            {
                p = _pops.FirstOrDefault(x => !x.On) ?? _pops.OrderBy(x => x.At).First();
                foreach (var x in _pops) if (x.On && x != p) x.RiseTo += Row;   // 前の数字は上へずらす
                p.On = true; p.Key = key; p.Pellets = pellets; p.Damage = 0f; p.Mult = 0f; p.Armor = p.Body = p.Head = false; p.Rise = p.RiseTo = 0f; p.World = at; p.Go.SetActive(true);
                CountForTest++;
            }
            p.At = now; p.Damage += damage; p.Armor |= armor;
            if (!armor) { p.Body = true; p.Head |= head; p.Mult = Mathf.Max(p.Mult, mult); }
            var c = !p.Body ? Grey : p.Head ? Yellow : p.Mult < 1f ? Blue : White;
            LastForTest = p.Damage >= 10f || p.Damage == 0f ? p.Damage.ToString("0") : p.Damage.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            p.Text.text = LastForTest; p.Text.color = c;
            p.Shield.gameObject.SetActive(p.Armor); p.Shield.color = c; p.Slash.gameObject.SetActive(p.Armor && p.Body);
            p.Text.rectTransform.anchoredPosition = new Vector2(p.Armor ? 16f : 0f, 0f);
            _any = true;
        }

        // 位置はカメラが動き終わったあと（描画の直前）に決める。LateUpdate の時点ではカメラがまだ前の向きで、数字がずれる
        static void BeforeRender()
        {
            if (!_any || Late == Time.frameCount) return;
            Late = Time.frameCount;
            try { Tick(); } catch (Exception e) { Core.LogOnce("range-pop", "[range] popup: " + e.Message); }
        }
        static int Late; static Canvas.WillRenderCanvases _hook;
        public static Vector2 LastViewForTest;

        static void Tick()
        {
            var cam = Camera.main; float now = Time.unscaledTime, dt = Time.unscaledDeltaTime; bool any = false;
            if (cam == null) { Clear(); return; }
            var size = _canvas.rect.size;
            foreach (var p in _pops)
            {
                if (!p.On) continue;
                float t = now - p.At;
                if (t > Life) { p.On = false; p.Key = IntPtr.Zero; p.Go.SetActive(false); continue; }
                any = true;
                var v = cam.WorldToViewportPoint(p.World); LastViewForTest = v;
                p.Rise = Mathf.MoveTowards(p.Rise, p.RiseTo, dt * 260f);
                float a = v.z <= 0.1f ? 0f : Mathf.Clamp01((Life - t) / Fade);
                p.Rt.anchoredPosition = new Vector2(v.x * size.x + OffX, v.y * size.y + OffY + p.Rise);
                p.Text.alpha = a;
                if (p.Armor) { var c = p.Shield.color; c.a = a; p.Shield.color = c; c = p.Slash.color; c.a = a * 0.9f; p.Slash.color = c; }
            }
            _any = any;
        }

        static TMP_FontAsset Font()
        {
            var all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().Where(f => f != null).ToList();
            foreach (var n in new[] { "Roboto-Regular SDF", "RobotoCondensed-Regular SDF", "LiberationSans SDF" }) { var f = all.FirstOrDefault(x => x.name == n); if (f != null) return f; }
            return null;   // 無ければ TMP の標準
        }

        static void Build()
        {
            if (_root != null) return;
            _pops.Clear();
            _root = new GameObject("FPRangePopups"); Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 31000;
            var sc = _root.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920f, 1080f); sc.matchWidthOrHeight = 1f;
            _canvas = _root.GetComponent<RectTransform>();
            if (_hook == null) { _hook = (Action)BeforeRender; Canvas.add_willRenderCanvases(_hook); }
            var font = Font(); var shield = ShieldSprite();
            for (int i = 0; i < Max; i++)
            {
                var p = new Pop { Go = new GameObject("Pop") };
                p.Go.transform.SetParent(_root.transform, false);
                p.Rt = p.Go.AddComponent<RectTransform>(); p.Rt.anchorMin = p.Rt.anchorMax = Vector2.zero; p.Rt.pivot = new Vector2(0f, 0.5f); p.Rt.sizeDelta = new Vector2(120f, 24f);
                p.Shield = Img(p.Go.transform, "Shield", new Vector2(11f, 13f), new Vector2(6f, 0f)); p.Shield.sprite = shield;
                p.Slash = Img(p.Shield.transform, "Slash", new Vector2(16f, 2f), Vector2.zero); p.Slash.color = new Color(0.08f, 0.08f, 0.1f, 0.9f); p.Slash.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 50f);
                p.Slash.rectTransform.anchorMin = p.Slash.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                var tg = new GameObject("Text"); tg.transform.SetParent(p.Go.transform, false);
                var tx = tg.AddComponent<TextMeshProUGUI>(); p.Text = tx;
                if (font != null) { tx.font = font; }
                tx.fontSize = Size; tx.alignment = TextAlignmentOptions.MidlineLeft; tx.raycastTarget = false; tx.enableWordWrapping = false; tx.fontStyle = FontStyles.Bold;
                var r = tx.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0.5f); r.sizeDelta = new Vector2(110f, 24f);
                // 明るい所でも読めるように暗い縁
                var mat = tx.fontMaterial; mat.EnableKeyword("OUTLINE_ON"); mat.SetFloat("_OutlineWidth", 0.18f); mat.SetColor("_OutlineColor", new Color(0f, 0f, 0f, 0.85f)); mat.SetFloat("_FaceDilate", 0.1f);
                p.Go.SetActive(false); _pops.Add(p);
            }
        }

        static Image Img(Transform parent, string name, Vector2 size, Vector2 pos)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f); rt.sizeDelta = size; rt.anchoredPosition = pos;
            var i = go.AddComponent<Image>(); i.raycastTarget = false; return i;
        }

        // 小さな盾の絵（ヒットマーカー mod と同じ自作の形）
        static Sprite ShieldSprite()
        {
            const int W = 44, H = 52;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontUnloadUnusedAsset };
            float In(float x, float y, float k) { float u = x / (W - 1), v = y / (H - 1), h = 0.5f - k, w = v > 0.42f ? h : h * MathF.Sqrt(MathF.Max(0f, v / 0.42f)), d = MathF.Abs(u - 0.5f); return MathF.Min(w - d, MathF.Min(1f - k - 0.08f * d - v, v - k * 0.6f)); }
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                float o = Math.Clamp(In(x, y, 0.02f) * W * 0.9f, 0f, 1f), i = Math.Clamp(In(x, y, 0.13f) * W * 0.9f, 0f, 1f); byte g = (byte)(255f * (0.12f + 0.88f * i));
                px[y * W + x] = new Color32(g, g, g, (byte)(255f * o));
            }
            tex.SetPixels32(px); tex.Apply();
            var s = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f); s.hideFlags = HideFlags.DontUnloadUnusedAsset; return s;
        }
    }
}
