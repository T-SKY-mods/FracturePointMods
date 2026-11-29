using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボット戦の終了画面：勝敗の大きな帯、得点、両チームの表（順位・名前・スコア・キル・デス・HS）、MVP、自分の成績。
    // 帯 → 表 → 行の順に、少しずつ動いて出てくる
    public static class BotBoard
    {
        public struct Row { public string Name; public int Team, Score, Kills, Deaths, Hs; public bool You; }

        static GameObject _root;
        static CanvasGroup _group;
        static RectTransform _banner, _left, _right, _strip;
        static readonly List<(CanvasGroup g, RectTransform rt, float delay)> _rows = new();
        static float _shownAt = -1f;
        public static bool Shown => _root != null && _root.activeSelf;
        public static string MvpForTest, BannerForTest;
        public static int RowsForTest;

        static readonly Color Blue = new(0.35f, 0.70f, 1f), Red = new(1f, 0.42f, 0.35f), Gold = new(1f, 0.82f, 0.24f);

        public static void Clear() { _root = null; _group = null; _rows.Clear(); _shownAt = -1f; }

        public static void Hide() { if (_root != null) _root.SetActive(false); }

        public static void Show(IList<Row> rows, int ours, int theirs, string subtitle)
        {
            var parent = Arena.HudRoot;
            if (parent == null) return;
            if (_root != null) Object.Destroy(_root);
            _rows.Clear();
            _root = new GameObject("FPSurvival bots board", new Il2CppSystem.Type[] { Il2CppInterop.Runtime.Il2CppType.Of<RectTransform>() });
            _root.transform.SetParent(parent, false);
            Fill(_root.GetComponent<RectTransform>());
            _group = _root.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false;

            // 背景：全体を暗く、中央の帯のところはさらに暗く
            var bg = Img(_root.transform, "bg", new Color(0.02f, 0.03f, 0.05f, 0.78f)); Fill(bg.rectTransform);
            bool win = ours > theirs, lose = ours < theirs;
            Color accent = win ? Gold : lose ? Red : new Color(0.8f, 0.8f, 0.8f);

            // 勝敗の帯
            var banner = Img(_root.transform, "banner", new Color(0f, 0f, 0f, 0.55f));
            _banner = banner.rectTransform; At(_banner, new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(2400f, 210f));
            var line1 = Img(banner.transform, "line top", accent); At(line1.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(2400f, 3f));
            var line2 = Img(banner.transform, "line bottom", new Color(accent.r, accent.g, accent.b, 0.5f)); At(line2.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(2400f, 2f));
            string word = win ? Main.T("勝利", "VICTORY") : lose ? Main.T("敗北", "DEFEAT") : Main.T("引き分け", "DRAW");
            BannerForTest = word;
            var title = Txt(banner.transform, "title", word, 96f, accent, TextAlignmentOptions.Center);
            title.characterSpacing = Main.Ja ? 24f : 18f; title.fontStyle = FontStyles.Bold;
            At(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(1200f, 110f));
            var score = Txt(banner.transform, "score", $"<color=#5AB4FF>{ours}</color>   <color=#8A9099>-</color>   <color=#FF6A5A>{theirs}</color>", 52f, Color.white, TextAlignmentOptions.Center);
            score.fontStyle = FontStyles.Bold;
            At(score.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -118f), new Vector2(800f, 64f));
            var sub = Txt(_root.transform, "subtitle", subtitle, 22f, new Color(0.75f, 0.78f, 0.82f), TextAlignmentOptions.Center);
            sub.characterSpacing = 6f;
            At(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -292f), new Vector2(1400f, 34f));

            // MVP：いちばんスコアの高い人
            var mvp = rows.OrderByDescending(r => r.Score).ThenByDescending(r => r.Kills).ThenBy(r => r.Deaths).FirstOrDefault();
            MvpForTest = mvp.Name;

            // 両チームの表
            _left = Panel(rows.Where(r => r.Team == 0).ToList(), 0, ours, mvp, new Vector2(-345f, -340f), 0.25f);
            _right = Panel(rows.Where(r => r.Team == 1).ToList(), 1, theirs, mvp, new Vector2(345f, -340f), 0.32f);

            // 自分の成績
            var me = rows.FirstOrDefault(r => r.You);
            var strip = Img(_root.transform, "you strip", new Color(0f, 0f, 0f, 0.6f));
            strip.gameObject.AddComponent<CanvasGroup>().alpha = 0f;
            _strip = strip.rectTransform; At(_strip, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(1330f, 74f));
            var sbar = Img(strip.transform, "you bar", Gold); At(sbar.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(5f, 74f)); sbar.rectTransform.pivot = new Vector2(0f, 0.5f);
            float kd = me.Deaths == 0 ? me.Kills : (float)me.Kills / me.Deaths;
            string L(string ja, string en) => $"<color=#8A9099><size=70%>{Main.T(ja, en)}</size></color>";
            var st = Txt(strip.transform, "you text",
                $"<color=#FFD23C><b>{Main.T("あなた", "YOU")}</b></color>      {L("スコア", "SCORE")} <b>{me.Score}</b>      {L("キル", "KILLS")} <b>{me.Kills}</b>      {L("デス", "DEATHS")} <b>{me.Deaths}</b>      {L("K/D", "K/D")} <b>{kd:0.00}</b>      {L("ヘッドショット", "HEADSHOTS")} <b>{me.Hs}</b>",
                28f, Color.white, TextAlignmentOptions.Center);
            Fill(st.rectTransform);
            RowsForTest = rows.Count;
            _shownAt = Time.unscaledTime;
            Tick();
        }

        static RectTransform Panel(List<Row> rows, int team, int score, Row mvp, Vector2 pos, float delay)
        {
            Color tc = team == 0 ? Blue : Red;
            const float W = 640f, RowH = 54f, HeadH = 58f, ColH = 34f;
            var panel = Img(_root.transform, "panel " + team, new Color(0.04f, 0.05f, 0.07f, 0.82f));
            var rt = panel.rectTransform;
            At(rt, new Vector2(0.5f, 1f), pos, new Vector2(W, HeadH + ColH + RowH * Math.Max(3, rows.Count) + 10f));
            // 見出し：チームの色の帯
            var head = Img(panel.transform, "head", new Color(tc.r * 0.55f, tc.g * 0.55f, tc.b * 0.55f, 0.95f));
            At(head.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(W, HeadH));
            var hbar = Img(head.transform, "bar", tc); At(hbar.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(W, 3f));
            var hn = Txt(head.transform, "name", team == 0 ? Main.T("味方", "ALLIES") : Main.T("敵", "ENEMIES"), 30f, Color.white, TextAlignmentOptions.Left);
            hn.fontStyle = FontStyles.Bold; hn.characterSpacing = 8f;
            At(hn.rectTransform, new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(300f, HeadH)); hn.rectTransform.pivot = new Vector2(0f, 0.5f);
            var hs = Txt(head.transform, "score", score.ToString(), 40f, Color.white, TextAlignmentOptions.Right);
            hs.fontStyle = FontStyles.Bold;
            At(hs.rectTransform, new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(200f, HeadH)); hs.rectTransform.pivot = new Vector2(1f, 0.5f);
            // 列の名前
            float y = -HeadH;
            ColumnTexts(panel.transform, y, ColH, new Color(0.6f, 0.64f, 0.7f), 18f, "#", Main.T("名前", "NAME"), Main.T("スコア", "SCORE"), Main.T("キル", "K"), Main.T("デス", "D"), "HS", false);
            y -= ColH;
            int rank = 1;
            foreach (var r in rows.OrderByDescending(r => r.Score).ThenByDescending(r => r.Kills).ThenBy(r => r.Deaths))
            {
                bool isMvp = r.Name == mvp.Name && r.Team == mvp.Team && mvp.Score > 0;
                var bgc = r.You ? new Color(Gold.r, Gold.g, Gold.b, 0.20f) : new Color(1f, 1f, 1f, rank % 2 == 1 ? 0.06f : 0.025f);
                var row = Img(panel.transform, "row " + rank, bgc);
                At(row.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, y - 2f), new Vector2(W - 16f, RowH - 4f));
                if (r.You) { var b = Img(row.transform, "you bar", Gold); At(b.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4f, RowH - 4f)); b.rectTransform.pivot = new Vector2(0f, 0.5f); }
                string name = (r.You ? $"<color=#FFD23C><b>{r.Name}</b></color>" : r.Name) + (isMvp ? "  <color=#FFD23C><size=70%><b>MVP</b></size></color>" : "");
                var g = row.gameObject.AddComponent<CanvasGroup>();
                ColumnTexts(row.transform, 0f, RowH - 4f, Color.white, 26f, rank.ToString(), name, r.Score.ToString(), r.Kills.ToString(), r.Deaths.ToString(), r.Hs.ToString(), true);
                _rows.Add((g, row.rectTransform, delay + 0.12f + 0.07f * rank));
                y -= RowH; rank++;
            }
            _rows.Insert(0, (panel.gameObject.AddComponent<CanvasGroup>(), rt, delay));
            return rt;
        }

        // 列：順位・名前・スコア・キル・デス・HS（行の中の位置）
        static void ColumnTexts(Transform parent, float y, float h, Color c, float size, string rank, string name, string score, string k, string d, string hs, bool inRow)
        {
            float[] xs = { 12f, 60f, 340f, 445f, 510f, 570f };
            float[] ws = { 40f, 280f, 100f, 60f, 60f, 50f };
            string[] tx = { rank, name, score, k, d, hs };
            for (int i = 0; i < 6; i++)
            {
                var t = Txt(parent, "col " + i, tx[i], size, i == 0 ? new Color(0.6f, 0.64f, 0.7f) : c, i == 1 ? TextAlignmentOptions.Left : TextAlignmentOptions.Center);
                if (!inRow && i > 0) t.characterSpacing = 4f;
                if (inRow && i == 2) t.fontStyle = FontStyles.Bold;
                var rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(i == 1 ? 0f : 0.5f, 1f);
                rt.anchoredPosition = new Vector2(i == 1 ? xs[i] : xs[i] + ws[i] / 2f, inRow ? 0f : y);
                rt.sizeDelta = new Vector2(ws[i], h);
                t.alignment = i == 1 ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Midline;
            }
        }

        public static void Tick()
        {
            if (_root == null || !_root.activeSelf || _shownAt < 0f) return;
            float t = Time.unscaledTime - _shownAt;
            if (_group != null) _group.alpha = Mathf.Clamp01(t / 0.25f);
            if (_banner != null)
            {
                // 帯：少し大きく出て、すぐ落ち着く
                float k = Mathf.Clamp01(t / 0.35f); k = 1f - (1f - k) * (1f - k) * (1f - k);
                float s = Mathf.Lerp(1.25f, 1f, k);
                _banner.localScale = new Vector3(1f, s, 1f);
                foreach (var tx in _banner.GetComponentsInChildren<TMP_Text>()) tx.rectTransform.localScale = new Vector3(s, 1f, 1f);
            }
            foreach (var (g, rt, delay) in _rows)
            {
                if (g == null) continue;
                float u = Mathf.Clamp01((t - delay) / 0.22f);
                float e = 1f - (1f - u) * (1f - u);
                g.alpha = e;
                rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, 0f);
                rt.localScale = new Vector3(1f, Mathf.Lerp(0.85f, 1f, e), 1f);
            }
            if (_strip != null) { var sg = _strip.GetComponent<CanvasGroup>(); if (sg != null) sg.alpha = Mathf.Clamp01((t - 0.75f) / 0.25f); }
        }

        // ---------- 部品 ----------
        static Image Img(Transform parent, string name, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = c; img.raycastTarget = false;
            return img;
        }

        static TMP_Text Txt(Transform parent, string name, string text, float size, Color c, TextAlignmentOptions align)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var t = go.AddComponent<TextMeshProUGUI>();
            var like = Refs.Interactions?.Description;
            if (like != null) { t.font = like.font; t.fontSharedMaterial = like.fontSharedMaterial; }
            UiFont.Apply(t);
            t.text = text; t.fontSize = size; t.color = c; t.alignment = align;
            t.raycastTarget = false; t.enableWordWrapping = false; t.outlineWidth = 0.1f;
            return t;
        }

        static void Fill(RectTransform rt) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }

        static void At(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = anchor; rt.anchoredPosition = pos; rt.sizeDelta = size;
        }
    }
}
