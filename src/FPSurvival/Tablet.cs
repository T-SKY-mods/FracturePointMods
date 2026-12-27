using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using Il2CppTMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // 拠点のエンドレス端末にホーム画面を足す：エンドレス・サバイバル・ボット戦をクリック（↑↓ と → / ENTER）で選ぶ。各ページの右上の「◀ ホーム」（または ←）で戻る。SPACE で開始。
    // ページ：0 エンドレス（ゲームのまま）・1 サバイバル・2 ボット戦・3 ホーム
    public static class Tablet
    {
        public static int Page { get; private set; }
        public const int Home = 3;
        static readonly TMP_Text[] _home = new TMP_Text[3];
        static int _homeSel;
        static readonly int[] AllHomePages = { 1, 2, 0 };   // ホームの並び：サバイバル・ボット戦・エンドレス
        // MOD タブでオフのモードはホームに出さない
        public static int[] HomePagesForTest => HomePages;
        static int[] HomePages => AllHomePages.Where(p => p == 0 || (p == 1 && Main.SurvivalOn) || (p == 2 && Main.BotsOn)).ToArray();
        static EndlessModeTablet _tablet;
        static Transform _canvas;
        static TMP_Text _tab, _title, _body, _modeNormal, _modeHard;
        public static bool HardPicked { get; private set; }   // 2 ページ目で選んでいる難易度
        public static int SkillPicked { get; private set; } = 1;   // 3 ページ目（ボット戦）で選んでいる敵の強さ
        public static int AllySkillPicked { get; private set; } = 1;   // 味方の強さ
        static readonly TMP_Text[] _askills = new TMP_Text[4];
        static readonly TMP_Text[] _skills = new TMP_Text[4];
        static readonly TMP_Text[] _maps = new TMP_Text[5];
        public static int MapPicked { get; private set; }   // 3 ページ目（ボット戦）で選んでいる地図（BotMaps.All の番号）
        // ボット戦の人数（1 チームの人数）・勝ちのポイント・制限時間
        public static readonly int[] TeamChoices = { 1, 2, 3, 4 }, ScoreChoices = { 50, 75, 100 }, MinuteChoices = { 5, 10, 15, 20 };
        public static int TeamPicked => EnemiesPicked;   // 古い呼び方（敵の数）
        public static readonly int[] EnemyChoices = { 1, 2, 3, 4, 5 }, AllyChoices = { 0, 1, 2, 3, 4 };
        public static int EnemiesPicked { get; private set; } = 4;
        public static int AlliesPicked { get; private set; } = 3;
        static readonly TMP_Text[] _enemies = new TMP_Text[5], _allies = new TMP_Text[5];
        public static int ScorePicked { get; private set; } = 100;
        public static int MinutesPicked { get; private set; } = 10;
        static readonly TMP_Text[] _teams = new TMP_Text[4], _scores = new TMP_Text[3], _mins = new TMP_Text[4], _labels = new TMP_Text[6];
        static Vector3 _bodyPos, _botBodyPos; static Vector2 _bodySize, _botBodySize;
        static readonly List<GameObject> _endlessOnly = new();
        static readonly List<(TMP_Text text, string orig)> _buttonTexts = new();
        static float _nextFind;

        public static void OnSceneLoaded()
        {
            Page = 0; _tablet = null; _canvas = null; _tab = null; _title = null; _body = null; _modeNormal = null; _modeHard = null;
            HardPicked = false;
            for (int i = 0; i < _skills.Length; i++) _skills[i] = null;
            for (int i = 0; i < _askills.Length; i++) _askills[i] = null;
            for (int i = 0; i < 5; i++) _enemies[i] = _allies[i] = null;
            for (int i = 0; i < _maps.Length; i++) _maps[i] = null;
            for (int i = 0; i < _home.Length; i++) _home[i] = null;
            foreach (var arr in new[] { _teams, _scores, _mins, _labels }) for (int i = 0; i < arr.Length; i++) arr[i] = null;
            _endlessOnly.Clear(); _buttonTexts.Clear(); _nextFind = 0f;
        }

        public static bool ReopenBots;
        public static int Reopened;
        static float _reopenAt = -1f;
        static bool _pageJa;   // 今の画面の文字を作ったときの言語
        public static void Tick()
        {
            if (Main.Scene != Core.HubScene) return;
            if (_tab != null && _pageJa != Main.Ja) SetPage(Page);   // 言語が変わったら書き直す
            // ボット戦から戻った：少し待ってから端末を手に取り、ボット戦の画面（前と同じ設定）を出す
            if (ReopenBots && _tab != null && _tablet != null && Refs.Fps != null)
            {
                if (_reopenAt < 0f) _reopenAt = Time.realtimeSinceStartup + 1.0f;
                else if (Time.realtimeSinceStartup >= _reopenAt)
                {
                    ReopenBots = false; _reopenAt = -1f;
                    try { if (!_tablet.focused) _tablet.Interact(); SetPage(2); Reopened++; Main.Log("[tablet] reopened on the bot match page"); }
                    catch (Exception e) { Main.Log("[tablet] reopen failed: " + e.Message); }
                }
            }
            if (_tab == null)
            {
                if (Time.realtimeSinceStartup < _nextFind) return;
                _nextFind = Time.realtimeSinceStartup + 2f;
                try { Build(); } catch (Exception e) { Main.Log("[tablet] build failed: " + e); _nextFind = Time.realtimeSinceStartup + 30f; }
                return;
            }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || _tablet == null || !_tablet.focused) return;
            if (Page == Home)
            {
                int n = HomePages.Length;
                if (kb.upArrowKey.wasPressedThisFrame) { _homeSel = (_homeSel + n - 1) % n; SetPage(Home); }
                else if (kb.downArrowKey.wasPressedThisFrame) { _homeSel = (_homeSel + 1) % n; SetPage(Home); }
                else if (kb.rightArrowKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame) SetPage(HomePages[_homeSel]);
            }
            else if (kb.leftArrowKey.wasPressedThisFrame) SetPage(Home);
            else if (Page == 1 && kb.upArrowKey.wasPressedThisFrame) Pick(false);
            else if (Page == 1 && kb.downArrowKey.wasPressedThisFrame) Pick(true);
            else if (Page == 2 && kb.upArrowKey.wasPressedThisFrame) PickSkill(SkillPicked - 1);
            else if (Page == 2 && kb.downArrowKey.wasPressedThisFrame) PickSkill(SkillPicked + 1);
            else if (Page == 2 && kb.mKey.wasPressedThisFrame) PickMap(NextMap());
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) Click(mouse.position.ReadValue());
        }

        // 右上の案内（「サバイバル ▶」/「◀ エンドレス」）をクリックするとページを切り替える
        public static bool Click(Vector2 screen)
        {
            if (_tab == null) return false;
            if (Page == Home)
            {
                for (int i = 0; i < HomePages.Length; i++) if (_home[i] != null && Hits(_home[i], screen)) { _homeSel = i; SetPage(HomePages[i]); return true; }
                return false;
            }
            if (Page == 1 && Hits(_modeNormal, screen)) { Pick(false); return true; }
            if (Page == 1 && Hits(_modeHard, screen)) { Pick(true); return true; }
            if (Page == 2) for (int i = 0; i < _skills.Length; i++) if (_skills[i] != null && Hits(_skills[i], screen)) { PickSkill(i); return true; }
            if (Page == 2) for (int i = 0; i < _maps.Length; i++) if (_maps[i] != null && BotMaps.IsOffered(i) && Hits(_maps[i], screen)) { PickMap(i); return true; }
            if (Page == 2) for (int i = 0; i < _askills.Length; i++) if (_askills[i] != null && Hits(_askills[i], screen)) { AllySkillPicked = i; SetPage(Page); return true; }
            if (Page == 2) for (int i = 0; i < _enemies.Length; i++) if (_enemies[i] != null && Hits(_enemies[i], screen)) { EnemiesPicked = EnemyChoices[i]; SetPage(Page); return true; }
            if (Page == 2) for (int i = 0; i < _allies.Length; i++) if (_allies[i] != null && Hits(_allies[i], screen)) { AlliesPicked = AllyChoices[i]; SetPage(Page); return true; }
            if (Page == 2) for (int i = 0; i < _scores.Length; i++) if (_scores[i] != null && Hits(_scores[i], screen)) { ScorePicked = ScoreChoices[i]; SetPage(Page); return true; }
            if (Page == 2) for (int i = 0; i < _mins.Length; i++) if (_mins[i] != null && Hits(_mins[i], screen)) { MinutesPicked = MinuteChoices[i]; SetPage(Page); return true; }
            if (!Hits(_tab, screen)) return false;
            SetPage(Home);
            return true;
        }

        static void Pick(bool hard)
        {
            HardPicked = hard;
            SetPage(Page);
        }

        public static void ChooseForTest(bool hard) { HardPicked = hard; SetPage(1); }

        static void PickSkill(int s)
        {
            SkillPicked = Math.Clamp(s, 0, 3);
            SetPage(Page);
        }
        public static void ChooseSkillForTest(int s) { SkillPicked = AllySkillPicked = Math.Clamp(s, 0, 3); SetPage(2); }

        static int NextMap() { for (int k = 1; k <= BotMaps.All.Length; k++) { int i = (MapPicked + k) % BotMaps.All.Length; if (BotMaps.IsOffered(i)) return i; } return 0; }
        static void PickMap(int m)
        {
            MapPicked = BotMaps.IsOffered(m) ? m : 0;
            SetPage(Page);
        }
        public static void ChooseRulesForTest(int team, int score, int minutes) { EnemiesPicked = team; AlliesPicked = team - 1; ScorePicked = score; MinutesPicked = minutes; SetPage(2); }
        public static Vector2? ScreenPointForTest(string name)
        {
            var cam = Camera.main;
            var t = _canvas == null ? null : _canvas.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(x => x.name == name);
            if (t == null || cam == null) return null;
            var c = Corners(t);
            var p = cam.WorldToScreenPoint((c[0] + c[2]) / 2f);
            return new Vector2(p.x, p.y);
        }
        public static void ChooseMapForTest(string id) { MapPicked = Math.Max(0, Array.FindIndex(BotMaps.All, x => x.Id == id)); SetPage(2); }

        static bool Hits(TMP_Text text, Vector2 screen)
        {
            var cam = Camera.main;
            if (cam == null || text == null || !text.gameObject.activeInHierarchy) return false;   // 出していない選択肢（今は地図）はクリックを取らない
            // 文字の周りを少し広めに当たりにする
            var corners = Corners(text);
            var min = new Vector2(float.MaxValue, float.MaxValue); var max = new Vector2(float.MinValue, float.MinValue);
            foreach (var c in corners)
            {
                var p = cam.WorldToScreenPoint(c);
                if (p.z <= 0f) return false;
                min = Vector2.Min(min, p); max = Vector2.Max(max, p);
            }
            float pad = Mathf.Max(8f, (max.y - min.y) * 0.3f);
            return screen.x >= min.x - pad && screen.x <= max.x + pad && screen.y >= min.y - pad && screen.y <= max.y + pad;
        }

        // 案内の四隅（ワールド座標）。ゲーム側の配列で受け取る（C# の配列を渡すと写しに書かれて値が戻らない）
        static Vector3[] Corners(TMP_Text text)
        {
            // 字が描かれている所だけ（枠は見出しと同じ高さで下に長く、エンドレスmod の「調整」に重なる）
            var tb = text.textBounds;
            if (tb.size.x > 0f && tb.size.y > 0f)
            {
                var rt = text.rectTransform;
                return new[] { rt.TransformPoint(new Vector3(tb.min.x, tb.min.y, 0f)), rt.TransformPoint(new Vector3(tb.min.x, tb.max.y, 0f)),
                               rt.TransformPoint(new Vector3(tb.max.x, tb.max.y, 0f)), rt.TransformPoint(new Vector3(tb.max.x, tb.min.y, 0f)) };
            }
            var arr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
            text.rectTransform.GetWorldCorners(arr);
            return new[] { arr[0], arr[1], arr[2], arr[3] };
        }

        public static Vector2? TabScreenPointForTest()
        {
            var cam = Camera.main;
            if (_tab == null || cam == null) return null;
            var corners = Corners(_tab);
            var mid = (corners[0] + corners[2]) / 2f;
            var p = cam.WorldToScreenPoint(mid);
            return new Vector2(p.x, p.y);
        }

        static void Build()
        {
            _tablet = Object.FindObjectOfType<EndlessModeTablet>();
            if (_tablet == null) return;
            _canvas = _tablet.transform.Find("Canvas");
            if (_canvas == null) { Main.Log("[tablet] canvas not found"); _nextFind = Time.realtimeSinceStartup + 30f; return; }
            var title = _canvas.Find("Text (TMP)")?.GetComponent<TMP_Text>();
            var warning = _canvas.Find("Text (TMP) (2)")?.GetComponent<TMP_Text>();
            if (title == null || warning == null) { Main.Log("[tablet] texts not found"); _nextFind = Time.realtimeSinceStartup + 30f; return; }
            foreach (var n in new[] { "Text (TMP)", "Text (TMP) (2)", "Text (TMP) (1)", "PERSONAL_UI_Prefab", "list parent" })
            {
                var t = _canvas.Find(n);
                if (t != null) _endlessOnly.Add(t.gameObject);
            }
            var button = _canvas.Find("Button (Panel)");
            if (button != null) foreach (var t in button.GetComponentsInChildren<TMP_Text>(true)) _buttonTexts.Add((t, Link.OriginalText(t)));

            var canvasRt = _canvas.GetComponent<RectTransform>();
            // ページ切り替えの案内（右上）
            _tab = Clone(title, "FPSurvival tab");
            var trt = _tab.rectTransform;
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(1f, 1f);
            trt.sizeDelta = new Vector2(canvasRt.rect.width * 0.5f, title.rectTransform.rect.height);
            trt.anchoredPosition = new Vector2(-canvasRt.rect.width * 0.03f, -canvasRt.rect.height * 0.02f);
            _tab.fontSize = title.fontSize * 0.6f;
            _tab.enableAutoSizing = false;
            _tab.alignment = TextAlignmentOptions.TopRight;
            _tab.gameObject.SetActive(true);

            // 2 ページ目の見出しと本文
            _title = Clone(title, "FPSurvival title");
            _title.text = Main.T("• サバイバルモード", "• SURVIVAL MODE");
            _body = Clone(warning, "FPSurvival body");
            // 見出しの下からボタンの上まで
            var cr = canvasRt.rect;
            var area = new Rect(cr.xMin + cr.width * 0.06f, cr.yMin + cr.height * 0.2f, cr.width * 0.88f, cr.height * 0.6f);
            var brt = _body.rectTransform;
            // 元の注意書きとは縮尺が違うので、キャンバス直下に置き直して見出しと同じ縮尺にする
            brt.SetParent(_canvas, false);
            var k = Math.Max(0.01f, title.rectTransform.localScale.x);
            brt.localScale = Vector3.one;   // 拡大した文字は表示されないので、等倍のまま文字の大きさの方を合わせる
            brt.localRotation = Quaternion.identity;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.localPosition = new Vector3(area.center.x, area.center.y, title.rectTransform.localPosition.z);
            brt.sizeDelta = area.size;
            _body.alignment = TextAlignmentOptions.TopLeft;
            _body.enableAutoSizing = true;
            _body.fontSizeMin = title.fontSize * k * 0.2f;
            _body.fontSizeMax = title.fontSize * k * 0.42f;
            _body.enableWordWrapping = true;
            _title.gameObject.SetActive(false);
            _body.gameObject.SetActive(false);
            // 見出しの横に難易度（↑↓ かクリックで選ぶ）
            _modeNormal = ModeText(title, "FPSurvival normal", canvasRt, 0f);
            _modeHard = ModeText(title, "FPSurvival hard", canvasRt, 0.2f);
            // ボット戦の強さ（見出しの横に 4 つ）
            // 行：敵の強さ・味方の強さ・敵の数・味方の数・勝利点・時間（行の名前は左）
            // 画面の下まで使う：行の間を広げ、文字を大きく。勝利報酬は行の下（ボタンの上）
            float[] rowY = { 0.31f, 0.21f, 0.11f, 0.01f, -0.09f, -0.19f };
            for (int i = 0; i < _skills.Length; i++) _skills[i] = BotRowText(title, "FPSurvival skill " + i, canvasRt, -0.13f + 0.16f * i, rowY[0]);   // 英語の「▶ NORMAL」が隣の「HARD」に重なっていた（0.135）
            for (int i = 0; i < _askills.Length; i++) _askills[i] = BotRowText(title, "FPSurvival askill " + i, canvasRt, -0.13f + 0.16f * i, rowY[1]);
            for (int i = 0; i < _enemies.Length; i++) _enemies[i] = BotRowText(title, "FPSurvival enemies " + i, canvasRt, -0.13f + 0.105f * i, rowY[2]);
            for (int i = 0; i < _allies.Length; i++) _allies[i] = BotRowText(title, "FPSurvival allies " + i, canvasRt, -0.13f + 0.105f * i, rowY[3]);
            // ボット戦の地図（強さの下に 5 つ）
            for (int i = 0; i < _maps.Length; i++) _maps[i] = ModeText(title, "FPSurvival map " + i, canvasRt, -0.12f + 0.11f * i, 0.33f);
            // 人数・ポイント・時間（地図の下に 1 行ずつ）。行の名前は左に
            // 地図（いまは屋上だけなので出さない）
            for (int i = 0; i < _scores.Length; i++) _scores[i] = BotRowText(title, "FPSurvival score " + i, canvasRt, -0.13f + 0.135f * i, rowY[4]);
            for (int i = 0; i < _mins.Length; i++) _mins[i] = BotRowText(title, "FPSurvival minutes " + i, canvasRt, -0.13f + 0.135f * i, rowY[5]);
            for (int i = 0; i < _labels.Length; i++) _labels[i] = BotRowText(title, "FPSurvival label " + i, canvasRt, -0.33f, rowY[i]);
            // ホームの 3 つ（大きめの文字で縦に並べる）
            for (int i = 0; i < _home.Length; i++)
            {
                _home[i] = ModeText(title, "FPSurvival home " + i, canvasRt, -0.2f, 0.2f - 0.14f * i);
                _home[i].fontSize = title.fontSize * 0.75f;
                _home[i].rectTransform.sizeDelta = new Vector2(_home[i].rectTransform.sizeDelta.x * 2.5f, _home[i].rectTransform.sizeDelta.y);
            }
            // ボット戦のページでは、本文を選ぶ行の下に縮める
            _bodyPos = brt.localPosition; _bodySize = brt.sizeDelta;
            var botArea = new Rect(area.xMin, area.yMin, area.width, cr.yMin + cr.height * 0.25f - area.yMin);   // 最後の行（時間）の下
            _botBodyPos = new Vector3(botArea.center.x, botArea.center.y, _bodyPos.z); _botBodySize = botArea.size;
            SetPage(Home);
            Main.Log($"[tablet] page 2 ready (body area {area}, button texts {_buttonTexts.Count})");
        }

        // ボット戦の行の文字：ふつうの選択肢より 2 割大きい
        static TMP_Text BotRowText(TMP_Text title, string name, RectTransform canvasRt, float x, float y)
        {
            var t = ModeText(title, name, canvasRt, x, y);
            t.fontSize = title.fontSize * 0.6f;
            t.enableWordWrapping = false;   // 「▶ エキスパート」が 2 行に折れて、下の行のクリックを取っていた
            t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        static TMP_Text ModeText(TMP_Text title, string name, RectTransform canvasRt, float x, float y = 0.4f)
        {
            var t = Clone(title, name);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(canvasRt.rect.width * 0.18f, canvasRt.rect.height * 0.1f) / Math.Max(0.01f, title.rectTransform.localScale.x);   // 見出しは拡大して置かれている
            rt.anchoredPosition = new Vector2(canvasRt.rect.width * x, canvasRt.rect.height * y);
            t.fontSize = title.fontSize * 0.5f;
            t.enableAutoSizing = false;
            UiFont.Apply(t);
            t.alignment = TextAlignmentOptions.Left;
            t.gameObject.SetActive(false);
            return t;
        }

        static TMP_Text Clone(TMP_Text src, string name)
        {
            var go = Object.Instantiate(src.gameObject, src.transform.parent, false);
            go.name = name;
            for (int i = go.transform.childCount - 1; i >= 0; i--) Object.Destroy(go.transform.GetChild(i).gameObject);   // 文字の部品（サブメッシュ）は作り直される
            return go.GetComponent<TMP_Text>();
        }

        // 部品の範囲をまとめた四角（キャンバスの座標）
        public static void SetPage(int page)
        {
            Page = page; _pageJa = Main.Ja;
            if (_tab == null) return;
            bool surv = page == 1, bots = page == 2, home = page == Home, mine = surv || bots || home;
            foreach (var g in _endlessOnly) if (g != null) g.SetActive(!mine);
            _title.gameObject.SetActive(mine);
            _body.gameObject.SetActive(surv || bots);
            _tab.gameObject.SetActive(!home);
            _tab.text = Main.T("◀ ホーム", "◀ HOME");
            string[] hj = { "サバイバルモード", "ボット戦", "エンドレスモード" }, he = { "SURVIVAL MODE", "BOT MATCH", "ENDLESS MODE" };
            var hp = HomePages;
            if (_homeSel >= hp.Length) _homeSel = 0;
            for (int i = 0; i < _home.Length; i++) ShowMode(_home[i], home && i < hp.Length, _homeSel == i, i < hp.Length ? (Main.Ja ? hj[Array.IndexOf(AllHomePages, hp[i])] : he[Array.IndexOf(AllHomePages, hp[i])]) : "");
            if (home)
            {
                _title.text = Main.T("• モードを選ぶ", "• CHOOSE A MODE");
                _title.ForceMeshUpdate(true, true);
            }
            string skill = Main.Ja ? BotMatch.SkillJa[SkillPicked] : BotMatch.SkillEn[SkillPicked];
            foreach (var (t, orig) in _buttonTexts)
                if (t != null) t.text = !mine ? orig : home ? Main.T("モードを選んでください", "CHOOSE A MODE") : bots ? Main.T($"無料 - {BotMaps.All[MapPicked].Ja}・{AlliesPicked + 1}対{EnemiesPicked}で開始 - SPACE", $"FREE - {BotMaps.All[MapPicked].En} {AlliesPicked + 1}v{EnemiesPicked} - PRESS SPACE")
                    : HardPicked ? Main.T("無料 - ハードで開始 - SPACE", "FREE - start HARD - PRESS SPACE") : Main.T("無料 - ノーマルで開始 - SPACE", "FREE - start NORMAL - PRESS SPACE");
            ShowMode(_modeNormal, surv, !HardPicked, Main.T("ノーマル", "NORMAL"));
            ShowMode(_modeHard, surv, HardPicked, Main.T("ハード", "HARD"));
            for (int i = 0; i < _skills.Length; i++) ShowMode(_skills[i], bots, SkillPicked == i, Main.Ja ? BotMatch.SkillJa[i] : BotMatch.SkillEn[i]);
            for (int i = 0; i < _maps.Length; i++) ShowMode(_maps[i], false, MapPicked == i, BotMaps.All[i].LabelNow);
            for (int i = 0; i < _askills.Length; i++) ShowMode(_askills[i], bots, AllySkillPicked == i, Main.Ja ? BotMatch.SkillJa[i] : BotMatch.SkillEn[i]);
            for (int i = 0; i < _enemies.Length; i++) ShowMode(_enemies[i], bots, EnemiesPicked == EnemyChoices[i], Main.T($"{EnemyChoices[i]} 人", $"{EnemyChoices[i]}"));
            for (int i = 0; i < _allies.Length; i++) ShowMode(_allies[i], bots, AlliesPicked == AllyChoices[i], Main.T($"{AllyChoices[i]} 人", $"{AllyChoices[i]}"));
            for (int i = 0; i < _scores.Length; i++) ShowMode(_scores[i], bots, ScorePicked == ScoreChoices[i], Main.T($"{ScoreChoices[i]} 点", $"{ScoreChoices[i]} PTS"));
            for (int i = 0; i < _mins.Length; i++) ShowMode(_mins[i], bots, MinutesPicked == MinuteChoices[i], Main.T($"{MinuteChoices[i]} 分", $"{MinuteChoices[i]} MIN"));
            string[] lj = { "敵の強さ", "味方の強さ", "敵の数", "味方の数", "勝利点", "時間" }, le = { "ENEMY", "ALLY", "ENEMIES", "ALLIES", "SCORE", "TIME" };
            for (int i = 0; i < _labels.Length; i++) if (_labels[i] != null)
                {
                    _labels[i].gameObject.SetActive(bots);
                    if (bots) { _labels[i].text = Main.Ja ? lj[i] : le[i]; _labels[i].color = new Color(0.75f, 0.75f, 0.75f); _labels[i].ForceMeshUpdate(true, true); }
                }
            if (_body != null && _bodySize != Vector2.zero)
            {
                _body.rectTransform.localPosition = bots ? _botBodyPos : _bodyPos;
                _body.rectTransform.sizeDelta = bots ? _botBodySize : _bodySize;
            }
            if (bots)
            {
                _title.text = Main.T("• ボット戦", "• BOT MATCH");
                _body.text = BotBodyText();
                foreach (var t in new[] { _title, _body, _tab }) t.ForceMeshUpdate(true, true);
            }
            if (surv)
            {
                _title.text = Main.T("• サバイバルモード", "• SURVIVAL MODE");   // 言語を切り替えたときのため
                _body.text = BodyText();
                foreach (var t in new[] { _title, _body, _tab }) t.ForceMeshUpdate(true, true);
            }
            Main.Log($"[tablet] page {page}");
        }

        static void ShowMode(TMP_Text t, bool show, bool picked, string name)
        {
            if (t == null) return;
            t.gameObject.SetActive(show);
            if (!show) return;
            t.text = (picked ? "▶ " : "   ") + name;
            t.color = picked ? Color.white : new Color(0.5f, 0.5f, 0.5f);
            t.ForceMeshUpdate(true, true);
        }

        static List<string> BestLines(Stash.BestRecord b)
        {
            var lines = new List<string>();
            if (b == null) lines.Add(Main.T("ベスト記録：まだありません", "Best: none yet"));
            else
            {
                string result = b.Result == "escaped" ? Main.T("脱出", "escaped") : Main.T("倒れた", "went down");
                lines.Add(Main.T($"ベスト記録：ウェーブ {b.Waves}（{result}・{b.Date}）", $"Best: wave {b.Waves} ({result}, {b.Date})"));
                lines.Add(Main.T($"  大型武器：{Survival.Show(b.Main)}　小型武器：{Survival.Show(b.Sub)}", $"  Big weapon: {Survival.Show(b.Main)}   Small weapon: {Survival.Show(b.Sub)}"));
                lines.Add(Main.T($"  脱出時のドル：${b.Dollars:N0}", $"  Dollars at escape: ${b.Dollars:N0}"));
            }
            return lines;
        }

        // ボット戦：持ち込みの注意と、勝ったときにもらえるドル（ルールの説明は出さない）
        static string BotBodyText()
        {
            var lines = new List<string>();
            var err = Survival.CheckLoadout(Survival.Held(Refs.Inv));
            if (err != null) lines.Add("<color=#FF6060>" + err + "</color>");
            int r = BotMatch.RewardFor(EnemiesPicked, SkillPicked, AlliesPicked, AllySkillPicked, ScorePicked);
            lines.Add(Main.T($"勝利報酬：<color=#FFD23C>${r:N0}</color>", $"Win reward: <color=#FFD23C>${r:N0}</color>"));
            return string.Join("\n", lines);
        }

        static string BodyText()
        {
            var lines = BestLines(HardPicked ? Stash.BestHard : Stash.Best);
            var err = Survival.CheckLoadout(Survival.Held(Refs.Inv));
            if (err != null) lines.Add("<color=#FF6060>" + err + "</color>");
            lines.Add("");
            lines.Add(Main.T("ルール", "Rules"));
            lines.AddRange(Main.Ja
                ? new[]
                {
                    "・持ち込めるのは大型武器と小型武器を 1 つずつ、装備中の防具、グレネード、暗視ゴーグルです",
                    $"・開始時に、武器ごとにマガジン {Survival.StartMags} 本と弾薬 {Survival.StartAmmo} 発が支給されます",
                    "・舞台は屋上です。敵を倒すとドルが手に入り、死体を調べると弾薬が見つかります",
                    $"・回復はウェーブの合間に自動販売機で。${Arena.FirstHealPrice:N0} から、買うたびに ${Arena.HealPriceStep:N0} ずつ上がります",
                    "・5 ウェーブごとに、レアの回復アイテムが届きます",
                    "・剛熊の像・時の像・戦士の花瓶・招き猫の像の効果と、難易度の設定はサバイバルでは働きません",
                    "・ウェーブの合間にエレベーター前の扉を調べると終了。武器箱で大型・小型武器を 1 つずつ受け取り、エレベーターで拠点へ戻ります",
                    "・持ち込む装備を絞るほど、武器箱から良い報酬が出やすくなります",
                    "・ハードはウェーブ 40 の敵から始まり、武器箱の報酬も早く良くなります",
                    "・ダウンしても持ち込んだ物は失いませんが、稼いだドルと拾った物は持ち帰れません",
                    "・持ち込まなかったドル・ルーブル・弾薬・回復アイテム・戦利品は預かり、拠点に戻ると返却します",
                }
                : new[]
                {
                    "- You may bring one big weapon and one small weapon, your worn armor, grenades and night vision goggles",
                    $"- Each weapon starts with {Survival.StartMags} magazines and {Survival.StartAmmo} rounds of ammo",
                    "- The fight takes place on the rooftop. Kills earn dollars, and searching bodies finds ammo",
                    $"- Heal at the Vending Machine between waves. Drinks start at ${Arena.FirstHealPrice:N0} and cost ${Arena.HealPriceStep:N0} more each time",
                    "- Every 5 waves you receive a rare health item",
                    "- The Mighty Bear Statue, Statue of Time, The Warrior's Vase, Lucky Cat Statue and the difficulty setting have no effect in survival",
                    "- Between waves, use the door to the elevator room to end the run. Take one big and one small weapon from the Weapon Crate, then return to the hub by elevator",
                    "- The lighter your loadout, the better the Weapon Crate rewards tend to be",
                    "- Hard starts with the enemies of wave 40, and Weapon Crate rewards improve sooner",
                    "- If you go down, you keep what you brought, but the dollars you earned and the items you found are lost",
                    "- The dollars, roubles, ammo, health items and loot you did not bring are kept safe and returned at the hub",
                });
            return string.Join("\n", lines);
        }

        // テスト用
        public static string DebugForTest() => _body == null ? "no body" :
            $"body active={_body.gameObject.activeInHierarchy} len={_body.text?.Length} overflow={_body.isTextOverflowing} preferredH={_body.preferredHeight:0} parsed={_body.GetParsedText()?.Length} size={_body.fontSize} color={_body.color} alpha={_body.alpha} rect={_body.rectTransform.rect} local={_body.rectTransform.localPosition} scale={_body.rectTransform.localScale} enabled={_body.enabled} canvasRect={_canvas.GetComponent<RectTransform>().rect} titleLocal={_title.rectTransform.localPosition}";
        public static EndlessModeTablet TabletForTest => _tablet;
        public static bool ReadyForTest => _tab != null;
        public static string BodyForTest => _body?.text ?? "";
    }
}
