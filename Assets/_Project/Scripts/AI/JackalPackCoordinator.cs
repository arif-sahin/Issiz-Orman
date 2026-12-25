using System.Collections.Generic;
using IssizOrman.Core;
using IssizOrman.Visuals;
using UnityEngine;
using UnityEngine.AI;

namespace IssizOrman.AI
{
    public enum PackRole
    {
        BaitFront,
        Flanker,
        OuterStalker
    }

    /// <summary>
    /// Coordinates wolf/jackal pack alerts, player-facing-relative Bait/Flank/OuterStalker NavMesh slots,
    /// staggered attack token budgeting with off-screen mercy, single-leader alert howls,
    /// Alpha command buffs, anti-stacking separation, and adaptive combat music reporting.
    /// </summary>
    public static class JackalPackCoordinator
    {
        private readonly struct SlotDescriptor
        {
            public readonly float RelativeAngleDeg;
            public readonly PackRole Role;
            public readonly float RingDistance;

            public SlotDescriptor(float relativeAngleDeg, PackRole role, float ringDistance)
            {
                RelativeAngleDeg = relativeAngleDeg;
                Role = role;
                RingDistance = ringDistance;
            }
        }

        // Player-facing-relative sectors (0 deg = directly in front of Alp's facing):
        // Slot 0/3: Front Bait pressure (+/- 24..34 deg, 3.6-3.7m)
        // Slot 1/2: Side/Rear Flankers (+/- 125..135 deg, 4.2-4.3m)
        // Slot 4/5: Outer Stalkers (rear/wide surround, 5.0-5.3m)
        private static readonly SlotDescriptor[] Slots =
        {
            new SlotDescriptor(24f, PackRole.BaitFront, 3.6f),
            new SlotDescriptor(-130f, PackRole.Flanker, 4.25f),
            new SlotDescriptor(130f, PackRole.Flanker, 4.25f),
            new SlotDescriptor(-32f, PackRole.BaitFront, 3.75f),
            new SlotDescriptor(165f, PackRole.OuterStalker, 5.15f),
            new SlotDescriptor(-92f, PackRole.OuterStalker, 5.05f)
        };

        private const int MaxNormalSimultaneousAttackers = 2;
        private const float TokenLeaseTimeoutSeconds = 3.2f;
        private const float GlobalAttackStaggerSeconds = 0.45f;
        private const float PackAlertHowlCooldownSeconds = 3.0f;
        private const float OffScreenMercyCloseOverrideDist = 3.8f;

        private static readonly List<JackalAI> ActiveJackals = new List<JackalAI>();
        private static readonly Dictionary<JackalAI, int> AssignedSlots = new Dictionary<JackalAI, int>();
        private static readonly HashSet<JackalAI> ActiveNormalAttackers = new HashSet<JackalAI>();
        private static readonly Dictionary<JackalAI, float> TokenGrantTimes = new Dictionary<JackalAI, float>();
        private static readonly List<JackalAI> CleanupScratch = new List<JackalAI>();
        private static NavMeshPath _reachabilityPath;

        private static float _lastTokenGrantTime = -10f;
        private static float _lastTokenReleaseTime = -10f;
        private static float _lastPackAlertHowlTime = -10f;

        private static Transform _cachedPlayerTransform;
        private static CharacterVisualRig _cachedPlayerRig;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ActiveJackals.Clear();
            AssignedSlots.Clear();
            ActiveNormalAttackers.Clear();
            TokenGrantTimes.Clear();
            CleanupScratch.Clear();
            _reachabilityPath = null;
            _lastTokenGrantTime = -10f;
            _lastTokenReleaseTime = -10f;
            _lastPackAlertHowlTime = -10f;
            _cachedPlayerTransform = null;
            _cachedPlayerRig = null;
        }

        public static void Register(JackalAI jackal)
        {
            if (jackal != null && !ActiveJackals.Contains(jackal))
            {
                ActiveJackals.Add(jackal);
                RefreshCombatActivity();
            }
        }

        public static void Unregister(JackalAI jackal)
        {
            if (jackal == null)
            {
                return;
            }

            ActiveJackals.Remove(jackal);
            AssignedSlots.Remove(jackal);
            ReleaseAttackToken(jackal);
            RefreshCombatActivity();
        }

        public static void NotifyCombatStateChanged()
        {
            RefreshCombatActivity();
        }

        /// <summary>
        /// Single-leader alert howl lock so a pack ambush produces one clear leader howl
        /// while packmates respond with staggered low growls instead of overlapping howl spam.
        /// </summary>
        public static bool TryClaimPackAlertHowl(bool isAlpha)
        {
            if (isAlpha)
            {
                _lastPackAlertHowlTime = Time.time;
                return true;
            }

            if (Time.time - _lastPackAlertHowlTime < PackAlertHowlCooldownSeconds)
            {
                return false;
            }

            _lastPackAlertHowlTime = Time.time;
            return true;
        }

        public static void AlertNearby(Vector3 origin, float radius, Transform target)
        {
            AlertNearby(origin, radius, target, null);
        }

        public static void AlertNearby(Vector3 origin, float radius, Transform target, JackalAI source)
        {
            if (target == null || radius <= 0f)
            {
                return;
            }

            float radiusSq = radius * radius;

            for (int i = ActiveJackals.Count - 1; i >= 0; i--)
            {
                JackalAI jackal = ActiveJackals[i];
                if (jackal == null)
                {
                    ActiveJackals.RemoveAt(i);
                    continue;
                }

                if (jackal == source || jackal.IsDead)
                {
                    continue;
                }

                Vector3 delta = jackal.transform.position - origin;
                delta.y = 0f;
                if (delta.sqrMagnitude <= radiusSq)
                {
                    jackal.ReceivePackAlert(target);
                }
            }

            RefreshCombatActivity();
        }

        /// <summary>
        /// Broadcasts Alpha Boss's command howl across nearby packmates, granting a temporary
        /// speed & flanking coordination buff and alerting any nearby dormant wolves.
        /// </summary>
        public static void BroadcastAlphaCommandBuff(
            Vector3 origin,
            float radius,
            float duration,
            float speedMultiplier,
            Transform target,
            JackalAI alphaSource)
        {
            float radiusSq = radius * radius;
            for (int i = ActiveJackals.Count - 1; i >= 0; i--)
            {
                JackalAI jackal = ActiveJackals[i];
                if (jackal == null)
                {
                    ActiveJackals.RemoveAt(i);
                    continue;
                }

                if (jackal == alphaSource || jackal.IsDead)
                {
                    continue;
                }

                Vector3 delta = jackal.transform.position - origin;
                delta.y = 0f;
                if (delta.sqrMagnitude <= radiusSq)
                {
                    if (target != null && !jackal.IsInCombat)
                    {
                        jackal.ReceivePackAlert(target);
                    }

                    jackal.ApplyPackCommandBuff(speedMultiplier, duration);
                }
            }
        }

        public static PackRole GetAssignedRole(JackalAI jackal)
        {
            if (jackal != null && AssignedSlots.TryGetValue(jackal, out int slot) && slot >= 0 && slot < Slots.Length)
            {
                return Slots[slot].Role;
            }

            return PackRole.BaitFront;
        }

        public static float GetRoleRingDistance(JackalAI jackal, float fallbackDist)
        {
            if (jackal == null)
            {
                return Mathf.Clamp(fallbackDist, 3.5f, 5.5f);
            }

            if (jackal.IsAlpha)
            {
                return Mathf.Clamp(fallbackDist, 3.4f, 4.4f);
            }

            if (AssignedSlots.TryGetValue(jackal, out int slot) && slot >= 0 && slot < Slots.Length)
            {
                return Mathf.Clamp(Slots[slot].RingDistance, 3.5f, 5.5f);
            }

            return Mathf.Clamp(fallbackDist, 3.5f, 5.5f);
        }

        /// <summary>
        /// Reserves a distinct, NavMesh-reachable Bait / Flanker / OuterStalker slot computed
        /// relative to Alp's current facing direction. Validates NavMeshPath reachability.
        /// </summary>
        public static Vector3 ReserveFlankSlot(
            JackalAI jackal,
            Transform player,
            float preferredDist,
            bool forceNewSlot = false)
        {
            if (player == null)
            {
                return jackal != null ? jackal.transform.position : Vector3.zero;
            }

            PruneStaleEntries();

            Vector3 playerForward = GetPlayerForward(player);
            Vector3 wolfPos = jackal != null ? jackal.transform.position : player.position;
            int currentSlot = -1;
            bool hasCurrentSlot = jackal != null && AssignedSlots.TryGetValue(jackal, out currentSlot);

            if (hasCurrentSlot && !forceNewSlot && currentSlot >= 0 && currentSlot < Slots.Length)
            {
                float slotDist = ResolveSlotDistance(jackal, currentSlot, preferredDist);
                if (TrySampleSlotPosition(player.position, playerForward, currentSlot, slotDist, out Vector3 existingPos) &&
                    IsReachableOnNavMesh(wolfPos, existingPos))
                {
                    return existingPos;
                }
            }

            bool hasActiveBait = IsRoleOccupiedByOther(PackRole.BaitFront, jackal);

            int bestSlot = -1;
            float bestScore = float.MaxValue;
            Vector3 bestPos = player.position;

            for (int slot = 0; slot < Slots.Length; slot++)
            {
                if (forceNewSlot && hasCurrentSlot && slot == currentSlot)
                {
                    continue;
                }

                float slotDist = ResolveSlotDistance(jackal, slot, preferredDist);
                if (!TrySampleSlotPosition(player.position, playerForward, slot, slotDist, out Vector3 sampledPos))
                {
                    continue;
                }

                bool occupied = IsSlotOccupiedByOther(slot, jackal);
                bool reachable = IsReachableOnNavMesh(wolfPos, sampledPos);

                Vector3 idealPos = ComputeRawSlotPosition(player.position, playerForward, slot, slotDist);
                float sampleDrift = HorizontalDistance(idealPos, sampledPos);
                float travelDist = HorizontalDistance(wolfPos, sampledPos);

                float score = travelDist + sampleDrift * 3.0f;
                if (!reachable)
                {
                    score += 200f;
                }

                if (occupied)
                {
                    score += 85f;
                }

                // Encourage natural Bait + Flank pack balance:
                // If nobody is pressuring the front, favor BaitFront; once front pressure exists,
                // strongly reward Flanker slots so the second wolf encircles Alp's sides/back!
                PackRole role = Slots[slot].Role;
                if (jackal != null && jackal.IsAlpha)
                {
                    if (role == PackRole.BaitFront)
                    {
                        score -= 2.5f;
                    }
                }
                else if (!hasActiveBait && role == PackRole.BaitFront)
                {
                    score -= 3.2f;
                }
                else if (hasActiveBait && role == PackRole.Flanker)
                {
                    score -= 3.8f;
                }
                else if (hasActiveBait && role == PackRole.BaitFront)
                {
                    score += 3.5f;
                }

                if (forceNewSlot)
                {
                    Vector3 fromPlayerToWolf = wolfPos - player.position;
                    fromPlayerToWolf.y = 0f;
                    Vector3 fromPlayerToSlot = sampledPos - player.position;
                    fromPlayerToSlot.y = 0f;
                    if (fromPlayerToWolf.sqrMagnitude > 0.01f && fromPlayerToSlot.sqrMagnitude > 0.01f)
                    {
                        float dot = Vector3.Dot(fromPlayerToWolf.normalized, fromPlayerToSlot.normalized);
                        score += dot * 4.5f;
                    }
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    bestSlot = slot;
                    bestPos = sampledPos;
                }
            }

            if (bestSlot >= 0 && jackal != null)
            {
                AssignedSlots[jackal] = bestSlot;
                return bestPos;
            }

            // Fallback: pick a reachable point near the player on NavMesh.
            Vector3 fallbackDir = wolfPos - player.position;
            fallbackDir.y = 0f;
            if (fallbackDir.sqrMagnitude < 0.01f)
            {
                fallbackDir = -playerForward;
            }

            Vector3 fallbackCandidate = player.position + fallbackDir.normalized * Mathf.Clamp(preferredDist, 2.4f, 4.2f);
            if (NavMesh.SamplePosition(fallbackCandidate, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
            {
                return hit.position;
            }

            return player.position;
        }

        /// <summary>
        /// Computes an orbiting stalk destination around the wolf's reserved player-relative sector.
        /// </summary>
        public static Vector3 GetStrafeSlotPosition(
            JackalAI jackal,
            Transform player,
            float preferredDist,
            float angleOffsetDeg)
        {
            if (player == null)
            {
                return jackal != null ? jackal.transform.position : Vector3.zero;
            }

            if (jackal == null || !AssignedSlots.TryGetValue(jackal, out int slot) || slot < 0 || slot >= Slots.Length)
            {
                return ReserveFlankSlot(jackal, player, preferredDist);
            }

            Vector3 playerForward = GetPlayerForward(player);
            float slotDist = ResolveSlotDistance(jackal, slot, preferredDist);
            float totalAngleDeg = Slots[slot].RelativeAngleDeg + angleOffsetDeg;
            Vector3 dir = RotateHorizontal(playerForward, totalAngleDeg);
            Vector3 candidate = player.position + dir * slotDist;

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2.2f, NavMesh.AllAreas) &&
                IsReachableOnNavMesh(jackal.transform.position, hit.position))
            {
                return hit.position;
            }

            return ReserveFlankSlot(jackal, player, preferredDist, forceNewSlot: true);
        }

        public static void ReleaseFlankSlot(JackalAI jackal)
        {
            if (jackal != null)
            {
                AssignedSlots.Remove(jackal);
            }
        }

        /// <summary>
        /// Grants up to 2 simultaneous normal attack tokens with 0.45s stagger between pack commits
        /// and off-screen mercy so wolves outside camera view circle into sight instead of cheap-shotting.
        /// Alpha Boss is independent and always has attack authority.
        /// </summary>
        public static bool TryAcquireAttackToken(JackalAI jackal, Transform player = null)
        {
            if (jackal == null || jackal.IsDead)
            {
                return false;
            }

            if (jackal.IsAlpha)
            {
                return true;
            }

            PruneStaleEntries();

            if (ActiveNormalAttackers.Contains(jackal))
            {
                TokenGrantTimes[jackal] = Time.time;
                return true;
            }

            if (ActiveNormalAttackers.Count >= MaxNormalSimultaneousAttackers)
            {
                return false;
            }

            float now = Time.time;

            // Enforce 0.45s stagger so two packmates never launch telegraphs/bites on the same frame.
            if (now - _lastTokenGrantTime < GlobalAttackStaggerSeconds)
            {
                return false;
            }

            if (ActiveNormalAttackers.Count > 0 &&
                now - _lastTokenReleaseTime < GlobalAttackStaggerSeconds * 0.65f)
            {
                return false;
            }

            // Off-screen mercy throttle: wolves outside the camera view must circle into view
            // (or within immediate close melee range) before committing an attack.
            if (!IsWithinCameraMercyView(jackal, player))
            {
                return false;
            }

            ActiveNormalAttackers.Add(jackal);
            TokenGrantTimes[jackal] = now;
            _lastTokenGrantTime = now;
            return true;
        }

        public static bool HasAttackToken(JackalAI jackal)
        {
            if (jackal == null || jackal.IsDead)
            {
                return false;
            }

            return jackal.IsAlpha || ActiveNormalAttackers.Contains(jackal);
        }

        public static void ReleaseAttackToken(JackalAI jackal)
        {
            if (jackal == null)
            {
                return;
            }

            if (ActiveNormalAttackers.Remove(jackal))
            {
                _lastTokenReleaseTime = Time.time;
            }

            TokenGrantTimes.Remove(jackal);
        }

        public static bool IsWithinCameraMercyView(JackalAI jackal, Transform player)
        {
            if (jackal == null)
            {
                return false;
            }

            if (player != null && HorizontalDistance(jackal.transform.position, player.position) <= OffScreenMercyCloseOverrideDist)
            {
                return true;
            }

            Camera cam = Camera.main;
            if (cam == null)
            {
                return true;
            }

            Vector3 vp = cam.WorldToViewportPoint(jackal.transform.position + Vector3.up * 0.7f);
            return vp.z > 0.2f && vp.x >= -0.04f && vp.x <= 1.04f && vp.y >= -0.04f && vp.y <= 1.04f;
        }

        /// <summary>
        /// Computes a gentle horizontal separation vector away from nearby living packmates
        /// to prevent nose-to-nose stacking.
        /// </summary>
        public static Vector3 ComputeSeparationOffset(JackalAI self, float desiredSpacing = 1.85f)
        {
            if (self == null || desiredSpacing <= 0.01f)
            {
                return Vector3.zero;
            }

            Vector3 push = Vector3.zero;
            Vector3 selfPos = self.transform.position;
            float spacingSq = desiredSpacing * desiredSpacing;

            for (int i = ActiveJackals.Count - 1; i >= 0; i--)
            {
                JackalAI other = ActiveJackals[i];
                if (other == null || other == self || other.IsDead)
                {
                    continue;
                }

                Vector3 delta = selfPos - other.transform.position;
                delta.y = 0f;
                float distSq = delta.sqrMagnitude;
                if (distSq < spacingSq)
                {
                    float dist = Mathf.Sqrt(distSq);
                    Vector3 awayDir = dist > 0.001f ? delta / dist : Vector3.right;
                    float strength = 1f - (dist / desiredSpacing);
                    push += awayDir * (strength * desiredSpacing * 0.7f);
                }
            }

            return Vector3.ClampMagnitude(push, desiredSpacing);
        }

        private static void RefreshCombatActivity()
        {
            bool anyAlerted = false;
            bool alphaAlerted = false;

            for (int i = ActiveJackals.Count - 1; i >= 0; i--)
            {
                JackalAI jackal = ActiveJackals[i];
                if (jackal == null)
                {
                    ActiveJackals.RemoveAt(i);
                    continue;
                }

                if (jackal.IsDead || !jackal.IsInCombat)
                {
                    continue;
                }

                anyAlerted = true;
                if (jackal.IsAlpha)
                {
                    alphaAlerted = true;
                }
            }

            GameManager.Instance?.ReportCombatActivity(anyAlerted, alphaAlerted);
        }

        private static Vector3 GetPlayerForward(Transform player)
        {
            if (player == null)
            {
                return Vector3.forward;
            }

            if (_cachedPlayerTransform != player)
            {
                _cachedPlayerTransform = player;
                _cachedPlayerRig = player.GetComponentInChildren<CharacterVisualRig>();
            }

            Vector3 forward = _cachedPlayerRig != null ? _cachedPlayerRig.CurrentFacingWorld : player.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = player.forward;
                forward.y = 0f;
            }

            return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        }

        private static float ResolveSlotDistance(JackalAI jackal, int slotIndex, float preferredDist)
        {
            if (jackal != null && jackal.IsAlpha)
            {
                return Mathf.Clamp(preferredDist, 3.4f, 4.6f);
            }

            float roleDist = Slots[slotIndex].RingDistance;
            if (preferredDist > 0.1f)
            {
                return Mathf.Clamp(Mathf.Lerp(roleDist, preferredDist, 0.35f), 3.5f, 5.5f);
            }

            return roleDist;
        }

        private static bool IsReachableOnNavMesh(Vector3 from, Vector3 to)
        {
            if (_reachabilityPath == null)
            {
                _reachabilityPath = new NavMeshPath();
            }

            if (!NavMesh.SamplePosition(from, out NavMeshHit startHit, 1.5f, NavMesh.AllAreas))
            {
                return false;
            }

            if (NavMesh.CalculatePath(startHit.position, to, NavMesh.AllAreas, _reachabilityPath))
            {
                return _reachabilityPath.status == NavMeshPathStatus.PathComplete;
            }

            return false;
        }

        private static bool IsSlotOccupiedByOther(int slot, JackalAI self)
        {
            foreach (KeyValuePair<JackalAI, int> kv in AssignedSlots)
            {
                if (kv.Key != null && kv.Key != self && !kv.Key.IsDead && kv.Value == slot)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsRoleOccupiedByOther(PackRole role, JackalAI self)
        {
            foreach (KeyValuePair<JackalAI, int> kv in AssignedSlots)
            {
                if (kv.Key != null && kv.Key != self && !kv.Key.IsDead &&
                    kv.Value >= 0 && kv.Value < Slots.Length &&
                    Slots[kv.Value].Role == role)
                {
                    return true;
                }
            }

            return false;
        }

        private static Vector3 ComputeRawSlotPosition(Vector3 playerPos, Vector3 playerForward, int slotIndex, float preferredDist)
        {
            Vector3 dir = RotateHorizontal(playerForward, Slots[slotIndex].RelativeAngleDeg);
            return playerPos + dir * preferredDist;
        }

        private static bool TrySampleSlotPosition(
            Vector3 playerPos,
            Vector3 playerForward,
            int slotIndex,
            float preferredDist,
            out Vector3 sampledPosition)
        {
            Vector3 candidate = ComputeRawSlotPosition(playerPos, playerForward, slotIndex, preferredDist);
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2.2f, NavMesh.AllAreas))
            {
                if (HorizontalDistance(playerPos, hit.position) >= Mathf.Min(1.6f, preferredDist * 0.45f))
                {
                    sampledPosition = hit.position;
                    return true;
                }
            }

            sampledPosition = candidate;
            return false;
        }

        private static Vector3 RotateHorizontal(Vector3 forward, float angleDeg)
        {
            float rad = angleDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            return new Vector3(
                forward.x * cos + forward.z * sin,
                0f,
                -forward.x * sin + forward.z * cos);
        }

        private static void PruneStaleEntries()
        {
            CleanupScratch.Clear();
            foreach (KeyValuePair<JackalAI, int> kv in AssignedSlots)
            {
                if (kv.Key == null || kv.Key.IsDead)
                {
                    CleanupScratch.Add(kv.Key);
                }
            }

            for (int i = 0; i < CleanupScratch.Count; i++)
            {
                AssignedSlots.Remove(CleanupScratch[i]);
            }

            CleanupScratch.Clear();
            float now = Time.time;
            foreach (JackalAI attacker in ActiveNormalAttackers)
            {
                if (attacker == null || attacker.IsDead)
                {
                    CleanupScratch.Add(attacker);
                    continue;
                }

                if (TokenGrantTimes.TryGetValue(attacker, out float grantedAt) &&
                    now - grantedAt > TokenLeaseTimeoutSeconds)
                {
                    CleanupScratch.Add(attacker);
                }
            }

            for (int i = 0; i < CleanupScratch.Count; i++)
            {
                ReleaseAttackToken(CleanupScratch[i]);
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
