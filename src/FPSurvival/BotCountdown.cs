using System;
using FPModOption;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦の開始の演出（CoD のチームデスマッチの始まり方を参考）：
    //   開始前：画面の上寄りに「試合開始まで」と残り秒、その下にモード名・目的・ルール。プレイヤーはその場で待つ
    //   開始：大きな文字は出さない。秒の表示はすぐ消え、モード名と目的だけ少し残ってから薄れる
    public static class BotCountdown
    {
        static RectTransform _root;
        static Image _panel, _line;
        static TMP_Text _title, _goal, _info, _num, _caption;
        static int _last = -1;
        static float _goAt = -1f;
        public static int Shown, Sounds;
        const float StaySeconds = 3.2f, FadeSeconds = 0.6f;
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
            _root.anchoredPosition = new Vector2(0f, 230f); _root.sizeDelta = new Vector2(0f, 0f);
            _panel = Img("panel", new Color(0.02f, 0.03f, 0.05f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(820f, 200f));
            _panel.rectTransform.anchoredPosition = new Vector2(0f, -10f);
            _line = Img("line", Gold, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 2f));
            _line.rectTransform.anchoredPosition = new Vector2(0f, 2f);
            _caption = Txt("caption", Main.T("試合開始まで", "MATCH BEGINS IN"), 20f, new Vector2(0f, 72f), FontStyles.Bold);
            _num = Txt("number", "", 56f, new Vector2(0f, 32f), FontStyles.Bold);
            _title = Txt("title", mode, 30f, new Vector2(0f, -22f), FontStyles.Bold);
            _goal = Txt("goal", Main.T("敵を倒してチームの得点を稼ぐ", "Kill enemies to score for your team"), 21f, new Vector2(0f, -56f), FontStyles.Normal);
            _info = Txt("info", info, 17f, new Vector2(0f, -86f), FontStyles.Normal);
            try { _num.outlineWidth = 0.1f; _num.outlineColor = new Color32(0, 0, 0, 140); } catch { }
            _title.characterSpacing = 10f; _caption.characterSpacing = 8f; _info.characterSpacing = 3f;
            _last = -1; _goAt = -1f; Shown = Sounds = 0;
            go.SetActive(false);
        }

        public static void Clear()
        {
            if (_root != null) Object.Destroy(_root.gameObject);
            _root = null; _panel = _line = null; _title = _goal = _info = _num = _caption = null;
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

        static float OutCubic(float t) { t = 1f - Mathf.Clamp01(t); return 1f - t * t * t; }

        // left：開始までの秒（開始後はマイナス）。prep：開始前の長さ
        public static void Tick(float left, float prep, bool live)
        {
            if (_root == null) return;
            float now = Time.realtimeSinceStartup;
            if (live && _goAt < 0f) { _goAt = now; Sound(2); }
            float sinceGo = _goAt < 0f ? -1f : now - _goAt;
            bool show = !live || sinceGo < StaySeconds + FadeSeconds;
            if (_root.gameObject.activeSelf != show) _root.gameObject.SetActive(show);
            if (!show) return;

            // 全体：開始前は 0.4 秒で現れ、開始後は StaySeconds 残ってから薄れる
            float a = live ? 1f - Mathf.Clamp01((sinceGo - StaySeconds) / FadeSeconds) : OutCubic((prep - left) / 0.4f);
            // 秒の表示：開始と同時に 0.25 秒で消える
            float cd = live ? 1f - Mathf.Clamp01(sinceGo / 0.25f) : a;
            _panel.color = new Color(0.02f, 0.03f, 0.05f, 0.45f * a);
            _line.rectTransform.sizeDelta = new Vector2(Mathf.Lerp(0f, 520f, OutCubic((live ? 1f : (prep - left) / 0.6f))), 2f);
            _line.color = new Color(Gold.r, Gold.g, Gold.b, 0.9f * a);
            _title.color = new Color(1f, 1f, 1f, 0.95f * a);
            _goal.color = new Color(1f, 1f, 1f, 0.85f * a);
            _info.color = new Color(0.78f, 0.82f, 0.88f, 0.8f * (live ? Mathf.Min(a, cd) : a));
            _caption.color = new Color(1f, 1f, 1f, 0.75f * cd);

            if (!live)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt(left));
                if (n != _last) { _last = n; Shown++; Sound(n <= 3 ? 1 : 0); }
                float f = 1f - (left - (n - 1));   // その数字の中での経過 0〜1
                float s = Mathf.Lerp(1.25f, 1f, OutCubic(f / 0.18f));
                _num.rectTransform.localScale = new Vector3(s, s, 1f);
                var c = n <= 3 ? Gold : Color.white;
                _num.color = new Color(c.r, c.g, c.b, cd);
                _num.text = n.ToString();
            }
            else
            {
                _num.color = new Color(Gold.r, Gold.g, Gold.b, cd);
                _num.text = "0";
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
