using System;
using System.Collections.Generic;
using UnityEngine;

namespace FPMall
{
    // Item spawn points, after the room is built (colliders exist):
    //   1) points on the floor may move onto a nearby counter, table or shelf (flat top 0.55-1.45 m high, free space above)
    //      so items lie where people left them, not in the middle of the floor;
    //   2) points floating in the air drop onto the surface below.
    //   Placement only. The game still decides what spawns (no balance change).
    public static class LootPlace
    {
        public static int ToFurniture, Settled, OnFloor, OffJunk;

        static bool Free(Vector3 p, Transform self)
        {
            foreach (var c in Physics.OverlapSphere(p, 0.09f, ~0, QueryTriggerInteraction.Ignore))
            { if (self != null && c.transform.IsChildOf(self)) continue; if (c.GetComponentInParent<CharacterController>() != null) continue; return false; }
            return true;
        }

        // Surfaces nobody puts things on: rubble, trash, bags, tents, boats, mannequins, scaffolds (sweep loot audit 1)
        static readonly string[] JunkWords = { "rubble", "debris", "trash", "garbage", "bag", "tent", "cement", "bin", "kayak", "mannequin", "scaffold", "escalator", "can", "pile", "ceiling", "cable", "duct", "tyre", "rock", "planter", "fountain", "plant" };
        static bool Junk(Collider c)
        {
            int up = 0;   // the collider and its 2 parents only, never a room or set name (room names like Works_ScaffoldVoid must not count)
            for (var t = c.transform; t != null && up < 3; t = t.parent, up++)
            {
                var n = t.name.ToLowerInvariant();
                if (RoomName(t.name)) break;
                foreach (var w in JunkWords) if (n.Contains(w)) return true;
            }
            return false;
        }
        // Finds the surface under p (from 0.3 m above). Returns false if nothing within 3 m.
        static readonly string[] RoomPrefixes = { "Works_", "Mall_", "Shop_", "Back_", "Atrium_", "Start_", "Border_", "set:", "unit:", "v:" };
        static bool RoomName(string n) { foreach (var p in RoomPrefixes) if (n.StartsWith(p)) return true; return false; }
        public static bool Below(Vector3 p, Transform self, out RaycastHit hit)
        {
            hit = default; float best = 99f; bool any = false;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 0.3f, Vector3.down, 3.3f, ~0, QueryTriggerInteraction.Ignore))
            { if (self != null && h.transform.IsChildOf(self)) continue; if (h.distance < best) { best = h.distance; hit = h; any = true; } }
            return any;
        }

        public static void Place(Transform t, System.Random rng, float floorY, double toFurniture = 0.6)
        {
            var p = t.position;
            if (!Below(p, t, out var h)) return;
            float gap = p.y - h.point.y;
            bool floor = h.point.y - floorY < 0.25f;
            // On a rubble pile or a trash heap (surface review s2: loot on rubble 3/3) → a table if one is near, else clean floor
            // 点のすぐ下の面がごみ・瓦礫か（上に下がった物・足場は関係ない：audit で木箱の上の点が床へ移されていた）
            bool onJunk = h.point.y - floorY > 0.04f && Junk(h.collider);
            if (onJunk) floor = true;
            if (floor && (onJunk || rng.NextDouble() < toFurniture))
            {
                // Search rings around the point for a flat furniture top
                for (float d = 0.6f; d <= 7.21f; d += 0.6f)
                {
                    int n = 12; float a0 = (float)rng.NextDouble() * 360f;
                    for (int a = 0; a < n; a++)
                    {
                        var q = p + Quaternion.Euler(0f, a0 + a * 360f / n, 0f) * Vector3.forward * d;
                        q.y = floorY + 1.6f;
                        if (!Physics.Raycast(q, Vector3.down, out var s, 1.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        float hy = s.point.y - floorY;
                        if (hy < 0.3f || hy > 1.55f || s.normal.y < 0.92f || Junk(s.collider)) continue;
                        var top = s.point + Vector3.up * 0.03f;
                        if (!Free(top + Vector3.up * 0.1f, t)) continue;
                        // Must be reachable: no wall between the old floor point and the top
                        if (Physics.Linecast(new Vector3(p.x, floorY + 1.0f, p.z), new Vector3(top.x, floorY + 1.0f, top.z), out var w, ~0, QueryTriggerInteraction.Ignore) && w.point.y - floorY > hy + 0.3f) continue;
                        t.position = top; ToFurniture++; return;
                    }
                }
            }
            if (onJunk)
                for (float d = 0.8f; d <= 3.21f; d += 0.8f)
                    for (int a = 0; a < 12; a++)
                    {
                        var q = p + Quaternion.Euler(0f, a * 30f, 0f) * Vector3.forward * d; q.y = floorY + 1.8f;
                        if (!Physics.Raycast(q, Vector3.down, out var s, 2.0f, ~0, QueryTriggerInteraction.Ignore) || s.point.y - floorY > 0.08f || s.normal.y < 0.9f) continue;
                        if (!Free(s.point + Vector3.up * 0.15f, t)) continue;
                        t.position = s.point + Vector3.up * 0.03f; OffJunk++; return;
                    }
            if (gap > 0.12f) { t.position = h.point + Vector3.up * 0.03f; Settled++; return; }
            if (floor) OnFloor++;
        }

        public static void PlaceAll(Transform room, uint seed)
        {
            var rng = new System.Random((int)(seed ^ (uint)room.name.GetHashCode()));
            float fy = room.position.y;
            var pts = new List<Transform>();
            foreach (var t in room.GetComponentsInChildren<Transform>(false)) if (t.name.StartsWith("FPMall loot") && !t.name.StartsWith(LootLayout.LootName)) pts.Add(t);   // 固定配置の点は動かさない
            // 床の真ん中には置かない：机・棚・台の上へ（PLACEMENT_REQUEST 2-4、店は 2026-12-05 の指示）
            foreach (var t in pts) try { Place(t, rng, fy, 1.0); } catch (Exception e) { Main.Log("loot place: " + e.Message); }
        }
    }
}
