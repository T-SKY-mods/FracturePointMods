using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPMall
{
    // カードキーと武器部屋の試験（autotest -Dev）
    //   mallkey      : 拠点で保存と読み込み → 本編の階（オフィス）の敵の死体からカード → 次の階（モール）で扉。写真も撮る（FP_MALL_FIRSTGAME=1 で流す）
    //   mallkeyseeds : 200 シード（FP_MALL_STATS で変更）で、部屋の位置・武器 3＋3・行き来・閉じていること
    public static class KeycardTest
    {
        public static void Register() { TestMode.ExternalScenarios["mallkey"] = Steps; TestMode.ExternalScenarios["mallkeyseeds"] = SeedSteps; }
        static void Log(string m) => Main.Log("[key] " + m);
        static void Check(string what, bool ok) => Core.Log($"[test] CHECK key: {what}: {(ok ? "PASS" : "FAIL")}");
        static void Wait(List<(string, Action)> s, int n) { for (int i = 0; i < n; i++) s.Add(("wait", () => { })); }
        static void Try(string what, Action a) { try { a(); } catch (Exception e) { Log(what + " failed: " + e); Check(what + " ran without an error", false); } }
        static string SaveDir => Application.persistentDataPath;
        // 本編のセーブのどのファイルにもカードの番号が無い（暗号化された物は復号できる関数で読む）
        static int FilesWithCard()
        {
            int n = 0; foreach (var f in Directory.GetFiles(SaveDir, "*", SearchOption.AllDirectories))
            {
                if (new FileInfo(f).Length > 5000000 || f.EndsWith(".log") || f.Contains("Player")) continue; string t = File.ReadAllText(f), d = "";
                try { d = SavesManager.ReadSaveJson(f) ?? ""; } catch { }
                if ((t + d).Contains("\"itemId\":" + Keycard.Id) || (t + d).Contains("\"itemId\": " + Keycard.Id)) { n++; Log("card id in " + Path.GetFileName(f)); }
            }
            return n;
        }
        internal static void SetCards(int n) { while (Keycard.Held() > n) Refs.Inv.DeleteLoot(Keycard.Id, 1, false); if (Keycard.Held() < n) Refs.Inv.AddLootItem(Keycard.Id, n - Keycard.Held(), false); }
        static SavesManager Saves => Object.FindObjectOfType<SavesManager>();

        // ---------- 武器部屋を数える ----------
        public class RoomState { public bool Found, Closed, Reach, InsideCut, NoOther; public int Main_, Sub, Legendary, Distinct, Touching; public string Where = "", Set = "", Stuck = ""; }
        static bool PathTo(Vector3 a, Vector3 b) { var p = new NavMeshPath(); return NavMesh.SamplePosition(a, out var ha, 4f, NavMesh.AllAreas) && NavMesh.SamplePosition(b, out var hb, 0.8f, NavMesh.AllAreas) && NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, p) && p.status == NavMeshPathStatus.PathComplete; }
        // 歩き：プレイヤーと同じ大きさの体を、エスカレーターの下から扉の前まで動かす（部屋＝吹き抜けの座標）
        static readonly Vector3[] WalkUp = { new(-7f, 0.1f, -1.2f), new(-7f, 4.4f, 10.6f), new(-5.4f, 4.4f, 10.8f), new(2.2f, 4.4f, 12.9f) };
        static readonly Vector3[] WalkIn = { new(2.2f, 4.4f, 12.9f), new(0.4f, 4.4f, 12.9f), new(0.4f, 4.4f, 15.1f), new(2.2f, 4.4f, 15.5f), new(2.2f, 4.4f, 17.5f), new(0f, 4.4f, 17.5f) };
        static Vector3 RoomPt(Vector3 p) => Armory.Root.parent.TransformPoint(p);
        static bool Walk(Vector3[] pts, out string stuck)
        {
            stuck = ""; var src = Refs.Fps.GetComponent<CharacterController>(); var go = new GameObject("FPMall walker"); go.layer = src.gameObject.layer; go.transform.position = RoomPt(pts[0]) + Vector3.up * 0.2f;
            var cc = go.AddComponent<CharacterController>(); cc.height = src.height; cc.radius = src.radius; cc.center = src.center; cc.slopeLimit = src.slopeLimit; cc.stepOffset = src.stepOffset; cc.skinWidth = src.skinWidth; Physics.SyncTransforms(); bool ok = true;
            for (int i = 1; i < pts.Length && ok; i++)
            {
                var to = RoomPt(pts[i]); float left = 0f, best = float.MaxValue; int n = 0, stall = 0, tries = 0, side = 0;
                while (true)
                {
                    var d = to - go.transform.position; d.y = 0f; left = d.magnitude; if (left < 0.25f || n++ > 1400) break; var f = d.normalized; var step = f * 0.05f;
                    if (side > 0) { side--; step = Vector3.Cross(Vector3.up, f) * ((tries % 2 == 1 ? 1f : -1f) * 0.05f); }   // 落ちている花瓶などは、人と同じように横へ避ける（当たりは消さない）
                    else if (left < best - 0.02f) { best = left; stall = 0; }
                    else if (++stall > 15 && tries < 4) { tries++; stall = 0; side = tries * 14; Log($"walk: side step {tries} at {Armory.Root.parent.InverseTransformPoint(go.transform.position):0.00}"); }
                    cc.Move(step + Vector3.down * 0.06f);
                }
                if (left >= 0.25f) { ok = false; var at = Armory.Root.parent.InverseTransformPoint(go.transform.position); stuck = $"stuck at {at:0.00} before point {i} {pts[i]:0.0}: " + string.Join(", ", Physics.OverlapSphere(go.transform.position + cc.center, cc.height / 2f, ~0, QueryTriggerInteraction.Ignore).Where(c => c.gameObject != go).Select(c => c.name).Distinct().Take(8)); }
            }
            float dy = Armory.Root.parent.InverseTransformPoint(go.transform.position).y - 4.4f; if (ok && Mathf.Abs(dy) > 1.6f) { ok = false; stuck = $"ended at the wrong height ({dy:0.0} m from the gallery)"; }
            Object.DestroyImmediate(go); return ok;
        }
        public static RoomState Look()
        {
            var r = new RoomState(); var root = Armory.Root; if (root == null) return r; r.Found = true; var lp = root.parent.localPosition; r.Where = $"{root.position:0.0}";
            r.Closed = Armory.ClosedSolid && !Armory.IsOpen; var ids = new HashSet<int>(); Physics.SyncTransforms();
            foreach (var (li, wi) in Armory.Placed)
            {
                if (li == null) continue; if (!Armory.Inside(li.transform.position)) { Log("weapon outside the room: " + wi.GetName()); continue; }
                if (wi.Type == WeaponItem.SlotType.Big) r.Main_++; else r.Sub++; ids.Add(wi.Id);
                if (Link.RarityActive ? Link.GroundTier?.Invoke(li) == Tier.Legendary : (int)wi.GetRarity() == 4) r.Legendary++;
                foreach (var c in li.GetComponentsInChildren<Collider>()) foreach (var o in Physics.OverlapBox(c.bounds.center, c.bounds.extents * 0.6f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) if (!o.transform.IsChildOf(li.transform.root == li.transform ? li.transform : Top(li.transform, root)) && !o.name.StartsWith("armory gun")) { r.Touching++; Log($"{wi.GetName()} touches {o.name}"); break; }
            }
            r.Distinct = ids.Count; r.Set = string.Join(",", ids.OrderBy(x => x));
            var st = PlayTest.Start; Vector3 from = st.EnterCollider != null ? st.EnterCollider.bounds.center : st.transform.position;
            for (int i = 0; i < st.levelParent.childCount; i++) { var c = st.levelParent.GetChild(i); if (!Floor.OldRooms.Contains(c.gameObject.Pointer) && c.name.StartsWith("Start_")) { from = c.position + Vector3.up * 0.5f; break; } }
            r.Reach = PathTo(from, RoomPt(WalkUp[0])) && Walk(WalkUp, out r.Stuck);   // 敵の経路はエスカレーターでつながらないので、上りは体の当たりで実際に歩く
            if (!r.Reach) { Log("walk: " + r.Stuck); var tp = root.TransformPoint(new Vector3(Kit.ArmDoorW / 2f + 0.62f, 0.1f, -1f)); var np = new NavMeshPath(); bool sa = NavMesh.SamplePosition(from, out var ha, 4f, NavMesh.AllAreas), sb = NavMesh.SamplePosition(tp, out var hb, 0.8f, NavMesh.AllAreas); if (sa && sb) NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, np); Log($"no path to the door: from {from:0.0} on mesh {sa} {ha.position:0.0}, door {tp:0.0} on mesh {sb} {hb.position:0.0}, status {np.status}, stops at {(np.corners.Length > 0 ? root.InverseTransformPoint(np.corners[np.corners.Length - 1]).ToString("0.0") : "-")} (armory space)"); }
            r.InsideCut = !PathTo(root.TransformPoint(new Vector3(0f, 0.1f, -1f)), root.TransformPoint(new Vector3(0f, 0.1f, 1.4f)));
            int others = 0; foreach (var x in Core.FindAll<LootSpawnPoint>()) if (x.gameObject.activeInHierarchy && Armory.Inside(x.transform.position)) others++; foreach (var x in Core.FindAll<EnemySpawner>()) if (x.gameObject.activeInHierarchy && Armory.Inside(x.transform.position)) others++;
            // ほかの部屋（エレベーター・出口など）の当たりが、武器部屋の中に入っていない
            foreach (var o in Physics.OverlapBox(root.TransformPoint(new Vector3(0f, 1.6f, 2.5f)), new Vector3(4.2f, 1.4f, 2.2f), root.rotation, ~0, QueryTriggerInteraction.Ignore)) if (!o.transform.IsChildOf(root)) { others++; Log("foreign collider in the armory: " + o.name); }
            r.NoOther = others == 0; return r;
        }
        static Transform Top(Transform t, Transform root) { while (t.parent != null && t.parent != root) t = t.parent; return t; }
        // 四方の壁・天井・床・シャッターをすき間なく撃って、外へ抜ける線が無いか（入口がシャッターだけ）
        static int Leaks(bool open)
        {
            var root = Armory.Root; int n = 0; foreach (var o in new[] { new Vector3(0f, 1.2f, 1.3f), new Vector3(-3.2f, 1.2f, 1.6f), new Vector3(3.2f, 1.2f, 1.6f) })
                for (int a = 0; a < 72; a++) foreach (float e in new[] { -25f, 0f, 20f, 45f })
                    {
                        var d = root.rotation * Quaternion.Euler(e, a * 5f, 0f) * Vector3.forward; var p = root.TransformPoint(o);
                        bool hit = Physics.RaycastAll(p, d, 9f, ~0, QueryTriggerInteraction.Ignore).Any(h => h.collider.transform.IsChildOf(root) || h.collider.name.StartsWith("wall") || h.collider.name.StartsWith("gallery"));
                        if (!hit) { n++; if (!open && n <= 5) Log($"leak from {o} angle {a * 5} elev {e}"); }
                    }
            return n;
        }

        // ---------- 敵の死体 ----------
        static readonly List<LootableChanceItems> _bodies = new();
        static void KillSome(int n)
        {
            _bodies.Clear(); int k = 0;
            foreach (var h in Object.FindObjectsOfType<Il2CppEnemyAI.EnemyHealth>(false))
            {
                if (k >= n || h == null) break; var c = h.GetComponentsInChildren<LootableChanceItems>(true).FirstOrDefault() ?? h.transform.root.GetComponentsInChildren<LootableChanceItems>(true).FirstOrDefault(x => x.GetComponentInParent<Il2CppEnemyAI.EnemyHealth>() == h);
                if (c == null || c.loot == null || !c.gameObject.activeInHierarchy) continue; c.enabled = true; _bodies.Add(c); k++;   // 敵は倒さない（倒すと実績の数が進む）。漁る部品を有効にして、次の段で漁る
            }
            Log($"bodies to search: {_bodies.Count} ({string.Join(", ", _bodies.Select(b => b.Name + (b.enabled ? "" : " (off)")).Distinct())})");
        }
        static void Search(LootableChanceItems c) { c.enabled = true; c.gameObject.SetActive(true); c.Interact(); }

        static readonly Vector3[] Eyes = { new(-0.7f, 1.6f, -1.9f), new(4.3f, 1.7f, -1.85f), new(0f, 1.62f, 0.35f), new(-3.6f, 1.75f, 0.7f), new(3.7f, 1.75f, 4.3f), new(0f, 1.6f, 1.3f), new(0.1f, 1.75f, 3.6f), new(0.6f, 1.6f, 3.6f) };
        static readonly Vector3[] Ats = { new(0.25f, 1.95f, 1f), new(-0.6f, 1.75f, 0.2f), new(0f, 1.15f, 4.5f), new(1.6f, 0.95f, 3.6f), new(-2.6f, 0.9f, 1.2f), new(0f, 1.4f, 4.8f), new(0f, 0.8f, 2.5f), new(-3.2f, 1.9f, 1.0f) };
        static readonly string[] ShotNames = { "front", "gallery", "inside", "inside_left", "inside_back", "wall", "counter", "corner" };
        static void Aim(Vector3 eye, Vector3 at) { if (QualTest._cam == null) return; QualTest._cam.transform.position = Armory.Root.TransformPoint(eye); QualTest._cam.transform.rotation = Quaternion.LookRotation(Armory.Root.TransformDirection(at - eye)); }
        static void RoomShots(List<(string, Action)> s, string tag, params int[] which)
        { foreach (int i in which) { int ii = i; s.Add(("aim", () => { ShowItems(); Aim(Eyes[ii], Ats[ii]); })); s.Add(("settle", () => ShowItems())); s.Add(("take", () => { QualTest.Shot($"key_{tag}_{ShotNames[ii]}"); if (tag == "open") foreach (var r in Armory.Root.GetComponentsInChildren<MeshRenderer>(true)) if (r.transform.parent.name.Contains("gun_") || r.name.Contains("gun_")) Log($"shot {ShotNames[ii]}: {r.transform.parent.name}/{r.name} active {r.gameObject.activeInHierarchy} enabled {r.enabled} off {r.forceRenderingOff} visible {r.isVisible} bounds {r.bounds.center:0.0} {r.bounds.size:0.0} lod {(r.GetComponentInParent<LODGroup>() != null)}"); })); } }
        static void ShowItems() { foreach (var (li, _) in Armory.Placed) if (li != null) foreach (var r in Top(li.transform, Armory.Root).GetComponentsInChildren<Renderer>(true)) r.enabled = true; foreach (var g in _drops) if (g != null) foreach (var r in g.GetComponentsInChildren<Renderer>(true)) r.enabled = true; }
        static readonly List<GameObject> _drops = new();

        static List<(string, Action)> Steps()
        {
            var s = new List<(string, Action)>(); Wait(s, 4);
            s.Add(("item", () => Try("item", () =>
            {
                Check($"the item is registered and the save filters are on (ready {Keycard.Ready})", Keycard.Ready && Keycard.Register() && Keycard.Item != null);
                var it = Keycard.Item; Log($"item '{it.GetName()}' weight {it.GetWeight()} price {it.price} rarity {it.GetRarity()} icon {it.Image.rect.width}x{it.Image.rect.height}; text: {Keycard.Info}");
                SetCards(0); SetCards(3); Check($"cards stack in the inventory (held {Keycard.Held()}, kinds {Count()})", Keycard.Held() == 3 && Count() == 1);
            })));
            s.Add(("save", () => Try("save", () => { var sm = Saves; Log("saves manager " + (sm != null)); sm?.Save(); }))); Wait(s, 4);
            s.Add(("saved", () => Try("saved", () => { Check($"the game's save files hold no keycard (files with it {FilesWithCard()}), the mod keeps the count (stored {Keycard.Stored().inv})", FilesWithCard() == 0 && Keycard.Stored().inv == 3); SetCards(0); UnityEngine.SceneManagement.SceneManager.LoadScene(Core.HubScene); }))); Wait(s, 16);
            s.Add(("loaded", () => Try("loaded", () => Check($"cards are back after loading the save (held {Keycard.Held()})", Keycard.Held() == 3))));
            s.Add(("stash", () => Try("stash", () =>
            {
                var b = Refs.Bag; if (b?.saveData == null) { Check("the stash was found", false); return; } b.saveData.LootItems ??= new(); b.saveData.LootItems.Add(new LootItemEntry { itemId = Keycard.Id, count = 2 }); b.SaveProgress();
            }))); Wait(s, 4);
            s.Add(("stash saved", () => Try("stash saved", () => { var st = Keycard.Stored(); Check($"the stash file holds no keycard ({FilesWithCard()}), the mod keeps the count (stored {st.stash})", FilesWithCard() == 0 && st.stash == 2); Refs.Bag.LoadProgress(); }))); Wait(s, 2);
            s.Add(("stash loaded", () => Try("stash loaded", () =>
            {
                int n = 0; foreach (var e in Refs.Bag.saveData.LootItems) if (e.itemId == Keycard.Id) n += e.count; Check($"stashed cards are back after loading ({n})", n == 2);
                for (int i = Refs.Bag.saveData.LootItems.Count - 1; i >= 0; i--) if (Refs.Bag.saveData.LootItems[i].itemId == Keycard.Id) Refs.Bag.saveData.LootItems.RemoveAt(i); Refs.Bag.SaveProgress();
                var seller = Object.FindObjectOfType<LootSeller>(true); if (seller != null) { seller.Interact(); Check($"selling all loot sells the cards too (held {Keycard.Held()})", Keycard.Held() == 0); } else Log("no loot seller here");
                SetCards(0);
                int win = 0; for (int i = 0; i < 200000; i++) if (Keycard.RollOnce()) win++; Check($"the drop chance is 1% ({win / 2000f:0.00}% of 200000 rolls)", Keycard.DropChance == 0.01f && win > 1800 && win < 2200);
            })));
            s.Add(("start run", () =>
            {
                try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { }
                if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f; Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun();
            }));
            Wait(s, 18); s.Add(("ride up", () => PlayTest.Ride(PlayTest.Start))); Wait(s, 24);
            s.Add(("setup", () => { G1Test.PickCard(); try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } }));
            // 本編の階の死体
            s.Add(("bodies", () => Try("bodies", () => { Log($"first floor is the mall: {Floor.Active}, scene {Main.CurrentScene}, chance here {Keycard.Chance()}"); SetCards(0); KillSome(6); Check($"there are enemies to search on a floor of the game ({_bodies.Count})", _bodies.Count > 0 && !Floor.Active); })));
            s.Add(("search", () => Try("search", () =>
            {
                Keycard.ChanceForTest = 0f; int r0 = Keycard.Rolls; Search(_bodies[0]); Check($"a lost roll gives nothing (held {Keycard.Held()}, rolls {Keycard.Rolls - r0})", Keycard.Held() == 0 && Keycard.Rolls - r0 == 1);
                Keycard.ChanceForTest = 1f; Search(_bodies[0]); Check($"the same body is rolled only once (held {Keycard.Held()})", Keycard.Held() == 0);
                Log($"corpse check: {_bodies[0].Name}, rolls so far {Keycard.Rolls}"); if (_bodies.Count > 1) { Search(_bodies[1]); int a = Keycard.Held(); Search(_bodies[1]); Search(_bodies[1]); Check($"one body gives at most one card (after one search {a}, after three {Keycard.Held()})", a == 1 && Keycard.Held() == 1); }
                foreach (var b in _bodies.Skip(2)) Search(b); Check($"cards from several bodies add up ({Keycard.Held()} from {_bodies.Count - 1})", Keycard.Held() == _bodies.Count - 1);
                var other = Core.FindAll<LootableChanceItems>().FirstOrDefault(c => c.gameObject.activeInHierarchy && c.GetComponentInParent<Il2CppEnemyAI.EnemyHealth>() == null && !_bodies.Contains(c)); int h0 = Keycard.Held(), r1 = Keycard.Rolls;
                if (other != null) { other.Interact(); Check($"furniture never gives a card ('{other.Name}', rolls {Keycard.Rolls - r1})", Keycard.Held() == h0 && Keycard.Rolls == r1); }
                Keycard.ChanceForTest = -1f; SetCards(2);
            })));
            s.Add(("walk into the exit room", () => PlayTest.WalkIn())); Wait(s, 3);
            s.Add(("exit button", () => PlayTest.RideExit()));
            for (int i = 0; i < 15; i++) { s.Add(("card", () => G1Test.PickCard())); Wait(s, 1); }
            s.Add(("mall", () => Try("mall", () => { Check($"the cards came along from the game's floor to the mall floor (mall {Floor.Active}, held {Keycard.Held()})", Floor.Active && Keycard.Held() == 2); })));
            s.Add(("rebuild", () => PlayTest.Rebuild(4711))); Wait(s, 6);
            s.Add(("closed room", () => Try("closed room", () =>
            {
                QualTest.MakeCam(); var r = Look(); Check($"the armory is there, closed, with 3 main and 3 sub Legendary weapons (found {r.Found}, closed {r.Closed}, main {r.Main_}, sub {r.Sub}, legendary {r.Legendary}, kinds {r.Distinct}, touching {r.Touching})", r.Found && r.Closed && r.Main_ == 3 && r.Sub == 3 && r.Legendary == 6 && r.Distinct == 6 && r.Touching == 0);
                Check($"the shutter is the only way in (path to the door {r.Reach}, no path inside {r.InsideCut}, leaks {Leaks(false)})", r.Reach && r.InsideCut && Leaks(false) == 0);
            })));
            RoomShots(s, "closed", 0, 1);
            // カード無し → 閉じたまま
            s.Add(("no card", () => Try("no card", () => { SetCards(0); Armory.Button.Interact(); Check($"without a card it stays closed and says so ('{Armory.LastMessage}')", !Armory.IsOpen && Armory.ClosedSolid && Armory.LastMessage.Length > 0); })));
            s.Add(("photo message", () => { foreach (var c in QualTest._hidden) if (c != null) c.enabled = true; })); s.Add(("take", () => QualTest.Shot("key_message"))); s.Add(("hide", () => { foreach (var c in QualTest._hidden) if (c != null) c.enabled = false; }));
            s.Add(("card", () => Try("card", () => { SetCards(2); var b = Armory.Button; b.Interact(); int a = Keycard.Held(); b.Interact(); b.Interact(); Armory.Press(); Check($"with a card it opens and uses exactly one, also when pressed again at once (2 -> {a} -> {Keycard.Held()})", Armory.IsOpen && a == 1 && Keycard.Held() == 1); }))); Wait(s, 4);
            s.Add(("open room", () => Try("open room", () => { if (!Walk(WalkIn, out var why)) Log("walk in: " + why); Check($"the shutter is up and the way in is free (solid {Armory.ClosedSolid}, path inside {PathTo(Armory.Root.TransformPoint(new Vector3(0f, 0.1f, -1f)), Armory.Root.TransformPoint(new Vector3(0f, 0.1f, 1.4f)))})", !Armory.ClosedSolid && Walk(WalkIn, out _) && PathTo(Armory.Root.TransformPoint(new Vector3(0f, 0.1f, -1f)), Armory.Root.TransformPoint(new Vector3(0f, 0.1f, 1.4f)))); })));
            RoomShots(s, "open", 0, 2, 3, 4, 5, 6, 7);
            s.Add(("reach", () => Try("reach", () =>
            {
                int ok = 0; foreach (var (li, wi) in Armory.Placed)
                {
                    var c = li.GetComponentInChildren<Collider>(); var p = c.bounds.center; bool hit = false;
                    foreach (var off in new[] { new Vector3(0f, 0f, -0.9f), new Vector3(-0.5f, 0f, -0.8f), new Vector3(0.5f, 0f, -0.8f), new Vector3(0f, 0f, 0.9f) })
                    { var l = Armory.Root.InverseTransformPoint(p) + off; l.y = 1.6f; var e = Armory.Root.TransformPoint(l); if (Physics.Raycast(e, p - e, out var h, 2.5f, ~0, QueryTriggerInteraction.Ignore) && h.collider.transform.IsChildOf(Top(li.transform, Armory.Root))) hit = true; }
                    if (hit) ok++; else Log("cannot be aimed at: " + wi.GetName());
                }
                Check($"every weapon can be aimed at and taken ({ok}/{Armory.Placed.Count})", ok == 6);
            })));
            // 地面のカード：暗い床に落とす（捨てたときと同じ道）
            s.Add(("drop", () => Try("drop", () =>
            {
                SetCards(1); var before = new HashSet<int>(Core.FindAll<LootableItem>().Select(i => i.GetInstanceID())); var fps = Refs.Fps; var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false; fps.transform.position = Armory.Root.TransformPoint(new Vector3(1.9f, 0.2f, 1.5f)); if (cc != null) cc.enabled = true; Physics.SyncTransforms();
                Refs.Inv.DeleteLoot(Keycard.Id, 1, true); foreach (var i in Core.FindAll<LootableItem>()) if (!before.Contains(i.GetInstanceID())) { _drops.Add(i.gameObject); Log($"dropped {i.name} at {i.transform.position}"); }
            }))); Wait(s, 4);
            s.Add(("dropped", () => Try("dropped", () =>
            {
                var g = _drops.FirstOrDefault(d => d != null); if (g == null) { Check("a dropped card lies on the ground", false); return; } var li = g.GetComponentInChildren<LootableItem>(); var mr = g.GetComponentInChildren<MeshRenderer>(true); var b = mr.bounds;
                float gap = 9f; foreach (var h in Physics.RaycastAll(b.center + Vector3.up * 0.2f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance)) if (!h.collider.transform.IsChildOf(g.transform) && h.collider.GetComponentInParent<CharacterController>() == null) { gap = b.min.y - h.point.y; break; }
                Check($"a dropped card lies flat on the floor (id {li.ItemId}, size {b.size:0.000}, gap to the floor {gap * 1000f:0} mm, text '{li.GetLootDisplayName()}')", li.ItemId == Keycard.Id && b.size.y < 0.03f && gap > -0.004f && gap < 0.012f);
            })));
            s.Add(("step away", () => { var fps = Refs.Fps; var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false; fps.transform.position = Armory.Root.TransformPoint(new Vector3(3.3f, 0.1f, -1.2f)); if (cc != null) cc.enabled = true; })); Wait(s, 1);
            for (int i = 0; i < 3; i++)
            {
                int ii = i; s.Add(("aim card", () => { var g = _drops.FirstOrDefault(d => d != null); if (g == null || QualTest._cam == null) return; ShowItems(); var c = g.GetComponentInChildren<MeshRenderer>(true).bounds.center; var o = new[] { new Vector3(0.10f, 0.22f, -0.20f), new Vector3(0f, 0.36f, -0.02f), new Vector3(-0.7f, 1.6f, -0.9f) }[ii]; QualTest._cam.transform.position = c + o; QualTest._cam.transform.rotation = Quaternion.LookRotation(-o); QualTest._cam.GetComponent<Camera>().fieldOfView = ii < 2 ? 42f : 70f; var fl = QualTest._cam.GetComponentInChildren<Light>(); fl.transform.localPosition = ii < 2 ? new Vector3(0f, 0.12f, -0.5f) : new Vector3(0.1f, -0.1f, 0f); fl.transform.LookAt(c); fl.intensity = ii < 2 ? 1.2f : 5f; }));
                s.Add(("settle", () => ShowItems())); s.Add(("take", () => QualTest.Shot("key_card_" + new[] { "near", "top", "standing" }[ii])));
            }
            s.Add(("pick", () => Try("pick", () => { var g = _drops.FirstOrDefault(d => d != null); int h = Keycard.Held(); g?.GetComponentInChildren<LootableItem>().Interact(Refs.Interactions); Check($"the dropped card can be picked up again ({h} -> {Keycard.Held()})", Keycard.Held() == h + 1); }))); 
            s.Add(("furniture", () => Try("furniture", () =>
            {
                // 家具が奥・横・正面の壁や床に埋まっていないか（保管庫が壁に 43 cm 埋まり、背板が壁の色に見えていた）
                var bad = new List<string>(); int n = 0;
                for (int i = 0; i < Armory.Root.childCount; i++)
                {
                    var c = Armory.Root.GetChild(i); if (!new[] { "gun_wall", "gun_counter", "gun_bench", "ammo_rack", "gun_safe", "gear_case", "ammo_spill" }.Any(k => c.name == "armory " + k)) continue; n++; var b = Kit.LocalBounds(c.gameObject, Armory.Root);
                    float o = Mathf.Max(Mathf.Max(Mathf.Abs(b.center.x) + b.extents.x - 4.40f, b.max.z - 4.90f), Mathf.Max(0.08f - b.min.z, -0.02f - b.min.y)); if (o > 0.02f) bad.Add($"{c.name} {o * 100f:0} cm {b.min:0.00}..{b.max:0.00}");
                }
                Check($"no furniture sticks into a wall or the floor ({n} pieces, {bad.Count}: {string.Join("; ", bad)})", n >= 8 && bad.Count == 0);
            })));
            s.Add(("drop on rubble", () => Try("drop on rubble", () =>
            {
                SetCards(1); var before = new HashSet<int>(Core.FindAll<LootableItem>().Select(i => i.GetInstanceID())); var fps = Refs.Fps; var cc = fps.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false; fps.transform.position = Armory.Root.TransformPoint(new Vector3(-3.4f, 0.4f, 1.0f)); if (cc != null) cc.enabled = true; Physics.SyncTransforms();
                Refs.Inv.DeleteLoot(Keycard.Id, 1, true); _drops.Clear(); foreach (var i in Core.FindAll<LootableItem>()) if (!before.Contains(i.GetInstanceID())) _drops.Add(i.gameObject);
            }))); Wait(s, 2);
            s.Add(("on rubble", () => Try("on rubble", () =>
            {
                var g = _drops.FirstOrDefault(d => d != null); if (g == null) { Check("a card dropped on the rubble stays in sight", false); return; } var li = g.GetComponentInChildren<LootableItem>(); var p = li.transform.position; string over = "nothing";
                foreach (var h in Physics.RaycastAll(p + Vector3.up * 0.5f, Vector3.down, 0.49f, ~0, QueryTriggerInteraction.Ignore)) if (!h.collider.transform.IsChildOf(g.transform) && !h.collider.transform.IsChildOf(Refs.Fps.transform)) over = h.collider.name;
                Check($"a card dropped on the rubble stays in sight (local {Armory.Root.InverseTransformPoint(p):0.00}, above it {over})", over == "nothing"); li.Interact(Refs.Interactions);
            })));
            s.Add(("take weapon", () => Try("take weapon", () => { var (li, wi) = Armory.Placed[3]; int n = Refs.Inv.WeaponsList.weaponPrefabs.Count; li.Interact(Refs.Interactions); Log($"took '{wi.GetName()}': weapons {n} -> {Refs.Inv.WeaponsList.weaponPrefabs.Count}"); }))); Wait(s, 2);
            // 武器の向きの一覧（全種類、棚に 9 丁ずつ）
            for (int pg = 0; pg < 4; pg++) { int p0 = pg; s.Add(("chart", () => Try("chart", () => Log($"chart {p0}: " + Armory.ChartForTest(p0))))); Wait(s, 1); s.Add(("aim", () => { ShowItems(); var mc = Camera.main; if (mc != null && QualTest._cam != null) QualTest._cam.GetComponent<Camera>().fieldOfView = mc.fieldOfView; Aim(new Vector3(0f, 1.6f, 2.95f), new Vector3(0f, 1.55f, 4.9f)); })); s.Add(("settle", () => ShowItems())); s.Add(("take", () => QualTest.Shot("key_chart_" + p0))); }
            // 拠点へ戻る（場面の読み直し＝本編の本当のロード）。カードが戻るか
            s.Add(("to hub", () => Try("to hub", () => { SetCards(2); Saves?.Save(); foreach (var c in QualTest._hidden) if (c != null) c.enabled = true; if (QualTest._cam != null) Object.Destroy(QualTest._cam); UnityEngine.SceneManagement.SceneManager.LoadScene(Core.HubScene); }))); Wait(s, 16);
            s.Add(("in hub", () => Try("in hub", () => Check($"cards are still there after a real load of the hub (scene {Main.CurrentScene}, held {Keycard.Held()}, files with the card {FilesWithCard()})", Main.CurrentScene == Core.HubScene && Keycard.Held() == 2 && FilesWithCard() == 0))));
            s.Add(("end", () => { foreach (var c in QualTest._hidden) if (c != null) c.enabled = true; if (QualTest._cam != null) Object.Destroy(QualTest._cam); SetCards(0); }));
            Wait(s, 2); return s;
        }
        static int Count() { int n = 0; foreach (var kv in Refs.Inv.LootItems) if (kv.Key != null && kv.Key.Id == Keycard.Id) n++; return n; }

        static List<(string, Action)> SeedSteps()
        {
            var s = new List<(string, Action)>(); Wait(s, 4);
            s.Add(("start run", () => { try { Type.GetType("FPRarity.EndlessBoss, FPRarity")?.GetField("ForceNormalForTest", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.SetValue(null, true); } catch { } if (Refs.Inv != null && Refs.Inv.DollarsCount < 2000f) Refs.Inv.DollarsCount = 2000f; Core.FindAll<ButtonStartEndlessMode>().FirstOrDefault()?.StartEndlessRun(); }));
            Wait(s, 18); s.Add(("ride up", () => PlayTest.Ride(PlayTest.Start))); Wait(s, 20);
            s.Add(("setup", () => { try { var p = Object.FindObjectOfType<PlayerHealthManager>(); if (p != null) p.invincible = true; } catch { } Floor.NoReseedForTest = true; }));
            int n = int.TryParse(Environment.GetEnvironmentVariable("FP_MALL_STATS"), out var k) ? k : 200; int floors = 0, found = 0, guns = 0, leg = 0, kinds = 0, closed = 0, reach = 0, cut = 0, clean = 0, path = 0, touch = 0; var sets = new HashSet<string>(); var names = new Dictionary<string, int>();
            for (int i = 0; i < n; i++)
            {
                uint seed = (uint)(1000 + i * 7919); s.Add(("rebuild", () => { if (floors >= 3 && found == 0) return; G1Test.PickCard(); PlayTest.Rebuild(seed); })); Wait(s, 3);
                s.Add(("look", () =>
                {
                    if (floors >= 3 && found == 0) return; G1Test.PickCard(); floors++; try
                    {
                        var r = Look(); if (r.Found) found++; if (r.Main_ == 3 && r.Sub == 3) guns++; if (r.Legendary == 6) leg++; if (r.Distinct == 6) kinds++; if (r.Closed) closed++; if (r.Reach) reach++; if (r.InsideCut) cut++; if (r.NoOther) clean++; touch += r.Touching; if (r.Set != "") sets.Add(r.Set);
                        foreach (var (_, wi) in Armory.Placed) names[wi.GetName()] = names.TryGetValue(wi.GetName(), out var c) ? c + 1 : 1; if (Floor.LastReport.StartsWith($"seed {seed}:") && !Floor.LastReport.Contains("NONE")) path++;
                        if (!r.Found || r.Main_ != 3 || r.Sub != 3 || r.Legendary != 6 || !r.Reach || !r.InsideCut || !r.NoOther || r.Touching > 0) Log($"seed {seed}: found {r.Found} main {r.Main_} sub {r.Sub} leg {r.Legendary} reach {r.Reach} cut {r.InsideCut} clean {r.NoOther} touching {r.Touching}");
                    }
                    catch (Exception e) { Log($"seed {seed}: {e}"); }
                }));
            }
            s.Add(("result", () =>
            {
                Floor.NoReseedForTest = false; Log("weapons seen: " + string.Join(", ", names.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value}")));
                Check($"seeds: the armory is on every mall floor, in the middle of the upper gallery ({found}/{floors})", floors == n && found == floors);
                Check($"seeds: always 3 main and 3 sub weapons in the right places ({guns}/{floors})", guns == floors); Check($"seeds: all six are Legendary ({leg}/{floors})", leg == floors); Check($"seeds: no weapon twice in one room ({kinds}/{floors})", kinds == floors);
                Check($"seeds: the weapons change with the seed ({sets.Count} different sets)", sets.Count > floors / 2); Check($"seeds: closed at the start ({closed}/{floors})", closed == floors);
                Check($"seeds: the door can be reached from the start ({reach}/{floors})", reach == floors); Check($"seeds: no way in but the shutter ({cut}/{floors})", cut == floors);
                Check($"seeds: no other room, loot or enemy inside ({clean}/{floors})", clean == floors); Check($"seeds: weapons do not stick into things ({touch})", touch == 0); Check($"seeds: every floor still has a path start->exit ({path}/{floors})", path == floors);
            }));
            Wait(s, 2); return s;
        }
    }
}
