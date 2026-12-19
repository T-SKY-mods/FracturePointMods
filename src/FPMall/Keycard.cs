using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using FPModOption;
using Il2Cpp;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FPMall
{
    // 武器庫カードキー（2026-12-15 の依頼、docs/rework/keycard/KEYCARD_REQUEST.md）
    //   ・本編のアイテムの一覧（LootData）に、動いている間だけ 1 種類足す。重さ・所持数・捨てる・倉庫は本編の仕組みのまま
    //   ・倒した敵を漁ったとき、死体ごとに 1 回だけ抽選（config/keycard.json の drop_chance、全マップ共通）
    //   ・本編のロードは、知らないアイテム番号があると例外で止まる（SavesManager.Load の Single）。mod を外したときにセーブが読めなくならないように、
    //     本編のセーブ（手持ち・倉庫）にはカードを書かない。書き込む直前に取り除き、枚数を UserData/FPExtraMaps/keycards.json に持つ。
    //     この割り込みが 1 つでも当たらなければ、カードは一切出さない
    public static class Keycard
    {
        public const int Id = 90417;
        public static bool Ready { get; private set; }
        public static float DropChance = 0.01f; static readonly Dictionary<string, float> _over = new();
        static LootItem _item; static GameObject _prefab, _holder; static Sprite _icon;
        static readonly System.Random _rng = new();
        static void Log(string m) => Main.Log("[keycard] " + m);
        static void Safe(string what, Action a) { try { a(); } catch (Exception e) { Log(what + " failed: " + e); } }

        // ---------- 設定 ----------
        public static string ReadConfig(string name)
        {
            var own = Path.Combine(Config.Dir, name); if (File.Exists(own)) return File.ReadAllText(own);
            using var s = typeof(Keycard).Assembly.GetManifestResourceStream("FPMall." + name); return s == null ? null : new StreamReader(s).ReadToEnd();
        }
        static void LoadConfig()
        {
            var t = ReadConfig("keycard.json"); if (t == null) return;
            using var d = JsonDocument.Parse(t);
            if (d.RootElement.TryGetProperty("drop_chance", out var c)) DropChance = Mathf.Clamp01(c.GetSingle());
            if (d.RootElement.TryGetProperty("overrides", out var o)) foreach (var p in o.EnumerateObject()) _over[p.Name] = Mathf.Clamp01(p.Value.GetSingle());
        }
        // マップごとの上書きの名前：モールの階は "mall"、ほかは場面（シーン）の名前
        public static float Chance() => _over.TryGetValue(Floor.Active ? "mall" : Main.CurrentScene ?? "", out var v) ? v : DropChance;

        public static void Install(HarmonyLib.Harmony h)
        {
            Safe("config", LoadConfig);
            var c = typeof(Keycard);
            // セーブを守る割り込みは、協力プレイで mod が止まっている間も動かす（gate: false）
            bool ok = SafePatcher.Patch(h, typeof(SavesManager), "EncryptSaveJson", null, nameof(Encrypt_Pre), null, c, false);
            ok &= SafePatcher.Patch(h, typeof(SaveBag), "SaveProgress", null, nameof(StashSave_Pre), null, c, false);
            ok &= SafePatcher.Patch(h, typeof(Il2CppCoop.CoopSaves), "WriteSnapshotAsync", null, nameof(Write_Pre), null, c, false);
            ok &= SafePatcher.Patch(h, typeof(SavesManager), "Load", null, nameof(Load_Pre), nameof(Load_Post), c);
            ok &= SafePatcher.Patch(h, typeof(SaveBag), "LoadProgress", null, nameof(Load_Pre), nameof(StashLoad_Post), c);
            ok &= SafePatcher.Patch(h, typeof(SavesManager), "WriteStarterEquipmentAsync", null, nameof(Lost_Pre), null, c);   // build 27479962 から SetStartEquipment は呼び出し元に埋め込まれ、書き込みはこの関数が行う（倒れたとき・セーブが無いとき）
            ok &= SafePatcher.Patch(h, typeof(LootableChanceItems), "Interact", Type.EmptyTypes, nameof(Search_Pre), nameof(Search_Post), c);
            ok &= SafePatcher.Patch(h, typeof(ButtonStartEndlessMode), "StartEndlessRun", null, nameof(Run_Pre), nameof(Run_Post), c);
            foreach (var n in new[] { "ResetProgress", "ResetAllProgress", "ClearAllData" }) SafePatcher.Patch(h, typeof(SavesManager), n, null, nameof(Reset_Pre), null, c);
            // ゲームの言語を切り替えたら、その場で名前も替える（日本語以外はすべて英語）
            SafePatcher.Patch(h, typeof(Il2CppGameLocalization.LocManager), "SetLanguageInternal", null, null, nameof(Lang_Post), c, false);
            SafePatcher.Patch(h, typeof(LootableItem), "GetTooltipText", null, null, nameof(Tip_Post), c);
            SafePatcher.Patch(h, typeof(Inventory), "SpawnDroppedObject", null, null, nameof(Drop_Post), c);
            Ready = ok;
            if (!ok) { Log("a save hook is missing: keycards OFF (the game's saves stay safe)"); GameVersion.AddDegraded("武器庫カードキー"); }
            else Log($"on, drop chance {DropChance}, overrides {_over.Count}");
        }

        // ---------- アイテムの定義 ----------
        public static string Name => Core.T("武器庫カードキー", "Armory Keycard");
        public static string Info => Core.T("ショッピングモール 2 階の武器庫のシャッターを開けるカード。1 回使うとなくなる。", "Opens the shutter of the armory on the mall's upper floor. Used up after one use.");
        public static LootItem Item => _item;
        static void Lang_Post() => Safe("language", () => { if (_item != null && _item.Name != Name) { _item.Name = Name; Log("name is now '" + Name + "'"); } });

        public static bool Register()
        {
            if (!Ready || CoopGuard.Off) return false;
            try
            {
                var datas = Resources.FindObjectsOfTypeAll<LootData>().Where(d => d != null && d.Loot != null && d.Loot.Count > 0).ToList(); if (datas.Count == 0) return false;
                if (_item == null || _prefab == null)
                {
                    // 値の元：本編の小物（いちばん軽い、拾える形のある物）。形・重力・表示の仕組みごと写して、見た目だけカードにする
                    LootItem src = null;
                    foreach (var l in datas[0].Loot) if (l != null && l.Id != Id && l.Prefab != null && l.Prefab.GetComponentInChildren<LootableItem>(true) != null && l.Prefab.GetComponentInChildren<MeshRenderer>(true) != null && l.GetWeight() > 0f && (src == null || l.GetWeight() < src.GetWeight())) src = l;
                    if (src == null) { Log("no small item to copy"); return false; }
                    _prefab = MakePrefab(src.Prefab); _icon ??= MakeIcon(src.Image); if (_prefab == null || _icon == null) { _prefab = null; return false; }
                    _item = new LootItem { Id = Id, Image = _icon, Prefab = _prefab, price = 50000 };   // 2026-12-16 ユーザーの指定：レジェンダリー・売値 5 万ドル
                    _item.Weight = src.Weight; _item.Rarity = RarityData.LootRarity.Legendary;
                    Log($"item made from '{src.GetName()}' (weight {src.Weight}, price {src.price}); LootData x{datas.Count}");
                }
                _item.Name = Name;
                foreach (var d in datas) { bool has = false; foreach (var l in d.Loot) if (l != null && l.Id == Id) { has = true; break; } if (!has) d.Loot.Add(_item); }
                return true;
            }
            catch (Exception e) { Log("register failed: " + e); return false; }
        }

        static string ModelDir => Path.Combine(Lib.AssetDir(), "props", "bl2_keycard");
        static Texture2D Png(string path, bool linear)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            if (!ImageConversion.LoadImage(t, (Il2CppStructArray<byte>)File.ReadAllBytes(path))) throw new Exception("image " + path); t.anisoLevel = 4; return t;
        }
        static Sprite MakeIcon(Sprite like)
        {
            var t = Png(Path.Combine(ModelDir, "icon.png"), false); t.name = "FPMall keycard icon";
            var s = Sprite.Create(t, new Rect(0f, 0f, t.width, t.height), new Vector2(0.5f, 0.5f), like != null ? like.pixelsPerUnit * t.width / Mathf.Max(1f, like.rect.width) : 100f);
            s.name = "FPMall keycard"; s.hideFlags = HideFlags.DontUnloadUnusedAsset; return s;
        }
        static GameObject MakePrefab(GameObject src)
        {
            if (_holder == null) { _holder = new GameObject("FPMall keycard holder"); _holder.SetActive(false); Object.DontDestroyOnLoad(_holder); }
            var g = Object.Instantiate(src, _holder.transform); g.name = "ArmoryKeycard"; g.transform.localPosition = Vector3.zero; g.transform.localRotation = Quaternion.identity;
            var li = g.GetComponentInChildren<LootableItem>(true); li.ItemType = LootableItem.LootType.Item; li.ItemId = Id;
            var mr = g.GetComponentsInChildren<MeshRenderer>(true).First(); var mat = new Material(mr.sharedMaterial) { name = "FPMall keycard", hideFlags = HideFlags.DontUnloadUnusedAsset };
            foreach (var p in new[] { "_BumpMap", "_MetallicGlossMap", "_SpecGlossMap", "_OcclusionMap", "_EmissionMap" }) if (mat.HasProperty(p)) mat.SetTexture(p, null);
            foreach (var k in new[] { "_NORMALMAP", "_METALLICSPECGLOSSMAP", "_OCCLUSIONMAP", "_EMISSION", "_SPECULAR_SETUP" }) mat.DisableKeyword(k);
            if (mat.HasProperty("_WorkflowMode")) mat.SetFloat("_WorkflowMode", 1f);
            mat.SetTexture("_BaseMap", Png(Path.Combine(ModelDir, "tex0_base.png"), false)); mat.SetTextureScale("_BaseMap", Vector2.one); mat.SetTextureOffset("_BaseMap", Vector2.zero);
            mat.SetColor("_BaseColor", new Color(0.82f, 0.82f, 0.82f)); mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Smoothness", 0.4f);
            var mesh = ModelLoader.LoadMesh(Path.Combine(ModelDir, "model.fpm")); mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
            // 元の物の形と当たりを外し、カードの形だけにする（拾う当たりは少し厚く：薄いと床を抜け、狙いにくい）
            foreach (var lod in g.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(lod);
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true).ToList()) { var mf = r.GetComponent<MeshFilter>(); Object.DestroyImmediate(r); if (mf != null) Object.DestroyImmediate(mf); }
            int layer = li.gameObject.layer;
            foreach (var c in g.GetComponentsInChildren<Collider>(true).ToList()) { layer = c.gameObject.layer; Object.DestroyImmediate(c); }
            var ls = li.transform.lossyScale; Vector3 inv = new(1f / Mathf.Max(0.001f, Mathf.Abs(ls.x)), 1f / Mathf.Max(0.001f, Mathf.Abs(ls.y)), 1f / Mathf.Max(0.001f, Mathf.Abs(ls.z)));
            li.gameObject.layer = layer;
            var bc = li.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0.006f * inv.y, 0f); bc.size = Vector3.Scale(new Vector3(0.112f, 0.012f, 0.07f), inv);
            var v = new GameObject("card"); v.layer = layer; v.transform.SetParent(li.transform, false); v.transform.localScale = inv; v.AddComponent<MeshFilter>().sharedMesh = mesh; v.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return g;
        }
        static void Tip_Post(LootableItem __instance, ref string __result) { if (__instance != null && __instance.ItemType == LootableItem.LootType.Item && __instance.ItemId == Id) __result = (string.IsNullOrEmpty(__result) ? "" : __result + "\n") + Info; }

        // 捨てた物は、本編では左足の骨の高さに置かれる（落ちない）。薄いカードだと床から浮いて見えるので、足元の床に寝かせる
        static void Drop_Post(GameObject __result) => Safe("drop", () =>
        {
            var li = __result != null ? __result.GetComponentInChildren<LootableItem>(true) : null; if (li == null || li.ItemType != LootableItem.LootType.Item || li.ItemId != Id) return;
            Lay(li); MelonLoader.MelonCoroutines.Start(LayLater(li));
        });
        static System.Collections.IEnumerator LayLater(LootableItem li) { yield return null; yield return null; try { if (li != null) Lay(li); } catch (Exception e) { Log("lay: " + e.Message); } }
        static void Lay(LootableItem li)
        {
            var t = li.transform; var top = li.transform; while (top.parent != null && top.parent.GetComponentInChildren<LootableItem>(true) == li && top.parent.childCount == 1) top = top.parent;
            Physics.SyncTransforms(); RaycastHit best = default; bool any = false;
            foreach (var h in Physics.RaycastAll(t.position + Vector3.up * 0.6f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
            {
                var c = h.collider; if (c == null || h.normal.y < 0.6f || c.transform.IsChildOf(top) || Refs.Fps != null && c.transform.IsChildOf(Refs.Fps.transform) || c.GetComponentInParent<CharacterController>() != null || c.GetComponentInParent<LootableItem>() != null) continue;
                if (c.attachedRigidbody != null) continue; if (!any || h.distance < best.distance) { best = h; any = true; }
            }
            if (!any) return; t.rotation = Quaternion.FromToRotation(Vector3.up, best.normal) * Quaternion.Euler(0f, t.eulerAngles.y, 0f); t.position = best.point + best.normal * 0.007f; Shadow(li);
        }
        // 縁の下の薄い影。材料はモールを作った後にしか無いので、床に置いた時だけ付ける（登録の時に作ると、拠点で登録ごと失敗する）。無ければ影なしのまま
        static void Shadow(LootableItem li)
        {
            if (!Lib.DecalsReady || li.transform.Find("card shadow") != null) return;
            try
            {
                var sh = Lib.Decal(li.gameObject, "gen_d_contact", Vector3.zero, Vector3.up, new Vector2(0.165f, 0.135f)); if (sh == null) return; var ls = li.transform.lossyScale; sh.name = "card shadow"; sh.layer = li.gameObject.layer;
                sh.transform.localPosition = new Vector3(0f, -0.0015f / Mathf.Max(0.001f, Mathf.Abs(ls.y)), 0f); sh.transform.localScale = new Vector3(0.165f / Mathf.Max(0.001f, Mathf.Abs(ls.x)), 0.135f / Mathf.Max(0.001f, Mathf.Abs(ls.z)), 1f);
            }
            catch (Exception e) { Main.Log("[keycard] shadow skipped: " + e.Message); }
        }

        // ---------- 所持 ----------
        public static int Held() { int n = 0; try { var d = Refs.Inv?.LootItems; if (d != null) foreach (var kv in d) if (kv.Key != null && kv.Key.Id == Id) n += kv.Value; } catch { } return n; }
        // 1 枚使う（無ければ false。何も変えない）
        public static bool Use()
        {
            int n = Held(); if (n <= 0) return false;
            Refs.Inv.DeleteLoot(Id, 1, false); int m = Held(); Log($"used one: {n} -> {m}"); return m == n - 1;
        }
        static void SetHeld(int n)
        {
            var d = Refs.Inv?.LootItems; if (d == null) return; var old = new List<LootItem>(); foreach (var kv in d) if (kv.Key != null && kv.Key.Id == Id) old.Add(kv.Key);
            foreach (var k in old) d.Remove(k); if (n > 0 && _item != null) d[_item] = n;
        }

        // ---------- 死体の抽選：死体ごとに 1 回、最大 1 枚 ----------
        static readonly HashSet<int> _rolled = new(); public static int Rolls, Wins; public static float ChanceForTest = -1f;
        public static bool RollOnce() => _rng.NextDouble() < (ChanceForTest >= 0f ? ChanceForTest : Chance());
        public static void OnScene() { _rolled.Clear(); Register(); }
        static bool IsCorpse(LootableChanceItems c) => c != null && c.GetComponentInParent<Il2CppEnemyAI.EnemyHealth>() is { } || c != null && c.transform.root != null && OwnerDead(c.transform);
        static bool OwnerDead(Transform t) { for (int k = 0; t != null && k < 12; t = t.parent, k++) { if (t.name.StartsWith("GeneratedLevel") || t.name.Contains("(Clone)") && t.GetComponentInChildren<LootSpawnPoint>(true) != null) return false; if (t.GetComponentInChildren<Il2CppEnemyAI.EnemyHealth>(true) != null) return true; } return false; }
        // 前と後の受け渡しに Harmony の __state は使えない（CoopGuard が関数ごとに別の型で包むので、前後で別の物になる。2026-12-15 の試験で、カードが一切出なかった）
        static IntPtr _searching;
        static void Search_Pre(LootableChanceItems __instance)
        {
            _searching = IntPtr.Zero; try { if (__instance != null && __instance.enabled && IsCorpse(__instance)) _searching = __instance.Pointer; } catch (Exception e) { Core.LogOnce("kc corpse", "[mall] [keycard] corpse check: " + e.Message); }
        }
        static void Search_Post(LootableChanceItems __instance)
        {
            if (__instance == null || _searching == IntPtr.Zero || _searching != __instance.Pointer) return; _searching = IntPtr.Zero;
            Safe("corpse", () =>
            {
                if (!_rolled.Add(__instance.GetInstanceID())) return;   // 同じ死体を何度漁っても結果は変わらない
                Rolls++; if (!RollOnce()) return;
                if (!Register()) return; Refs.Inv.AddLootItem(Id, 1, false); Wins++; Log($"found on a corpse in {Main.CurrentScene} (held {Held()})");
            });
        }

        // ---------- セーブ：本編のファイルには書かない ----------
        static string File_ => Path.Combine(Config.Dir, "keycards.json");
        public static (int inv, int stash) Stored()
        {
            try { if (File.Exists(File_)) { using var d = JsonDocument.Parse(File.ReadAllText(File_)); return (d.RootElement.GetProperty("inventory").GetInt32(), d.RootElement.GetProperty("stash").GetInt32()); } } catch (Exception e) { Log("read: " + e.Message); }
            return (0, 0);
        }
        // 枚数が減るときは、前のファイルを keycards.prev.json に残し、keycards_history.log に理由を書く（2026-12-19 ユーザー指摘：Mod の更新の後にカードが消えた。後から戻せるように）
        static void Store(int? inv, int? stash, string why = "save")
        {
            var o = Stored(); int a = inv ?? o.inv, b = stash ?? o.stash; if (a == o.inv && b == o.stash) return;
            Directory.CreateDirectory(Config.Dir);
            if (a + b < o.inv + o.stash)
                try
                {
                    if (File.Exists(File_)) File.Copy(File_, Path.Combine(Config.Dir, "keycards.prev.json"), true);
                    File.AppendAllText(Path.Combine(Config.Dir, "keycards_history.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {why}: inventory {o.inv}->{a}, stash {o.stash}->{b} (held now {Held()})\n");
                }
                catch (Exception e) { Log("history: " + e.Message); }
            var tmp = File_ + ".tmp"; File.WriteAllText(tmp, $"{{\"inventory\": {a}, \"stash\": {b}}}\n"); File.Move(tmp, File_, true); Log($"stored ({why}): inventory {a}, stash {b}");
        }
        static readonly Regex _entry = new(@"\{[^{}]*""itemId""\s*:\s*" + Id + @"\b[^{}]*\}", RegexOptions.Compiled), _count = new(@"""count""\s*:\s*(\d+)", RegexOptions.Compiled);
        public static string Strip(string json, out int count)
        {
            int n = 0; count = 0; if (string.IsNullOrEmpty(json) || !json.Contains(Id.ToString())) return json;
            foreach (Match m in _entry.Matches(json)) { var c = _count.Match(m.Value); if (c.Success) n += int.Parse(c.Groups[1].Value); }
            json = Regex.Replace(json, @",\s*" + _entry, ""); json = Regex.Replace(json, _entry + @"\s*,?", ""); count = n; return json;
        }
        static readonly bool Trace = Environment.GetEnvironmentVariable("FP_MALL_KEYTRACE") == "1";
        static void Encrypt_Pre(ref string json)
        {
            try { json = Strip(json, out int n); if (Trace) Log($"save: cards in the file {n}, held {Held()}, loaded {_invLoaded}, stored {Stored()}"); if (CoopGuard.Off || !_invLoaded) return; if (n > 0) Store(n, null, "save"); else if (Refs.Inv != null && Held() == 0) Store(0, null, "save: none held"); }
            catch (Exception e) { Log("save filter failed: " + e); }
        }
        static void Write_Pre(ref string json)
        {
            // 倉庫（暗号化されない JSON、"Weapons" の一覧がある）。手持ちは暗号化の前に直してある
            try
            {
                if (json == null || !json.StartsWith("{") || !json.Contains("\"LootItems\"")) return;
                bool stash = json.Contains("\"Weapons\""); json = Strip(json, out int n);
                if (stash && _stashLoaded && !CoopGuard.Off) Store(null, n, "stash file");
            }
            catch (Exception e) { Log("stash filter failed: " + e); }
        }
        static int StashCount(SaveBag b) { int n = 0; var l = b?.saveData?.LootItems; if (l != null) foreach (var e in l) if (e != null && e.itemId == Id) n += e.count; return n; }
        static void StashSave_Pre(SaveBag __instance) => Safe("stash save", () => { if (_stashLoaded && !CoopGuard.Off) Store(null, StashCount(__instance), "stash save"); });

        static bool _invLoaded, _stashLoaded;   // カードを戻し終えたか（戻す前の保存で枚数を 0 に書き換えない）
        static void Load_Pre() => Register();
        static void Load_Post() { _invLoaded = false; Safe("load", () => { int n = Stored().inv; if (!Register()) return; SetHeld(n); _invLoaded = Held() == n; if (n > 0) Log("inventory cards restored: " + Held()); }); }
        static void StashLoad_Post(SaveBag __instance)
        {
            _stashLoaded = false;
            Safe("stash load", () => { int n = Stored().stash; if (!Register() || __instance?.saveData == null) return; _stashLoaded = true; if (n <= 0 || StashCount(__instance) > 0) return; __instance.saveData.LootItems ??= new(); __instance.saveData.LootItems.Add(new LootItemEntry { itemId = Id, count = n }); Log("stash cards restored: " + n); });
        }
        // 2026-12-17：エンドレスの開始で、本編は手持ちの戦利品を全部空にする（LootItems を新しい入れ物に替える）。カードはランの中で使う物なので持ち込む。
        // サバイバルは開始の前に預かって空にするので、ここでは 0 枚＝何もしない（二重にならない）
        static int _carry;
        static void Run_Pre() { _carry = 0; Safe("run start", () => _carry = Held()); }
        static void Run_Post()
        {
            int n = _carry; _carry = 0; if (n <= 0 || Held() >= n) return;
            Safe("run start", () => { SetHeld(n); if (Held() == n) Store(n, null, "run start"); Log($"the run start emptied the bag: {Held()} of {n} card(s) kept"); });
        }
        static void Lost_Pre() => Safe("lost", () => Store(0, null, "died"));        // 倒れたとき：本編の手持ちと同じくなくなる
        static void Reset_Pre() => Safe("reset", () => Store(0, 0, "save reset"));          // セーブの初期化
    }
}
