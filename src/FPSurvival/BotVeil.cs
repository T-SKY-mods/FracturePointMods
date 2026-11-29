using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦の始まり：エレベーターで屋上（または階）へ着いてから、味方の側へ移るまでの間を暗い画面で隠す。
    //   移った後で少し待ってから、ゆっくり明ける。何かで準備が止まっても 25 秒で明ける
    public static class BotVeil
    {
        static GameObject _go;
        static Image _img;
        static float _shownAt = -1f, _openAt = -1f;
        const float FadeSeconds = 0.45f, OpenDelay = 0.2f, MaxSeconds = 25f;
        public static int Shown;
        public static bool Covering => _go != null && _go.activeSelf;

        public static void Show()
        {
            if (_go == null)
            {
                _go = new GameObject("FPSurvival veil");
                Object.DontDestroyOnLoad(_go);
                var cv = _go.AddComponent<Canvas>();
                cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 30000;
                var g = new GameObject("FPSurvival veil black");
                g.transform.SetParent(_go.transform, false);
                _img = g.AddComponent<Image>(); _img.raycastTarget = false;
                var rt = _img.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            }
            _img.color = Color.black;
            _go.SetActive(true);
            _shownAt = Time.realtimeSinceStartup; _openAt = -1f; Shown++;
        }

        // 準備ができた（プレイヤーを移した）
        public static void Open()
        {
            if (Covering && _openAt < 0f) _openAt = Time.realtimeSinceStartup + OpenDelay;
        }

        public static void Hide()
        {
            if (_go != null) _go.SetActive(false);
            _shownAt = _openAt = -1f;
        }

        public static void Tick()
        {
            if (!Covering) return;
            float now = Time.realtimeSinceStartup;
            if (_openAt < 0f && now - _shownAt > MaxSeconds) { Main.Log("[veil] opened by timeout"); _openAt = now; }
            if (_openAt < 0f || now < _openAt) return;
            float a = 1f - (now - _openAt) / FadeSeconds;
            if (a <= 0f) { Hide(); return; }
            _img.color = new Color(0f, 0f, 0f, a);
        }
    }
}
