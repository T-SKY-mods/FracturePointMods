using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;

namespace FPCustom
{
    public enum Cat { Muzzle, Grip, Sight, SideRail, Mag, Stock }

    // 見た目の出どころ。ゲームで実際に使われている部品（Vanilla）だけを流用し、無いものは無料素材（Asset）で作る
    public enum Source { Vanilla, Asset, StatsOnly }

    public sealed class Att
    {
        public string Id, Ja, En;
        public Cat Cat;
        public bool Pistol;
        public Source Source;
        public bool OnlyFactory;               // 最初から付いている武器だけ（Swiss のスコープ：他の武器には付けない）
        public int[] Factory = new int[0];     // 最初から付いている武器（ゲームのまま）。この武器では最初から解放済み・装着済み
        public string Look;                    // 見た目を借りる部品（色違いのレーザー：形は Look のもの。最初から付いている武器ではその部品を見せる）
        public UnityEngine.Color? Beam;        // レーザーの光線の色（null＝ゲームの赤のまま）
        // 付けたときの効果（プラス・マイナス）。値の単位は熟練度と同じ（ダメージ・連射＝%、コントロール・エルゴ＝ポイント）。
        // 数値にならない効果は Notes（Plus＝プラスの効果）。中身は Effects.Define
        public readonly List<(WeaponStat Stat, float Value)> Effects = new();
        public readonly List<(string Ja, string En, bool Plus)> Notes = new();
        public string Name(bool ja) => ja ? Ja : En;
    }

    // アタッチメントの一覧。種類を増やすときはここに足す
    public static class Catalog
    {
        public const int RpgId = 26;
        // 銃口の部品を付けない武器：VAL は銃身そのものがサプレッサー、Hunter-32 は銃口の部品が太くてかぶせられない
        public static readonly int[] NoMuzzle = { 14 };
        // Update 23（build 27479962）の武器 30〜37：実物で付けられそうな部品だけ（ユーザーの指示「現実的に付かなそうなアタッチメントは実装しなくても良い」）。
        //   ここに無い部品は出さない。見た目の位置を確かめるまで（Fitted に無い間）は、見た目の無いもの（マガジン）だけ
        //   PK-Prime・PP-41：マガジン（弾薬箱・ドラム）は効果だけ（ユーザーの指示）。Double-12：サイドレールだけ（サイトは付けない 2026-12-18）。PD-90：50 発の専用マガジンのみ
        public static readonly Dictionary<int, string[]> Realistic = new()
        {
            [30] = new[] { "suppressor", "pd90_supp", "muzzle_brake", "vr05t", "arrowhead", "flash_cone", "flash_hider", "bipod", "vertical_grip", "angled_grip", "stubby_grip", "kac_grip", "shift_grip", "rk6_grip", "bcm_grip", "stock_mcx", "stock_prs", "stock_sba3", "stock_moe", "stock_glcore", "pkp_holo", "holo", "ak_sight", "ace_sight", "m16t_scope", "sr20_scope", "laser", "laser_blue", "laser_green", "ext_mag", "fast_mag" },   // PK-Prime：上のレール・ハンドガードの横のレール
            [31] = Array.Empty<string>(),   // Double-12：何も付けない（2026-12-26 チョークも絵で確認して無し：横並びの銃口では不自然。サイト 2026-12-18、サイドレールも 2026-12-19 ユーザー指定。カスタマイズの一覧に出さない）
            [32] = new[] { "suppressor", "pd90_supp", "muzzle_brake", "vr05t", "arrowhead", "flash_cone", "flash_hider", "vertical_grip", "angled_grip", "stubby_grip", "kac_grip", "shift_grip", "rk6_grip", "bcm_grip", "stock_mcx", "stock_prs", "stock_sba3", "stock_moe", "stock_glcore", "holo", "ak_sight", "ace_sight", "m16t_scope", "sr20_scope", "laser", "laser_blue", "laser_green", "ext_mag", "fast_mag" },   // MP-9C（上のレール。拡張マガジンは効果だけ：ユーザー指定 2026-12-19）
            [33] = new[] { "holo", "ak_sight", "ace_sight", "m16t_scope", "sr20_scope", "laser", "laser_blue", "laser_green", "ext_mag", "fast_mag" },   // PP-41：機関部の上にレールを足す。マガジンは効果だけ。グリップは付けない（ドラムがあり、バニラの左手の近くに置けず腕が伸び切る。ユーザー指定 2026-12-19）
            [34] = new[] { "suppressor", "pd90_supp", "muzzle_brake", "vr05t", "arrowhead", "flash_cone", "flash_hider", "pd90_dot", "holo", "ak_sight", "ace_sight", "m16t_scope", "sr20_scope", "laser", "laser_blue", "laser_green", "ext_mag", "fast_mag" },   // PD-90（マガジンは効果だけ：ユーザー指定 2026-12-19）
            [35] = new[] { "suppressor", "pd90_supp", "muzzle_brake", "vr05t", "arrowhead" /* 2026-12-26 ユーザー指定。胸も頭と同じ倍率：Effects.SniperArrow */, "flash_hider", "bipod", "sr20_scope", "laser", "laser_blue", "laser_green" },                                                    // SR-20S（ボルトアクション。スコープは最初のまま）
            [36] = new[] { "suppressor", "pd90_supp", "muzzle_brake", "vr05t", "arrowhead", "flash_cone", "flash_hider", "vertical_grip", "angled_grip", "kac_grip", "shift_grip", "rk6_grip", "bcm_grip", "stubby_grip", "stock_mcx", "stock_prs", "stock_sba3", "stock_moe", "stock_glcore",
                           "m16t_scope", "holo", "ak_sight", "ace_sight", "laser", "laser_blue", "laser_green", "ext_mag", "fast_mag" },   // M16 Tactical（Burris は付けない：ユーザー指定 2026-12-19 3 回目）
            [90006] = new[] { "suppressor", "pd90_supp", "muzzle_brake", "vr05t", "arrowhead", "flash_cone", "flash_hider", "pd90_dot", "holo", "ak_sight", "ace_sight", "m16t_scope", "sr20_scope", "laser", "laser_blue", "laser_green", "ext_mag", "fast_mag" },   // PM40（新武器mod）：サイト・サイドレール・マズル・マガジンだけ（2026-12-25 ユーザー指定）
            [37] = new[] { "p_suppressor", "p_pd90_supp", "p_compensator", "p_tjs", "p_arrowhead", "p_linear_comp", "p_flash_hider", "p_stock", "p_poly_stock", "p_wood_stock", "p_frame_stock", "p_flux_stock", "p_dot", "p_light", "p_laser", "p_laser_blue", "p_laser_green", "p_ext_mag", "p_fast_mag" },           // F-57（サプレッサーは最初から付いている。外せる。ハンマーの無い形なので VP70 ストックも）
        };
        // 見た目の位置を確かめた Update 23 の武器
        public static readonly HashSet<int> Fitted = new() { 30, 31, 32, 33, 34, 35, 36, 37, 90001, 90002, 90003, 90004, 90005, 90006, 90007, 90008, 90009, 90010, 90011, 90012, 90013 };

        // レーザーの色違い（色相だけ。明るさ・濃さはゲームの赤の光線のまま）
        public static readonly UnityEngine.Color BlueBeam = new(0.10f, 0.35f, 1f), GreenBeam = new(0.15f, 1f, 0.20f);

        public static readonly List<Att> All = new()
        {
            // ---- メイン武器 ----
            new Att { Id = "suppressor",    Cat = Cat.Muzzle,   Ja = "サプレッサー",          En = "Suppressor",       Source = Source.Asset },
            // PD-90 に最初から付いているサプレッサー（ゲームの部品の複製。2026-12-22 ユーザー指定）：弾速アップで防具を貫きやすい。基礎ダメージは下がる
            new Att { Id = "pd90_supp",     Cat = Cat.Muzzle,   Ja = "PD-90サプレッサー",     En = "PD-90 suppressor", Source = Source.Vanilla, Factory = new[] { 34 } },
            new Att { Id = "muzzle_brake",  Cat = Cat.Muzzle,   Ja = "マズルブレーキ",        En = "Muzzle brake",     Source = Source.Vanilla, Factory = new[] { 2, 21 } },
            new Att { Id = "arrowhead",     Cat = Cat.Muzzle,   Ja = "アローヘッドブレーキ",  En = "Arrowhead brake",  Source = Source.Asset },
            new Att { Id = "flash_cone",       Cat = Cat.Muzzle,   Ja = "フラッシュコーン",      En = "Flash cone",       Source = Source.Asset },
            new Att { Id = "flash_hider",   Cat = Cat.Muzzle,   Ja = "フラッシュハイダー",    En = "Flash hider",      Source = Source.Asset },
            // 2026-12-26 ユーザー指定。VR-05T（ユーザーの指定の絵。自作の模型）、ショットガンのチョーク（自作。散弾の武器だけ：AssetParts.MuzzleModel）
            new Att { Id = "vr05t",         Cat = Cat.Muzzle,   Ja = "VR-05T",           En = "VR-05T",      Source = Source.Asset },
            new Att { Id = "choke",         Cat = Cat.Muzzle,   Ja = "ショットガンチョーク",  En = "Shotgun choke",    Source = Source.Asset },
            new Att { Id = "vertical_grip", Cat = Cat.Grip,     Ja = "バーティカルグリップ",  En = "Vertical grip",    Source = Source.Vanilla, Factory = new[] { 2, 28, 18, 15, 36 } },
            new Att { Id = "angled_grip",   Cat = Cat.Grip,     Ja = "アングルフォアグリップ", En = "Angled foregrip", Source = Source.Asset },
            new Att { Id = "bipod",         Cat = Cat.Grip,     Ja = "バイポッド",            En = "Bipod",            Source = Source.Asset, Factory = new[] { 30 } },   // PK-Prime：最初から付いているバイポッド（ほかのグリップを付けると外れる）
            new Att { Id = "kac_grip",    Cat = Cat.Grip,     Ja = "KACグリップ",           En = "KAC grip",         Source = Source.Asset },
            new Att { Id = "stubby_grip",           Cat = Cat.Grip,     Ja = "スタビーグリップ",      En = "Stubby grip",      Source = Source.Asset },
            // 2026-12-26 ユーザー指定（KK の Foregrip_14・11・5。名前は実物の名前）
            new Att { Id = "shift_grip",    Cat = Cat.Grip,     Ja = "SHIFTグリップ",         En = "SHIFT grip",       Source = Source.Asset },
            new Att { Id = "rk6_grip",      Cat = Cat.Grip,     Ja = "RK-6グリップ",          En = "RK-6 grip",        Source = Source.Asset },
            new Att { Id = "bcm_grip",      Cat = Cat.Grip,     Ja = "BCMグリップ",           En = "BCM grip",         Source = Source.Asset },
            new Att { Id = "holo",          Cat = Cat.Sight,    Ja = "ホロサイト",            En = "Holo sight",       Source = Source.Vanilla, Factory = new[] { 2, 15, 28 } },
            new Att { Id = "reddot",        Cat = Cat.Sight,    Ja = "ドクターサイト",        En = "Docter sight",    Source = Source.Vanilla, Factory = new[] { 18 }, OnlyFactory = true },   // 他の武器に載せると照準の模様が出ないので Hunter-32 だけ
            new Att { Id = "ace_sight",     Cat = Cat.Sight,    Ja = "シールド RMS",          En = "Shield RMS",        Source = Source.Vanilla, Factory = new[] { 16 } },
            new Att { Id = "ak_sight",      Cat = Cat.Sight,    Ja = "OKP-7リフレックスサイト", En = "OKP-7 reflex sight",    Source = Source.Vanilla, Factory = new[] { 12, 14 } },
            new Att { Id = "swiss_scope",   Cat = Cat.Sight,    Ja = "ケルン 4倍スコープ",    En = "Kern 4x scope",            Source = Source.Vanilla, Factory = new[] { 17 }, OnlyFactory = true },
            // Update 23 の武器に最初から付いているサイト（その武器だけ）
            new Att { Id = "m16t_scope",    Cat = Cat.Sight,    Ja = "ACOG 4倍スコープ",      En = "ACOG 4x scope",    Source = Source.Vanilla, Factory = new[] { 36 }, OnlyFactory = true },   // M16 Tactical だけ（ユーザー指定 2026-12-19 2回目：他の武器には付けない）
            new Att { Id = "pd90_dot",      Cat = Cat.Sight,    Ja = "ROMEO1 リフレックスサイト", En = "ROMEO1 reflex sight", Source = Source.Vanilla, Factory = new[] { 34 }, OnlyFactory = true },   // ほかの武器に載せると不自然なので PD-90 だけ（ユーザー判断 2026-12-22）
            new Att { Id = "sr20_scope",    Cat = Cat.Sight,    Ja = "Burris XTR スコープ",   En = "Burris XTR scope", Source = Source.Vanilla, Factory = new[] { 35 } },   // ほかの武器にも（画面のレンズごと。ユーザー指定 2026-12-19）。AKSU・Hunter-12・Hunter-32 は除く（Optics の NotOn）
            new Att { Id = "pkp_holo",      Cat = Cat.Sight,    Ja = "大型ホロサイト",        En = "Large holo sight", Source = Source.Vanilla, Factory = new[] { 30 }, OnlyFactory = true },
            new Att { Id = "laser",         Cat = Cat.SideRail, Ja = "レーザーサイト(赤)",    En = "Laser sight (red)",   Source = Source.Vanilla, Factory = new[] { 2, 21, 28 } },
            new Att { Id = "laser_blue",    Cat = Cat.SideRail, Ja = "レーザーサイト(青)",    En = "Laser sight (blue)",  Source = Source.Vanilla, Look = "laser", Beam = BlueBeam },
            new Att { Id = "laser_green",   Cat = Cat.SideRail, Ja = "レーザーサイト(緑)",    En = "Laser sight (green)", Source = Source.Vanilla, Look = "laser", Beam = GreenBeam },
            // ストック（KK Models の LOW POLY MODULAR WEAPON BUNDLE - PACK ALPHA。ユーザーが購入。チューブなどの部品とセットで付ける）。
            //   バニラでストックの付いていない武器には付けない（RiflePlates.Supported）。付けたら元のストックを隠す
            new Att { Id = "stock_mcx",     Cat = Cat.Stock,    Ja = "MCX折りたたみストック", En = "MCX folding stock", Source = Source.Asset },
            new Att { Id = "stock_prs",     Cat = Cat.Stock,    Ja = "PRSストック",           En = "PRS stock",        Source = Source.Asset },
            new Att { Id = "stock_sba3",    Cat = Cat.Stock,    Ja = "SBA3ストック",          En = "SBA3 stock",       Source = Source.Asset },
            new Att { Id = "stock_moe",     Cat = Cat.Stock,    Ja = "MOEストック",           En = "MOE stock",        Source = Source.Asset },
            new Att { Id = "stock_glcore", Cat = Cat.Stock,   Ja = "GL-COREストック", En = "GL-CORE stock", Source = Source.Asset, Factory = new[] { 90009 } /* STN は最初から（見た目は STN のストック。2026-12-31 ユーザー指定） */ },   // KK の Stock_7（名前はユーザー指定 2026-12-22）
            new Att { Id = "ext_mag",       Cat = Cat.Mag,      Ja = "拡張マガジン",          En = "Extended mag",     Source = Source.StatsOnly },
            new Att { Id = "fast_mag",      Cat = Cat.Mag,      Ja = "ファストマグ",          En = "Fast mag",         Source = Source.StatsOnly },

            // ---- サブ武器（ハンドガン） ----
            new Att { Id = "p_suppressor",  Cat = Cat.Muzzle,   Ja = "サプレッサー",          En = "Suppressor",       Source = Source.Vanilla, Factory = new[] { 23, 37 }, Pistol = true },
            new Att { Id = "p_pd90_supp",   Cat = Cat.Muzzle,   Ja = "PD-90サプレッサー",     En = "PD-90 suppressor", Source = Source.Vanilla, Pistol = true },
            new Att { Id = "p_compensator", Cat = Cat.Muzzle,   Ja = "コンペンセイター",      En = "Compensator",      Source = Source.Asset, Pistol = true },
            new Att { Id = "p_arrowhead",   Cat = Cat.Muzzle,   Ja = "アローヘッドブレーキ",  En = "Arrowhead brake",  Source = Source.Asset, Pistol = true },
            new Att { Id = "p_linear_comp",     Cat = Cat.Muzzle,   Ja = "リニアコンペンセイター", En = "Linear compensator", Source = Source.Asset, Pistol = true },
            new Att { Id = "p_flash_hider", Cat = Cat.Muzzle,   Ja = "フラッシュハイダー",    En = "Flash hider",      Source = Source.Asset, Pistol = true },
            new Att { Id = "p_tjs",         Cat = Cat.Muzzle,   Ja = "TJ's Customコンペンセイター", En = "TJ's Custom compensator", Source = Source.Asset, Pistol = true },   // ハンドガン用のダメージ +10%（2026-12-26 ユーザー指定：メインとは別の見た目）
            new Att { Id = "p_stock",       Cat = Cat.Stock,    Ja = "M93Rストック",         En = "M93R stock",       Source = Source.Asset, Pistol = true },
            new Att { Id = "p_poly_stock",  Cat = Cat.Stock,    Ja = "VP70ストック",         En = "VP70 stock",       Source = Source.Asset, Pistol = true },   // ハンマーの無いハンドガンだけ
            new Att { Id = "p_wood_stock",  Cat = Cat.Stock,    Ja = "ウッドストック",        En = "Wooden stock",     Source = Source.Asset, Pistol = true },
            new Att { Id = "p_frame_stock", Cat = Cat.Stock,    Ja = "ワイヤーストック",      En = "Wire stock",   Source = Source.Asset, Pistol = true },
            new Att { Id = "p_flux_stock",  Cat = Cat.Stock,    Ja = "FLUXブレース",         En = "Flux Brace",       Source = Source.Asset, Pistol = true },   // 2026-12-29 ユーザー指定（写真のストック。上のアーチは無し。効果は SHIFT グリップと同じ）
            new Att { Id = "p_dot",         Cat = Cat.Sight,    Ja = "RMR",                  En = "RMR",    Source = Source.Vanilla, Factory = new[] { 9 }, Pistol = true },
            new Att { Id = "p_laser",       Cat = Cat.SideRail, Ja = "レーザーサイト(赤)",    En = "Laser sight (red)",   Source = Source.Vanilla, Factory = new[] { 7, 9 }, Pistol = true },
            new Att { Id = "p_laser_blue",  Cat = Cat.SideRail, Ja = "レーザーサイト(青)",    En = "Laser sight (blue)",  Source = Source.Vanilla, Look = "p_laser", Beam = BlueBeam, Pistol = true },
            new Att { Id = "p_light",       Cat = Cat.SideRail, Ja = "ウェポンライト",        En = "Weapon light",     Source = Source.Vanilla, Factory = new[] { 37 }, OnlyFactory = true, Pistol = true },   // F-57 に最初から付いている
            new Att { Id = "p_laser_green", Cat = Cat.SideRail, Ja = "レーザーサイト(緑)",    En = "Laser sight (green)", Source = Source.Vanilla, Look = "p_laser", Beam = GreenBeam, Pistol = true },
            new Att { Id = "p_ext_mag",     Cat = Cat.Mag,      Ja = "拡張マガジン",          En = "Extended mag",     Source = Source.StatsOnly, Pistol = true },
            new Att { Id = "p_fast_mag",    Cat = Cat.Mag,      Ja = "ファストマグ",          En = "Fast mag",         Source = Source.StatsOnly, Pistol = true },
        };

        public static readonly Cat[] RifleCats = { Cat.Muzzle, Cat.Grip, Cat.Sight, Cat.SideRail, Cat.Stock, Cat.Mag };
        public static readonly Cat[] PistolCats = { Cat.Muzzle, Cat.Stock, Cat.Sight, Cat.SideRail, Cat.Mag };

        // サイトを付けていないときの効果（エルゴ +6。ユーザー指定 2026-12-22）。一覧の「なし」に出す。部品ではないので All には入れない
        public static readonly Att NoSight = new() { Id = "no_sight", Cat = Cat.Sight, Ja = "サイトなし", En = "No sight", Source = Source.StatsOnly };
        // サイトの欄があり、サイトを外せる武器だけ（外すと狙えない武器は「なし」にできない）
        public static bool NoSightOk(int weaponId) => weaponId != RpgId && CanRemove(weaponId, Cat.Sight) && For(weaponId, Cat.Sight).Count > 0;

        public static Att Get(string id) => All.FirstOrDefault(a => a.Id == id);

        // 見た目の位置（銃口・レール・グリップ・サイト・ストック）を確かめた武器。build 26773098 の時点の id 0〜29。
        // それより後に増えた武器（このビルドで先に入っている PKP = id 30、今後の武器アップデートの武器）は、確かめて Fits などに足してからここを上げる
        public const int CheckedMaxId = 29;
        public static bool Checked(int weaponId) => weaponId >= 0 && weaponId <= CheckedMaxId || Fitted.Contains(weaponId);

        public static bool IsPistol(int weaponId) => Tracker.ItemById(weaponId)?.Type == WeaponItem.SlotType.Small;

        public static bool Eligible(WeaponItem wi) => wi != null && wi.Id != RpgId && FPModOption.Weapons.Released(wi.Id) && (!Realistic.TryGetValue(wi.Id, out var ok) || ok.Length > 0);

        // ストックを付けられないメイン武器（バニラでストックの無い AKMS・Hunter-12・"Beater" MPS-5 と、ストックが本体と一体の武器）はストックの欄を出さない
        static readonly Cat[] RifleCatsNoStock = { Cat.Muzzle, Cat.Grip, Cat.Sight, Cat.SideRail, Cat.Mag };
        public static Cat[] CatsFor(int weaponId)
        {
            var cats = IsPistol(weaponId) ? PistolCats : Checked(weaponId) && RifleStocks.Fits.ContainsKey(weaponId) ? RifleCats : RifleCatsNoStock;
            // Update 23 の武器：付けられる物の無い欄は出さない
            return Realistic.ContainsKey(weaponId) ? cats.Where(c => For(weaponId, c).Count > 0).ToArray() : cats;
        }

        // その武器に付けられるもの（見た目の確認が済むまでは、メイン武器用・ハンドガン用の全部）
        // 実物で付けられる部品の一覧（Realistic）に入っているか（一覧の無い武器はいつも true）
        public static bool Allowed(int weaponId, Att a) => (!Realistic.TryGetValue(weaponId, out var ok) || ok.Contains(a.Id)) && (IsFactory(a, weaponId) || a.Cat != Cat.Sight || Optics.Get(a) is not { } o || !o.NotOn.Contains(weaponId));

        public static List<Att> For(int weaponId, Cat cat)
        {
            bool pistol = IsPistol(weaponId);
            bool Real(Att a) => !Realistic.TryGetValue(weaponId, out var ok) || ok.Contains(a.Id);
            // 位置を合わせていない新しい武器は、見た目の無いもの（マガジン）だけ
            if (!Checked(weaponId)) return All.Where(a => a.Cat == cat && a.Pistol == pistol && a.Source == Source.StatsOnly && Real(a)).ToList();
            if (cat == Cat.Muzzle && NoMuzzle.Contains(weaponId)) return new List<Att>();
            return All.Where(a => a.Cat == cat && a.Pistol == pistol && Real(a) && (!a.OnlyFactory || IsFactory(a, weaponId)) && (IsFactory(a, weaponId) || cat switch { Cat.Grip => Grips.Supported(weaponId, a), Cat.Sight => Optics.Supported(weaponId, a), _ => AssetParts.Supported(weaponId, a) })).ToList();
        }

        // 「なし」にできるか。アイアンサイトの無い武器（ACE-31・Hunter-32）はサイトを外すと狙えないので外せない（別のサイトへの付け替えはできる）
        //   STN（90009）：ストックは「なし」にできない（最初から付いているのが銃の自前のストック。2026-12-31 ユーザー指定）
        public static bool CanRemove(int weaponId, Cat cat) => cat == Cat.Stock ? weaponId != 90009 : cat != Cat.Sight || Sights.HasIron(weaponId);

        public static bool IsFactory(Att a, int weaponId) => a != null && a.Factory.Contains(weaponId);

        // 見た目の部品（色違いのレーザーは元のレーザー）
        public static Att LookOf(Att a) => a?.Look != null ? Get(a.Look) ?? a : a;
        // 最初から付いている部品をそのまま見せるか（色違いも、形が同じなら最初の部品を使う）
        public static bool ShowsFactory(Att a, int weaponId) => IsFactory(LookOf(a), weaponId);

        public static string CatName(Cat c, bool ja) => c switch
        {
            Cat.Muzzle => ja ? "マズル" : "Muzzle",
            Cat.Grip => ja ? "グリップ" : "Grip",
            Cat.Sight => ja ? "サイト" : "Sight",
            Cat.SideRail => ja ? "サイドレール" : "Side rail",
            Cat.Mag => ja ? "マガジン" : "Magazine",
            Cat.Stock => ja ? "ストック" : "Stock",
            _ => c.ToString(),
        };
    }
}
