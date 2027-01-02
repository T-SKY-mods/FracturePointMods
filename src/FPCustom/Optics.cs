using System;
using System.Collections.Generic;
using FPModOption;
using UnityEngine;
using DemoWeapon = Il2CppDemo.Scripts.Runtime.Item.Weapon;

namespace FPCustom
{
    // 最初から付いていないサイトを載せる。ゲームの武器に実際に付いているサイトを複製して、武器ごとの台座の上に置き、
    // 照準点を照準の模様の中心へ、弾の発射点を照準の線の上へ移す（FPRarity の熟練度のサイトと同じ考え方。完成時に熟練度のサイトは外す）
    public static class Optics
    {
        public sealed class Optic
        {
            public string Att;                 // アタッチメント
            public int WeaponId;               // 複製元の武器
            public string Path;                // 複製する部品
            public string Reticle;             // 照準の模様（子の名前。null ならサブメッシュ ReticleSub、それも無ければ全体の中心）
            public int ReticleSub = -1;
            public string[] Exclude = Array.Empty<string>();   // 複製しない子（サイトの下にまとめられている銃の部品）
            public float Bottom;               // 計算上の底面から見た目の底面までの高さ
            public string[] Extra = Array.Empty<string>();   // 一緒に複製する、複製元の武器の根元からの道（サイトの子ではない部品：M16 Tactical の ACOG のレンズ・模様・画面のレンズのガラス）
            public string ReticlePath;         // 照準の模様（複製元の武器の根元からの道。Reticle の代わり）
            public string LensGlass;           // 画面のレンズ（ScreenSpaceLens）のガラスの名前。付けた武器にゲームの拡大のレンズを付ける（Lens.Attach）
            public HashSet<int> NotOn = new(); // 付けない武器
            // 読み込み時に求める（複製元の武器の根元の座標）
            public GameObject Go; public Bounds Bounds; public Vector3 Ret, Pivot, Scale; public Quaternion Rot;
            public List<(GameObject go, Vector3 pos, Quaternion rot, Vector3 scale)> Extras = new();   // サイトに対する位置
            public Material LensMat;
        }

        public sealed class Part { public string Model; public Vector3 Pos, Euler; public Vector3 Scale = Vector3.one; }
        public sealed class Swap { public string Renderer, Mesh; public int SrcVerts; }

        // 最初からサイトが付いている武器で、ほかのサイトを載せたときに差し替える形（Swiss 751：回転式のリアサイトを削る）
        static readonly Dictionary<int, Swap[]> FactorySwaps = new()
        {
            [17] = new[] { new Swap { Renderer = "SIG 751 1/main_part", Mesh = "swiss_norear.fpm", SrcVerts = 10109 } },
        };
        // 描画の範囲が前に大きく伸びているサイト（Swiss 751 のスコープは中心が z=0.06 になり、ホロ等が銃口側へ行く）：レールの後ろ寄りに置く（高さはレールの歯の上面）。
        // Swiss のレールの歯は z=-0.1325 から前。その後ろの平らな台はリアサイトと一緒に消えるので、サイトの脚が歯の上だけに載る位置に
        static readonly Dictionary<int, (float z, float y)> FactoryPlace = new() { [17] = (-0.075f, 0.0412f) };

        public sealed class Spot
        {
            public float Z, BaseY, X;          // サイトの底面の中心
            public string[] Hide = Array.Empty<string>();
            public string[] Show = Array.Empty<string>();   // サイトを付けたときだけ見せる部品（GROSA：キャリングハンドルの代わりの上のレール）
            public Swap[] Swaps = Array.Empty<Swap>();
            public Part[] Parts = Array.Empty<Part>();
            public string Body;                // 本体が骨で動く武器は、一式をこの部品に付ける
            public float Size = 1f;            // サイトの大きさ（倍）
            public Borrow Borrow;              // ほかの武器の台座を複製して使う（台座の上面・中心にサイトを置く）
        }

        // ほかの武器の部品を複製する。From（複製元）と To（この武器）は同じ模型の同じ部品で、そこを基準に同じ位置へ置く
        public sealed class Borrow
        {
            public int WeaponId; public string Path, Child, From, To, Ref, RefCenter, RefAtt; public bool Ready; public Matrix4x4 Pose; public float RefBase;
            // 台座の上面の補正：描画の範囲（骨で動く模型）は実際の歯の上面より高く出る。MPS-5 は 6mm（2026-12-19 横からの近写しで、ACE・ACOG・Burris が浮いていた。他の武器と同じく留め具がレールの溝に入る高さへ）
            public float TopFix;
            // 部品の名前に「/」が入っているもの（Viper の "other/rail.smd"）は Find で探せないので、親の子から名前で探す
            public Transform Find(Transform src)
            {
                var parent = src?.Find(Path);
                if (parent == null || Child == null) return parent;
                for (int i = 0; i < parent.childCount; i++) if (parent.GetChild(i).name == Child) return parent.GetChild(i);
                return null;
            }
        }

        public static readonly List<Optic> All = new()
        {
            new Optic { Att = "holo", WeaponId = 15, Path = "holo", Reticle = "cobra-glass" },                         // Tactic R-15
            new Optic { Att = "ace_sight", WeaponId = 16, Path = "sk_ace32/SightLP", Reticle = "Cube" },               // ACE-31
            // ハンドガン（SP-320 以外）：熟練度の Mod（FPRarity）のサイトと同じ、ゲームの Trijicon RMR をスライドに直に載せる（同じ位置・大きさ）
            new Optic { Att = "p_dot", WeaponId = 0, Path = "Trijicon/RMRMount/Reddot", Reticle = "Plane", Bottom = 0.0042f },
            // M16 Tactical の ACOG・SR-20S の Burris XTR（ユーザー指定 2026-12-19：サイトを載せられる武器すべてに）。ゲームの画面のレンズ（拡大）ごと付ける。
            //   照準の模様＝レンズのガラスの中心（構えた目の線。M16 Tactical の照準点の高さと同じ）
            new Optic { Att = "m16t_scope", WeaponId = 36, Path = "WPN_M16/WPN_Optic_Scope", LensGlass = "scope pro glass (1) (Pro Glass)",
                        Extra = new[] { "WPN_M16/WPN_Optic_Scope_lenses", "WPN_M16/WPN_Optic_Scope_reticle", "WPN_M16/scope pro glass (1) (Pro Glass)" },
                        ReticlePath = "WPN_M16/scope pro glass (1) (Pro Glass)",
                        NotOn = new() { 35, 28, 90011 /* SR-3V：スコープは付けない（2026-12-31 ユーザー指定） */ } },   // Viper M5A3：ポイントエイムしかできない（のぞけない）。SR-20S：照準点が無く目の線が決まっている（Burris の筒の中心。レールの上 21mm）。ACOG の目の線は 43mm 上で、のぞけない
            new Optic { Att = "sr20_scope", WeaponId = 35, Path = "Model Alignment/SR20 Mechanism/Source/WeaponRig.001/Root/scopes_sr20/Burris_XTR_14", LensGlass = "scope pro glass (1) (Pro Glass)",
                        Reticle = "scope pro glass (1) (Pro Glass)", NotOn = new() { 90011, 16 /* ACE-31：続けて撃つと筒の内側が見える（ユーザー指定 2026-12-31） */, 28, 11, 18, 19, 36, 90002, 90003 /* Vityag・AR75：レールが短く台座の半分がはみ出す（ユーザー指定 2026-12-23） */ } },   // M16 Tactical(36)：付けない（2026-12-19 3 回目）   // Viper M5A3：ポイントエイムだけ。AKSU(11)・Hunter-32(18)・Hunter-12(19)：付けない（ユーザー指定 2026-12-19 2回目）
        };

        // スコープを前へずらす量（m）。構えるとき・撃った反動で銃が目に寄ると、目がスコープの中に入って筒の中が見えた（2026-12-19 ユーザー指摘：PK-Prime・M16 Tactical）。
        //   カメラ（照準点）は動かさず、スコープを台座の上で前へ（目と接眼レンズの間をあける）。FP_SCOPE_FWD はテスト用の上書き
        public static readonly Dictionary<(int, string), float> ScopeFwd = new() { [(30, "sr20_scope")] = 0.04f, [(0, "sr20_scope")] = 0.06f, [(12, "sr20_scope")] = 0.06f, [(90002, "sr20_scope")] = 0.06f,
            [(90002, "holo")] = -0.016f, [(90003, "holo")] = -0.022f };   // Vityag・AR75：ホロの前の足がレールの端から出ていた（ユーザー指摘 2026-12-23）→ レールの上まで後ろへ   // scopekick（2026-12-19）：PK-Prime はレールの前の端まで 4cm、AK-74・AKM はサイドマウントの上で 6cm
        static float ScopeFwdOf(int id, string att)
        {
            var env = Environment.GetEnvironmentVariable("FP_SCOPE_FWD");
            if (env != null && float.TryParse(env, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var e)) return e;
            return ScopeFwd.TryGetValue((id, att), out var f) ? f : 0f;
        }

        // 構えたときのカメラの左右・上下の手直し（m、Canon）。FitTable.Aim（測って計算した表）に足す。
        //   PK-Prime の Burris：前へ 4cm ずらした後、レンズがカメラの 1.3mm 右に見えた（構えた画面の画像で、0 で右・-1.9mm で左。-1.3mm で中央）（scopekick の ads ログ、2026-12-19 ユーザー指摘）。FP_AIM_EXTRA="x,y" はテスト用
        public static readonly Dictionary<(int, string), Vector3> AimExtra = new() { [(30, "sr20_scope")] = new Vector3(-0.0013f, 0f, 0f), [(0, "sr20_scope")] = new Vector3(0.0011f, 0f, 0f), [(12, "sr20_scope")] = new Vector3(0.0014f, 0.0005f, 0f), [(90005, "holo")] = new Vector3(0.0019f, 0f, 0f), [(90005, "ace_sight")] = new Vector3(0.0019f, 0f, 0f), [(90005, "sr20_scope")] = new Vector3(0.0019f, 0f, 0f) };   // AR75 の 1.0mm は、FPNewWeapon の照準点（Guns.cs の Aim）で直した：元の照準点をずらすと、サイトを載せたときのカメラも同じだけ動く（2026-12-23 実測）
        static Vector3 AimExtraOf(int id, string att)
        {
            var env = Environment.GetEnvironmentVariable("FP_AIM_EXTRA");
            if (env != null)
            {
                var p = env.Split(',');
                float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x);
                float y = 0f; if (p.Length > 1) float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y);
                return new Vector3(x, y, 0f);
            }
            return AimExtra.TryGetValue((id, att), out var v) ? v : Vector3.zero;
        }

        const string PistolSlide = "W_Mk23Mod0_Skeleton/Mk23Mod0Rig/Root/Slider";   // ハンドガン共通のスライドの骨

        // 武器ごとの台座。最初からサイトが付いている武器は、そのサイトの底面（SpotFromFactory）
        public static readonly Dictionary<int, Spot> Spots = new()
        {
            // M16：キャリングハンドルを削った形に差し替えてレール（FPRarity のモデル。共有版に無ければ付けない）
            [10] = new Spot { Z = -0.020f, BaseY = 0.036f, Swaps = new[] { new Swap { Renderer = "M16/M16", Mesh = "m16_flattop.fpm", SrcVerts = 7678 } },
                              Hide = new[] { "M16/sight" }, Parts = new[] { new Part { Model = "rail_riser", Pos = new Vector3(0f, 0.031f, -0.0185f), Scale = new Vector3(0.53f, 0.53f, 0.94f) } } },
            // AK-74・AKSU・AKM：機関部の左の AK 用サイドマウント（MTK-83）
            [0] = new Spot { Z = -0.090f, BaseY = 0.045f, Parts = new[] { new Part { Model = "mtk83", Pos = new Vector3(0f, 0.051f, -0.090f) } } },
            [11] = new Spot { Z = -0.100f, BaseY = 0.046f, Parts = new[] { new Part { Model = "mtk83", Pos = new Vector3(0f, 0.052f, -0.100f) } } },
            [12] = new Spot { Z = -0.090f, BaseY = 0.045f, Parts = new[] { new Part { Model = "mtk83", Pos = new Vector3(0f, 0.051f, -0.090f) } } },
            // QBZ 191：レール上のリアサイトを削った形に差し替え
            [3] = new Spot { Z = -0.030f, BaseY = 0.042f, Swaps = new[] { new Swap { Renderer = "AKS-74N/cmr/QBZ", Mesh = "qbz_norear.fpm", SrcVerts = 37168 } } },
            // AKMS・Hunter-12：ハンドガードの上にレール（スカウトマウント）
            [4] = new Spot { Z = 0.170f, BaseY = 0.049f, Parts = new[] { new Part { Model = "rail_riser", Pos = new Vector3(0f, 0.044f, 0.170f), Scale = new Vector3(0.53f, 0.53f, 0.55f) } } },
            [19] = new Spot { Z = 0.155f, BaseY = 0.054f, Parts = new[] { new Part { Model = "rail_riser", Pos = new Vector3(0f, 0.049f, 0.155f), Scale = new Vector3(0.53f, 0.53f, 0.55f) } } },
            // Type 89：機関部の上にレール（本体が骨で動く）
            [20] = new Spot { Z = 0.015f, BaseY = 0.034f, Body = "type89_classic/type89_rig_classic/root",
                              Parts = new[] { new Part { Model = "rail_riser", Pos = new Vector3(0f, 0.029f, 0.015f), Scale = new Vector3(0.53f, 0.53f, 0.60f) } } },
            // ER-15S：もとからあるレールの上。リアサイトは隠す
            [21] = new Spot { Z = 0.000f, BaseY = 0.028f, Body = "ar15 long/Reciever", Hide = new[] { "IronSight_Rear", "IronSight_RearAim" } },
            // MPS-5：Viper（同じ模型）に最初から付いている台座（rail.smd）を複製して、同じ位置に載せる。
            // サイトは Viper の最初のホロと同じ前後の中心・照準の模様の左右に置く。高さはホロだけ Viper と同じ（台座を下から抱える）、ほかは台座の上面
            [27] = new Spot { Body = "mp5/Armature/Root",
                              Borrow = new Borrow { WeaponId = 28, Path = "mp5 custom/Armature/sight", Child = "other/rail.smd", From = "mp5 custom/Armature", To = "mp5/Armature",
                                                  Ref = "mp5 custom/Armature/sight/holo", RefCenter = "mp5 custom/Armature/sight/cobra-glass", RefAtt = "holo", TopFix = -0.006f } },
            // UNP45（新武器mod）：もとからある上のレール
            // Vityag・AR75・SG 552：上のレールの歯の上
            [90002] = new Spot { Z = -0.098f, BaseY = 0.0450f }, [90003] = new Spot { Z = -0.093f, BaseY = 0.0529f, Hide = new[] { "AR75_rear", "AR75_front" } }, [90004] = new Spot { Z = -0.018f, BaseY = 0.0508f }, [90005] = new Spot { X = 0.0016f, Z = -0.045f, BaseY = 0.1168f, Hide = new[] { "FAMS_rear", "FAMS_front" } }, [90007] = new Spot { Z = -0.040f, BaseY = 0.0681f, Hide = new[] { "G63_rear", "G63_front" } }, [90008] = new Spot { Z = -0.045f, BaseY = 0.0620f, Hide = new[] { "SKAR-H_rear", "SKAR-H_front" } }, [90009] = new Spot { Z = -0.010f, BaseY = 0.0445f, Hide = new[] { "STN_rear", "STN_front" } },
            [90010] = new Spot { Z = 0.040f, BaseY = 0.0025f, Hide = new[] { "G4_rear", "G4_front" }, Parts = new[] { new Part { Model = "rail_riser", Pos = new Vector3(0f, -0.0030f, 0.040f), Scale = new Vector3(0.53f, 0.53f, 0.94f) } } },
            [90013] = new Spot { Z = -0.105f, BaseY = 0.0669f, Hide = new[] { "GROSA_rear", "GROSA_front" }, Show = new[] { "GROSA_toprail" } },
            [90012] = new Spot { Z = -0.030f, BaseY = 0.0583f, Hide = new[] { "RFV_rear", "RFV_front" } },
            [90011] = new Spot { Z = -0.060f, BaseY = 0.0245f, Parts = new[] { new Part { Model = "rail_riser", Pos = new Vector3(0f, 0.0190f, -0.060f), Scale = new Vector3(0.53f, 0.53f, 0.70f) } } },
            // PM40：機関部の筒の上、照門の後ろに短いレール（サイトを付けたときだけ出る）
            [90006] = new Spot { Z = -0.060f, BaseY = 0.0265f, Parts = new[] { new Part { Model = "rail_riser", Pos = new Vector3(0f, 0.0215f, -0.060f), Scale = new Vector3(0.53f, 0.53f, 0.55f) } } },
            [90001] = new Spot { Z = 0.055f, BaseY = 0.001f, Body = "mp5/Armature/Root" },
            // MPS-5 系：MP5 用のクローマウント
            // Viper M5A3：MPS-5 と同じ模型。最初のホロの台座の高さでは低すぎるので、MPS-5 と同じクローマウントに
            [28] = new Spot { Z = 0.030f, BaseY = -0.002f, Body = "mp5 custom/Armature/Root",
                              Parts = new[] { new Part { Model = "mp5_claw", Pos = new Vector3(0f, -0.023f, 0.030f), Scale = new Vector3(1f, 1f, 0.7f) } } },

            // ハンドガン：熟練度の Mod と同じ位置（スライドの上、リアサイトの前）。スライドと一緒に動かす。X＝スライドの中心の左右のずれ
            [1] = new Spot { Body = PistolSlide, Z = 0.017f, BaseY = 0.0716f },   // 底板がスライドに付く高さ（custseat）
            [5] = new Spot { Body = PistolSlide, Z = 0.022f, BaseY = 0.079f, X = 0.0006f },
            [6] = new Spot { Body = PistolSlide, Z = 0.007f, BaseY = 0.063f },
            [7] = new Spot { Body = PistolSlide, Z = 0.027f, BaseY = 0.072f, X = -0.0011f },
            [8] = new Spot { Body = PistolSlide, Z = 0.017f, BaseY = 0.0647f },   // 底板がスライドに付く高さ（custseat）
            [13] = new Spot { Body = PistolSlide, Z = 0.002f, BaseY = 0.053f },
            [22] = new Spot { Body = PistolSlide, Z = 0.037f, BaseY = 0.065f, X = 0.0015f },
            [23] = new Spot { Body = PistolSlide, Z = 0.012f, BaseY = 0.056f },
            [25] = new Spot { Body = PistolSlide, Z = 0.017f, BaseY = 0.067f },
            [24] = new Spot { Body = PistolSlide + "/slider", Z = 0.007f, BaseY = 0.056f },
            [37] = new Spot { Body = PistolSlide, Z = 0.015f, BaseY = 0.0646f },   // F-57：リアサイト（z -0.027〜-0.011）の前、スライドの上面
            // 銃身が +Y を向いている武器（Mount.YForward）：前＝銃身・上＝-Z の座標
            [32] = new Spot { Z = 0.208f, BaseY = -0.0337f },   // 2026-12-19 ユーザー確認済み：後ろの端がリアサイトの耳に乗り中央が 3.2mm 浮いていた → 前へ 8mm・下へ 3.7mm（0.5mm 埋め込み）    // MP-9C：機関部の上のレール（z 0.15〜0.30。リアサイトはその後ろ）。-0.020 では 10mm 浮いていた（2026-12-18 Unity の絵）
            [34] = new Spot { Z = 0.2588f, BaseY = -0.0031f },   // PD-90：最初のリフレックスサイトの底面の中心（custsurvey23 の Sight Body の範囲から）
            // PK-Prime：最初のホロ（上のカバーの高いレールの上、カバーと一緒に動く）と同じ所
            // Double-12：銃身（折れて動く前の部分の骨）の上のリブ（上面 -0.0287、z 0.126〜）にライザーのレールを付ける（Mount.YForward の座標）
            [31] = new Spot { Body = "weapon/Rig_ST12SL/root/body front rotation", Z = 0.190f, BaseY = -0.0360f,   // 銃身の上面 -0.041（cust23 の TOP、z 0.10〜0.32）
                              Parts = new[] { new Part { Model = "rail_riser", Pos = new Vector3(0f, -0.0410f, 0.190f), Scale = new Vector3(0.53f, 0.53f, 0.55f) } } },
            // PP-41：照門（z 0.15〜0.17）の前、放熱筒の上（上面 -0.0331、z 0.20〜0.49）にライザーのレール
            [33] = new Spot { Z = 0.250f, BaseY = -0.0281f, X = 0.0020f,   // X：サイトがライザー・放熱筒の中心から 2mm 左だった（2026-12-19 ユーザー指摘）
                             
                              Parts = new[] { new Part { Model = "rail_riser", Pos = new Vector3(0f, -0.0331f, 0.250f), Scale = new Vector3(0.53f, 0.53f, 0.55f) } } },
            // SR-20S：最初のスコープの下のレール（Cube。上面 -0.0288、z 0.221〜0.367）に直に
            [35] = new Spot { Z = 0.294f, BaseY = -0.0288f, X = 0.0592f },
            [30] = new Spot { Body = "pkpanim-edited/zenitco_pkp_rig/root/top.cover", Z = 0.1175f, BaseY = 0.1122f },
        };

        // AR 系：低いサイトをレールに直に載せると、機関部（チャージングハンドル・たたんだ照門）が目の前をふさぐ。
        // 照準の模様がこの高さ（武器の根元の座標）より低いときは、ライザー（かさ上げの台）に載せる（実銃でも AR には高さを合わせる台を使う）
        static readonly Dictionary<int, float> MinReticle = new() { [10] = 0.070f, [15] = 0.082f, [21] = 0.070f, [36] = 0.070f, [35] = EyeLine35 };
        // 照準点（スコープの枠）の無い武器（SR-20S）：構えたときの目の線はゲームの決まった位置（最初のスコープの筒の中心の線）。照準の模様をその高さに置く（仮。cust23 で確かめる）
        const float EyeLine35 = -0.0076f;   // R-15 はたたんだ照門（上端 0.061）より十分上に
        const string RiserModel = "rail_riser";

        public static Optic Get(Att a) => a == null ? null : All.Find(o => o.Att == a.Id);

        // 最初からサイトが付いている武器：そのサイトの描画の範囲の底面の中心に置く（台座はそのサイトのものを使わない＝サイトごと消える）
        static readonly Dictionary<int, Spot> _fromFactory = new();
        static Spot SpotFromFactory(int id)
        {
            if (_fromFactory.TryGetValue(id, out var c)) return c;
            Spot sp = null;
            var prefab = Tracker.ItemById(id)?.Weapon?.gameObject;
            foreach (var p in Factory.On(id))
            {
                if (Catalog.Get(p.Att)?.Cat != Cat.Sight || prefab == null) continue;
                var t = prefab.transform.Find(p.Paths[0]);
                if (t == null) continue;
                var b = Lab.MeshBounds(t, prefab.transform);
                // 骨の下にあるサイト（Viper）は、その骨に付けて一緒に動かす
                string body = null;
                var parentPath = SightLab.RelPath(t.parent, prefab.transform);
                if (t.parent != prefab.transform && parentPath.Contains("Armature")) body = parentPath;
                // 左右は最初の照準の線（銃の中心）に合わせる（サイトの描画の範囲の中心は、横のつまみ等で中心からずれている）
                sp = new Spot { Z = b.center.z, BaseY = b.min.y, Body = body, Swaps = FactorySwaps.TryGetValue(id, out var fs) ? fs : Array.Empty<Swap>() };
                if (FactoryPlace.TryGetValue(id, out var fp)) { sp.Z = fp.z; sp.BaseY = fp.y; }
                break;
            }
            return _fromFactory[id] = sp;
        }

        public static Spot SpotFor(int id)
        {
            var f = SpotFromFactory(id);
            if (f != null && !Spots.ContainsKey(id)) return f;
            return Spots.TryGetValue(id, out var s) ? s : f;
        }

        // 付けられるか（台座・モデル・複製元がそろっている）
        // 載せる場所が無い武器（VAL：機関部の上にレールも台座も付けられない。最初の横のスコープだけ）
        static readonly HashSet<int> NoOptic = new() { 14 };

        public static bool Supported(int id, Att a)
        {
            if (NoOptic.Contains(id)) return false;
            var o = Get(a);
            if (o == null || o.NotOn.Contains(id)) return false;
            var sp = SpotFor(id);
            if (sp == null || !EnsureOptic(o)) return false;
            foreach (var sw in sp.Swaps) if (!ModelLoader.Exists(sw.Mesh)) return false;
            foreach (var p in sp.Parts) if (!ModelLoader.Exists(System.IO.Path.Combine(p.Model, "model.json"))) return false;
            if (sp.Borrow != null && !FitBorrow(sp, Tracker.ItemById(id)?.Weapon?.gameObject)) return false;
            return true;
        }

        // 複製する台座の位置（この武器の根元の座標）を求め、台座の上面の中心をサイトの底面の中心にする
        static bool FitBorrow(Spot sp, GameObject prefab)
        {
            var b = sp.Borrow;
            if (b.Ready) return true;
            var src = Tracker.ItemById(b.WeaponId)?.Weapon?.transform;
            var part = b.Find(src); var sa = src?.Find(b.From); var ta = prefab?.transform.Find(b.To);
            if (part == null || sa == null || ta == null) { Main.Log($"[optic] borrow {b.Path}/{b.Child} missing (part {part != null}, from {sa != null}, to {ta != null})"); return false; }
            var toPrefab = prefab.transform.worldToLocalMatrix * ta.localToWorldMatrix;
            b.Pose = toPrefab * sa.worldToLocalMatrix * part.localToWorldMatrix;
            // 複製元の部品の描画の範囲を、この武器の根元の座標で
            Bounds Mapped(Transform t)
            {
                var bb = Lab.MeshBounds(t, sa);
                var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue); var hi = -lo;
                for (int i = 0; i < 8; i++)
                {
                    var c = toPrefab.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? bb.min.x : bb.max.x, (i & 2) == 0 ? bb.min.y : bb.max.y, (i & 4) == 0 ? bb.min.z : bb.max.z));
                    lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c);
                }
                var mb = new Bounds(); mb.SetMinMax(lo, hi); return mb;
            }
            var rail = Mapped(part);
            var pap = AimPoint(prefab.GetComponent<DemoWeapon>());
            float apX = pap != null ? prefab.transform.InverseTransformPoint(pap.position).x : 0f;
            // 置く所：参考のサイト（複製元に最初から付いているもの）があればその底面・前後の中心・照準の模様の左右、無ければ台座の上面の中心
            var refT = b.Ref != null ? src.Find(b.Ref) : null;
            var refC = b.RefCenter != null ? src.Find(b.RefCenter) : null;
            if (refT != null)
            {
                var rb = Mapped(refT);
                float cx = refC != null ? Mapped(refC).center.x : rb.center.x;
                sp.X = cx - apX; sp.BaseY = rail.max.y + b.TopFix; sp.Z = rb.center.z; b.RefBase = rb.min.y;
            }
            else { sp.X = rail.center.x - apX; sp.BaseY = rail.max.y + b.TopFix; sp.Z = rail.center.z; }
            Main.Log($"[optic] borrow {b.Child}: rail top={rail.max.y:F4} center=({rail.center.x:F4},{rail.center.z:F4}); sight base=({sp.X:F4},{sp.BaseY:F4},{sp.Z:F4}) ref={refT != null}/{refC != null}");
            b.Ready = true;
            return true;
        }

        static readonly HashSet<int> NoRoll = new();   // Double-12 はサイト無しになった
        // 模型の機関部がゲームの上（-Z）から傾いている武器：サイトを銃と同じだけ傾ける（照準の模様の位置を中心に回す）。度。正＝上が左（-x）へ
        //   MP-9C：機関部の左右の中心が下へ行くほど右へずれる（-0.080/m、4.6°）。まっすぐ載せると台座の片側が浮き、銃の中心からずれて見えた（2026-12-19 ユーザー指摘）
        public static readonly Dictionary<int, float> GunRoll = new();
        // 爪の埋め込み（m）。かさ上げの台に載せたときだけ
        //   2026-12-19 断面の絵で測った値（爪がライザーの上面から Burris 1.3〜1.5mm・ACE 1.1mm 上）。docs/attach_fix.md
        static readonly Dictionary<(int, string), float> SightDrop = new() { [(90001, "holo")] = 0.0048f, [(90002, "holo")] = 0.0048f, [(90003, "holo")] = 0.0048f, [(90004, "holo")] = 0.0048f, [(90005, "holo")] = 0.0048f, [(90006, "holo")] = 0.0017f, [(90007, "holo")] = 0.0048f, [(90008, "holo")] = 0.0048f, [(90007, "ace_sight")] = 0.0067f, [(90008, "ace_sight")] = 0.0067f, [(90009, "holo")] = 0.0048f, [(90009, "ace_sight")] = 0.0067f, [(90013, "holo")] = 0.0048f, [(90012, "holo")] = 0.0048f, [(90013, "ace_sight")] = 0.0067f, [(90012, "ace_sight")] = 0.0067f, [(90010, "holo")] = 0.0017f, [(90010, "ace_sight")] = 0.0055f, [(90010, "sr20_scope")] = -0.0012f, [(90011, "holo")] = 0.0017f, [(90011, "ace_sight")] = 0.0055f, [(90011, "sr20_scope")] = -0.0012f, [(90001, "ace_sight")] = 0.0067f, [(90002, "ace_sight")] = 0.0067f, [(90003, "ace_sight")] = 0.0067f, [(90004, "ace_sight")] = 0.0067f, [(90005, "ace_sight")] = 0.0067f, [(90006, "ace_sight")] = 0.0055f, [(90006, "sr20_scope")] = -0.0012f,   // 新武器：足の先だけ乗って浮いて見えた（ユーザー指摘 2026-12-23）。本体の底がレールの歯に付くまで下げる
            [(33, "holo")] = 0.0017f, [(33, "ace_sight")] = 0.0055f, [(32, "ace_sight")] = 0.0029f,   // ACE：中央のすき間（2.4・3.0mm）＋0.5mm（2026-12-19 ユーザー OK）
             [(33, "sr20_scope")] = -0.0012f };
        static readonly Dictionary<string, float> ClawEmbed = new() { ["sr20_scope"] = 0.0018f, ["ace_sight"] = 0.0014f };
        // サイトを銃身にまっすぐ載せる武器 → 銃身まわりの傾き（度。正＝上が左）
        //   傾きは構えたときに画面で水平になる値（構えたカメラは銃に対して MP-9C 2.7°・PP-41 2.2° 傾いている。custads23 の roll sight が 0 になるように）
        static readonly Dictionary<int, float> Straight = new() { [32] = 4.66f, [33] = 4.30f, [37] = 0f };   // 32・33：模型のレールの面に合わせる（模型が Canon から左へ 4.66°・4.30° 傾いて作られている。research/symfit、2026-12-19）   // 32・33：2026-12-19 ユーザー指示で傾き（2.7°・2.25°）をやめ、銃と同じ向きに
        // サイトを銃の左右の中心（Fits.Muzzles の X）に載せ、構えたときのカメラの傾きを銃に合わせる武器（2026-12-19 ユーザー指示：銃が傾いて見え、サイトが銃の中心にない）
        public static float ApRollTest = 0f;   // 測定用（tiltprobe）：照準点に足す傾き。NaN なら照準点の向きを変えない
        // 構えたときにレールが画面で水平になる照準点の傾き（railfix で測る）・サイトをレールの面に合わせる傾き（Canon、°）
        // 構えたとき模型（左右対称の面）が画面で水平になる照準点の傾き。サイトを載せたとき：模型の傾き＋測った残り（0.68・0.75）。
        //   バニラ（アイアンサイト）：構えた傾き +2.66°・+2.33° を模型の傾きまで回す分（2026-12-19 ユーザー OK）
        public static readonly Dictionary<int, float> ApRoll = new() { [32] = 4.66f + 0.68f, [33] = 4.30f + 0.75f };
        public static readonly Dictionary<int, float> VanillaApRoll = new() { [32] = 4.66f - 2.66f, [33] = 4.30f - 2.33f + 0.16f };   // PP-41：levelcheck で -0.16° 残った分
        public static readonly Dictionary<int, float> ModelRoll = new() { [32] = 4.66f, [33] = 4.30f };
        // 模型の左右対称の面（Canon）：法線 (cos a, -sin a, 0)、a = -ModelRoll、原点からの距離 d（research/symfit/sym.py）。照準の模様をこの面の上に
        static readonly Dictionary<int, float> PlaneD = new() { [32] = 0.0559f, [33] = 0.0465f };
        static float PlaneX(int id, float y)
        {
            float a = -ModelRoll[id] * Mathf.Deg2Rad;
            return (PlaneD[id] + Mathf.Sin(a) * y) / Mathf.Cos(a);
        }
        // バニラの照準点を、構えたカメラの向きのまま傾きだけ回す（Sights.Apply から。照準点をゲームのままに戻した後）
        public static void LevelVanilla(GameObject inst, int id, Transform ap)
        {
            if (!FitTable.On || ap == null || !VanillaApRoll.TryGetValue(id, out var dv)) return;
            var root = inst.transform; var fq = Mount.Frame(id);
            var apRot = Quaternion.Inverse(root.rotation) * ap.rotation * fq;
            var camC = Quaternion.Inverse(apRot) * Quaternion.AngleAxis(dv, Vector3.forward);
            ap.rotation = root.rotation * Quaternion.Inverse(camC) * Quaternion.Inverse(fq);
        }   // railfix（2026-12-19）：構えたときの銃の傾き 0.0±0.05°（バニラは 2.66°・2.33°）
        public static readonly Dictionary<int, float> RailRoll = new();
        public static readonly HashSet<int> CentreOnBody = new() { 32, 33 };
        static float BodyXFix(int id) { var e = Environment.GetEnvironmentVariable($"FP_BODYX_{id}"); return e != null && float.TryParse(e, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0f; }
        // 銃の左右の中心（Canon x）：後ろからの絵（fix_b）で、サイトの下の機関部・放熱筒の左右の端の中央を測った値（MP-9C 0.4mm・PP-41 0.8mm 右）
        static readonly Dictionary<int, float> BodyMid = new() { [32] = 0.0606f, [33] = 0.0506f };
        static float BodyX(int id) => BodyMid.TryGetValue(id, out var v) ? v : Fits.Muzzles.TryGetValue(id, out var m) ? m.X : 0f;   // 37：照準点が銃身から下へ 0.63° 向く（ゼロイン）。サイトの体は銃身に平行、照準点はカメラの向きの線上（attach_fix D9）

        public static Transform AimPointOf(DemoWeapon dw) => AimPoint(dw);
        static Transform AimPoint(DemoWeapon dw)
        {
            var g = dw?.scopeGroups;
            return g != null && g.Count > 0 && g[0]?.attachments != null && g[0].attachments.Count > 0 ? g[0].attachments[0]?.aimPoint : null;
        }

        // 銃身の中心の左右の位置（弾の発射点。武器の根元の座標）
        public static float? BoreX(GameObject prefab)
        {
            var sp = Ballistic(prefab)?.PhysicalBulletSpawnPoint;
            return sp == null ? null : prefab.transform.InverseTransformPoint(sp.position).x;
        }

        internal static Il2CppBallistics.Weapon Ballistic(GameObject go) => go.GetComponentInChildren<Il2CppBallistics.Weapon>(true);

        // 毎回ゲームのままに戻してから付け直す（形の差し替え・隠した部品・弾の発射点）
        public static void Restore(GameObject inst, GameObject prefab, int id)
        {
            var root = inst.transform;
            Lens.Detach(inst, prefab);
            var sp = Spots.TryGetValue(id, out var s) ? s : FactorySwaps.ContainsKey(id) ? SpotFromFactory(id) : null;
            if (sp != null)
            {
                foreach (var sw in sp.Swaps)
                {
                    var mf = root.Find(sw.Renderer)?.GetComponent<MeshFilter>();
                    var pmf = prefab.transform.Find(sw.Renderer)?.GetComponent<MeshFilter>();
                    if (mf != null && pmf != null && mf.sharedMesh != pmf.sharedMesh) mf.sharedMesh = pmf.sharedMesh;
                }
                SetHidden(root, sp, false);
            }
            var b = Ballistic(inst)?.PhysicalBulletSpawnPoint; var pb = Ballistic(prefab)?.PhysicalBulletSpawnPoint;
            if (b != null && pb != null) { b.localPosition = pb.localPosition; b.localRotation = pb.localRotation; }
        }

        // シールド RMS（ACE-31 のサイト）の照準の模様を、丸と点からただの赤い点に（最初から付いている ACE-31 も、ほかの銃に載せたものも）
        const string RmsMat = "Reflex Sight 5";
        static Material _rmsDot; static Texture2D _dotTex;
        public static void RedDot(GameObject inst)
        {
            foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = r.sharedMaterial;
                if (m == null || m == _rmsDot || !m.name.StartsWith(RmsMat) || !m.HasProperty("_RedDotTex")) continue;
                if (_rmsDot == null)
                {
                    _rmsDot = new Material(m) { name = RmsMat + " dot", hideFlags = HideFlags.DontUnloadUnusedAsset };
                    _rmsDot.SetTexture("_RedDotTex", DotTex());
                    _rmsDot.SetColor("_RedDotColor", new Color(1f, 0.08f, 0.05f, 1f));
                    _rmsDot.SetFloat("_UseTextureColor", 0f);
                }
                r.sharedMaterial = _rmsDot;
            }
        }
        public static float DotRadius = 0.045f;   // 模様の画像の幅に対する点の半径（構えたときハンドガンのドットサイトの点と同じ大きさ）
        static Texture2D DotTex()
        {
            if (_dotTex != null) return _dotTex;
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "fpc_red_dot", wrapMode = TextureWrapMode.Clamp };
            var px = new Color[N * N];
            float rad = DotRadius * N, soft = 2f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - N / 2f) * (x + 0.5f - N / 2f) + (y + 0.5f - N / 2f) * (y + 0.5f - N / 2f));
                    float a = Mathf.Clamp01((rad - d) / soft + 0.5f);
                    px[y * N + x] = new Color(a, a, a, a);
                }
            tex.SetPixels(px); tex.Apply(true, false);
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _dotTex = tex;
            return tex;
        }

        public static Vector3 LastReticle, LastAim;   // テスト用（武器の根元の座標）
        public static readonly Dictionary<int, Vector3> ReticleById = new();

        public static bool Apply(GameObject inst, GameObject prefab, int id, Att a)
        {
            var o = Get(a); var spot = SpotFor(id);
            if (o == null || spot == null || !Supported(id, a)) { Main.Log($"[optic] {a?.Id} not supported on {Tracker.NameOf(id)}"); return false; }
            var root = inst.transform;
            int layer = inst.layer;
            // 銃身が +Y を向いている武器（Mount.YForward）：「前＝銃身・上＝-Z」の座標（Canon）で計算して、最後にその向きに回す
            var fq = Mount.Frame(id); var fi = Quaternion.Inverse(fq);
            var mount = new GameObject(Mount.Prefix + "sight");
            mount.layer = layer;
            mount.transform.SetParent(root, false);
            foreach (var p in spot.Parts)
            {
                var go = ModelLoader.Spawn(p.Model, mount.transform, layer);
                go.transform.localPosition = p.Pos;
                go.transform.localRotation = Quaternion.Euler(p.Euler);
                go.transform.localScale = id == 28 && SightMount.IsRms(o.Att) ? new Vector3(p.Scale.x * 0.78f, p.Scale.y, p.Scale.z) : p.Scale;   // Viper のクローの上のレールを本物の幅に
            }
            var sight = UnityEngine.Object.Instantiate(o.Go, mount.transform, false);
            sight.name = Mount.Prefix + "optic_" + o.Att;
            foreach (var ex in o.Exclude) { var c = sight.transform.Find(ex); if (c != null) UnityEngine.Object.DestroyImmediate(c.gameObject); }
            foreach (var (ego, epos, erot, esc) in o.Extras)
            {
                var e = UnityEngine.Object.Instantiate(ego, sight.transform, false);
                e.name = ego.name;
                e.transform.localPosition = epos; e.transform.localRotation = erot; e.transform.localScale = esc;
            }
            foreach (var mb in sight.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(mb);
            sight.SetActive(true);
            SetLayer(sight.transform, layer);
            sight.transform.localRotation = o.Rot;
            // 大きさは複製元の根元（Pivot）を中心に k 倍
            float k = spot.Size;
            Vector3 S(Vector3 p) => o.Pivot + (p - o.Pivot) * k;
            sight.transform.localScale = o.Scale * k;
            float baseY = spot.Borrow is { Ready: true } sb && sb.RefAtt == o.Att ? sb.RefBase : spot.BaseY;
            var shift = new Vector3(-S(o.Ret).x, baseY - S(o.Bounds.min).y - o.Bottom * k, spot.Z - S(o.Bounds.center).z);
            shift.z += ScopeFwdOf(id, o.Att);
            float lift = MinReticle.TryGetValue(id, out var minRet) ? Mathf.Max(0f, minRet - (S(o.Ret) + shift).y) : 0f;
            GameObject riser = null; Vector3 riserSc = default, riserC = default;
            if (lift > 0.001f)
            {
                shift.y += lift;
                riser = ModelLoader.Spawn(RiserModel, mount.transform, layer);
                riser.name = Mount.Prefix + "riser";
                var rb = ModelLoader.Load(RiserModel).Bounds;
                var sc = new Vector3(o.Bounds.size.x * k * 0.75f / rb.size.x, lift / rb.size.y, o.Bounds.size.z * k * 0.7f / rb.size.z);
                riser.transform.localScale = sc;
                riser.transform.localPosition = new Vector3(-rb.center.x * sc.x, baseY + lift / 2f - rb.center.y * sc.y, spot.Z - rb.center.z * sc.z);
                riserSc = sc; riserC = rb.center;
                Skin.Apply(riser, root, Skin.Role.Body);
            }
            // 爪（クランプ）で挟む台座のサイト：かさ上げの台（レールより幅が広い）に載せると爪が台の上に乗るだけで噛み合わない。
            //   爪を少しだけ台に埋め込む（ユーザー指定 2026-12-19：噛み合わないものは爪部分を少しだけ埋め込む）
            // 2026-12-19 ユーザー確認済み：PP-41 の台の上のサイトは、測った中央のすき間＋0.5mm 下げる（爪の埋め込みの代わり）
            if (FitTable.On && SightDrop.TryGetValue((id, o.Att), out var drop)) shift.y -= drop;
            else if (lift > 0.001f && FitTable.On && !FitTable.NoSightFix.Contains(id) && ClawEmbed.TryGetValue(o.Att, out var emb))
            {
                var envE = Environment.GetEnvironmentVariable("FP_CLAW_EMBED");
                if (envE != null && float.TryParse(envE, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ee)) emb = ee;
                shift.y -= emb;
            }
            // 測って計算した補正（FitTable、docs/attach_fix.md）：上下
            var fit = FitTable.Sight(id, o.Att);
            shift.y += fit.y;
            if (riser == null) shift.y += SightMount.Raise(id, o.Att);
            sight.transform.localPosition = o.Pivot + shift;
            var reticle = S(o.Ret) + shift;
            if (SightMount.Is(o.Att))
            {
                float top = float.NaN;
                if (riser != null)   // かさ上げの台：レールを本物の幅に、RMS は台をサイトのすぐ下まで高く
                {
                    top = SightMount.IsRms(o.Att) ? reticle.y + SightMount.RiserTop : baseY + lift;
                    float h = top - baseY, size = ModelLoader.Load(RiserModel).Bounds.size.y;
                    var sc = new Vector3(riserSc.x * SightMount.RiserX, h / size, riserSc.z / 0.7f * 0.98f);
                    riser.transform.localScale = sc;
                    riser.transform.localPosition = new Vector3(-riserC.x * sc.x, baseY + h / 2f - riserC.y * sc.y, spot.Z - riserC.z * sc.z);
                }
                SightMount.Build(id, o.Att, mount, sight, root, reticle, top, layer);
            }

            foreach (var s in spot.Swaps)
            {
                var mf = root.Find(s.Renderer)?.GetComponent<MeshFilter>();
                if (mf != null) mf.sharedMesh = ModelLoader.LoadMesh(s.Mesh);
            }
            SetHidden(root, spot, true);

            // 構えたときのカメラの向き（照準点の向きの逆）に合わせる
            var gunRot = Quaternion.identity; var gunPos = Vector3.zero;
            Vector3? camLook = null;   // 構えたときのカメラの向き（Canon）。サイトを銃身にまっすぐ載せる武器でも、照準点はこの向きの線上に置く（模様が画面の中央）
            var pap = AimPoint(prefab.GetComponent<DemoWeapon>());
            if (pap != null)
            {
                var apPos = fi * prefab.transform.InverseTransformPoint(pap.position);
                // 照準点の向き A（武器の根元の座標）：構えたカメラの向きは A の逆（Mount.YForward の武器は A の前が -Y・上が +Z）。
                //   Canon でのカメラの向き＝fi・A⁻¹ なので、ここでの apRot は A・fq（YForward でない武器は A のまま）
                var apRot = (Quaternion.Inverse(prefab.transform.rotation) * pap.rotation) * fq;
                gunRot = Quaternion.Angle(apRot, Quaternion.identity) > 0.05f ? Quaternion.Inverse(apRot) : Quaternion.identity;
                if (FitTable.On) camLook = gunRot * Vector3.forward;
                // 銃身のリブに載せる武器：照準点の傾き（ロール）は付けない。銃にまっすぐ載せる（Double-12 は約 6° 傾いて見えた。ユーザー指摘 2026-12-18）
                if (NoRoll.Contains(id)) gunRot = Quaternion.LookRotation(gunRot * Vector3.forward, Vector3.up);
                // 照準点が銃身から横に約 3.3° 向いている武器（MP-9C・PP-41）：照準点の向きに合わせるとサイトが斜めに付き、傾いて・ずれて見えた。
                //   構えたときのカメラは銃身の向き（Canon の +Z）を見ているので、サイトは銃身にまっすぐ・銃の上に垂直に載せる（2026-12-19 ユーザー指摘 2 回目）
                if ((id != 37 || FitTable.On) && Straight.TryGetValue(id, out var sroll))
                {
                    if (FitTable.On && RailRoll.TryGetValue(id, out var rr)) sroll = rr;
                    var env = Environment.GetEnvironmentVariable($"FP_SIGHT_ROLL_{id}");
                    if (env != null && float.TryParse(env, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var er)) sroll = er;
                    gunRot = Quaternion.AngleAxis(sroll, Vector3.forward);
                }
                // MPS-5・Viper も熟練度のサイト（FPRarity.SightMount）と同じ置き方：照準点の向き（模型のわずかな傾きの補正）のまま、
                // 左右は最初の照準の線を中心に（台座が受けにまっすぐ載る）
                gunPos = apPos + gunRot * (new Vector3(apPos.x + spot.X, 0f, 0f) - apPos);
            }
            // 照準の模様を銃の中心の線（最初の照準点の左右＋ X）にそろえる（照準点の向きで回した分のずれを直す）
            if (pap != null)
            {
                var want = FitTable.On && PlaneD.ContainsKey(id) ? PlaneX(id, (gunPos + gunRot * reticle).y) + BodyXFix(id) : FitTable.On && CentreOnBody.Contains(id) ? BodyX(id) + BodyXFix(id) : (fi * prefab.transform.InverseTransformPoint(pap.position)).x + spot.X + fit.x;
                gunPos.x += want + SightMount.ShiftX(id, o.Att) - (gunPos + gunRot * reticle).x;
            }
            else gunPos.x = spot.X + fit.x;   // 照準点の無い武器：模様を X（銃身の中心の線）に
            if (GunRoll.TryGetValue(id, out var roll))
            {
                var ret0 = gunPos + gunRot * reticle;
                gunRot = Quaternion.AngleAxis(roll, Vector3.forward) * gunRot;
                gunPos = ret0 - gunRot * reticle;
            }
            if (pap == null && MinReticle.TryGetValue(id, out var line) && (gunPos + reticle).y > line + 0.001f)
                Main.Log($"[optic] {o.Att} on {Tracker.NameOf(id)}: reticle {(gunPos + reticle).y - line:F4} above the eye line");
            Transform body = spot.Body != null ? root.Find(spot.Body) : null;
            Transform pBody = spot.Body != null ? prefab.transform.Find(spot.Body) : null;
            if (body != null && pBody != null)
            {
                var p = prefab.transform;
                mount.transform.SetParent(body, false);
                mount.transform.localPosition = pBody.InverseTransformPoint(p.TransformPoint(fq * gunPos));
                mount.transform.localRotation = Quaternion.Inverse(pBody.rotation) * (p.rotation * fq * gunRot);
                var ls = pBody.lossyScale; var ps = p.lossyScale;
                mount.transform.localScale = new Vector3(ps.x / ls.x, ps.y / ls.y, ps.z / ls.z);
            }
            else { mount.transform.localPosition = fq * gunPos; mount.transform.localRotation = fq * gunRot; }
            if (spot.Borrow is { Ready: true } bw && bw.Find(Tracker.ItemById(bw.WeaponId)?.Weapon?.transform) is { } bsrc)
            {
                var rail = UnityEngine.Object.Instantiate(bsrc.gameObject, mount.transform, false);
                rail.name = Mount.Prefix + "rail";
                foreach (var mb in rail.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(mb);
                rail.SetActive(true);
                SetLayer(rail.transform, layer);
                var L = Matrix4x4.TRS(gunPos, gunRot, Vector3.one).inverse * bw.Pose;
                rail.transform.localPosition = L.GetColumn(3);
                rail.transform.localRotation = L.rotation;
                rail.transform.localScale = L.lossyScale;
            }
            var retRoot = gunPos + gunRot * reticle;
            var camFwd = camLook ?? gunRot * Vector3.forward;
            LastReticle = fq * retRoot;   // テスト用は武器の根元の座標
            ReticleById[id] = fq * retRoot;

            // 照準点を照準の模様の中心の線上へ（前後の位置は元のまま）
            var ap = AimPoint(inst.GetComponent<DemoWeapon>());
            if (ap != null)
            {
                var local = fi * (pap != null ? prefab.transform.InverseTransformPoint(pap.position) : root.InverseTransformPoint(ap.position));
                float len = Mathf.Abs(camFwd.z) > 0.1f ? (retRoot.z - local.z) / camFwd.z : 0f;
                var newAp = retRoot - camFwd * len;
                var aimCanon = new Vector3(newAp.x, newAp.y, local.z);
                LastAim = fq * aimCanon;
                // 構えたときゲームのカメラは照準点から少しずれる（武器ごとにほぼ一定。attads の CAMOFF）。その分だけ照準点を逆へ置き、カメラを模様の中心の線に乗せる
                ap.position = root.TransformPoint(LastAim - fq * (FitTable.Aim(id, o.Att) + AimExtraOf(id, o.Att)));
                // カメラの傾き（ロール）を銃に合わせる：向きはそのまま（模様は画面の中央）、上を銃の上に
                if (FitTable.On && CentreOnBody.Contains(id) && !float.IsNaN(ApRollTest))
                {
                    var camC = Quaternion.LookRotation(camFwd, Vector3.up) * Quaternion.AngleAxis(ApRollTest + (ApRoll.TryGetValue(id, out var apr) ? apr : 0f), Vector3.forward);
                    ap.rotation = root.rotation * Quaternion.Inverse(camC) * Quaternion.Inverse(fq);
                }
                AlignBullet(inst, prefab, LastAim, fq * camFwd, fq * Vector3.forward);
            }
            if (o.LensGlass != null && o.LensMat != null)
            {
                MeshRenderer glass = null;
                foreach (var r in sight.GetComponentsInChildren<MeshRenderer>(true)) if (r.gameObject.name == o.LensGlass) { glass = r; break; }
                if (glass != null) Lens.Attach(inst, glass, o.LensMat);
                else Main.Log($"[optic] {o.Att}: lens glass not found in the copy");
            }
            Main.Log($"[optic] {o.Att} on {Tracker.NameOf(id)}: base=({spot.X:F4},{baseY:F4},{spot.Z:F4}) reticle=({retRoot.x:F4},{retRoot.y:F4},{retRoot.z:F4})");
            return true;
        }

        // 弾は発射点から前へ飛ぶ。発射点を「銃口と同じ前後位置の、照準の線の上」に移し、向きを照準の線と同じにする（距離に関係なく照準の位置に当たる）
        static void AlignBullet(GameObject inst, GameObject prefab, Vector3 aim, Vector3 camFwd, Vector3 gunFwd)
        {
            var sp = Ballistic(inst)?.PhysicalBulletSpawnPoint;
            var psp = Ballistic(prefab)?.PhysicalBulletSpawnPoint;
            if (sp == null || psp == null || !sp.IsChildOf(inst.transform)) return;
            var p = prefab.transform;
            var pos = p.InverseTransformPoint(psp.position);
            var fwd = p.InverseTransformDirection(psp.forward);
            float cf = Vector3.Dot(camFwd, gunFwd);   // 銃身の向き（ふつうは +Z。Mount.YForward の武器は +Y）の成分
            float len = Mathf.Abs(cf) > 0.1f ? Vector3.Dot(pos - aim, gunFwd) / cf : 0f;
            var newPos = aim + camFwd * len;
            var parent = psp.parent != null ? psp.parent : p;
            var parentRot = Quaternion.Inverse(p.rotation) * parent.rotation;
            var spRot = Quaternion.Inverse(p.rotation) * psp.rotation;
            sp.localPosition = parent.InverseTransformPoint(p.TransformPoint(newPos));
            sp.localRotation = Quaternion.Inverse(parentRot) * Quaternion.FromToRotation(fwd, camFwd) * spRot;
        }

        static bool EnsureOptic(Optic o)
        {
            if (o.Go != null) return true;
            var srcRoot = Tracker.ItemById(o.WeaponId)?.Weapon?.transform;
            var t = srcRoot?.Find(o.Path);
            if (t == null) return false;
            // 複製元の武器の根元の座標を Canon（前＝+Z・上＝+Y）に（銃身が +Y を向いている SR-20S などから複製するとき）
            var sfi = Quaternion.Inverse(Mount.Frame(o.WeaponId));
            var toCanon = Matrix4x4.Rotate(sfi) * srcRoot.worldToLocalMatrix;
            o.Extras.Clear();
            foreach (var ep in o.Extra)
            {
                var e = srcRoot.Find(ep);
                if (e == null) { Main.Log($"[optic] source {o.Att}: {ep} not found"); return false; }
                var ts0 = t.lossyScale; var es = e.lossyScale;
                o.Extras.Add((e.gameObject, t.InverseTransformPoint(e.position), Quaternion.Inverse(t.rotation) * e.rotation, new Vector3(es.x / ts0.x, es.y / ts0.y, es.z / ts0.z)));
            }
            if (o.LensGlass != null)
            {
                o.LensMat = srcRoot.GetComponent<DemoWeapon>()?.screenLensMaterial;
                if (o.LensMat == null) { Main.Log($"[optic] source {o.Att}: no lens material"); return false; }
            }
            o.Go = t.gameObject;
            o.Bounds = Bounds(t, toCanon, o.Exclude);
            var ret = o.ReticlePath != null ? srcRoot.Find(o.ReticlePath) : o.Reticle != null ? t.Find(o.Reticle) : null;
            if (ret != null) o.Ret = Bounds(ret, toCanon, null).center;
            else if (o.ReticleSub >= 0 && t.GetComponent<MeshFilter>()?.sharedMesh is { } mesh && o.ReticleSub < mesh.subMeshCount)
                o.Ret = (toCanon * t.localToWorldMatrix).MultiplyPoint3x4(mesh.GetSubMesh(o.ReticleSub).bounds.center);
            else o.Ret = o.Bounds.center;
            o.Pivot = toCanon.MultiplyPoint3x4(t.position);
            o.Rot = sfi * (Quaternion.Inverse(srcRoot.rotation) * t.rotation);
            var rs = srcRoot.lossyScale; var ts = t.lossyScale;
            o.Scale = new Vector3(ts.x / rs.x, ts.y / rs.y, ts.z / rs.z);
            Main.Log($"[optic] source {o.Att}: bounds min=({o.Bounds.min.x:F4},{o.Bounds.min.y:F4},{o.Bounds.min.z:F4}) max=({o.Bounds.max.x:F4},{o.Bounds.max.y:F4},{o.Bounds.max.z:F4}) reticle=({o.Ret.x:F4},{o.Ret.y:F4},{o.Ret.z:F4})");
            return true;
        }

        static Bounds Bounds(Transform obj, Transform root, string[] exclude) => Bounds(obj, root.worldToLocalMatrix, exclude);
        static Bounds Bounds(Transform obj, Matrix4x4 toRoot, string[] exclude)
        {
            bool first = true; var all = new Bounds();
            foreach (var mf in obj.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh == null || (exclude != null && Excluded(mf.transform, obj, exclude))) continue;
                var m = toRoot * mf.transform.localToWorldMatrix;
                var mb = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (first) { all = new Bounds(c, Vector3.zero); first = false; } else all.Encapsulate(c);
                }
            }
            return all;
        }

        static bool Excluded(Transform t, Transform top, string[] exclude)
        {
            for (; t != null && t != top; t = t.parent)
                if (t.parent == top && Array.IndexOf(exclude, t.name) >= 0) return true;
            return false;
        }

        static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }

        static void SetHidden(Transform root, Spot spot, bool hide)
        {
            if (spot.Hide.Length == 0) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var path = SightLab.RelPath(r.transform, root);
                foreach (var h in spot.Hide) if (path.EndsWith(h, StringComparison.Ordinal)) r.enabled = !hide;
                foreach (var h in spot.Show) if (path.EndsWith(h, StringComparison.Ordinal)) r.enabled = hide;
            }
        }
    }
}
