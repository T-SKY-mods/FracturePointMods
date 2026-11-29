using System;
using System.Collections.Generic;
using System.Linq;
using FPModOption;
using Il2Cpp;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace FPSurvival
{
    // ボットの投げるグレネード：見た目と爆発はゲームのグレネードから借り、ダメージはボット戦の側で計算する（ゲームのグレネードの処理は使わない）
    public static class BotGrenades
    {
        public const float Fuse = 3.0f, KillRadius = 2.5f, Radius = 7f, MaxDamage = 130f, MinDamage = 12f;

        sealed class Live
        {
            public Bot Owner; public GameObject Go;
            public Vector3 From, To; public float ReleasedAt, Flight;
        }
        static readonly List<Live> _live = new();
        static Grenade _tpl;
        static bool _searched;
        public static int Thrown, Exploded, BoomSounds;
        static readonly List<AudioClip> _boom = new();

        public static void Clear()
        {
            foreach (var g in _live) if (g.Go != null) Object.Destroy(g.Go);
            _live.Clear();
            _tpl = null; _searched = false; _boom.Clear();
        }

        public static void Prewarm() => Template();   // 試合の準備中に探しておく（初めて投げた時に固まっていた）
        static Grenade Template()
        {
            if (_tpl != null || _searched) return _tpl;
            _searched = true;
            try
            {
                Grenade best = null;
                var datas = new List<GrenadeData>();
                try { var own = Refs.Inv?.GrenadeData; if (own != null) datas.Add(own); } catch { }
                foreach (var d0 in Resources.FindObjectsOfTypeAll<GrenadeData>()) datas.Add(d0);
                foreach (var data in datas)
                {
                    if (data?.Grenades == null) continue;
                    foreach (var item in data.Grenades)
                    {
                        var g = item?.Prefab != null ? item.Prefab.GetComponent<Grenade>() : null;
                        if (g == null || g.Explosion == null) continue;
                        BotMatch.Log($"grenade template candidate {item.Prefab.name} type {g.type} kill {g.killDistance:0.0} radius {g.explosionRadius:0.0}");
                        // 時限式の破片グレネードを選ぶ（いちばん殺傷距離が長いもの）
                        if (g.type == Grenade.ExplosiveType.Timer && (best == null || g.killDistance > best.killDistance)) best = g;
                    }
                }
                if (best == null)
                    foreach (var g in Resources.FindObjectsOfTypeAll<Grenade>())
                        if (g != null && g.Explosion != null && g.type == Grenade.ExplosiveType.Timer && (best == null || g.killDistance > best.killDistance)) best = g;
                _tpl = best;
                BotMatch.Log("grenade template: " + (best != null ? best.gameObject.name : "none"));
                // 爆発の音：ゲームのグレネードの音の部品（AudioPrefab・爆発）から音を取り出し、こちらの音源で鳴らす（部品をそのまま出しても鳴らなかった）
                if (best != null)
                    foreach (var src in new[] { best.AudioPrefab, best.Explosion, best.gameObject })
                    {
                        if (src == null) continue;
                        foreach (var a in src.GetComponentsInChildren<AudioSource>(true)) if (a != null && a.clip != null && !_boom.Contains(a.clip)) _boom.Add(a.clip);
                    }
                _boom.RemoveAll(c => System.Text.RegularExpressions.Regex.IsMatch(c.name, "(?i)fuse|pin|throw|bounce|hit|impact|tick"));   // 爆発以外の音（導火線など）は除く
                if (_boom.Count == 0)
                    foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>())
                        if (c != null && System.Text.RegularExpressions.Regex.IsMatch(c.name, "(?i)grenade.*expl|explo.*grenade|^explosion")) _boom.Add(c);
                BotMatch.Log($"grenade sounds: {string.Join(", ", _boom.Select(c => c.name))}");
            }
            catch (Exception e) { BotMatch.Log("grenade template failed: " + e.Message); }
            return _tpl;
        }

        // 手から離れる（投げるアニメーションの途中で呼ぶ）
        public static bool Release(Bot owner, Vector3 from, Vector3 to)
        {
            var tpl = Template();
            if (tpl == null) return false;
            GameObject go = null;
            try
            {
                // 動く前に部品を外すため、止めた親の下で作る
                var holder = new GameObject("FPSurvival grenade holder");
                holder.SetActive(false);
                go = Object.Instantiate(tpl.gameObject, holder.transform);
                foreach (var c in go.GetComponentsInChildren<Grenade>(true)) Object.DestroyImmediate(c);
                foreach (var c in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(c);
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                foreach (var c in go.GetComponentsInChildren<Light>(true)) c.enabled = false;
                go.name = "FPSurvival bot grenade";
                go.transform.SetParent(null, false);
                go.transform.position = from;
                Object.Destroy(holder);
                go.SetActive(true);
            }
            catch (Exception e) { BotMatch.Log("grenade spawn failed: " + e.Message); if (go != null) Object.Destroy(go); return false; }
            float d = Vector3.Distance(from, to);
            _live.Add(new Live { Owner = owner, Go = go, From = from, To = to, ReleasedAt = Time.time, Flight = Mathf.Clamp(d / 13f, 0.5f, 1.5f) });
            Thrown++;
            return true;
        }

        public static void Tick()
        {
            for (int i = _live.Count - 1; i >= 0; i--)
            {
                var g = _live[i];
                float t = Time.time - g.ReleasedAt;
                if (g.Go != null)
                {
                    float k = Mathf.Clamp01(t / g.Flight);
                    float arc = Mathf.Max(1.2f, Vector3.Distance(g.From, g.To) * 0.22f);
                    var p = Vector3.Lerp(g.From, g.To + Vector3.up * 0.08f, k) + Vector3.up * (4f * arc * k * (1f - k));
                    g.Go.transform.position = p;
                    if (k < 1f) g.Go.transform.Rotate(new Vector3(1f, 0.3f, 0f) * (720f * Time.deltaTime), Space.Self);
                }
                if (t < Fuse) continue;
                _live.RemoveAt(i);
                Explode(g);
            }
        }

        static void Explode(Live g)
        {
            var at = g.To + Vector3.up * 0.15f;
            if (g.Go != null) Object.Destroy(g.Go);
            Exploded++;
            var tpl = Template();
            try
            {
                if (tpl != null && tpl.Explosion != null) Object.Destroy(Object.Instantiate(tpl.Explosion, at, Quaternion.identity), 10f);
                if (_boom.Count > 0)
                {
                    var sgo = new GameObject("FPSurvival grenade sound");
                    sgo.transform.position = at;
                    var a = Il2CppCoop.CoopAudio.CreateSfxSource(sgo);
                    a.playOnAwake = false; a.spatialBlend = 1f; a.dopplerLevel = 0f;
                    a.rolloffMode = AudioRolloffMode.Logarithmic; a.minDistance = 10f; a.maxDistance = 220f;
                    a.PlayOneShot(_boom[UnityEngine.Random.Range(0, _boom.Count)], 1f);
                    Object.Destroy(sgo, 8f);
                    BoomSounds++;
                }
                else if (tpl != null && tpl.AudioPrefab != null) Object.Destroy(Object.Instantiate(tpl.AudioPrefab, at, Quaternion.identity), 10f);
            }
            catch (Exception e) { Core.LogOnce("botgrenadefx", "[bots] grenade fx failed: " + e.Message); }
            if (BotMatch.Now != BotMatch.State.Live || g.Owner == null) return;
            // 相手チームだけに当たる（チームデスマッチなので味方には当たらない）
            foreach (var (t, chest) in BotMatch.EnemiesOf(g.Owner.Team))
            {
                float d = Vector3.Distance(at, chest);
                if (d > Radius || !BotMatch.Clear(at + Vector3.up * 0.3f, chest)) continue;
                float dmg = d <= KillRadius ? MaxDamage : Mathf.Lerp(MaxDamage * 0.6f, MinDamage, (d - KillRadius) / (Radius - KillRadius));
                BotMatch.Hit(g.Owner, t, dmg, false);
            }
        }

        public static int LiveCountForTest => _live.Count;
        public static Vector3? FirstLandingForTest => _live.Count > 0 ? _live[0].To : null;
    }
}
