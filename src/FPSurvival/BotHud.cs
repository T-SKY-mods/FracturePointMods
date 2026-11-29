using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FPSurvival
{
    // ボット戦の画面：倒されたときの画面、倒したときの表示（+100）、被弾の方向、終了時の成績表
    public static class BotHud
    {
        static Image _dim;
        static TMP_Text _deathText, _popup, _board;
        // 被弾の方向：画面の中央を囲む赤い弧（撃ってきた方向に出て、ゆっくり消える）と、画面の端の赤み（体力が減るほど濃い）
        static readonly Image[] _arcs = new Image[4];
        static readonly (Vector3 from, float at, float power)[] _hits = new (Vector3, float, float)[4];
        static Image _edge;
        static Sprite _arcSprite, _edgeSprite;
        static float _hurtAt = -10f;
        public static int ArcsShown;
        public static float LastArcAngle;
        static float _popupAt = -10f;
        public const float ArrowTime = 1.4f, PopupTime = 1.6f;

        public static void Build()
        {
            _dim = Arena.AddHudImage("bots dim", new Color(0.05f, 0f, 0f, 1f));
            _deathText = Arena.AddHudText("bots death", 44f, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), TextAlignmentOptions.Center, new Vector2(1400f, 300f));
            _popup = Arena.AddHudText("bots popup", 36f, new Vector2(0.5f, 0.5f), new Vector2(0f, -110f), TextAlignmentOptions.Center, new Vector2(900f, 120f));
            _board = Arena.AddHudText("bots board", 28f, new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), TextAlignmentOptions.Top, new Vector2(900f, 600f));
            if (_arcSprite == null) _arcSprite = MakeArc();
            if (_edgeSprite == null) _edgeSprite = MakeEdge();
            _edge = Arena.AddHudImage("bots hurt edge", new Color(0.75f, 0f, 0f, 0f));
            if (_edge != null) { _edge.sprite = _edgeSprite; _edge.gameObject.SetActive(false); }
            for (int i = 0; i < _arcs.Length; i++)
            {
                var a = Arena.AddHudImage("bots hit arc " + i, new Color(1f, 0.12f, 0.08f, 0f));
                _arcs[i] = a;
                _hits[i] = (Vector3.zero, -10f, 0f);
                if (a == null) continue;
                a.sprite = _arcSprite;
                var rt = a.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(ArcSize, ArcSize); rt.anchoredPosition = Vector2.zero;
                a.transform.SetAsLastSibling();
                a.gameObject.SetActive(false);
            }
            _hurtAt = -10f;
            if (_dim != null) _dim.gameObject.SetActive(false);
            foreach (var t in new[] { _deathText, _popup, _board }) if (t != null) t.gameObject.SetActive(false);
            _popupAt = -10f;
        }

        public static void Clear()
        {
            _dim = null; _deathText = _popup = _board = null;
            BotBoard.Clear();
            for (int i = 0; i < _arcs.Length; i++) _arcs[i] = null;
            _edge = null;
        }

        public const float ArcSize = 560f;
        // 弧の絵：円の上の部分（左右に ±32 度）。外側ほど濃く、両端はなめらかに消える
        static Sprite MakeArc()
        {
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            float c = (N - 1) / 2f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x - c) / c, dy = (y - c) / c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Abs(Mathf.Atan2(dx, dy) * Mathf.Rad2Deg);   // 0 = 真上
                    float radial = Mathf.Clamp01((r - 0.80f) / 0.08f) * Mathf.Clamp01((0.985f - r) / 0.03f);
                    radial *= Mathf.Lerp(0.55f, 1f, Mathf.Clamp01((r - 0.80f) / 0.18f));
                    float side = Mathf.Clamp01((32f - ang) / 14f);
                    side = side * side * (3f - 2f * side);
                    byte a = (byte)Mathf.RoundToInt(255f * radial * side);
                    px[y * N + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        }

        // 画面の端の赤み：中央は透明、四隅ほど濃い
        static Sprite MakeEdge()
        {
            const int W = 128, H = 72;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = (x - (W - 1) / 2f) / ((W - 1) / 2f), dy = (y - (H - 1) / 2f) / ((H - 1) / 2f);
                    float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 1.1f);
                    float a = Mathf.Clamp01((d - 0.7f) / 0.55f);
                    px[y * W + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a * a));
                }
            tex.SetPixels32(px); tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        }

        // 被弾：撃ってきた位置を覚える（同じ相手なら同じ弧を濃くし直す）
        public static void HitFrom(Vector3 from)
        {
            int slot = 0; float oldest = float.MaxValue;
            for (int i = 0; i < _hits.Length; i++)
            {
                if (Time.time - _hits[i].at < ArrowTime && Vector3.Distance(_hits[i].from, from) < 3f) { slot = i; oldest = -1f; break; }
                if (_hits[i].at < oldest) { oldest = _hits[i].at; slot = i; }
            }
            float power = oldest < 0f && Time.time - _hits[slot].at < 0.5f ? Mathf.Min(1f, _hits[slot].power + 0.25f) : 0.75f;
            _hits[slot] = (from, Time.time, power);
            _hurtAt = Time.time;
            ArcsShown++;
        }

        public static void Popup(string text)
        {
            if (_popup == null) return;
            _popup.text = text;
            _popupAt = Time.time;
        }

        public static void Tick(float deadLeft, string killer, bool over, float hpFrac = 1f)
        {
            // 倒された画面
            bool dead = deadLeft > 0f && !over;
            if (_dim != null && _dim.gameObject.activeSelf != dead) _dim.gameObject.SetActive(dead);
            if (_deathText != null)
            {
                if (_deathText.gameObject.activeSelf != dead) _deathText.gameObject.SetActive(dead);
                if (dead)
                    _deathText.text = (killer != null ? Main.T($"<color=#FF6A5A>{killer}</color> に倒された", $"Killed by <color=#FF6A5A>{killer}</color>") : Main.T("倒された", "You died"))
                        + "\n<size=60%>" + Main.T($"復活まで {Mathf.CeilToInt(deadLeft)}", $"Respawning in {Mathf.CeilToInt(deadLeft)}") + "</size>";
            }
            // 倒したときの表示
            if (_popup != null)
            {
                float t = Time.time - _popupAt;
                bool show = t < PopupTime && !dead;
                if (_popup.gameObject.activeSelf != show) _popup.gameObject.SetActive(show);
                if (show) { var c = _popup.color; c.a = t < PopupTime * 0.6f ? 1f : 1f - (t - PopupTime * 0.6f) / (PopupTime * 0.4f); _popup.color = c; }
            }
            // 被弾の方向：画面の中央を囲む赤い弧。撃たれた瞬間は少し大きく、すぐ縮んで、ゆっくり消える
            var cam = Camera.main;
            for (int i = 0; i < _arcs.Length; i++)
            {
                var a = _arcs[i];
                if (a == null) continue;
                float t = Time.time - _hits[i].at;
                bool show = cam != null && t < ArrowTime && !dead && !over;
                if (a.gameObject.activeSelf != show) a.gameObject.SetActive(show);
                if (!show) continue;
                var fwd = cam.transform.forward; fwd.y = 0f;
                var to = _hits[i].from - cam.transform.position; to.y = 0f;
                float ang = Vector3.SignedAngle(fwd, to, Vector3.up);
                LastArcAngle = ang;
                a.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -ang);
                float pop = 1f + 0.08f * Mathf.Clamp01(1f - t / 0.15f);
                a.rectTransform.localScale = new Vector3(pop, pop, 1f);
                float fade = t < 0.35f ? 1f : 1f - (t - 0.35f) / (ArrowTime - 0.35f);
                var c = a.color; c.a = _hits[i].power * fade * fade; a.color = c;
            }
            // 画面の端の赤み：体力が減るほど濃く、撃たれた直後は少し濃く
            if (_edge != null)
            {
                float since = Time.time - _hurtAt;
                // 体力が半分を切ってから濃くなる（それまでは撃たれた瞬間だけ薄く）
                float low = Mathf.Clamp01((0.6f - hpFrac) / 0.6f);
                float alpha = low * 0.5f + (since < 0.35f ? 0.18f * (1f - since / 0.35f) : 0f);
                bool show = alpha > 0.02f && !dead && !over;
                if (_edge.gameObject.activeSelf != show) _edge.gameObject.SetActive(show);
                if (show) { var c = _edge.color; c.a = Mathf.Clamp01(alpha); _edge.color = c; }
            }
            // 終了時の成績表
            if (_board != null && _board.gameObject.activeSelf) _board.gameObject.SetActive(false);
            if (!over && BotBoard.Shown) BotBoard.Hide();
            BotBoard.Tick();
        }

    }
}
