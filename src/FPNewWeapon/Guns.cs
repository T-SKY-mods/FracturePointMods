using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using AttachHand = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.AttachHandLayer.AttachHandLayerSettings;
using Asset = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Playables.FPSAnimationAsset;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;
using LayerSettings = Il2CppKINEMATION.FPSAnimationFramework.Runtime.Core.FPSAnimatorLayerSettings;

namespace FPNewWeapon
{
    // 新しい武器 1 つ分の設定と作り方。ゲームのファイルは変えない（起動中のデータの複製に対して行う）
    //   手の動き・持ち方は元の武器（Donor）の物を使い、模型・弾倉・音・数値を替える
    public sealed class Gun
    {
        // 番号：ゲームの武器は 0 から順に増える（今 37 まで）ので、ぶつからない離れた番号に。プレハブの名前も武器の見分けに使われるので独自の名前に
        public int Id, Donor, LootLike, AmmoLike, BulletLike = -1 /* 弾の重さ・太さ・空気抵抗だけ借りる武器（-1 = AmmoLike） */, FeelLike = -1, ShakeLike = -1; public string Name, Key;
        public RarityData.LootRarity Rarity;
        public float Damage, FireRate, BulletSpeed, AimSpeed, Weight, Caliber; public int Rounds, Price, MagPrice, Ergo, Control;
        public Vector2 RecoilH, RecoilV; public Vector3? KickPivot;   // 照準中の反動で銃が回る中心（RecoilAnimData の aimPivotOffset）
        public Vector2 Sight;   // アイアンサイトで狙う線の左右・高さ（実測したカメラの位置）。弾はこの線の上を飛ぶ
        public Vector3 Muzzle, Port, Aim; public Vector3? PortTurn;   // 武器の根元の座標、m
        public Vector3 HandShift;            // 「グリップなし」の左手をずらす量
        public (string part, string bone, string key)[] Parts;
        public FireSound.Tone Tone;
        // 遊底：Ride＝骨に付けて動かす量の割合、Cycle＝撃ったときに自分で往復させる距離
        public float Ride = 1f, Cycle; public Vector3 PullShift;   // リロードの最後にハンドルを引く右手をずらす量
        public bool Pd90Reload, Bullpup, MagHold /* 構えで左手が弾倉を握る（PM40） */; public Vector3 View;   // View：構えたときの銃の位置（本編の武器ごとの設定に足す。x 右・y 上・z 前）

        public string Prefix => Name.Replace(" ", "");
        public string PrefabName => Prefix + "_" + Id;
        public WeaponItem Item; public Mag Mag;
    }

    public static class Guns
    {
        public const string Mp5Mag = "mp5/Armature/mag"; const string Mp5 = "mp5/Armature/", Ak = "AKS-74N/AK12Rig/Root/";

        // UNP45：.45 ACP のサブマシンガン。低い連射速度・高いダメージ・小さい反動・低いエルゴ（2026-12-22 ユーザー指定）
        static readonly Gun Unp45 = new()
        {
            Id = 90001, Donor = 27, LootLike = 27, AmmoLike = 25 /* .45 ACP の 1911 Works */, BulletLike = 27 /* 拳銃の重い弾を 600m/s で撃つと、体に入るダメージがほかの SMG の約4割になる（実測 2026-12-27） */, Name = "UNP45", Key = "unp45", Rarity = RarityData.LootRarity.Elite,
            Damage = 185f, FireRate = 600f, BulletSpeed = 600f, AimSpeed = 1.8f, Weight = 2.5f, Caliber = 45f, Rounds = 25, Price = 6900, MagPrice = 45, Ergo = 40, Control = 90,
            RecoilH = new(-0.5f, 0.5f), RecoilV = new(-0.45f, -0.6f), Muzzle = new(-0.0055f, -0.051f, 0.362f), Port = new(0.0150f, -0.047f, 0.115f), Aim = new(-0.0055f, 0.0155f, -0.165f), Sight = new(-0.0055f, 0.0159f), Cycle = 0.055f,
            Parts = new[] { ("body", Mp5 + "Root", "Root"), ("stock", Mp5 + "Root", "Root"), ("front", Mp5 + "Root", "Root"), ("rear", Mp5 + "Root", "Root"), ("bolt", Mp5 + "Root", "Root"), ("handle", Mp5 + "Root/bolt", "bolt"), ("mag", Mp5 + "mag", "mag") },
            Tone = new() { Pitch = 0.87f, Low = 0.05f, Thump = 0.06f, ThumpHz = 80f, Cut = 7000f, Clack1 = 0.032f, Clack2 = 0.066f, Clack = 1.3f, Seed = 4500, From = 27 } /* 重すぎた → 軽く（ユーザー指定 2026-12-23） */,
        };
        // 下の 3 丁（2026-12-23 ユーザー指定）は AKSU の骨組み・持ち方。部品は武器の根元に置き、弾倉・遊底だけ骨に付ける
        static readonly Gun Vityag = new()
        {
            Id = 90002, Donor = 11, LootLike = 27, AmmoLike = 27 /* 9x19 */, FeelLike = 28, Name = "Vityag", Key = "vityag", Rarity = RarityData.LootRarity.Rare,
            Damage = 84f, FireRate = 720f, BulletSpeed = 600f, AimSpeed = 3.3f, Weight = 2.9f, Caliber = 9f, Rounds = 30, Price = 5400, MagPrice = 45, Ergo = 82, Control = 94,
            KickPivot = new(-0.0061f, -0.0930f, 0.1610f), RecoilH = new(-0.5f, 0.5f), RecoilV = new(-0.3f, -0.45f), Muzzle = new(0f, 0f, 0.256f), Port = new(0.0190f, 0.012f, -0.060f), Aim = new(-0.0009f, 0.0500f, -0.2350f) /* カメラが平均 0.9mm 右に来る（実測、2026-12-23） */, Sight = new(0f, 0.0502f), HandShift = new(0f, -0.006f, -0.028f), Ride = 0.62f, PullShift = new(0f, -0.010f, -0.058f),
            Parts = AkParts("bolt"),
            Tone = new() { Pitch = 0.94f, Low = 0.30f, Thump = 0.20f, ThumpHz = 72f, Cut = 6200f, Clack1 = 0.030f, Clack2 = 0.062f, Clack = 1.5f, Seed = 5200 },
        };
        // AR75：弾倉が上に寝る 5.7mm。持ち方はピストルグリップの銃、リロードだけ PD-90 の動き（Pd90Reload.cs）
        static readonly Gun Ar75 = new()
        {
            Id = 90003, Donor = 11, LootLike = 34, AmmoLike = 34 /* 5.7x28 */, FeelLike = 27, Name = "AR75", Key = "ar75", Rarity = RarityData.LootRarity.Elite /* 2026-12-23 ユーザー指定：レジェンダリー → エリート。店売りもエリートの平均 */,
            Damage = 167f /* エリートの平均（変えたら FPRarity の ChangeV17 も見る） */, FireRate = 800f, BulletSpeed = 900f /* ライフル並み：AK-74 などと同じ（2026-12-23 ユーザー指定） */, AimSpeed = 2.15f /* エルゴ：レジェンダリー平均 53（2026-12-23 ユーザー指定） */, Weight = 2.75f, Caliber = 5.7f, Rounds = 50, Price = 7800, MagPrice = 45, Ergo = 43, Control = 60,
            KickPivot = new(-0.0077f, -0.1084f, 0.1420f), RecoilH = new(-1.8f, 1.8f), RecoilV = new(-2.2f, -3.4f) /* コントロールをさらに下げ、ダメージを上げた（2026-12-23 ユーザー指定）：レジェンダリー平均 コントロール 50・ダメージ 220 */, Muzzle = new(0f, 0.010f, 0.3166f), Port = new(0f, -0.073f, -0.028f), PortTurn = new(0f, 0f, -90f), Aim = new(-0.0010f, 0.0820f, -0.2450f) /* カメラは照準点の右 1.0・上 0.3mm に来る（実測）。後ろの丸の中心 (0, 82.3) に目を置く（2026-12-23） */, Sight = new(0f, 0.0823f), Pd90Reload = true,
            Parts = new[] { ("body", "", ""), ("muz", "", ""), ("stock", "", ""), ("front", "", ""), ("rear", "", ""), ("handle", "", ""), ("mag", "", "") },
            Tone = new() { Pitch = 1.09f, Low = 0.12f, Thump = 0.13f, ThumpHz = 92f, Cut = 7600f, Clack1 = 0.026f, Clack2 = 0.055f, Clack = 1.2f, Seed = 6100, From = 10 },
        };
        static readonly Gun Sg552 = new()
        {
            Id = 90004, Donor = 11, LootLike = 17, AmmoLike = 10 /* 5.56x45 */, Name = "SG 552", Key = "sg552", Rarity = RarityData.LootRarity.Elite,
            Damage = 206f /* エリートの平均。レジェンダリーが標準だったころの 280 が残っていた（2026-12-24） */, FireRate = 700f, BulletSpeed = 820f, AimSpeed = 2.49f, Weight = 3.2f, Caliber = 5.56f, Rounds = 30, Price = 7600, MagPrice = 150, Ergo = 58, Control = 38,
            KickPivot = new(0.0008f, -0.0499f, 0.0353f), RecoilH = new(-2.2f, 2.2f), RecoilV = new(-3.4f, -5.7f) /* レジェンダリー平均 ダメージ 290・コントロール 42・エルゴ 68（2026-12-23 ユーザー指定） */, Muzzle = new(0f, 0.009f, 0.318f), Port = new(0.0185f, 0.022f, -0.030f), Aim = new(-0.0008f, 0.0560f, -0.2550f) /* カメラが平均 0.8mm 右に来る（実測、2026-12-23） */, Sight = new(0f, 0.0562f), HandShift = new(0f, 0f, -0.012f), Ride = 0.86f, PullShift = new(0f, 0.006f, -0.013f),
            Parts = AkParts("bolt"),
            Tone = new() { Pitch = 0.92f, Low = 0.45f, Thump = 0.30f, ThumpHz = 62f, Cut = 5600f, Clack1 = 0.031f, Clack2 = 0.064f, Clack = 1.3f, Seed = 7300, From = 20 },
        };
        // FAMS（2026-12-23 ユーザー指定）：5.56mm のブルパップ。1200rpm・ダメージ低め・反動とエルゴは中くらい。性能は PD-90 を基準に。リロードは自作（FamsReload.cs）
        static readonly Gun Fams = new()
        {
            Id = 90005, Donor = 11, LootLike = 34, AmmoLike = 10 /* 5.56x45 */, FeelLike = 27, ShakeLike = 10, Name = "FAMS", Key = "fams", Rarity = RarityData.LootRarity.Elite /* 2026-12-23 ユーザー指定：レジェンダリー → エリート */,
            Damage = 114f /* エリートの平均 */, FireRate = 1200f, BulletSpeed = 900f, AimSpeed = 1.89f, Weight = 3.6f, Caliber = 5.56f, Rounds = 30, Price = 8000, MagPrice = 170, Ergo = 30, Control = 56,
            KickPivot = new(-0.0076f, -0.1722f, 0.1720f) /* 銃の跳ね方は MPS-5 の物：M16 は単発・3 点の銃で、1200rpm だと銃が 5mm 沈んだままになり、サイトが 2 度下がった */, RecoilH = new(-1.525f, 1.525f), RecoilV = new(-1.346f, -2.079f) /* レジェンダリー平均 ダメージ 147・コントロール 64（前は 69 → 60）・エルゴ 40（2026-12-24 ユーザー指定） */, Muzzle = new(0f, 0.009f, 0.300f), Port = new(0.0230f, 0.011f, -0.265f), Aim = new(-0.0016f, 0.1298f, -0.2750f), Sight = new(0f, 0.1300f), HandShift = new(0f, -0.008f, -0.115f), View = new(0.028f, -0.060f, 0.090f), Bullpup = true,
            Parts = new[] { ("body", "", ""), ("muz", "", ""), ("front", "", ""), ("rear", "", ""), ("handle", "", ""), ("mag", "", "") },
            Tone = new() { Pitch = 1.04f, Low = 0.22f, Thump = 0.18f, ThumpHz = 78f, Cut = 6900f, Clack1 = 0.022f, Clack2 = 0.044f, Clack = 1.1f, Seed = 8400, From = 21 },
        };
        // PM40（2026-12-25 ユーザー指定）：9x19 のサブマシンガン。450rpm・高威力。反動はやや大きく右上へ流れる。構えはやや速い。左手は弾倉を握る（Pm40Reload.cs）
        static readonly Gun Pm40 = new()
        {
            Id = 90006, Donor = 11, LootLike = 27, AmmoLike = 27 /* 9x19 */, FeelLike = 27, Name = "PM40", Key = "pm40", Rarity = RarityData.LootRarity.Elite,
            Damage = 233f /* エリートの平均。レジェンダリーの平均 300 */, FireRate = 450f, BulletSpeed = 600f, AimSpeed = 2.64f, Weight = 3.9f, Caliber = 9f, Rounds = 30, Price = 7200, MagPrice = 45, Ergo = 64, Control = 48,
            KickPivot = new(-0.0078f, -0.0566f, 0.1320f), RecoilH = new(-0.3f, 1.8f) /* 右へ流れる */, RecoilV = new(-1.9f, -2.7f), Muzzle = new(0f, 0.006f, 0.457f), Port = new(0.0185f, 0.012f, 0.178f), Aim = new(-0.0006f, 0.0302f, -0.2350f), Sight = new(0f, 0.0304f), HandShift = new(0.0013f, -0.1294f, 0.0225f), Cycle = 0.085f, MagHold = true,
            Parts = new[] { ("body", "", ""), ("muz", "", ""), ("stock", "", ""), ("front", "", ""), ("rear", "", ""), ("handle", "", ""), ("trigger", "", ""), ("mag", "", "") },
            Tone = new() { From = 27, With = 33, Mix = new FireSound.Layer[]   // MPS-5 を土台に PP-41 の機械音を重ね、MP40 に寄せる（2026-12-25 ユーザーが候補 A を選択。research/pm40/lay.py）
            {
                new() { Gain = 0.95f, Pitch = 0.90f, Hi = 11000f, Hold = 0.05f, Tau = 0.05f, Floor = 0.22f },
                new() { Gain = 0.45f, Pitch = 0.90f, Lo = 300f, Hi = 1500f, Hold = 0.05f, Tau = 0.045f, Floor = 0.15f } /* こもった中音 */,
                new() { Src = 1, Gain = 0.60f, Pitch = 0.86f, Lo = 1500f, Hi = 12000f, Hold = 0.03f, Tau = 0.025f, Floor = 0.05f },
                new() { Src = 1, Gain = 1.6f, Pitch = 0.86f, Lo = 1100f, Hi = 8000f, At = 0.078f, A = 0.118f, B = 0.152f, Tau = 9f, Floor = 0f } /* ボルトが下がりきる音：Pm40Reload の BackT と同じころ */,
            } },
        };
        static (string, string, string)[] AkParts(string bolt) => new[] { ("body", "", ""), ("muz", "", ""), ("stock", "", ""), ("front", "", ""), ("rear", "", ""), (bolt, Ak + "Charge", "Charge"), ("mag", Ak + "Mag", "Mag") };

        public static readonly Gun[] All = { Unp45, Vityag, Ar75, Sg552, Fams, Pm40 };
        public static Gun Of(int id) { foreach (var g in All) if (g.Id == id) return g; return null; }
        public static bool Is(int id) => Of(id) != null;
        public static bool In(string text) { foreach (var g in All) if (text.Contains(g.Id.ToString())) return true; return false; }

        // 構えたときの骨の置き方（武器の根元の座標の行列）
        static readonly Dictionary<string, float[]> Hold = new()
        {
            ["mag"] = new[] { -0.07635516f, 0.5102054f, 10.96049f, -0.002586365f, 1.928611f, -10.7895f, 0.5156816f, -0.06849122f, 10.80154f, 1.930065f, -0.01459527f, 0.1065063f, 0f, 0f, 0f, 1f },
            ["Root"] = new[] { -0.4572534f, -0.003007054f, 10.96309f, -0.003723145f, 10.95996f, 0.2627054f, 0.4571959f, -0.04246545f, -0.2626f, 10.96949f, -0.007940114f, 0.01512146f, 0f, 0f, 0f, 1f },
            ["bolt"] = new[] { -0.4572534f, -0.00300616f, 10.96309f, -0.00478363f, 10.95996f, 0.2627047f, 0.4571961f, -0.01397061f, -0.2626f, 10.96949f, -0.00794059f, 0.1767578f, 0f, 0f, 0f, 1f },
            ["Charge"] = new[] { -100f, 0f, 0f, 0f, 0f, 0f, 100f, 0.0203233f, 0f, 100f, 0f, -0.0207596f, 0f, 0f, 0f, 1f },
            ["Mag"] = new[] { -100f, 0f, 0f, 0f, 0f, -100f, 0f, -0.0358391f, 0f, 0f, 100f, -0.0115814f, 0f, 0f, 0f, 1f },
        };
        static Matrix4x4 M(float[] a) { var m = new Matrix4x4(); for (int i = 0; i < 16; i++) m[i / 4, i % 4] = a[i]; return m; }

        public static GameObject Holder;

        public static void Make(Gun g, Func<int, WeaponItem> item, Mag srcMag)
        {
            if (Holder == null) { Holder = new GameObject("FPNewWeapon_Prefabs"); Holder.SetActive(false); UnityEngine.Object.DontDestroyOnLoad(Holder); }   // 止めた親の下なので Awake は動かない
            var src = item(g.Donor);
            var w = UnityEngine.Object.Instantiate(src.Weapon.gameObject, Holder.transform); w.name = g.PrefabName;
            var dw = w.GetComponent<DemoWeapon>();
            Dress(g, w.transform); Values(g, w, dw, item(g.FeelLike)?.Weapon, item(g.Tone.From >= 0 ? g.Tone.From : g.AmmoLike)?.Weapon, item(g.ShakeLike)?.Weapon, item(g.Tone.With)?.Weapon, item(g.BulletLike >= 0 ? g.BulletLike : g.AmmoLike)?.Weapon); Points(g, w.transform, dw);
            if (g.Pd90Reload) Pd90Reload.Setup(dw, item(34)?.Weapon); if (g.Bullpup) FamsReload.Setup(dw); if (g.MagHold) Pm40Reload.Setup(dw);
            var pickup = Clone(g, src.Prefab, "Pickup"); Dress(g, pickup.transform);
            g.Item = new WeaponItem
            {
                Id = g.Id, Type = src.Type, Weight = g.Weight, Name = g.Name, Image = Icon(g, "icon_gun.png", src.Image) ?? src.Image, Weapon = dw, Prefab = pickup,
                Ergonomic = g.Ergo, Control = g.Control, price = g.Price, Rarity = g.Rarity,
            };
            var mag = srcMag.Clone(); mag.Index = g.Id; mag.WeaponName = g.Name; mag.MaxAmmoCount = g.Rounds; mag.AmmoCount = 0; mag.Caliber = g.Caliber; mag.price = g.MagPrice; mag.IsInternal = false;
            mag.Prefab = MagPickup(g, srcMag.Prefab); mag.Image = Icon(g, "icon_mag.png", srcMag.Image) ?? srcMag.Image; g.Mag = mag;
        }

        static GameObject Clone(Gun g, GameObject src, string name)
        {
            var o = UnityEngine.Object.Instantiate(src, Holder.transform); o.name = g.Prefix + "_" + name;
            foreach (var li in o.GetComponentsInChildren<LootableItem>(true)) li.ItemId = g.Id;
            return o;
        }

        static bool Shown(Transform t, Transform root) { for (; t != null && t.Pointer != root.Pointer; t = t.parent) if (!t.gameObject.activeSelf) return false; return true; }

        // 元の模型を消して、新しい部品を骨に付ける
        static void Dress(Gun g, Transform root)
        {
            int layer = root.gameObject.layer; bool shadow = false; int n = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.TryCast<MeshRenderer>() == null && r.TryCast<SkinnedMeshRenderer>() == null) continue;
                // 弾倉の骨の下で最初から隠れている部品（MPS-5 の 9mm 弾）は、リロードの動きが途中で表示に戻す。描かれないようにして、弾倉の横に弾が浮くのを防ぐ（ユーザー指摘 2026-12-23）
                if (!Shown(r.transform, root)) { for (var t = r.transform; t != null && t.Pointer != root.Pointer; t = t.parent) if (string.Equals(t.name, "mag", StringComparison.OrdinalIgnoreCase)) { r.enabled = false; Core.Log($"[nw] {g.Name}: hidden magazine part {r.name} is never drawn"); break; } continue; }
                shadow |= r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off; layer = r.gameObject.layer; r.gameObject.SetActive(false); r.enabled = false; n++;
            }
            if (n == 0) throw new Exception("donor model not found in " + root.name);
            foreach (var (part, bone, key) in g.Parts)
            {
                var b = bone == "" ? root : root.Find(bone); if (b == null) throw new Exception("bone " + bone);
                var go = ModelLoader.Spawn(g.Key + "_" + part, b, layer); go.name = g.Prefix + "_" + part;
                if (key != "") { var m = M(Hold[key]).inverse; go.transform.localPosition = m.GetColumn(3); go.transform.localRotation = m.rotation; go.transform.localScale = m.lossyScale; }
                if (shadow) go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }

        static T Own<T>(T src, string name) where T : UnityEngine.Object { var c = UnityEngine.Object.Instantiate(src); c.name = name; c.hideFlags = HideFlags.DontUnloadUnusedAsset; return c; }

        static void Values(Gun g, GameObject w, DemoWeapon dw, DemoWeapon feel, DemoWeapon voice, DemoWeapon shake, DemoWeapon voice2, DemoWeapon bullet)
        {
            dw.fireRate = g.FireRate; dw.supportsAuto = true; dw.supportsBurst = false;
            if (voice != null) FireSound.Add(g, dw, voice, voice2);   // 同じ種類の弾の銃声を加工して独自の音に
            if (feel != null) { dw.recoilData = feel.recoilData; dw.cameraShake = shake?.cameraShake ?? feel.cameraShake; }
            // 反動の回転の中心は武器の根元から見た位置なので、元の武器と目の高さ・前後が違う分だけ動かす。借りたままだと、撃っている間サイトが着弾点から 1.3〜5 度外れた（既存の武器は 0.3〜0.6 度。ユーザー指摘 2026-12-23）
            if (g.KickPivot is { } kp && dw.recoilData != null) { var rd = Own(dw.recoilData, "Recoil_" + g.Prefix); rd.aimPivotOffset = kp; dw.recoilData = rd; }
            var b = w.GetComponentInChildren<Il2CppBallistics.Weapon>(true); var lb = bullet?.GetComponentInChildren<Il2CppBallistics.Weapon>(true);
            b.MuzzleDamage = g.Damage; b.MaxBulletSpeed = g.BulletSpeed;
            if (lb != null) { b.BulletMass = lb.BulletMass; b.Diameter = lb.Diameter; b.DragCoefficient = lb.DragCoefficient; }
            // 反動・構えの設定はほかの武器と共有しているので、複製してから変える
            var pat = Own(dw.recoilPatternSettings, "RecoilPattern_" + g.Prefix); pat.horizontalRecoil = g.RecoilH; pat.verticalRecoil = g.RecoilV; dw.recoilPatternSettings = pat;
            var ent = w.GetComponent<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Core.FPSAnimatorEntity>();
            var prof = Own(ent.animatorProfile, "AnimatorProfile_" + g.Prefix);
            for (int i = 0; i < prof.settings.Count; i++)
            {
                if (g.View != Vector3.zero && prof.settings[i]?.TryCast<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.ViewLayer.ViewLayerSettings>() is { } vs)
                {
                    var vc = Own(vs, vs.name + "_" + g.Prefix); var ik = vc.ikHandGun; var ps = ik.pose; ps.position += g.View; ik.pose = ps; vc.ikHandGun = ik; prof.settings[i] = vc.Cast<LayerSettings>(); continue;
                }
                var ads = prof.settings[i]?.TryCast<Il2CppKINEMATION.FPSAnimationFramework.Runtime.Layers.AdsLayer.AdsLayerSettings>(); if (ads == null) continue;
                var c = Own(ads, ads.name + "_" + g.Prefix); c.aimingSpeed = g.AimSpeed; prof.settings[i] = c.Cast<LayerSettings>();
            }
            ent.animatorProfile = prof;
        }

        static void Points(Gun g, Transform root, DemoWeapon dw)
        {
            void Put(Transform t, Vector3 p) { if (t != null) t.position = root.TransformPoint(p); }
            Put(root.Find("EmptySuppressor"), g.Muzzle + new Vector3(0f, 0f, 0.003f)); Put(root.Find("MuzzleFlash10"), g.Muzzle);
            var port = root.Find("ShellEjection") ?? root.Find("ShellEffect"); Put(port, g.Port); if (port != null && g.PortTurn is { } e) port.localRotation = Quaternion.Euler(e) * port.localRotation;
            var a = root.Find("AimPoint"); if (a != null) { Put(a, g.Aim); a.localRotation = Quaternion.identity; }
            // 弾の発射点：元の武器のままだと、銃身の傾きの分アイアンサイトの狙いから 50m で 60cm 以上外れる。狙う線の上に専用の点を置く（火・サプレッサーの位置 EmptySuppressor は動かさない）
            var bw = root.GetComponentInChildren<Il2CppBallistics.Weapon>(true); var bp = new GameObject(g.Prefix + "_bullet").transform; bp.SetParent(root, false);
            bp.localPosition = new Vector3(g.Sight.x, g.Sight.y, g.Muzzle.z); bp.localRotation = Quaternion.identity; bw.PhysicalBulletSpawnPoint = bp;
            if (g.HandShift == Vector3.zero) return;
            // 左手の位置（グリップなしの持ち方の設定を複製してずらす）
            var slot = root.Find("EmptyGrip")?.GetComponent<Il2CppDemo.Scripts.Runtime.AttachmentSystem.BaseAttachment>(); var l = slot?.attachmentLayerSettings; if (l == null) { Core.Log("[nw] no hand pose in " + root.name); return; }
            var nl = new Il2CppSystem.Collections.Generic.List<LayerSettings>();
            for (int i = 0; i < l.Count; i++)
            {
                var ah = l[i]?.TryCast<AttachHand>(); if (ah == null) { nl.Add(l[i]); continue; }
                var c = Own(ah, ah.name + "_" + g.Prefix); var o = c.handPoseOffset; o.position += g.HandShift; c.handPoseOffset = o; nl.Add(c.Cast<LayerSettings>());
            }
            slot.attachmentLayerSettings = nl;
        }

        // 弾倉のアイテム：元の弾倉の模型と同じ所・同じ向き（長い方・薄い方をそろえる）に置く
        static GameObject MagPickup(Gun gun, GameObject src)
        {
            var g = Clone(gun, src, "Mag"); var rs = g.GetComponentsInChildren<Renderer>(true).ToArray(); Bounds? bb = null; int layer = g.layer;
            foreach (var r in rs)
            {
                var mesh = r.TryCast<SkinnedMeshRenderer>()?.sharedMesh ?? r.GetComponent<MeshFilter>()?.sharedMesh; if (mesh == null) continue;
                var mb = mesh.bounds; var m = g.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++) { var p = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))); if (bb == null) bb = new Bounds(p, Vector3.zero); else { var q = bb.Value; q.Encapsulate(p); bb = q; } }
                layer = r.gameObject.layer; r.enabled = false;
            }
            var name = gun.Key + "_mag"; var o = ModelLoader.Spawn(name, g.transform, layer); o.name = gun.Prefix + "_mag"; o.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var ub = ModelLoader.Load(name).Bounds; float k = Mathf.Max(1e-6f, Mathf.Abs(g.transform.localScale.x));   // 根元が拡大されている模型（約 100 倍）なので、その分を戻す
            o.transform.localScale = Vector3.one / k; ub = new Bounds(ub.center / k, ub.size / k); var t = bb ?? new Bounds(Vector3.zero, new Vector3(0.03f, 0.2f, 0.06f));
            // 長い・中・薄い の軸どうしを合わせる
            int[] Order(Vector3 s) { int[] a = { 0, 1, 2 }; Array.Sort(a, (i, j) => s[j].CompareTo(s[i])); return a; }
            Vector3 Ax(int i) { var v = Vector3.zero; v[i] = 1f; return v; }
            var to = Order(t.size); var no = Order(ub.size);
            o.transform.localRotation = Quaternion.LookRotation(Ax(to[1]), Ax(to[0])) * Quaternion.Inverse(Quaternion.LookRotation(Ax(no[1]), Ax(no[0])));
            o.transform.localPosition = t.center - o.transform.localRotation * ub.center;
            // 当たり判定も見た目の大きさに：元の弾倉の箱のままだと、細長い弾倉（AR75）の端を見ても拾えなかった（ユーザー指摘 2026-12-23）。薄い弾倉も 4cm は確保
            foreach (var bc in g.GetComponentsInChildren<BoxCollider>(true))
            {
                Bounds? cb = null; var m = bc.transform.worldToLocalMatrix * o.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++) { var p = m.MultiplyPoint3x4(ub.center * k + Vector3.Scale(ub.extents * k, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))); if (cb == null) cb = new Bounds(p, Vector3.zero); else { var q = cb.Value; q.Encapsulate(p); cb = q; } }
                var sc = bc.transform.lossyScale; var min = new Vector3(0.04f / Mathf.Max(1e-6f, Mathf.Abs(sc.x)), 0.04f / Mathf.Max(1e-6f, Mathf.Abs(sc.y)), 0.04f / Mathf.Max(1e-6f, Mathf.Abs(sc.z)));
                bc.center = cb.Value.center; bc.size = Vector3.Max(cb.Value.size, min);
            }
            return g;
        }

        static Sprite Icon(Gun g, string file, Sprite like)
        {
            try
            {
                var key = g.Key + "/" + file; if (!ModelLoader.Exists(key)) return null;
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = g.Prefix + "_" + file, hideFlags = HideFlags.DontUnloadUnusedAsset, wrapMode = TextureWrapMode.Clamp };
                ImageConversion.LoadImage(t, ModelLoader.ReadBytes(key), false); t.Compress(true); t.Apply(false, true);
                var s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), like != null ? like.pixelsPerUnit * t.width / Mathf.Max(1f, like.rect.width) : 80f);
                s.name = g.Prefix + "_" + file; s.hideFlags = HideFlags.DontUnloadUnusedAsset; return s;
            }
            catch (Exception e) { Core.Log("[nw] icon " + e.Message); return null; }
        }

        // ---------- 遊底 ----------
        const float CycleTime = 0.075f;
        static DemoWeapon _w; static Gun _g; static Transform _bolt, _bone, _root; static Vector3 _bolt0; static float _bone0; static int _ammo = -1; static float _fired = -1f, _loaded; static bool _open;   // _open：撃ち切って遊底が後ろで止まっている（UNP45、実銃の UMP と同じ）
        // 撃った合図：銃声が鳴った瞬間（Main の Sound_Post が数える）。弾の減りで見ると、弾が減らない射撃場で動かない（2026-12-25 ユーザー指摘）
        public static int Shots; public static IntPtr SoundPtr; static int _shots;
        public static float BackForTest, MaxBack;   // 確認用：ボルトが下がった最大の距離
        // 骨が後ろへ動いた距離（手の補正が使う）
        public static float PullNow(DemoWeapon w) { var b = w.transform.Find(Ak + "Charge"); return b == null ? 0f : Mathf.Max(0f, M(Hold["Charge"]).GetColumn(3).z - w.transform.InverseTransformPoint(b.position).z); }
        // 銃声の合図。合図が来ないとき（銃声が無いなど）は弾の減りで見る。弾が 1 コマ遅れて減っても 2 回に数えない
        public static bool Fired(ref int seen, int before, int now, float last) { bool s = Shots != seen && before != 0; seen = Shots; return s || before > 0 && now == before - 1 && (last < 0f || Time.time - last > 0.04f); }
        public static void LateTick()
        {
            var w = Weapons.Active(); var g = w == null ? null : Of(Weapons.IdOf(w)); if (g == null) { _w = null; _g = null; SoundPtr = IntPtr.Zero; return; } SoundPtr = w.fireSound?.Pointer ?? IntPtr.Zero;
            if (_w == null || _w.Pointer != w.Pointer)
            {
                _w = w; _g = g; _root = w.transform; _ammo = -1; _shots = Shots; _fired = -1f; _open = w.SelectedMag != null && w.SelectedMag.AmmoCount == 0; _bolt = _bone = null; if (g.MagHold) return;
                string bone = g.Id == 90001 ? Mp5 + "Root/bolt" : g.Pd90Reload || g.Bullpup ? null : Ak + "Charge", bolt = g.Id == 90001 ? Mp5 + "Root/UNP45_bolt" : g.Pd90Reload || g.Bullpup ? null : Ak + "Charge/" + g.Prefix + "_bolt";
                if (bone == null) return;
                _bone = _root.Find(bone); _bolt = _root.Find(bolt); if (_bolt == null || _bone == null) return;
                _bolt0 = g.Item.Weapon.transform.Find(bolt).localPosition; _bone0 = M(Hold[g.Id == 90001 ? "bolt" : "Charge"]).GetColumn(3).z;
            }
            if (_bolt == null || _bone == null) return;
            float back = Mathf.Max(0f, _bone0 - _root.InverseTransformPoint(_bone.position).z);
            if (g.Cycle > 0f)
            {
                // UNP45：ハンドルを引いた分だけ後ろへ。撃つと一往復
                back = Mathf.Min(back, g.Cycle); int a = w.SelectedMag?.AmmoCount ?? -1; if (Fired(ref _shots, _ammo, a, _fired)) _fired = Time.time; if (_ammo == 1 && a == 0) _open = true; _ammo = a;
                // リロードでハンドルが後ろまで引かれたら、そこからはハンドルと一緒に前へ戻る。引かないまま弾が入っていたら 4 秒で閉じる
                if (a <= 0) _loaded = Time.time; if (back > g.Cycle * 0.95f || Time.time - _loaded > 4f) _open = false;
                if (_fired >= 0f) { float k = (Time.time - _fired) / CycleTime; if (k >= 1f) _fired = -1f; else back = Mathf.Max(back, g.Cycle * (k < 0.4f ? k / 0.4f : _open ? 1f : (1f - k) / 0.6f)); }
                if (_open && _fired < 0f) back = g.Cycle;
                _bolt.localPosition = _bolt0 + _bolt.parent.InverseTransformVector(_root.TransformVector(new Vector3(0f, 0f, -back)));
            }
            else { _bolt.localPosition = _bolt0 + _bone.InverseTransformVector(_root.TransformVector(new Vector3(0f, 0f, back * (1f - g.Ride)))); back *= g.Ride; }   // 骨の動く距離は AK の物なので、この銃の溝の長さに縮める
            BackForTest = back; if (back > MaxBack) MaxBack = back;
        }
    }
}
