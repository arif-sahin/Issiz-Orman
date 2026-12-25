using UnityEngine;
using IssizOrman.Player;

namespace IssizOrman.Visuals
{
    /// <summary>
    /// Zero-GC bridge placed on the Hero Animator GameObject to forward Unity AnimationEvents
    /// from Humanoid/3D attack clips up to PlayerCombat on the Player root.
    /// Carries an active attack token guard so stale events from blended-out clips cannot
    /// fire double hits or prematurely close an active swing window.
    /// </summary>
    [DisallowMultipleComponent]
    public class HeroAnimationEventRelay : MonoBehaviour
    {
        private PlayerCombat _combat;
        private int _activeAttackToken;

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
        /// Arms the relay with the active attack token so only matching attack events are forwarded.
        /// </summary>
        public void SetActiveAttackToken(int token)
        {
            _activeAttackToken = token;
        }

        /// <summary>
        /// Disarms the relay (e.g., on dash-cancel, death, or run reset) so stale events are dropped.
        /// </summary>
        public void ClearActiveAttackToken()
        {
            _activeAttackToken = 0;
        }

        /// <summary>
        /// Unity AnimationEvent (~0.18-0.22): Wind-up finishes and blade accelerates.
        /// Enables 2-layer sword trail, plays swing SFX, and triggers micro step-in lunge.
        /// </summary>
        public void AnimEvent_SwingStart()
        {
            if (!TryGetValidToken(out int token))
                return;

            _combat.OnAnimEvent_SwingStart(token);
        }

        /// <summary>
        /// Unity AnimationEvent (~0.32-0.40): Blade sweeps through front strike axis.
        /// Runs hit detection (at most once per swing), sweeping slash VFX, sparks, impact SFX, HitStop, and camera bump.
        /// </summary>
        public void AnimEvent_HitImpact()
        {
            if (!TryGetValidToken(out int token))
                return;

            _combat.OnAnimEvent_HitImpact(token);
        }

        /// <summary>
        /// Unity AnimationEvent (~0.52-0.58): Active swing concludes and follow-through begins.
        /// Disables sword trail emission and closes active swing window.
        /// </summary>
        public void AnimEvent_SwingEnd()
        {
            if (!TryGetValidToken(out int token))
                return;

            _combat.OnAnimEvent_SwingEnd(token);
        }

        /// <summary>
        /// Unity AnimationEvent (~0.60-0.65): Recovery cancel window opens.
        /// Enables buffered combo chaining and Space dash-cancel.
        /// </summary>
        public void AnimEvent_ComboCancelOpen()
        {
            if (!TryGetValidToken(out int token))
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

        private bool TryGetValidToken(out int token)
        {
            if (_combat == null)
            {
                _combat = GetComponentInParent<PlayerCombat>();
                if (_combat == null)
                {
                    token = 0;
                    return false;
                }
            }

            // Use explicitly synced token when armed; gracefully fall back to PlayerCombat's live token
            // if a custom model was hot-swapped mid-run, while still requiring an active armed attack (> 0).
            token = _activeAttackToken > 0 ? _activeAttackToken : _combat.ActiveAttackToken;
            return token > 0;
        }
    }
}
