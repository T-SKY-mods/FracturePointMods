using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2Cpp;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

using FPModOption;

namespace FPRarity
{
    // 確認用（autotest -Scenario stashfilter）：保管庫の並び（名前 → レアリティ低い順 → 入れた順）とフィルター。
    //   各フィルターで、見えている項目がその種類だけか・数が合うかを確かめて撮影する。
    //   熟練度・カスタマイズのページを開いたとき、フィルターのボタンの位置をクリックしてもボタンに当たらないこと（ページが受ける）を確かめる
    public static class StashFilterTest
    {
        static string ShotDir => Path.Combine(Main.Dir, "shots");
        static void W(List<(string, Action)> s, int n = 1) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }

        public static List<(string, Action)> Steps()
        {
            Directory.CreateDirectory(ShotDir);
            var s = new List<(string, Action)>
            {
                ("open stash (Interact)", () => Refs.Bag.Interact()),
            };
            W(s, 4);
            s.Add(("sorted", () =>
            {
                var prob = StashSort.Problems(Refs.Bag);
                TestMode.Check($"stash sorted: name, then rarity low first ({(prob == "" ? "ok" : prob)})", prob == "");
                Main.Log("[test] stash order: " + string.Join(", ", Tracker.Stash.Select(r => $"{Tracker.NameOf(r.WeaponId)}:{Features.View(r).Tier}")));
            }));
            s.Add(("bar shown", () =>
            {
                TestMode.Check($"filter bar shown with the stash ({StashFilter.Bar != null && StashFilter.Bar.activeInHierarchy})", StashFilter.Bar != null && StashFilter.Bar.activeInHierarchy);
                var labels = string.Join(",", Enum.GetValues(typeof(StashFilter.Cat)).Cast<StashFilter.Cat>().Select(c => StashFilter.Bar.transform.Find("FPR_StashFilter_" + c)?.GetComponent<UiItemParams>()?.texts[0].GetParsedText()));
                TestMode.Check($"filter labels ({labels})", labels == "ALL,武器,弾薬,戦利品,防具,その他" || labels == "ALL,WEAPONS,AMMO,LOOT,ARMOR,OTHER");
                int h = Hits(out var top);
                TestMode.Check($"stash page: a click on each filter button reaches it ({h}/6, top={top})", h == 6);
            }));
            foreach (StashFilter.Cat c in Enum.GetValues(typeof(StashFilter.Cat)))
            {
                var cat = c;
                s.Add(($"filter {cat}", () => Click(cat)));
                W(s, 2);
                s.Add(($"check {cat}", () =>
                {
                    int vis = StashFilter.VisibleStashItems(cat, out var wrong);
                    int want = cat == StashFilter.Cat.All ? Refs.Bag.StashList.childCount : StashFilter.CountKnown(cat);
                    TestMode.Check($"filter {cat}: only that kind shown ({vis} shown, want {want}, wrong {wrong})", wrong == 0 && vis == want && (cat != StashFilter.Cat.All || vis > 0));
                    ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, $"filter_{cat}.png"));
                }));
                W(s, 1);
            }
            s.Add(("back to ALL", () => Click(StashFilter.Cat.All)));
            W(s, 1);

            // 熟練度ページ
            s.Add(("open mastery page", () => { if (Features.Mastery) MasteryUi.ShowPage(true); }));
            W(s, 2);
            s.Add(("mastery: no hit on filter", () => CheckNoHit("mastery page", Features.Mastery)));
            s.Add(("close mastery page", () => { if (Features.Mastery) MasteryUi.ShowPage(false); }));
            W(s, 2);

            // カスタマイズページ（武器カスタマイズmod のタブを押す）
            s.Add(("open custom page", () =>
            {
                var b = Refs.Bag.canvas.transform.Find("FPC_CustomButton")?.GetComponent<UiItemParams>();
                Main.Log($"[test] custom tab {(b != null ? "found" : "not found")}");
                b?.Button.onClick.Invoke();
            }));
            W(s, 2);
            s.Add(("custom: no hit on filter", () => CheckNoHit("custom page", Link.CustomPageOpen != null && Link.CustomPageOpen())));
            s.Add(("close custom page", () => { if (Link.CustomPageOpen != null && Link.CustomPageOpen()) Refs.Bag.ClosePage(); }));
            W(s, 2);
            s.Add(("bar back", () => TestMode.Check($"filter bar back after leaving the pages ({StashFilter.Bar != null && StashFilter.Bar.activeInHierarchy})", StashFilter.Bar != null && StashFilter.Bar.activeInHierarchy)));
            s.Add(("close stash", () => Refs.Bag.ClosePage()));
            W(s, 2);
            s.Add(("bar hidden after close", () => TestMode.Check($"filter bar hidden after closing the stash ({StashFilter.Bar != null && !StashFilter.Bar.activeInHierarchy})", StashFilter.Bar != null && !StashFilter.Bar.activeInHierarchy)));
            return s;
        }

        static void Click(StashFilter.Cat c)
        {
            var b = StashFilter.Bar?.transform.Find("FPR_StashFilter_" + c)?.GetComponent<UiItemParams>();
            if (b == null) { Main.Log($"[test] filter button {c} not found"); return; }
            b.Button.onClick.Invoke();   // プレイヤーのクリックと同じ処理
        }

        // ページを開いているとき：フィルターのボタンが隠れていて、その位置へのレイキャストがボタンに当たらないこと
        static void CheckNoHit(string page, bool pageOpen)
        {
            if (!pageOpen) { Main.Log($"[test] CHECK {page}: SKIP (page not open)"); return; }
            bool hidden = StashFilter.Bar != null && !StashFilter.Bar.activeInHierarchy;
            int hits = Hits(out var top);
            ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, $"filter_{page.Replace(' ', '_')}.png"));
            TestMode.Check($"{page}: filter buttons hidden and not clickable (hidden={hidden}, hits={hits}, top={top})", hidden && hits == 0 && top != "");
        }

        // 各ボタンの中心へのレイキャストで、いちばん上がそのボタン（の部品）だった数。top は最初の位置のいちばん上
        static int Hits(out string top)
        {
            int hits = 0; top = "";
            foreach (StashFilter.Cat c in Enum.GetValues(typeof(StashFilter.Cat)))
            {
                var t = StashFilter.Bar?.transform.Find("FPR_StashFilter_" + c)?.TryCast<RectTransform>();
                if (t == null) { if (top == "") top = $"button {c} not found"; continue; }
                var cam = t.GetComponentInParent<Canvas>()?.worldCamera;
                var sp = RectTransformUtility.WorldToScreenPoint(cam, t.position);
                var ev = new PointerEventData(EventSystem.current) { position = sp };
                var res = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
                EventSystem.current.RaycastAll(ev, res);
                if (res.Count > 0 && top == "") top = $"{res[0].gameObject.name} at {sp}";
                if (res.Count > 0 && res[0].gameObject.transform.IsChildOf(t)) hits++;
            }
            return hits;
        }
    }
}
