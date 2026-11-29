using System;
using FPModOption;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦の開始の演出：
    //   開始の 7 秒前：画面の真ん中に暗い帯が開き、金の線が左右に伸びる。帯にモード名・地図・ルール
    //   5〜1：大きな数字が飛び込むように縮んで止まり、薄れる（3 から金色）。音は鳴らさない
    //   開始：帯が白く光って「戦闘開始」が広がり、帯が閉じて消える
    public static class BotCountdown
    {
        static RectTransform _root;
        static Image _band, _flash, _lineTop, _lineBot;
        static TMP_Text _title, _info, _num, _caption;
        static int _last = -1;
        static float _goAt = -1f;
        public static int Shown, Sounds;
        const float GoSeconds = 1.7f;
        static readonly Color Gold = new(1f, 0.78f, 0.22f);

        public static void Build(string mode, string info)
        {
            Clear();
            var hud = Arena.HudRoot;
            if (hud == null) return;
            var go = new GameObject("FPSurvival countdown");
            go.transform.SetParent(hud, false);
            _root = go.AddComponent<RectTransform>();
            _root.anchorMin = new Vector2(0f, 0.5f); _root.anchorMax = new Vector2(1f, 0.5f); _root.pivot = new Vector2(0.5f, 0.5f);
            _root.anchoredPosition = new Vector2(0f, 60f); _root.sizeDelta = new Vector2(0f, 0f);
            _band = Img("band", new Color(0.02f, 0.03f, 0.05f, 0.78f), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0f));
            _flash = Img("flash", new Color(1f, 1f, 1f, 0f), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0f));
            _lineTop = Img("line top", Gold, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 3f));
            _lineBot = Img("line bottom", Gold, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 3f));
            _title = Txt("title", mode, 34f, new Vector2(0f, 100f), FontStyles.Bold);
            _info = Txt("info", info, 24f, new Vector2(0f, -102f), FontStyles.Normal);
            _caption = Txt("caption", Main.T("開始まで", "STARTING IN"), 18f, new Vector2(-190f, 0f), FontStyles.Normal);
            _num = Txt("number", "", 150f, new Vector2(0f, 0f), FontStyles.Bold);
            try { _num.outlineWidth = 0.12f; _num.outlineColor = new Color32(0, 0, 0, 160); } catch { }
            _title.characterSpacing = 14f; _caption.characterSpacing = 10f; _info.characterSpacing = 4f;
            _last = -1; _goAt = -1f; Shown = Sounds = 0;
            go.SetActive(false);
        }

        public static void Clear()
        {
            if (_root != null) Object.Destroy(_root.gameObject);
            _root = null; _band = _flash = _lineTop = _lineBot = null; _title = _info = _num = _caption = null;
        }

        static Image Img(string name, Color c, Vector2 amin, Vector2 amax, Vector2 size)
        {
            var g = new GameObject("FPSurvival countdown " + name);
            g.transform.SetParent(_root, false);
            var i = g.AddComponent<Image>(); i.color = c; i.raycastTarget = false;
            var rt = i.rectTransform; rt.anchorMin = amin; rt.anchorMax = amax; rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = size; rt.anchoredPosition = Vector2.zero;
            return i;
        }
        static TMP_Text Txt(string name, string text, float size, Vector2 pos, FontStyles style)
        {
            var t = Arena.AddHudText("countdown " + name, size, new Vector2(0.5f, 0.5f), pos, TextAlignmentOptions.Center, new Vector2(1400f, size * 1.6f));
            if (t == null) return null;
            t.transform.SetParent(_root, false);
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            t.rectTransform.anchoredPosition = pos;
            t.text = text; t.fontStyle = style; t.enableWordWrapping = false;
            return t;
        }

        static float OutBack(float t) { const float c1 = 1.70158f, c3 = c1 + 1f; t = Mathf.Clamp01(t) - 1f; return 1f + c3 * t * t * t + c1 * t * t; }
        static float OutCubic(float t) { t = 1f - Mathf.Clamp01(t); return 1f - t * t * t; }

        // left：開始までの秒（開始後はマイナス）。prep：開始前の長さ
        public static void Tick(float left, float prep, bool live)
        {
            if (_root == null) return;
            float now = Time.realtimeSinceStartup;
            if (live && _goAt < 0f) { _goAt = now; Sound(2); }
            float sinceGo = _goAt < 0f ? -1f : now - _goAt;
            bool show = !live || sinceGo < GoSeconds;
            if (_root.gameObject.activeSelf != show) _root.gameObject.SetActive(show);
            if (!show) return;

            float open = live ? 1f - OutCubic((sinceGo - GoSeconds + 0.45f) / 0.45f) : OutCubic((prep - left) / 0.5f);
            float bandH = 270f * open;
            _band.rectTransform.sizeDelta = new Vector2(0f, bandH);
            _flash.rectTransform.sizeDelta = new Vector2(0f, bandH);
            float lineW = Mathf.Lerp(0f, 1500f, OutCubic((prep - left - 0.15f) / 0.7f)) * (live ? open : 1f);
            _lineTop.rectTransform.sizeDelta = new Vector2(lineW, 3f); _lineTop.rectTransform.anchoredPosition = new Vector2(0f, bandH / 2f);
            _lineBot.rectTransform.sizeDelta = new Vector2(lineW, 3f); _lineBot.rectTransform.anchoredPosition = new Vector2(0f, -bandH / 2f);
            float textA = live ? open : OutCubic((prep - left - 0.3f) / 0.5f);
            _title.color = new Color(1f, 1f, 1f, 0.9f * textA);
            _info.color = new Color(0.8f, 0.84f, 0.9f, 0.85f * textA);

            if (!live)
            {
                int n = Mathf.CeilToInt(left);
                bool counting = n >= 1 && n <= 5;
                _caption.color = new Color(1f, 1f, 1f, counting ? 0.6f * textA : 0f);
                if (counting)
                {
                    if (n != _last) { _last = n; Shown++; Sound(n <= 3 ? 1 : 0); }
                    float f = 1f - (left - (n - 1));   // その数字の中での経過 0〜1
                    float s = Mathf.Lerp(1.9f, 1f, OutBack(f / 0.22f));
                    _num.rectTransform.localScale = new Vector3(s, s, 1f);
                    var c = n <= 3 ? Gold : Color.white;
                    _num.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(f / 0.08f) * Mathf.Lerp(1f, 0.25f, Mathf.Clamp01((f - 0.55f) / 0.45f)));
                    _num.characterSpacing = 0f; _num.fontSize = 150f;
                    _num.text = n.ToString();
                }
                else _num.text = "";
                _flash.color = new Color(1f, 1f, 1f, 0f);
            }
            else
            {
                // 開始：帯が白く光って消え、文字が広がる
                _caption.color = new Color(1f, 1f, 1f, 0f);
                _flash.color = new Color(1f, 0.95f, 0.85f, 0.55f * Mathf.Clamp01(1f - sinceGo / 0.35f));
                float s = Mathf.Lerp(1.5f, 1f, OutCubic(sinceGo / 0.25f));
                _num.rectTransform.localScale = new Vector3(s, s, 1f);
                _num.fontSize = 120f;
                _num.characterSpacing = Mathf.Lerp(0f, 26f, OutCubic(sinceGo / GoSeconds));
                _num.color = new Color(Gold.r, Gold.g, Gold.b, open);
                _num.text = Main.T("戦闘開始", "FIGHT");
            }
        }

        // 音（作った電子音）：0 低い刻み、1 高い刻み、2 開始の和音と打撃
        static AudioClip _lo, _hi, _go;
        static AudioClip Tone(string name, float sec, Func<float, float> wave)
        {
            int rate = 44100, n = (int)(rate * sec);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(wave(i / (float)rate), -1f, 1f);
            var c = AudioClip.Create(name, n, 1, rate, false);
            c.SetData(data, 0);
            c.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return c;
        }
        static float Sin(float hz, float t) => Mathf.Sin(2f * Mathf.PI * hz * t);
        public const bool SoundsOn = false;   // 開始の音は鳴らさない（ユーザーの指定）
        static void Sound(int kind)
        {
            if (!SoundsOn) return;
            try
            {
                if (_lo == null)
                {
                    _lo = Tone("FPSurvival tick lo", 0.12f, t => 0.32f * Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t * 38f) * (Sin(660f, t) + 0.3f * Sin(1320f, t)));
                    _hi = Tone("FPSurvival tick hi", 0.16f, t => 0.36f * Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t * 26f) * (Sin(990f, t) + 0.35f * Sin(1980f, t)));
                    _go = Tone("FPSurvival go", 1.1f, t =>
                    {
                        float hit = 0.55f * Mathf.Exp(-t * 14f) * Sin(Mathf.Lerp(110f, 48f, Mathf.Clamp01(t / 0.25f)), t);   // 低い打撃（下がる音）
                        float chord = 0.16f * Mathf.Min(1f, t / 0.01f) * Mathf.Exp(-t * 2.6f) * (Sin(523.25f, t) + Sin(659.25f, t) + Sin(783.99f, t) + 0.5f * Sin(1046.5f, t));
                        return hit + chord;
                    });
                }
                var clip = kind == 2 ? _go : kind == 1 ? _hi : _lo;
                var g = new GameObject("FPSurvival countdown sound");
                var a = Il2CppCoop.CoopAudio.CreateSfxSource(g);
                a.spatialBlend = 0f; a.playOnAwake = false;
                a.PlayOneShot(clip, 1f);
                Object.Destroy(g, 3f);
                Sounds++;
            }
            catch (Exception e) { Core.LogOnce("cdsound", "[bots] countdown sound failed: " + e.Message); }
        }
    }
}
