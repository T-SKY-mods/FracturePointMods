using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using FPModOption;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(FPNewWeapon.Main), "FPNewWeapon", "1.0.0", "Claude")]
[assembly: MelonGame("Kyrylo Burlaka", "Fracture Point Release")]

namespace FPNewWeapon
{
    // 新武器mod：UNP45・Vityag・AR75・SG 552（Guns.cs）を武器の一覧・弾倉の一覧・床の抽選に加える。ゲームのファイルは変えない（起動中のデータに足すだけ）。
    //   セーブ：ゲームのセーブには新武器を書かず、別ファイル（UserData/FPNewWeapon/weapons.json）に分けて保存する。
    //     分けないと、この dll を外した後にゲームがセーブを読めず、お金や弾が消える（2026-12-22 に確認）。
    //     起動時に分ける処理を試し、効いていなければ（ゲームの更新など）新武器を出さない
    //   協力プレイでは使わない（始まったら一覧から外す）
    public class Main : MelonMod
    {
        const int SafeMag = 10;   // SafeHeld の弾倉の番号（Mag.Index）
        const int SafeHeld = 6;   // 手持ちが新武器だけのとき、ゲームのセーブに代わりに書く武器（最初から持っている TT）
        public static bool Active;
        static string Dir => Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "FPNewWeapon");

        public override void OnInitializeMelon()
        {
            try
            {
                if (GameVersion.Disabled) { Core.Log("[nw] all mods are disabled: new weapon OFF"); return; }
                if (!Settings.Enabled("FPNewWeapon")) { Core.Log("[nw] turned off in the MOD tab"); return; }
                if (!KkPack.Load()) { Core.Log("[nw] this build has no model: new weapon OFF"); return; }
                bool ok = true;
                void P(Type t, string m, string pre, string post, Type[] a = null) { if (!SafePatcher.Patch(HarmonyInstance, t, m, a, pre, post, typeof(Main))) { ok = false; Core.Log($"[nw] hook failed: {t.Name}.{m}"); } }
                // セーブを分ける（これが 1 つでも入らなければ新武器は出さない）
                foreach (var a in new[] { new[] { typeof(Il2CppSystem.Object), typeof(Il2CppNewtonsoft.Json.Formatting) }, new[] { typeof(Il2CppSystem.Object), typeof(Il2CppNewtonsoft.Json.Formatting), typeof(Il2CppNewtonsoft.Json.JsonSerializerSettings) } })
                {
                    var m = typeof(Il2CppNewtonsoft.Json.JsonConvert).GetMethod("SerializeObject", a);
                    if (m == null) { ok = false; Core.Log("[nw] SerializeObject not found"); } else HarmonyInstance.Patch(m, null, new HarmonyLib.HarmonyMethod(typeof(Main), nameof(Serialize_Post)));   // co-op の間も通す（新武器の番号を本編のデータに書かせない。別ファイルは触らない）
                }
                P(typeof(SavesManager), "ReadSaveJson", null, nameof(ReadSave_Post));
                P(typeof(SaveBag), "ReadStash", null, nameof(ReadStash_Post));
                // 売買はデフォルトのレアリティだけ
                P(typeof(EquipmentShop), "GetSellOffers", null, nameof(Offers_Post));
                P(typeof(EquipmentShop), "SellWeapon", nameof(Sell_Pre), null);
                P(typeof(DeliveryBox), "Interact", nameof(Box_Pre), nameof(Box_Post));
                if (!ok) { Core.Log("[nw] the game changed: new weapon OFF (saved weapons are kept in " + SideFile + ")"); return; }
                // 手の補正と AR75 のリロード（入らなければ AR75 も元の武器のリロードのまま）
                var fa = typeof(Il2CppKINEMATION.FPSAnimationFramework.Runtime.Core.FPSAnimator);
                Hands.Hooked = SafePatcher.Patch(HarmonyInstance, fa, "LateUpdate", null, nameof(Rig_Pre), nameof(Rig_Post), typeof(Main)) && SafePatcher.Patch(HarmonyInstance, typeof(Il2CppDemo.Scripts.Runtime.Item.Weapon), "OnReload", null, null, nameof(Reload_Post), typeof(Main));
                if (!SafePatcher.Patch(HarmonyInstance, typeof(FireSoundController), "Fire", null, null, nameof(Sound_Post), typeof(Main))) Core.Log("[nw] gunshot hook missing: bolts follow the ammo count");
                Active = true;
                // 武器の一覧を読む前に足す
                P(typeof(SavesManager), "Load", nameof(Early), null);
                P(typeof(Inventory), "Start", nameof(Early), null);
                P(typeof(Store), "Start", nameof(Early), null);
                P(typeof(SaveBag), "LoadProgress", nameof(Early), null);
                // 死んだとき：ゲームは手持ちを最初の装備に書き直す（SerializeObject を通らない）。手持ちの新武器の記録も消す
                P(typeof(LoadDeathScene), "Load", nameof(Death_Pre), null);
                CoopGuard.Entered += RemoveAll;
                Core.Log("[nw] ready");
            }
            catch (Exception e) { Active = false; Core.Log("[nw] init failed: " + e); }
        }

        public override void OnSceneWasLoaded(int i, string n) => Early();
        public override void OnLateUpdate()
        {
            if (!Active || CoopGuard.Off) return;
            try { if (!FireSound.Tick()) ModelLoader.LoadNext(); Guns.LateTick(); Pd90Reload.LateTick(); FamsReload.LateTick(); Pm40Reload.LateTick(); } catch (Exception e) { Core.LogOnce("nw-bolt", "[nw] bolt: " + e.Message); }
        }

        static void Rig_Pre(Il2CppKINEMATION.FPSAnimationFramework.Runtime.Core.FPSAnimator __instance) { try { Hands.Before(__instance); } catch (Exception e) { Core.LogOnce("nw-hand0", "[nw] hands: " + e); } }
        static void Rig_Post(Il2CppKINEMATION.FPSAnimationFramework.Runtime.Core.FPSAnimator __instance) { try { Hands.After(__instance); } catch (Exception e) { Core.LogOnce("nw-hand", "[nw] hands: " + e); } }
        static void Sound_Post(FireSoundController __instance) { if (__instance.Pointer == Guns.SoundPtr) Guns.Shots++; }
        static void Reload_Post(Il2CppDemo.Scripts.Runtime.Item.Weapon __instance, bool __result) { try { if (!__result) return; var g = Guns.Of(FPModOption.Weapons.IdOf(__instance)); if (g == null) return; if (g.Pd90Reload) Pd90Reload.Start(__instance); if (g.Bullpup) FamsReload.Start(__instance); if (g.MagHold) Pm40Reload.Start(__instance); } catch (Exception e) { Core.LogOnce("nw-rel", "[nw] reload: " + e); } }

        // ---------- 武器の一覧・弾倉の一覧・床の抽選に足す ----------
        static void Early()
        {
            if (!Active || CoopGuard.Off) return;
            try { Ensure(); } catch (Exception e) { Active = false; Core.Log("[nw] could not add the weapon: " + e); try { RemoveAll(); } catch { } }
        }
        static IEnumerable<T> Assets<T>() where T : UnityEngine.Object { foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<T>())) { var t = o.TryCast<T>(); if (t != null) yield return t; } }
        static WeaponItem Find(WeaponsData wd, int id) { for (int i = 0; i < wd.Weapons.Count; i++) if (wd.Weapons[i]?.Id == id) return wd.Weapons[i]; return null; }

        static bool _tested;
        static void Ensure()
        {
            var datas = Assets<WeaponsData>().Where(d => d.Weapons != null && d.Weapons.Count > 0).ToList(); var mags = Assets<MagData>().Where(d => d.Mags != null && d.Mags.Count > 0).ToList();
            if (datas.Count == 0 || mags.Count == 0) return;
            if (Guns.Holder == null)
            {
                var wd = datas.FirstOrDefault(d => Guns.All.All(g => Find(d, g.Donor)?.Weapon != null)); if (wd == null) return;
                ModelLoader.Defer = true;
                try
                {
                    foreach (var g in Guns.All)
                    {
                        Mag sm = null; string sn = Find(wd, g.Donor).GetName();
                        foreach (var md in mags) for (int i = 0; i < md.Mags.Count; i++) if (md.Mags[i]?.WeaponName == sn) sm = md.Mags[i];
                        if (sm == null) throw new Exception("donor magazine not found");
                        var sw = System.Diagnostics.Stopwatch.StartNew(); Guns.Make(g, i => i < 0 ? null : Find(wd, i), sm); Core.Log($"[nw] {g.Name} made in {sw.ElapsedMilliseconds} ms");
                        FPModOption.Weapons.AddExtra(g.Id);
                    }
                }
                finally { ModelLoader.Defer = false; }
            }
            if (!_tested) { _tested = true; if (!SelfTest()) { Active = false; Core.Log("[nw] save check FAILED: new weapon OFF"); return; } }
            foreach (var g in Guns.All)
            {
                foreach (var wd in datas) if (Find(wd, g.Id) == null && Find(wd, g.Donor) != null) { wd.Weapons.Add(g.Item); Core.Log($"[nw] {g.Name} added to {wd.name}: {wd.Weapons.Count} weapons"); }
                int likeMag = -1; string dn = Find(datas[0], g.Donor)?.GetName(), ln = Find(datas[0], g.LootLike)?.GetName();
                foreach (var md in mags)
                {
                    bool has = false, donor = false;
                    for (int i = 0; i < md.Mags.Count; i++) { var m = md.Mags[i]; if (m == null) continue; has |= m.Index == g.Id; donor |= m.WeaponName == dn; if (m.WeaponName == ln) likeMag = m.Index; }
                    if (!has && donor) md.Mags.Add(g.Mag);
                }
                // 床・箱の抽選：同じ種類の武器（LootLike。弾倉はその弾倉）が出る表に、1 つずつ足す（レアリティの重みはゲームが付ける）
                string added = "";
                foreach (var t in Assets<SpawnableLoot>())
                {
                    var l = t.lootDrop; if (l == null) continue; bool w = false, hw = false, m = false, hm = false;
                    for (int i = 0; i < l.Count; i++)
                    {
                        var d = l[i]; if (d == null) continue;
                        if (d.dropType == LootDrop.DropType.Weapon) { w |= d.ItemIndex == g.LootLike; hw |= d.ItemIndex == g.Id; }
                        if (d.dropType == LootDrop.DropType.Mag) { m |= d.ItemIndex == likeMag; hm |= d.ItemIndex == g.Id; }
                    }
                    if (w && !hw) l.Add(new LootDrop { dropType = LootDrop.DropType.Weapon, ItemIndex = g.Id });
                    if (m && !hm) l.Add(new LootDrop { dropType = LootDrop.DropType.Mag, ItemIndex = g.Id });
                    if (w && !hw || m && !hm) added += $" {t.name}{(w ? "(weapon)" : "")}{(m ? "(magazine)" : "")}";
                }
                if (added != "") Core.Log($"[nw] {g.Name} added to loot tables:{added}");
            }
        }

        static void RemoveAll()
        {
            foreach (var wd in Assets<WeaponsData>()) for (int i = (wd.Weapons?.Count ?? 0) - 1; i >= 0; i--) if (wd.Weapons[i]?.Id is int x && Guns.Is(x)) wd.Weapons.RemoveAt(i);
            foreach (var md in Assets<MagData>()) for (int i = (md.Mags?.Count ?? 0) - 1; i >= 0; i--) if (md.Mags[i]?.Index is int x && Guns.Is(x)) md.Mags.RemoveAt(i);
            foreach (var t in Assets<SpawnableLoot>()) for (int i = (t.lootDrop?.Count ?? 0) - 1; i >= 0; i--) if (t.lootDrop[i]?.ItemIndex is int x && Guns.Is(x)) t.lootDrop.RemoveAt(i);
            Core.Log("[nw] taken out of the lists");
        }

        // 起動時の自己点検：新武器の入った保管庫・手持ちのデータを本編の書き出しに通して、番号が残らないか（ファイルには書かない）
        static bool _testing;
        static bool SelfTest()
        {
            _testing = true;
            try
            {
                var st = new StashData(); st.Weapons ??= new Il2CppSystem.Collections.Generic.List<WeaponStashEntry>();
                foreach (int id in Guns.All.Select(g => g.Id).Prepend(11)) st.Weapons.Add(new WeaponStashEntry { weaponId = id, Mags = new Il2CppSystem.Collections.Generic.List<Mag>() });
                var sd = new SaveData(); sd.WeaponsIndecies = new Il2CppSystem.Collections.Generic.List<int>(); sd.WeaponsIndecies.Add(11); foreach (var g in Guns.All) sd.WeaponsIndecies.Add(g.Id);
                sd.MagStored ??= new Il2CppSystem.Collections.Generic.List<Mag>();
                bool ok = true;
                foreach (var o in new Il2CppSystem.Object[] { st, sd })
                {
                    var a = Il2CppNewtonsoft.Json.JsonConvert.SerializeObject(o, Il2CppNewtonsoft.Json.Formatting.None); _last = null;
                    var b = Il2CppNewtonsoft.Json.JsonConvert.SerializeObject(o, Il2CppNewtonsoft.Json.Formatting.Indented, (Il2CppNewtonsoft.Json.JsonSerializerSettings)null); _last = null;
                    bool good = a != null && b != null && a.Length > 10 && !Guns.In(a) && !Guns.In(b) && a.Contains("11");
                    if (!good) Core.Log("[nw] save check " + o.GetIl2CppType().Name + ": " + a); ok &= good;
                }
                Core.Log("[nw] save check " + (ok ? "OK" : "FAILED")); return ok;
            }
            catch (Exception e) { Core.Log("[nw] save check error: " + e); return false; }
            finally { _testing = false; }
        }

        // ---------- 売買はデフォルトのレアリティだけ ----------
        // レアリティmod が無ければ、武器のレアリティは種類ごとに 1 つ（＝いつもデフォルト）
        static object Roll(WeaponItem item)
        {
            var m = Type.GetType("FPRarity.Tracker, FPRarity")?.GetMethod("HeldRollFor"); if (m == null) return null;
            return m.Invoke(null, new object[] { item });
        }
        public static bool DefaultRarity(WeaponItem item)
        {
            var r = Roll(item); if (r == null) return true;
            return (int)r.GetType().GetProperty("Steps").GetValue(r) == 0;
        }
        static void Offers_Post(Il2CppSystem.Collections.Generic.List<EquipmentShop.SellOffer> __result)
        {
            try
            {
                for (int i = 0; __result != null && i < __result.Count; i++)
                    if (__result[i].Type == EquipmentShop.ShopItemType.Weapon && __result[i].Item?.TryCast<WeaponItem>() is { } wi && Guns.Is(wi.Id) && !DefaultRarity(wi))
                    { __result[i].CanSell = false; __result[i].BlockReason = Core.Ja ? "初期のレアリティの物だけ売れます" : "Only the default rarity can be sold"; }
            }
            catch (Exception e) { Core.Log("[nw] offers " + e.Message); }
        }
        static bool Sell_Pre(WeaponItem weaponItem, ref bool __result)
        {
            try { if (weaponItem != null && Guns.Is(weaponItem.Id) && !DefaultRarity(weaponItem)) { __result = false; Core.Log("[nw] sale refused (not the default rarity)"); return false; } } catch (Exception e) { Core.Log("[nw] sell " + e.Message); }
            return true;
        }
        // 店で買った箱を開けるとき：レアリティmod にデフォルトのレアリティ（平均の性能）で渡す
        static object _boxRoll;
        // 銃が渡されなかったとき（もう開けた箱など）は予約を消す。残すと、次に保管庫から出した新武器のレアリティが入れ替わる
        static void Box_Post()
        {
            var r = _boxRoll; _boxRoll = null; if (r == null) return;
            try
            {
                var tk = Type.GetType("FPRarity.Tracker, FPRarity"); const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public; bool left = false;
                foreach (var f in new[] { "_incomingHeld", "_announce" }) if (tk?.GetField(f, F)?.GetValue(null) is System.Collections.IList l && l.Contains(r)) { l.Remove(r); left = true; }
                if (left) Core.Log("[nw] box gave no weapon: the reserved rarity was dropped");
            }
            catch (Exception e) { Core.Log("[nw] box after " + e.Message); }
        }
        static void Box_Pre(DeliveryBox __instance)
        {
            _boxRoll = null;
            try
            {
                Gun g = null; for (int i = 0; __instance.weapons != null && i < __instance.weapons.Count; i++) g ??= Guns.Of(__instance.weapons[i].Id);
                if (g == null) return;
                var rt = Type.GetType("FPRarity.RarityTable, FPRarity"); var tk = Type.GetType("FPRarity.Tracker, FPRarity"); if (rt == null) return;
                var bt = FPModOption.Weapons.BaseTier(g.Item);
                // 性能は、床で拾うデフォルトのレアリティの平均（抽選の真ん中）にそろえる
                var roll = rt.GetMethod("Average").Invoke(null, new object[] { g.Item, bt });
                if (roll != null) roll.GetType().GetProperty("Uid").SetValue(roll, Guid.NewGuid().ToString("N").Substring(0, 8));
                else roll = rt.GetMethod("Legacy").Invoke(null, new object[] { g.Id, bt });
                tk.GetMethod("ExpectIncoming").Invoke(null, new object[] { roll, true }); _boxRoll = roll;
                Core.Log("[nw] bought: " + roll);
            }
            catch (Exception e) { Core.Log("[nw] box " + e.Message); }
        }

        // ---------- セーブを分ける ----------
        static string SideFile => Path.Combine(Dir, "weapons.json");
        static string BackFile => SideFile + ".bak";   // 1 つ前の保存
        static JsonObject Read(string f) { try { return File.Exists(f) ? JsonNode.Parse(File.ReadAllText(f)).AsObject() : null; } catch (Exception e) { Core.Log($"[nw] {Path.GetFileName(f)} can't be read: {e.Message.Split('\n')[0]}"); return null; } }
        // 本体が読めなければ控えから。どちらも読めなければ、壊れた物を別名で残して空から始める
        static JsonObject Side()
        {
            var o = Read(SideFile); if (o != null) return o;
            o = Read(BackFile); if (o != null) { Core.Log("[nw] using the previous copy of the saved new weapons"); return o; }
            if (File.Exists(SideFile)) try { File.Copy(SideFile, SideFile + ".broken", true); } catch (Exception e) { Core.Log("[nw] " + e.Message); }
            return new JsonObject();
        }
        static DateTime _wrote;
        static void Write(JsonObject o, bool both = false)
        {
            Directory.CreateDirectory(Dir);
            // 控えは 1 回の保存（手持ち・保管庫の続けて来る書き込み）の始めにだけ取る。途中の物を取ると、移した銃が両方にある・どちらにも無い控えになる
            if (!both && (DateTime.UtcNow - _wrote).TotalSeconds > 5 && Read(SideFile) != null) File.Copy(SideFile, BackFile, true);
            var b = System.Text.Encoding.UTF8.GetBytes(o.ToJsonString());
            using (var f = new FileStream(SideFile + ".tmp", FileMode.Create)) { f.Write(b, 0, b.Length); f.Flush(true); }
            File.Move(SideFile + ".tmp", SideFile, true); _wrote = DateTime.UtcNow;
            if (both) File.Copy(SideFile, BackFile, true);
        }
        static void ForgetHeld(JsonObject o) { o.Remove("heldAll"); o.Remove("heldLeft"); o.Remove("mags"); }
        // 「拠点で復活」のときだけ装備を失う。「その場でやり直し」では手持ちが残る
        static void Death_Pre(LoadDeathScene __instance)
        {
            try { if (!Active || __instance.reviveOption != LoadDeathScene.ReviveOption.ReviveAtHub) return; _apart = false; var o = Side(); if (o["heldAll"] == null) return; ForgetHeld(o); Write(o, true); Core.Log("[nw] died: new weapons in hand are gone"); }
            catch (Exception e) { Core.Log("[nw] death " + e.Message); }
        }
        // 1 人用のセーブか（協力プレイ用は別のフォルダ）
        static bool Solo(string path) { try { return string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || string.Equals(Path.GetFullPath(Path.GetDirectoryName(path)), Path.GetFullPath(Application.persistentDataPath), StringComparison.OrdinalIgnoreCase); } catch { return true; } }
        const int Ours = 90000;   // これ以上の番号は新武器（この版に無い銃も）
        // この版で作れて、ゲームの一覧に入っている銃か
        static bool Ready(int id)
        {
            if (NotReadyForTest == id) return false; var g = Guns.Of(id); if (g?.Item == null || g.Mag == null) return false;
            bool any = false; foreach (var wd in Assets<WeaponsData>()) { if (wd.Weapons == null || wd.Weapons.Count == 0 || Find(wd, g.Donor) == null) continue; if (Find(wd, id) == null) return false; any = true; }
            return any;
        }
        static readonly int NotReadyForTest = int.TryParse(Environment.GetEnvironmentVariable("FP_NW_NOTREADY"), out var nr) ? nr : 0;
        static readonly HashSet<int> _ready = new(); static bool _loaded;   // 最後の読み込みで作れた銃・この起動で保管庫を読んだか
        static void FindReady() { _ready.Clear(); foreach (var g in Guns.All) if (Ready(g.Id)) _ready.Add(g.Id); }
        static bool _apart, _rescued;   // 手持ちが Mod 無しで変わっていた／戻せない手持ちの分を保管庫に足した

        static string _last;
        static void Serialize_Post(ref string __result)
        {
            try
            {
                if (__result == null || __result == _last) return;
                bool coop = CoopGuard.Off; if (coop && !Guns.In(__result)) return;
                // 新武器を出せなかったとき：別ファイルに分けてある物を空で上書きしない。遊んでいる途中で止まったとき（データに新武器がある）は、本編のセーブに混ざらないよう必ず分ける
                if (!Active && !_testing && !Guns.In(__result)) return;   // 中で呼び合っても 1 回だけ
                bool held = __result.Contains("\"WeaponsIndecies\""), stash = !held && __result.Contains("\"Weapons\":");
                if (!held && !stash) return;
                var j = JsonNode.Parse(__result).AsObject(); var side = Side(); JsonArray Cut(JsonArray a, Func<JsonNode, bool> ours) { var o = new JsonArray(); for (int i = a.Count - 1; i >= 0; i--) if (ours(a[i])) { var n = a[i]; a.RemoveAt(i); o.Insert(0, n); } return o; }
                if (held)
                {
                    var wi = j["WeaponsIndecies"].AsArray(); var all = wi.ToJsonString();
                    var cut = Cut(wi, n => Guns.Is((int)n));
                    bool safe = cut.Count > 0 && wi.Count == 0; if (safe) wi.Add(SafeHeld);   // 武器 0 本のセーブはゲームが想定していないので、元の武器を入れておく
                    side["heldAll"] = JsonNode.Parse(all); side["heldLeft"] = JsonNode.Parse(wi.ToJsonString());
                    side["mags"] = Cut(j["MagStored"].AsArray(), n => Guns.Is((int)n["Index"]));
                    // 代わりの TT には弾倉も要る（1 つも無いと、ゲームは TT を構えられず、ほかの銃も拾えなくなる）。最初の装備と同じ 2 つ。Mod で読み込むときに外す
                    var ms = j["MagStored"].AsArray(); int add = safe && !ms.Any(n => (int)n["Index"] == SafeMag) ? 2 : 0; side["safeMags"] = add;
                    for (int i = 0; i < add; i++) ms.Add(new JsonObject { ["AmmoCount"] = 8, ["Caliber"] = 7.6, ["Index"] = SafeMag, ["MagSize"] = 0, ["MaxAmmoCount"] = 8, ["Rarity"] = 1, ["WeaponName"] = "TT", ["price"] = 0 });
                }
                else
                {
                    // 読み込みのとき保管庫に戻せなかった物（この版で作れない銃。読み込み自体が無かったときは全部）は "keep" に残す
                    var keep = new JsonArray(); bool first = _rescued || !_loaded;
                    if (first) foreach (var k in new[] { "stash", "rescue", "keep" }) if (side[k] is JsonArray ka) foreach (var n in ka) if (!_loaded || !_ready.Contains((int)n["weaponId"])) keep.Add(JsonNode.Parse(n.ToJsonString()));
                    side["stash"] = Cut(j["Weapons"].AsArray(), n => Guns.Is((int)n["weaponId"]));
                    if (first && !_testing) { side.Remove("rescue"); if (keep.Count > 0) side["keep"] = keep; else side.Remove("keep"); _rescued = false; }
                }
                if (!_testing && !coop) Write(side); __result = _last = j.ToJsonString(); if (_testing) return;
                Core.Log($"[nw] save split ({(held ? "held" : "stash")}): {side.ToJsonString().Length} chars aside, ours left in the game save={Guns.In(__result)}");
            }
            catch (Exception e) { Core.Log("[nw] split failed, the game save is unchanged: " + e); }
        }
        static void ReadSave_Post(ref string __result, string __0)
        {
            try
            {
                if (!Active || __result == null || !Solo(__0)) return; _apart = false; var side = Side(); if (side["heldAll"] == null) return;
                var j = JsonNode.Parse(__result).AsObject();
                if (Guns.In(__result)) Core.Log("[nw] WARNING: the game save has the new weapon in it");
                if (j["WeaponsIndecies"].ToJsonString() != side["heldLeft"].ToJsonString()) { _apart = true; Core.Log("[nw] the game save was changed without this mod (or reset): weapons in hand go to the stash"); return; }
                // 作れない銃が 1 丁でもあれば手持ちに戻さない（一覧に無い番号をゲームに読ませない）。作れる分は保管庫、作れない分は記録に残る
                FindReady(); if (side["heldAll"].AsArray().Any(x => (int)x >= Ours && !_ready.Contains((int)x))) { _apart = true; Core.Log("[nw] a weapon in hand can't be made in this version: not put back in hand"); return; }
                j["WeaponsIndecies"] = JsonNode.Parse(side["heldAll"].ToJsonString());
                var ms = j["MagStored"].AsArray(); int extra = side["safeMags"] is JsonNode sm ? (int)sm : 0; for (int i = ms.Count - 1; i >= 0 && extra > 0; i--) if ((int)ms[i]["Index"] == SafeMag) { ms.RemoveAt(i); extra--; }   // 代わりの TT の弾倉
                foreach (var m in side["mags"].AsArray()) j["MagStored"].AsArray().Add(JsonNode.Parse(m.ToJsonString()));
                __result = j.ToJsonString(); Core.Log("[nw] save merged: held " + j["WeaponsIndecies"].ToJsonString());
            }
            catch (Exception e) { Core.Log("[nw] merge failed: " + e); }
        }
        static void ReadStash_Post(StashData __result, string __0)
        {
            try
            {
                if (!Active || __result?.Weapons == null || !Solo(__0)) return;
                if (!File.Exists(Path.Combine(Application.persistentDataPath, "StashData.json")))
                {
                    // 最初からやり直したとき
                    var o = Side(); if (o["stash"] != null || o["rescue"] != null || o["keep"] != null) { foreach (var k in new[] { "stash", "rescue", "keep" }) o.Remove(k); Write(o); Core.Log("[nw] no stash save: a new game"); }
                    _loaded = true; return;
                }
                var side = Side(); FindReady(); if (_ready.Count == 0) Core.Log("[nw] the new weapons are not in the game's list: saved ones are kept aside");
                if (_apart && side["heldAll"] != null)
                {
                    // 手持ちに戻せない分。保管庫が保存されるまで "rescue" に置く（途中で落ちても消えない）
                    var r = side["rescue"]?.AsArray() ?? new JsonArray(); side["rescue"] = r; var left = side["mags"]?.AsArray().ToList() ?? new();
                    foreach (var h in side["heldAll"].AsArray().Select(x => (int)x).Where(x => x >= Ours))
                    {
                        var m = new JsonArray(); foreach (var x in left.Where(x => (int)x["Index"] == h).ToList()) { m.Add(JsonNode.Parse(x.ToJsonString())); left.Remove(x); }
                        r.Add(new JsonObject { ["weaponId"] = h, ["Mags"] = m, ["AmmoCount"] = 0, ["AmmoCaliber"] = Guns.Of(h)?.Caliber ?? -1f });
                    }
                    int k = r.Count; ForgetHeld(side); Write(side); Core.Log($"[nw] {k} new weapons that were in hand are in the stash now");
                }
                _apart = false; var s = new List<JsonNode>(); if (side["stash"] is JsonArray sa) s.AddRange(sa); foreach (var k in new[] { "rescue", "keep" }) if (side[k] is JsonArray ra) s.AddRange(ra);
                _rescued = _loaded = true; int all = s.Count; s = s.Where(n => _ready.Contains((int)n["weaponId"])).ToList(); if (s.Count < all) Core.Log($"[nw] {all - s.Count} saved weapons can't be made in this version: kept aside");
                if (s.Count == 0) return;
                foreach (var n in s)
                {
                    var g = Guns.Of((int)n["weaponId"]); if (g == null) continue;
                    var mags = new Il2CppSystem.Collections.Generic.List<Mag>();
                    foreach (var mj in n["Mags"].AsArray()) { var m = g.Mag.Clone(); m.AmmoCount = (int)mj["AmmoCount"]; mags.Add(m); }
                    __result.Weapons.Add(new WeaponStashEntry { weaponId = g.Id, Mags = mags, AmmoCount = (int)n["AmmoCount"], AmmoCaliber = (float)n["AmmoCaliber"] });
                }
                Core.Log($"[nw] stash merged: +{s.Count}");
            }
            catch (Exception e) { Core.Log("[nw] stash merge failed: " + e); }
        }
    }
}
