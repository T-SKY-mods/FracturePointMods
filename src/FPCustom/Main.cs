using System;
using System.IO;
using FPModOption;
using MelonLoader;

[assembly: MelonInfo(typeof(FPCustom.Main), "FPCustom", "0.0.1", "Claude")]
[assembly: MelonGame("Kyrylo Burlaka", "Fracture Point Release")]

namespace FPCustom
{
    // 武器カスタマイズ（開発中）。保管庫の熟練度の次のページで、壊れた武器部品を使ってアタッチメントを解放・付け外しする。
    // 共通の土台（FPModOption）が必要。レアリティmod があれば熟練度のページと並べる（無ければ保管庫にこの Mod のボタンだけ）。
    // 完成するまでは autotest.ps1 -Dev のときだけ読み込まれる
    public class Main : MelonMod
    {
        public const string Version = "0.0.1";
        public static string Dir;
        public static bool Enabled { get; private set; }
        public static bool Pure;

        public override void OnInitializeMelon()
        {
            Dir = Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "FPCustom");
            Directory.CreateDirectory(Dir);
            Log($"FPCustom {Version} start");
            KkPack.Load();   // 暗号化した KK の模型をメモリに（ストックより先に）
            try
            {
                if (GameVersion.Disabled) { Log("[init] all mods are disabled: customization OFF"); return; }
                if (!Settings.Enabled("FPCustom"))
                {
                    Log("[init] turned off in the MOD tab: customization OFF (attachments kept)");
                    // 拡張マガジンの余った弾は捨てる（ゲームのセーブのマガジンは元の大きさで書いてある。オンに戻しても戻さない）
                    Effects.DropExtraRounds();
                    return;
                }
                // テスト用：FP_CUST_PURE=1 で何も変えず、持ち方の測定だけ（本当のバニラの持ち方と見比べる）
                if (Environment.GetEnvironmentVariable("FP_CUST_PURE") == "1") { Pure = true; HandLab.Register(); Log("[init] PURE: measure only, no changes"); return; }
                Store.Load();
                CustomUi.Install(HarmonyInstance);
                CustomUi.HookTooltip();
                Mount.Install(HarmonyInstance);
                FPModOption.Link.DecorateWeapon = Mount.ApplyRandom;
                Effects.Install(HarmonyInstance);
                // ここから下は 1 つずつ独立：ゲームの更新で 1 つ失敗しても、ほかの機能は動かす
                void Step(string n, Action a) { try { a(); } catch (Exception e) { Log($"[init] {n} failed: " + e); SafePatcher.Track("FPCustom", n, e.GetType().Name); } }
                Step("TacReload", TacReload.Install);
                Step("Stance", () => Stance.Install(HarmonyInstance));
                Step("SightReturn", () => SightReturn.Install(HarmonyInstance));
                Step("ViewSteady", () => ViewSteady.Install(HarmonyInstance));
                Step("Slide", () => Slide.UseRoles(HarmonyInstance));         // スライディング中の回避とメイン武器のエイム制限
                Step("SlidePistol", () => Slide.UsePistol(HarmonyInstance));   // ハンドガンの動き（アタッチメントで変わる）
                Step("Parts", () => Parts.Install(HarmonyInstance));
                Scan.Register();
                StockScan.Register(); AimTest.Register();
                StockFxTest.Register();
                CustomTest.Register();
                ShowcaseTest.Register();
                MountTest.Register();
                EffectTest.Register();
                MagRunTest.Register();
                NewPartsTest.Register();
                MuzzleLab.Register();
                NewWeaponLab.Register();
                MuzzleCheck.Register();
                FixLab.Register();
                Lab.Register();
                LaserLab.Register();
                LaserAdsLab.Register();
                SeatLab.Register();
                StatLab.Register();
                OpticLab.Register();
                ReticleLab.Register();
                GuardLab.Register();
                PartsLab.Register();
                SkinLab.Register();
                AdsLab.Register();
                HandLab.Register();
                AnimLab.Register();
                StanceLab.Register();
                Probe23.Register(); SightLineLab.Register(); ScopeKick.Register(); SuppCheck.Register(); ReloadProbe.Register(); TacReloadTest.Register(); FollowCheck.Register(); RapidHit.Register(); ArmorPen.Register(); NewAtt1222.Register(); NewAtt1226.Register(); AttLook.Register(); LangScan.Register();
                AttachAudit.Register(); AdsAudit.Register();
                Enabled = true;
                Log("[init] OK");
            }
            catch (Exception e) { Log("[init] failed: " + e); GameVersion.ModOff("FPCustom", e.GetType().Name); Slide.StopRoles(); Slide.StopPistol(); try { HarmonyInstance.UnpatchSelf(); } catch { } }
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            if (Enabled && !CoopGuard.Off) CustomUi.OnSceneChanged();
        }

        public override void OnUpdate()
        {
            if (Pure) { HandLab.Tick(); return; }
            if (!Enabled || GameVersion.Disabled || CoopGuard.Off) return;
            try { CustomUi.Tick(); CustomUi.WheelTick(); } catch (Exception e) { Log("[ui] tick failed: " + e); }
            Effects.Tick();
            Parts.Release();
            DebugMode.Tick();
            HandLab.Tick();
            TacReloadTest.Tick(); AnimLab.Tick(); ReloadProbe.Tick(); RapidHit.Tick(); ArmorPen.Tick();
            ScopeKick.Tick();
            StanceLab.Tick(); SightLineLab.Tick(); SightReturn.Tick();
            StatLab.Tick();
        }

        public override void OnLateUpdate()
        {
            if (Pure || !Enabled || GameVersion.Disabled || CoopGuard.Off) return;
            try { TacReload.LateTick(); } catch (Exception e) { Log("[tac] tick failed: " + e.Message); }
            try { BodyFollow.LateTick(); } catch (Exception e) { Log("[follow] tick failed: " + e.Message); }
            TacReloadTest.LateTick();
        }

        public static void Log(string msg) => Core.Log("[cust] " + msg);
    }
}
