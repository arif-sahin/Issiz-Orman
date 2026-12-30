using System.Collections.Generic;
using IssizOrman.Core;
using IssizOrman.Visuals;
using UnityEngine;
using UnityEngine.AI;

namespace IssizOrman.AI
{
    public enum PackRole { BaitFront, Flanker, OuterStalker }

    /// <summary>
    /// Zero-GC wolf pack coordinator: active living registry, dynamic strike-token budget
    /// (1 normal striker, or 2 when >= 4 surround; Alpha independent), smooth 3.4m-5.0m
    /// flank encirclement, staggered 14m pack alert fan-out, and anti-stacking separation.
    /// </summary>
    public static class WolfPackCoordinator
    {
        private static readonly float[] SlotAngles = { 26f, -115f, 115f, 175f, -68f, 68f };
        private static readonly PackRole[] SlotRoles = { PackRole.BaitFront, PackRole.Flanker, PackRole.Flanker, PackRole.OuterStalker, PackRole.Flanker, PackRole.OuterStalker };
        private static readonly float[] SlotRadii = { 3.55f, 4.10f, 4.10f, 4.65f, 4.35f, 4.90f };

        private const float TokenLeaseTimeout = 3.0f, GlobalAttackStagger = 0.55f, RelayYieldWindow = 0.75f;
        private const float AlertHowlCooldown = 3.0f, CloseMercyDist = 4.0f, AnchorTurnSpeedDeg = 42f;

        private static readonly List<JackalAI> ActiveWolves = new List<JackalAI>(16);
        private static readonly Dictionary<JackalAI, int> AssignedSlots = new Dictionary<JackalAI, int>(16);
        private static readonly HashSet<JackalAI> ActiveStrikers = new HashSet<JackalAI>();
        private static readonly Dictionary<JackalAI, float> TokenGrantTimes = new Dictionary<JackalAI, float>(8);
        private static readonly List<JackalAI> Scratch = new List<JackalAI>(16);

        private static NavMeshPath _reachPath;
        private static float _lastGrantTime = -10f, _lastReleaseTime = -10f, _lastHowlTime = -10f;
        private static JackalAI _lastAttacker;
        private static Transform _cachedPlayer;
        private static CharacterVisualRig _cachedPlayerRig;
        private static Camera _cachedMainCamera;
        private static Vector3 _smoothedAnchorFwd = Vector3.forward;
        private static int _lastAnchorFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ActiveWolves.Clear(); AssignedSlots.Clear(); ActiveStrikers.Clear(); TokenGrantTimes.Clear(); Scratch.Clear();
            _reachPath = null; _lastAttacker = null; _cachedPlayer = null; _cachedPlayerRig = null; _cachedMainCamera = null;
            _lastGrantTime = _lastReleaseTime = _lastHowlTime = -10f; _smoothedAnchorFwd = Vector3.forward; _lastAnchorFrame = -1;
        }

        public static void Register(JackalAI w) { if (w != null && !ActiveWolves.Contains(w)) { ActiveWolves.Add(w); NotifyCombatStateChanged(); } }
        public static void Unregister(JackalAI w) { if (w == null) return; ActiveWolves.Remove(w); AssignedSlots.Remove(w); ReleaseAttackToken(w); if (_lastAttacker == w) _lastAttacker = null; NotifyCombatStateChanged(); }
        public static void ReleaseFlankSlot(JackalAI w) { if (w != null) AssignedSlots.Remove(w); }
        public static bool HasAttackToken(JackalAI w) => w != null && !w.IsDead && (w.IsAlpha || ActiveStrikers.Contains(w));
        public static bool TryClaimPackAlertHowl(bool isAlpha) { if (!isAlpha && Time.time - _lastHowlTime < AlertHowlCooldown) return false; _lastHowlTime = Time.time; return true; }
        public static PackRole GetAssignedRole(JackalAI w) => (w != null && AssignedSlots.TryGetValue(w, out int s) && s >= 0 && s < SlotRoles.Length) ? SlotRoles[s] : PackRole.BaitFront;
        public static float GetRoleRingDistance(JackalAI w, float fallback) => w == null ? Mathf.Clamp(fallback, 3.4f, 5.0f) : (w.IsAlpha ? Mathf.Clamp(fallback, 3.4f, 4.5f) : (AssignedSlots.TryGetValue(w, out int s) && s >= 0 && s < SlotRadii.Length ? SlotRadii[s] : Mathf.Clamp(fallback, 3.4f, 5.0f)));

        public static void NotifyCombatStateChanged()
        {
            bool anyCombat = false, alphaCombat = false;
            for (int i = ActiveWolves.Count - 1; i >= 0; i--)
            {
                JackalAI w = ActiveWolves[i];
                if (w == null) { ActiveWolves.RemoveAt(i); continue; }
                if (w.IsDead || !w.IsInCombat) continue;
                anyCombat = true; if (w.IsAlpha) alphaCombat = true;
            }
            GameManager gm = GameManager.Instance;
            if (gm != null) gm.ReportCombatActivity(anyCombat, alphaCombat);
        }

        public static void AlertNearby(Vector3 origin, float radius, Transform target, JackalAI source = null)
        {
            if (target == null || radius <= 0f) return;
            float rSq = radius * radius; int idx = 0;
            for (int i = ActiveWolves.Count - 1; i >= 0; i--)
            {
                JackalAI w = ActiveWolves[i];
                if (w == null) { ActiveWolves.RemoveAt(i); continue; }
                if (w == source || w.IsDead || w.IsInCombat) continue;
                Vector3 d = w.transform.position - origin; d.y = 0f;
                if (d.sqrMagnitude <= rSq) { w.ReceivePackAlert(target, Mathf.Min(0.62f, 0.18f + idx * 0.14f), (idx & 1) == 0 ? 1f : -1f); idx++; }
            }
            NotifyCombatStateChanged();
        }

        public static void BroadcastAlphaCommandBuff(Vector3 origin, float radius, float duration, float speedMult, Transform target, JackalAI alpha)
        {
            float rSq = radius * radius; int idx = 0;
            for (int i = ActiveWolves.Count - 1; i >= 0; i--)
            {
                JackalAI w = ActiveWolves[i];
                if (w == null) { ActiveWolves.RemoveAt(i); continue; }
                if (w == alpha || w.IsDead) continue;
                Vector3 d = w.transform.position - origin; d.y = 0f;
                if (d.sqrMagnitude <= rSq)
                {
                    if (target != null && !w.IsInCombat) { w.ReceivePackAlert(target, 0.16f + (idx & 3) * 0.10f, (idx & 1) == 0 ? 1f : -1f); idx++; }
                    w.ApplyPackCommandBuff(speedMult, duration);
                }
            }
        }

        public static Vector3 ReserveFlankSlot(JackalAI wolf, Transform player, float preferredDist, bool forceNewSlot = false)
        {
            if (player == null) return wolf != null ? wolf.transform.position : Vector3.zero;
            PruneStale();
            Vector3 fwd = GetSmoothedAnchor(player), wolfPos = wolf != null ? wolf.transform.position : player.position;
            int curSlot = -1; bool hasSlot = wolf != null && AssignedSlots.TryGetValue(wolf, out curSlot);
            if (hasSlot && !forceNewSlot && curSlot >= 0 && curSlot < SlotAngles.Length)
            {
                Vector3 raw = player.position + RotateY(fwd, SlotAngles[curSlot]) * SlotDist(wolf, curSlot, preferredDist);
                if (NavMesh.SamplePosition(raw, out NavMeshHit keepHit, 2.2f, NavMesh.AllAreas) && HorizDist(player.position, keepHit.position) >= 1.8f && IsReachable(wolfPos, keepHit.position))
                    return keepHit.position;
            }
            bool hasBait = false;
            foreach (KeyValuePair<JackalAI, int> kv in AssignedSlots)
                if (kv.Key != null && kv.Key != wolf && !kv.Key.IsDead && kv.Value >= 0 && kv.Value < SlotRoles.Length && SlotRoles[kv.Value] == PackRole.BaitFront) { hasBait = true; break; }
            int bestSlot = -1; float bestScore = float.MaxValue; Vector3 bestPos = player.position;
            for (int s = 0; s < SlotAngles.Length; s++)
            {
                if (forceNewSlot && hasSlot && s == curSlot) continue;
                Vector3 raw = player.position + RotateY(fwd, SlotAngles[s]) * SlotDist(wolf, s, preferredDist);
                if (!NavMesh.SamplePosition(raw, out NavMeshHit hit, 2.2f, NavMesh.AllAreas) || HorizDist(player.position, hit.position) < 1.8f) continue;
                bool taken = false;
                foreach (KeyValuePair<JackalAI, int> kv in AssignedSlots) if (kv.Key != null && kv.Key != wolf && !kv.Key.IsDead && kv.Value == s) { taken = true; break; }
                float score = HorizDist(wolfPos, hit.position) + HorizDist(raw, hit.position) * 2.8f + (taken ? 90f : 0f) + (IsReachable(wolfPos, hit.position) ? 0f : 200f);
                PackRole role = SlotRoles[s];
                if (wolf != null && wolf.IsAlpha) score += role == PackRole.BaitFront ? -2.4f : 0f;
                else if (!hasBait && role == PackRole.BaitFront) score -= 3.2f;
                else if (hasBait && role == PackRole.Flanker) score -= 4.2f;
                else if (hasBait && role == PackRole.BaitFront) score += 4.0f;
                if (forceNewSlot) { Vector3 a = wolfPos - player.position; a.y = 0f; Vector3 b = hit.position - player.position; b.y = 0f; if (a.sqrMagnitude > 0.01f && b.sqrMagnitude > 0.01f) score += Vector3.Dot(a.normalized, b.normalized) * 5.0f; }
                if (score < bestScore) { bestScore = score; bestSlot = s; bestPos = hit.position; }
            }
            if (bestSlot >= 0 && wolf != null) { AssignedSlots[wolf] = bestSlot; return bestPos; }
            Vector3 fb = wolfPos - player.position; fb.y = 0f;
            Vector3 cand = player.position + (fb.sqrMagnitude > 0.01f ? fb.normalized : -fwd) * Mathf.Clamp(preferredDist, 3.0f, 4.4f);
            return NavMesh.SamplePosition(cand, out NavMeshHit fbHit, 3.0f, NavMesh.AllAreas) ? fbHit.position : player.position;
        }

        public static Vector3 GetStrafeSlotPosition(JackalAI wolf, Transform player, float preferredDist, float angleOffsetDeg)
        {
            if (player == null) return wolf != null ? wolf.transform.position : Vector3.zero;
            if (wolf == null || !AssignedSlots.TryGetValue(wolf, out int slot) || slot < 0 || slot >= SlotAngles.Length) return ReserveFlankSlot(wolf, player, preferredDist);
            Vector3 cand = player.position + RotateY(GetSmoothedAnchor(player), SlotAngles[slot] + angleOffsetDeg) * SlotDist(wolf, slot, preferredDist);
            if (NavMesh.SamplePosition(cand, out NavMeshHit hit, 2.2f, NavMesh.AllAreas) && IsReachable(wolf.transform.position, hit.position)) return hit.position;
            return ReserveFlankSlot(wolf, player, preferredDist, forceNewSlot: true);
        }

        public static bool TryAcquireAttackToken(JackalAI wolf, Transform player = null)
        {
            if (wolf == null || wolf.IsDead) return false;
            if (wolf.IsAlpha) return true;
            PruneStale(); float now = Time.time;
            if (ActiveStrikers.Contains(wolf)) { TokenGrantTimes[wolf] = now; return true; }
            int activeNormals = 0; bool hasReadyMate = false;
            for (int i = ActiveWolves.Count - 1; i >= 0; i--)
            {
                JackalAI w = ActiveWolves[i];
                if (w == null) { ActiveWolves.RemoveAt(i); continue; }
                if (w.IsDead || w.IsAlpha || !w.IsInCombat) continue;
                float dist = player != null ? HorizDist(w.transform.position, player.position) : 0f;
                if (dist <= 18f) activeNormals++;
                if (w != wolf && !ActiveStrikers.Contains(w) && dist <= 5.8f) hasReadyMate = true;
            }
            if (ActiveStrikers.Count >= (activeNormals >= 4 ? 2 : 1) || now - _lastGrantTime < GlobalAttackStagger) return false;
            if (ActiveStrikers.Count > 0 && now - _lastReleaseTime < GlobalAttackStagger * 0.65f) return false;
            if (wolf == _lastAttacker && hasReadyMate && now - _lastReleaseTime < RelayYieldWindow) return false;
            if (!IsWithinCameraMercyView(wolf, player)) return false;
            ActiveStrikers.Add(wolf); TokenGrantTimes[wolf] = now; _lastGrantTime = now; return true;
        }

        public static void ReleaseAttackToken(JackalAI wolf)
        {
            if (wolf == null) return;
            if (ActiveStrikers.Remove(wolf)) { _lastReleaseTime = Time.time; _lastAttacker = wolf; }
            TokenGrantTimes.Remove(wolf);
        }

        public static bool IsWithinCameraMercyView(JackalAI wolf, Transform player)
        {
            if (wolf == null) return false;
            if (player != null && HorizDist(wolf.transform.position, player.position) <= CloseMercyDist) return true;
            if (_cachedMainCamera == null) _cachedMainCamera = Camera.main;
            if (_cachedMainCamera == null) return true;
            Vector3 vp = _cachedMainCamera.WorldToViewportPoint(wolf.transform.position + Vector3.up * 0.7f);
            return vp.z > 0.2f && vp.x >= -0.04f && vp.x <= 1.04f && vp.y >= -0.04f && vp.y <= 1.04f;
        }

        public static Vector3 ComputeSeparationOffset(JackalAI self, float desiredSpacing = 1.9f)
        {
            if (self == null || desiredSpacing <= 0.01f) return Vector3.zero;
            Vector3 push = Vector3.zero, selfPos = self.transform.position; float sq = desiredSpacing * desiredSpacing;
            for (int i = ActiveWolves.Count - 1; i >= 0; i--)
            {
                JackalAI other = ActiveWolves[i];
                if (other == null || other == self || other.IsDead) continue;
                Vector3 d = selfPos - other.transform.position; d.y = 0f;
                if (d.sqrMagnitude < sq) { float dist = Mathf.Sqrt(d.sqrMagnitude); push += (dist > 0.001f ? d / dist : Vector3.right) * ((1f - dist / desiredSpacing) * desiredSpacing * 0.72f); }
            }
            return Vector3.ClampMagnitude(push, desiredSpacing);
        }

        public static Vector3 GetPlayerFacing(Transform player)
        {
            if (player == null) return Vector3.forward;
            if (_cachedPlayer != player) { _cachedPlayer = player; _cachedPlayerRig = player.GetComponentInChildren<CharacterVisualRig>(); }
            Vector3 f = _cachedPlayerRig != null ? _cachedPlayerRig.CurrentFacingWorld : player.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) { f = player.forward; f.y = 0f; }
            return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
        }

        private static Vector3 GetSmoothedAnchor(Transform player)
        {
            Vector3 raw = GetPlayerFacing(player);
            if (_lastAnchorFrame < 0) { _lastAnchorFrame = Time.frameCount; _smoothedAnchorFwd = raw; }
            else if (_lastAnchorFrame != Time.frameCount)
            {
                _lastAnchorFrame = Time.frameCount;
                _smoothedAnchorFwd = Vector3.RotateTowards(_smoothedAnchorFwd, raw, AnchorTurnSpeedDeg * Mathf.Deg2Rad * Mathf.Min(Time.deltaTime, 0.1f), 0f);
                _smoothedAnchorFwd.y = 0f; _smoothedAnchorFwd = _smoothedAnchorFwd.sqrMagnitude > 0.001f ? _smoothedAnchorFwd.normalized : raw;
            }
            return _smoothedAnchorFwd;
        }

        private static float SlotDist(JackalAI w, int slot, float pref) => (w != null && w.IsAlpha) ? Mathf.Clamp(pref, 3.4f, 4.6f) : (pref > 0.1f ? Mathf.Clamp(Mathf.Lerp(SlotRadii[slot], pref, 0.3f), 3.4f, 5.0f) : SlotRadii[slot]);
        private static bool IsReachable(Vector3 from, Vector3 to) { if (_reachPath == null) _reachPath = new NavMeshPath(); return NavMesh.SamplePosition(from, out NavMeshHit sHit, 1.5f, NavMesh.AllAreas) && NavMesh.CalculatePath(sHit.position, to, NavMesh.AllAreas, _reachPath) && _reachPath.status == NavMeshPathStatus.PathComplete; }
        private static void PruneStale()
        {
            Scratch.Clear(); foreach (KeyValuePair<JackalAI, int> kv in AssignedSlots) if (kv.Key == null || kv.Key.IsDead) Scratch.Add(kv.Key);
            for (int i = 0; i < Scratch.Count; i++) AssignedSlots.Remove(Scratch[i]);
            Scratch.Clear(); float now = Time.time;
            foreach (JackalAI s in ActiveStrikers) if (s == null || s.IsDead || (TokenGrantTimes.TryGetValue(s, out float t) && now - t > TokenLeaseTimeout)) Scratch.Add(s);
            for (int i = 0; i < Scratch.Count; i++) ReleaseAttackToken(Scratch[i]);
        }
        private static Vector3 RotateY(Vector3 f, float deg) { float r = deg * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r); return new Vector3(f.x * c + f.z * s, 0f, -f.x * s + f.z * c); }
        private static float HorizDist(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }
    }
}
