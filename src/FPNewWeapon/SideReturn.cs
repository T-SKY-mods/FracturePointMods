using System;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPNewWeapon
{
    // 反動が左右どちらかに寄っている銃（PM40）：撃ち終わりの横の戻りから、自分で抑えた分を引く（縦は本編がもう引いている）。
    //   本編は横だけ「マウス＋反動」を合わせた動きで抑えた分を数えるので、まっすぐ抑えるほど 0 に見え、溜まった横の反動が全部戻る。
    //   左右対称の銃は平均 0 なので目立たないが、PM40 は 1 マガジンで何十度もずれた（ユーザー指摘 2026-12-29）。左右対称の銃は本編のまま
    internal static class SideReturn
    {
        const float Lean = 0.14f;           // 横の範囲の平均（度/発）がこれを超える新武器だけ（2026-12-31 に全武器へ独自のくせを付けたので 0.5 から下げた）
        internal static bool Off;           // テスト用（直す前と比べる）
        static float _start, _x; static bool _go;

        static bool Leans(DemoWeapon w) { var g = Guns.Of(FPModOption.Weapons.IdOf(w)); return g != null && Mathf.Abs(g.RecoilH.x + g.RecoilH.y) * 0.5f > Lean; }

        internal static void Pressed(DemoWeapon w)
        {
            var rp = w._recoilPattern; if (rp == null || rp._isFiring) return;
            _start = rp._recoil.x;          // 前の戻りが残っているうちに撃ち直したとき、その分は数えない
        }
        internal static void Before(DemoWeapon w)
        {
            _go = false; if (Off) return;
            var rp = w._recoilPattern; if (rp == null || !rp._isFiring || !Leans(w)) return;
            float r = rp._recoil.x, hand = rp._compensation.x - (r - _start);   // 手で動かした分
            _x = r * hand < 0f ? r * (1f - Mathf.Clamp01(Mathf.Abs(hand / r))) : r; _go = true;
        }
        internal static void After(DemoWeapon w)
        {
            if (!_go) return; _go = false;
            var rp = w._recoilPattern; if (rp == null || rp._isFiring) return;
            rp._recoil = new Vector2(_x, rp._recoil.y); rp._cachedRecoil = new Vector2(_x, rp._cachedRecoil.y); rp._targetRecoil = new Vector2(_x, rp._targetRecoil.y);
        }
    }
}
