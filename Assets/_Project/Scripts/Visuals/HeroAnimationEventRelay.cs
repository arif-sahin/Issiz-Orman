using UnityEngine;
using IssizOrman.Player;

namespace IssizOrman.Visuals
{
    /// <summary>
    /// Zero-GC bridge placed on the Hero Animator GameObject to forward Unity AnimationEvents
    /// from Humanoid/3D attack clips up to PlayerCombat on the Player root.
    /// Filters out outgoing cross-fade clip events via animatorClipInfo.weight >= 0.5f,
    /// expected Animator state hash, and active attack token guard so stale events can never
    /// fire double hits or prematurely close an active swing window.
    /// </summary>
    [DisallowMultipleComponent]
    public class HeroAnimationEventRelay : MonoBehaviour
    {
        private const float MinDominantClipWeight = 0.5f;

        private PlayerCombat _combat;
        private int _activeAttackToken;
        private int _expectedStateHash;

        /// <summary>
        /// Currently bound attack token synced by PlayerCombat when an attack or skill is armed.
        /// </summary>
        public int ActiveAttackToken => _activeAttackToken;

        private void Awake()
        {
            CacheCombatReference();
        }

        private void OnEnable()
        {
            CacheCombatReference();
        }

        /// <summary>
        /// Explicitly binds PlayerCombat (called by CharacterVisualRig or PlayerCombat on initialization/model swap).
        /// </summary>
        public void BindCombat(PlayerCombat combat)
        {
            if (combat != null)
            {
                _combat = combat;
            }
        }

        /// <summary>
        /// Arms the relay with the active attack token and optional expected Animator state shortNameHash.
        /// </summary>
        public void SetActiveAttackToken(int token, int expectedStateHash = 0)
        {
            _activeAttackToken = token;
            _expectedStateHash = expectedStateHash;
        }

        /// <summary>
        /// Disarms the relay (e.g., on dash-cancel, stagger, death, or run reset) so stale events are dropped.
        /// </summary>
        public void ClearActiveAttackToken()
        {
            _activeAttackToken = 0;
            _expectedStateHash = 0;
        }

        /// <summary>
        /// Unity AnimationEvent: Wind-up finishes and blade accelerates.
        /// Enables sword ribbon, plays swing SFX, and triggers step-in lunge.
        /// </summary>
        public void AnimEvent_SwingStart(AnimationEvent evt)
        {
            if (!TryValidateEvent(evt, out int token))
                return;

            _combat.OnAnimEvent_SwingStart(token);
        }

        /// <summary>
        /// Unity AnimationEvent: Blade sweeps through front strike axis.
        /// Runs hit detection (at most once per swing), slash crescent VFX, sparks, impact SFX, HitStop, and camera bump.
        /// </summary>
        public void AnimEvent_HitImpact(AnimationEvent evt)
        {
            if (!TryValidateEvent(evt, out int token))
                return;

            _combat.OnAnimEvent_HitImpact(token);
        }

        /// <summary>
        /// Unity AnimationEvent: Active swing concludes and follow-through begins.
        /// Disables sword ribbon emission and closes active swing window.
        /// </summary>
        public void AnimEvent_SwingEnd(AnimationEvent evt)
        {
            if (!TryValidateEvent(evt, out int token))
                return;

            _combat.OnAnimEvent_SwingEnd(token);
        }

        /// <summary>
        /// Unity AnimationEvent: Recovery cancel window opens.
        /// Enables buffered combo chaining, Space dash-cancel, and delayed movement cancel.
        /// </summary>
        public void AnimEvent_ComboCancelOpen(AnimationEvent evt)
        {
            if (!TryValidateEvent(evt, out int token))
                return;

            _combat.OnAnimEvent_ComboCancelOpen(token);
        }

        private void CacheCombatReference()
        {
            if (_combat == null)
            {
                _combat = GetComponentInParent<PlayerCombat>();
            }
        }

        private bool TryValidateEvent(AnimationEvent evt, out int token)
        {
            token = 0;

            // Cross-fade weight filter: reject events emitted by an outgoing blended-out clip.
            if (evt != null && evt.animatorClipInfo.clip != null && evt.animatorClipInfo.weight < MinDominantClipWeight)
                return false;

            // Expected state hash filter: reject events emitted by a previous Animator state during blend.
            if (evt != null && _expectedStateHash != 0 && evt.animatorStateInfo.shortNameHash != 0 &&
                evt.animatorStateInfo.shortNameHash != _expectedStateHash)
            {
                return false;
            }

            if (_combat == null)
            {
                _combat = GetComponentInParent<PlayerCombat>();
                if (_combat == null)
                    return false;
            }

            token = _activeAttackToken > 0 ? _activeAttackToken : _combat.ActiveAttackToken;
            return token > 0;
        }
    }
}
