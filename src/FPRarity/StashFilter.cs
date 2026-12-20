using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;

using FPModOption;

namespace FPRarity
{
    // 保管庫の一覧のフィルター（2026-12-20 ユーザー指定）：[ALL][武器][弾薬][戦利品][防具][その他]
    //   置き場所は保管庫の見出しの行の下、一覧の上（タブ [熟練度][カスタマイズ] の下）。選んでいるボタンは金色
    //   一覧の項目は消さずに隠すだけ（SetActive）。項目の並び（何番目か）は変わらないので、レアリティの色付けはそのまま合う
    //   項目の種類は、ゲームが項目を作るとき（SetupItemButton）に渡すクリック処理の持ち主（UpdateStashList の中のクラス）で見分ける
    //   熟練度・カスタマイズのページを開いている間と、保管庫を閉じている間はボタンごと隠す（ほかのページに当たり判定を残さない）
    public static class StashFilter
    {
        public enum Cat { All, Weapon, Ammo, Loot, Armor, Other }
        static readonly (Cat cat, string ja, string en)[] Buttons =
        {
            (Cat.All, "ALL", "ALL"), (Cat.Weapon, "武器", "WEAPONS"), (Cat.Ammo, "弾薬", "AMMO"),
            (Cat.Loot, "戦利品", "LOOT"), (Cat.Armor, "防具", "ARMOR"), (Cat.Other, "その他", "OTHER"),
        };
        // 画面（1920x1080 基準、中心が原点）：一覧の右端（x=800）に右をそろえ、見出しの行とタブの下（y=432）
        const float BtnW = 92, BtnH = 40, Gap = 8, RightX = 800, RowY = 432;
        static readonly Color Gold = new(1f, 0.85f, 0.4f, 1f);
        static readonly Color Dim = new(1f, 1f, 1f, 0.5f);

        static Cat _cur = Cat.All;
        static SaveBag _bag;
        static GameObject _bar;
        static readonly List<(Cat cat, UiItemParams btn, string label)> _btns = new();
        static readonly Dictionary<IntPtr, Cat> _itemCat = new();
        static bool _builtJa;
        static float _nextApply;

        public static Cat Current => _cur;
        public static GameObject Bar => _bar;

        public static void Install(HarmonyLib.Harmony h)
        {
            SafePatcher.Patch(h, typeof(SaveBag), "SetupItemButton", null, null, nameof(SetupItemButton_Post), typeof(StashFilter));
        }

        public static void OnSceneChanged()
        {
            _bag = null; _bar = null; _btns.Clear(); _itemCat.Clear(); _cur = Cat.All;
        }

        // ゲームが一覧の項目を1つ作るたび：種類を覚えて、今のフィルターに合わなければ隠す
        static void SetupItemButton_Post(SaveBag __instance, UiItemParams item, Il2CppSystem.Action onLeftClick) => Safe("item", () =>
        {
            if (item == null || __instance.StashList == null) return;
            var parent = item.transform.parent;
            if (parent == null || parent.Pointer != __instance.StashList.Pointer) return;
            if (_itemCat.Count > 3000) _itemCat.Clear();
            var cat = CatOf(onLeftClick);
            _itemCat[item.gameObject.Pointer] = cat;
            if (_cur != Cat.All && cat != _cur) item.gameObject.SetActive(false);
        });

        static Cat CatOf(Il2CppSystem.Action a)
        {
            var name = a?.Target?.GetIl2CppType()?.Name ?? "";
            // UpdateStashList の中のクラス：28_1 武器、28_3 弾薬、28_5 戦利品、28_7 防具、28_9 回復、28_11 グレネード
            if (name.EndsWith("_1")) return Cat.Weapon;
            if (name.EndsWith("_3")) return Cat.Ammo;
            if (name.EndsWith("_5")) return Cat.Loot;
            if (name.EndsWith("_7")) return Cat.Armor;
            return Cat.Other;
        }

        // Main.OnUpdate から（拠点だけ）
        public static void Tick()
        {
            if (Main.Scene != Main.HubScene) return;
            var bag = Refs.Bag;
            bool open = bag != null && bag._stashOpened;
            bool otherPage = (Features.Mastery && MasteryUi.IsOpen) || (Link.CustomPageOpen != null && Link.CustomPageOpen());
            if (open && (!Refs.Alive(_bar) || _bag == null || _bag.Pointer != bag.Pointer || _builtJa != UiPatches.Japanese)) Safe("build", () => Build(bag));
            if (_bar != null)
            {
                bool show = open && !otherPage;
                if (_bar.activeSelf != show) _bar.SetActive(show);
            }
            // ゲームが項目を出し直しても合うように、ときどき掛け直す（保管庫を開いている間だけ）
            if (open && _cur != Cat.All && Time.realtimeSinceStartup >= _nextApply) { _nextApply = Time.realtimeSinceStartup + 0.25f; Safe("apply", Apply); }
        }

        public static void Select(Cat c)
        {
            if (_cur == c) return;
            _cur = c;
            Apply();
            Paint();
            var sr = _bag?.StashList?.GetComponentInParent<ScrollRect>();
            if (sr != null) sr.verticalNormalizedPosition = 1f;
            Main.Log($"[stashfilter] {c}");
        }

        static void Apply()
        {
            var list = _bag?.StashList;
            if (list == null) return;
            for (int i = 0; i < list.childCount; i++)
            {
                var go = list.GetChild(i).gameObject;
                bool want = _cur == Cat.All || !_itemCat.TryGetValue(go.Pointer, out var c) || c == _cur;
                if (go.activeSelf != want) go.SetActive(want);
            }
        }

        static void Paint()
        {
            foreach (var (cat, b, label) in _btns)
            {
                if (b.texts != null && b.texts.Length > 0 && b.texts[0].text != label) b.texts[0].text = label;
                var col = cat == _cur ? Gold : Dim;
                if (b.Background != null) b.Background.color = col;
                if (b.texts != null && b.texts.Length > 0) b.texts[0].color = cat == _cur ? Gold : Color.white;
            }
        }

        static void Build(SaveBag bag)
        {
            if (Refs.Alive(_bar)) UnityEngine.Object.Destroy(_bar);
            _btns.Clear();
            _bag = bag;
            var canvas = bag.canvas != null ? bag.canvas.transform : null;
            if (canvas == null || bag.ItemPrefab == null) { Main.Log("[stashfilter] stash canvas not found"); return; }
            _builtJa = UiPatches.Japanese;

            // ボタンを入れる箱（絵も当たり判定も持たない）。ページ（熟練度・カスタマイズ）より下に描く
            _bar = new GameObject("FPR_StashFilter");
            var rt = _bar.AddComponent<RectTransform>();
            rt.SetParent(canvas, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;
            int sibling = canvas.childCount;
            for (int i = 0; i < canvas.childCount; i++)
            {
                var n = canvas.GetChild(i).name;
                if (n.StartsWith("Modal") || n == "FPR_MasteryButton" || n == "FPR_MasteryPage" || n.StartsWith("FPC_")) { sibling = i; break; }
            }
            _bar.transform.SetSiblingIndex(sibling);

            float fs = _builtJa ? 20 : 16;
            for (int k = 0; k < Buttons.Length; k++)
            {
                var (cat, ja, en) = Buttons[k];
                float x = RightX - BtnW / 2 - (Buttons.Length - 1 - k) * (BtnW + Gap);
                var b = NewButton(bag, _bar.transform, _builtJa ? ja : en, new Vector2(x, RowY), new Vector2(BtnW, BtnH), fs);
                b.gameObject.name = "FPR_StashFilter_" + cat;
                var c = cat;
                b.Button.onClick.AddListener(new Action(() => Safe("click", () => Select(c))));
                _btns.Add((cat, b, _builtJa ? ja : en));
            }
            Paint();
            Main.Log($"[stashfilter] built {_btns.Count} buttons (sibling {sibling})");
        }

        // 武器カードを複製してボタンにする（枠と文字だけ使う。熟練度ページのボタンと同じ作り）
        static UiItemParams NewButton(SaveBag bag, Transform parent, string label, Vector2 pos, Vector2 size, float fontSize)
        {
            var go = UnityEngine.Object.Instantiate(bag.ItemPrefab, parent, false);
            go.SetActive(true);
            var b = go.GetComponent<UiItemParams>();
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            if (b.MainSprite != null) b.MainSprite.gameObject.SetActive(false);
            if (b.texts != null)
            {
                for (int i = 1; i < b.texts.Length; i++) b.texts[i].gameObject.SetActive(false);
                if (b.texts.Length > 0)
                {
                    var t = b.texts[0];
                    // ゲームの翻訳部品を外す（"ALL" が訳語の見出しとして「殺せ」に置き換わるため）
                    foreach (var mb in t.GetComponents<MonoBehaviour>())
                    {
                        var tn = mb.GetIl2CppType().Name;
                        if (tn != "TextMeshProUGUI" && tn != "TextMeshPro") UnityEngine.Object.DestroyImmediate(mb);
                    }
                    // 描く直前の翻訳（LocTextHook）からも外す
                    Il2CppGameLocalization.LocTextHook.Ignore(t);
                    t.textPreprocessor = null;
                    var trt = t.rectTransform;
                    trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
                    trt.offsetMin = trt.offsetMax = Vector2.zero;
                    t.alignment = TextAlignmentOptions.Center;
                    t.enableWordWrapping = false;
                    t.fontSize = fontSize;
                    t.text = label;
                }
            }
            return b;
        }

        // テスト用
        public static int VisibleStashItems(Cat c, out int wrong)
        {
            wrong = 0; int n = 0;
            var list = _bag?.StashList;
            if (list == null) return 0;
            for (int i = 0; i < list.childCount; i++)
            {
                var go = list.GetChild(i).gameObject;
                if (!go.activeSelf) continue;
                n++;
                if (c != Cat.All && _itemCat.TryGetValue(go.Pointer, out var ic) && ic != c) wrong++;
            }
            return n;
        }
        public static int CountKnown(Cat c)
        {
            int n = 0; var list = _bag?.StashList;
            if (list == null) return 0;
            for (int i = 0; i < list.childCount; i++) if (_itemCat.TryGetValue(list.GetChild(i).gameObject.Pointer, out var v) && v == c) n++;
            return n;
        }

        static readonly HashSet<string> _logged = new();
        static void Safe(string where, Action a)
        {
            try { a(); }
            catch (Exception e) { if (_logged.Add(where)) Main.Log($"[stashfilter] {where} ERROR {e}"); }
        }
    }
}
