using System;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;

namespace FPCustom
{
    // 確認用のデバッグモード（UserData/FPCustom/debug がある間だけ）。
    //   ・すべてのアタッチメントを解放済みにする（解放の記録は書かない）
    //   ・部屋に入ったら、持っていない種類の武器を 1 丁ずつ保管庫へ入れる（手持ちがいっぱいなら最後の 1 丁を保管庫へ移す）
    //     debug の中身が new のとき：新武器mod の武器だけを、全部レジェンダリーで（2026-12-23 ユーザー指定）
    // 終わったらセーブ（とレジストリ）をデバッグ前の控えに戻し、Mod と UserData/FPCustom を外す（tools/debug_mode.ps1）
    public static class DebugMode
    {
        // ファイルの確認は毎フレームやると重いので、数秒に 1 回だけ（部屋に入った直後は確認し直す）
        public static bool On
        {
            get
            {
                if (Time.unscaledTime >= _onNext || _onScene != Core.Scene)
                {
                    _on = Main.Dir != null && File.Exists(Path.Combine(Main.Dir, "debug"));
                    _onNext = Time.unscaledTime + 5f; _onScene = Core.Scene;
                }
                return _on;
            }
        }
        static bool _on;
        static float _onNext;
        static string _onScene;

        static bool _done;
        static float _next;
        const int FirstNewId = 90001;   // 新武器mod の番号
        // 渡し終えた番号（デバッグの終了時に FPCustom のフォルダごと消える）。同じ武器の普通の 1 丁を持っていても渡し、起動し直しても二重には渡さない
        static string GivenFile => Path.Combine(Main.Dir, "debug_given.txt");
        static bool Given(int id) { try { return File.Exists(GivenFile) && File.ReadAllLines(GivenFile).Contains(id.ToString()); } catch { return false; } }
        static bool OnlyNew() { try { return File.ReadAllText(Path.Combine(Main.Dir, "debug")).Trim() == "new"; } catch { return false; } }
        static int _helper = -1;    // 付与の間だけ手に持つ銃（本編は、手持ちが 1 丁だけだと保管庫へ移せない。2026-12-25）
        static bool _waitLogged;
        static int _pending = -1;   // 手持ちに入れて、保管庫へ移すのを待っている武器

        public static void Tick()
        {
            if (_done || Core.Scene != Core.HubScene || !On || Refs.Bag == null || Tracker.Inv == null) return;
            if (_next == 0f) { _next = Time.unscaledTime + 3f; return; }   // 部屋に入ってから少し待つ
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1.0f;
            try
            {
                if (_pending >= 0)
                {
                    Refs.Bag.MoveWeaponToStash(Tracker.ItemById(_pending));
                    Main.Log($"[debug] {Tracker.NameOf(_pending)} -> stash");
                    _pending = -1;
                    return;
                }
                bool only = OnlyNew();
                var w = Tracker.Inv.WeaponData.Weapons.ToArray().FirstOrDefault(x => Catalog.Eligible(x) && (!only || x.Id >= FirstNewId)
                    && !(only && Tracker.Held.Any(h => h.Roll.WeaponId == x.Id))   // 手に持っている物は、保管庫へしまわれてから渡す
                    && (only && !Given(x.Id) || !Tracker.Stash.Any(r => r.WeaponId == x.Id) && !Tracker.Held.Any(h => h.Roll.WeaponId == x.Id)));
                if (w == null && only)
                {
                    if (_helper >= 0) { Refs.Bag.MoveWeaponToStash(Tracker.ItemById(_helper)); Main.Log($"[debug] helper {Tracker.NameOf(_helper)} -> stash"); _helper = -1; return; }
                    var left = Tracker.Held.Where(h => h.Roll.WeaponId >= FirstNewId && !Given(h.Roll.WeaponId)).Select(h => Tracker.NameOf(h.Roll.WeaponId)).ToArray();
                    if (left.Length > 0) { if (!_waitLogged) Main.Log("[debug] in hand, given once stashed: " + string.Join(", ", left)); _waitLogged = true; return; }
                }
                if (w != null && only && Tracker.Held.Count <= 1)
                {
                    var big = Tracker.Held.Any(h => Tracker.ItemById(h.Roll.WeaponId)?.Type == WeaponItem.SlotType.Big);
                    var hw = Tracker.Inv.WeaponData.Weapons.ToArray().FirstOrDefault(x => Catalog.Eligible(x) && x.Id < FirstNewId && !Tracker.Held.Any(h => h.Roll.WeaponId == x.Id)
                        && Tracker.ItemById(x.Id) is { } hi && (hi.Type == WeaponItem.SlotType.Small) == big);
                    if (hw == null || !Tracker.Inv.AddWeapon(Tracker.ItemById(hw.Id))) { _done = true; Main.Log("[debug] no helper weapon could be added"); return; }
                    _helper = hw.Id; Main.Log($"[debug] helper {hw.GetName()} in hand"); return;
                }
                if (w == null) { _done = true; Main.Log(only ? "[debug] every new weapon is in the stash or in hand" : "[debug] every weapon is in the stash or in hand"); return; }
                if (only)   // 手持ちは動かさず、レジェンダリーで保管庫へ直接。弾の入った弾倉も 2 本（保管庫の武器と一緒に入る枠）
                {
                    var wi = Tracker.ItemById(w.Id); var had = Refs.Bag.saveData.Weapons.ToArray().Where(x => x != null).Select(x => x.Pointer).ToHashSet(); bool ok = Link.GiveToStash?.Invoke(wi, Tier.Legendary) ?? false; int mags = 0;
                    if (!ok) { _done = true; Main.Log($"[debug] {w.GetName()}: could not be given (rarity mod off, or already in hand)"); return; }
                    var ws = Refs.Bag.saveData.Weapons; WeaponStashEntry en = null; for (int i = 0; i < ws.Count; i++) if (ws[i]?.weaponId == w.Id && !had.Contains(ws[i].Pointer)) en = ws[i];   // いま足した枠
                    var src = Tracker.Inv.MagData?.Mags?.ToArray().FirstOrDefault(m => m != null && m.WeaponName == w.GetName());
                    if (en != null && src != null)
                    {
                        en.Mags ??= new Il2CppSystem.Collections.Generic.List<Mag>();
                        for (; mags < 2; mags++) { var m = src.MemberwiseClone().Cast<Mag>(); m.AmmoCount = m.MaxAmmoCount; en.Mags.Add(m); }
                    }
                    File.AppendAllText(GivenFile, w.Id + "\n"); Main.Log($"[debug] {w.GetName()} legendary -> stash, magazines {mags}"); return;
                }
                if (Tracker.Held.Count >= 3)
                {
                    var last = Tracker.Held.Last().Roll.WeaponId;
                    Refs.Bag.MoveWeaponToStash(Tracker.ItemById(last));
                    Main.Log($"[debug] hands full: {Tracker.NameOf(last)} -> stash");
                    return;
                }
                Main.Log($"[debug] add {w.GetName()} -> {Tracker.Inv.AddWeapon(Tracker.ItemById(w.Id))}");
                _pending = w.Id;
            }
            catch (Exception e) { _done = true; Main.Log("[debug] failed: " + e); }
        }
    }
}
