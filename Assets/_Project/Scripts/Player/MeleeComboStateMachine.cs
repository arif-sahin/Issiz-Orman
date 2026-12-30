using UnityEngine;

namespace IssizOrman.Player
{
    public enum CombatPhase
    {
        Idle = 0,
        WindUp = 1,
        Active = 2,
        FollowThrough = 3,
        CancelWindow = 4,
        Recovery = 5
    }

    public enum BufferedActionType
    {
        None = 0,
        LightAttack = 1,
        Skill = 2,
        Dash = 3
    }

    public struct MeleeAttackTimingConfig
    {
        public float FallbackSwingStart;
        public float FallbackHitImpact;
        public float FallbackSwingEnd;
        public float FallbackCancelOpen;
        public float MoveCancelDelayAfterCancelOpen;
        public float FinisherReattackCommitDelay;
        public float MaxSafetyDuration;
    }

    public struct MeleeTickResult
    {
        public bool FireSwingStart;
        public bool FireHitImpact;
        public bool FireSwingEnd;
        public bool FireCancelOpen;
        public bool MoveCancelJustOpened;
        public bool FinishedToIdle;
    }

    /// <summary>
    /// Pure C# zero-GC deterministic 3-hit melee combo state machine (Single Source of Truth).
    /// Owns phase progression (Idle -> WindUp -> Active -> FollowThrough -> CancelWindow -> Recovery),
    /// single-slot prioritized input buffer (Dash > Skill > LightAttack), combo reset timer,
    /// Attack3 recovery commitment lock, and safety fallback timers so clicks are never dropped
    /// or allowed to self-reset Attack1 to frame 0.
    /// </summary>
    public sealed class MeleeComboStateMachine
    {
        private int _nextToken;
        private int _activeToken;
        private CombatPhase _phase = CombatPhase.Idle;
        private bool _isSkill;
        private int _currentComboStep;
        private int _armedComboStep;
        private Vector3 _armedAimDirection = Vector3.forward;

        private float _armedElapsed;
        private float _cancelElapsed;
        private float _comboResetTimer;
        private float _finisherCommitTimer;
        private float _staggerRecoveryTimer;

        private bool _swingStarted;
        private bool _hitImpactFired;
        private bool _swingEnded;
        private bool _cancelOpened;
        private bool _moveCancelNotified;

        private MeleeAttackTimingConfig _timing;

        private BufferedActionType _bufferedType = BufferedActionType.None;
        private float _bufferedRemaining;
        private Vector3 _bufferedAimDirection = Vector3.forward;

        public CombatPhase Phase => _phase;
        public bool HasArmedAttack => _phase != CombatPhase.Idle;
        public bool IsAttacking => _phase == CombatPhase.WindUp || _phase == CombatPhase.Active || _phase == CombatPhase.FollowThrough;
        public bool IsCastingSkill => _isSkill && _phase != CombatPhase.Idle && _phase != CombatPhase.Recovery;
        public bool IsSkill => _isSkill;
        public int CurrentComboStep => _currentComboStep;
        public int ArmedComboStep => _armedComboStep;
        public int ActiveAttackToken => _phase != CombatPhase.Idle ? _activeToken : 0;
        public Vector3 ArmedAimDirection => _armedAimDirection;
        public float ArmedElapsed => _armedElapsed;
        public bool HasSwingStarted => _swingStarted;
        public bool HasHitImpactFired => _hitImpactFired;
        public bool HasSwingEnded => _swingEnded;
        public bool HasCancelOpened => _cancelOpened;

        public BufferedActionType BufferedAction => _bufferedRemaining > 0f ? _bufferedType : BufferedActionType.None;
        public Vector3 BufferedAimDirection => _bufferedAimDirection;
        public bool HasBufferedDash => _bufferedRemaining > 0f && _bufferedType == BufferedActionType.Dash;

        public bool CanDashCancel =>
            _phase == CombatPhase.Idle ||
            _phase == CombatPhase.CancelWindow ||
            _phase == CombatPhase.Recovery;

        public bool CanMoveCancel =>
            _phase == CombatPhase.Idle ||
            _phase == CombatPhase.Recovery ||
            (_phase == CombatPhase.CancelWindow && _cancelElapsed >= _timing.MoveCancelDelayAfterCancelOpen);

        public bool CanExecuteLightAttackNow
        {
            get
            {
                if (_staggerRecoveryTimer > 0f)
                    return false;

                if (_phase == CombatPhase.Idle)
                    return _finisherCommitTimer <= 0f;

                if (_phase == CombatPhase.CancelWindow || _phase == CombatPhase.Recovery)
                {
                    if (!_isSkill && _armedComboStep >= 1 && _armedComboStep < 3)
                        return true;

                    return _finisherCommitTimer <= 0f;
                }

                return false;
            }
        }

        public bool CanExecuteSkillNow
        {
            get
            {
                if (_staggerRecoveryTimer > 0f)
                    return false;

                return _phase == CombatPhase.Idle ||
                       _phase == CombatPhase.CancelWindow ||
                       _phase == CombatPhase.Recovery;
            }
        }

        public int ComputeNextComboStep()
        {
            bool canContinueFromActive =
                (_phase == CombatPhase.CancelWindow || _phase == CombatPhase.Recovery) &&
                !_isSkill &&
                _armedComboStep >= 1 &&
                _armedComboStep < 3;

            if (canContinueFromActive)
                return _armedComboStep + 1;

            bool canContinueFromIdle =
                _phase == CombatPhase.Idle &&
                _comboResetTimer > 0f &&
                _currentComboStep >= 1 &&
                _currentComboStep < 3;

            return canContinueFromIdle ? _currentComboStep + 1 : 1;
        }

        public int ArmLightAttack(int comboStep, Vector3 aimDirection, MeleeAttackTimingConfig timing)
        {
            int clampedStep = Mathf.Clamp(comboStep, 1, 3);
            _activeToken = ++_nextToken;
            _phase = CombatPhase.WindUp;
            _isSkill = false;
            _currentComboStep = clampedStep;
            _armedComboStep = clampedStep;
            _armedAimDirection = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : Vector3.forward;
            _timing = timing;

            _armedElapsed = 0f;
            _cancelElapsed = 0f;
            _comboResetTimer = 0f;
            _finisherCommitTimer = 0f;
            _swingStarted = false;
            _hitImpactFired = false;
            _swingEnded = false;
            _cancelOpened = false;
            _moveCancelNotified = false;
            ClearBuffer();

            return _activeToken;
        }

        public int ArmSkill(Vector3 aimDirection, MeleeAttackTimingConfig timing)
        {
            _activeToken = ++_nextToken;
            _phase = CombatPhase.WindUp;
            _isSkill = true;
            _currentComboStep = 0;
            _armedComboStep = 3;
            _armedAimDirection = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : Vector3.forward;
            _timing = timing;

            _armedElapsed = 0f;
            _cancelElapsed = 0f;
            _comboResetTimer = 0f;
            _finisherCommitTimer = 0f;
            _swingStarted = false;
            _hitImpactFired = false;
            _swingEnded = false;
            _cancelOpened = false;
            _moveCancelNotified = false;
            ClearBuffer();

            return _activeToken;
        }

        public void BufferAction(BufferedActionType actionType, Vector3 aimDirection, float bufferWindowSeconds)
        {
            if (actionType == BufferedActionType.None)
                return;

            // Priority enforcement: Dash (3) > Skill (2) > LightAttack (1).
            // Never let a lower-priority click overwrite a queued defensive Dash or Skill.
            if (_bufferedRemaining > 0f && GetPriority(actionType) < GetPriority(_bufferedType))
                return;

            _bufferedType = actionType;
            _bufferedRemaining = Mathf.Max(0.10f, bufferWindowSeconds);
            if (aimDirection.sqrMagnitude > 0.0001f)
            {
                _bufferedAimDirection = aimDirection.normalized;
            }
        }

        public bool TryConsumeBufferedAction(out BufferedActionType actionType, out Vector3 aimDirection)
        {
            if (_bufferedRemaining <= 0f || _bufferedType == BufferedActionType.None)
            {
                actionType = BufferedActionType.None;
                aimDirection = Vector3.forward;
                return false;
            }

            bool ready = false;
            switch (_bufferedType)
            {
                case BufferedActionType.Dash:
                    ready = CanDashCancel;
                    break;
                case BufferedActionType.Skill:
                    ready = CanExecuteSkillNow;
                    break;
                case BufferedActionType.LightAttack:
                    ready = CanExecuteLightAttackNow;
                    break;
            }

            if (!ready)
            {
                actionType = BufferedActionType.None;
                aimDirection = Vector3.forward;
                return false;
            }

            actionType = _bufferedType;
            aimDirection = _bufferedAimDirection;
            ClearBuffer();
            return true;
        }

        public void ClearBuffer()
        {
            _bufferedType = BufferedActionType.None;
            _bufferedRemaining = 0f;
        }

        public bool TryMarkSwingStart(int token)
        {
            if (!IsTokenValid(token) || _swingStarted)
                return false;

            _swingStarted = true;
            if (_phase == CombatPhase.WindUp)
                _phase = CombatPhase.Active;
            return true;
        }

        public bool TryMarkHitImpact(int token)
        {
            if (!IsTokenValid(token) || _hitImpactFired)
                return false;

            _hitImpactFired = true;
            if (_phase == CombatPhase.WindUp)
                _phase = CombatPhase.Active;
            return true;
        }

        public bool TryMarkSwingEnd(int token)
        {
            if (!IsTokenValid(token) || _swingEnded)
                return false;

            _swingEnded = true;
            if (_phase == CombatPhase.WindUp || _phase == CombatPhase.Active)
                _phase = CombatPhase.FollowThrough;
            return true;
        }

        public bool TryMarkCancelOpen(int token)
        {
            if (!IsTokenValid(token) || _cancelOpened)
                return false;

            _cancelOpened = true;
            _cancelElapsed = 0f;
            _phase = CombatPhase.CancelWindow;

            // Enforce Attack3 heavy finisher commitment before a fresh Attack1 can start,
            // while keeping defensive Dash-Cancel immediately open.
            if (_timing.FinisherReattackCommitDelay > 0f)
            {
                _finisherCommitTimer = Mathf.Max(_finisherCommitTimer, _timing.FinisherReattackCommitDelay);
            }

            return true;
        }

        public MeleeTickResult Tick(float dt, float comboResetWindow)
        {
            MeleeTickResult result = default;
            if (dt <= 0f)
                return result;

            if (_bufferedRemaining > 0f)
            {
                _bufferedRemaining -= dt;
                if (_bufferedRemaining <= 0f)
                {
                    ClearBuffer();
                }
            }

            if (_finisherCommitTimer > 0f)
                _finisherCommitTimer = Mathf.Max(0f, _finisherCommitTimer - dt);

            if (_staggerRecoveryTimer > 0f)
                _staggerRecoveryTimer = Mathf.Max(0f, _staggerRecoveryTimer - dt);

            if (_phase == CombatPhase.Idle)
            {
                if (_comboResetTimer > 0f)
                {
                    _comboResetTimer -= dt;
                    if (_comboResetTimer <= 0f)
                    {
                        _comboResetTimer = 0f;
                        _currentComboStep = 0;
                    }
                }
                return result;
            }

            _armedElapsed += dt;

            if (!_swingStarted && _armedElapsed >= _timing.FallbackSwingStart)
            {
                if (TryMarkSwingStart(_activeToken))
                    result.FireSwingStart = true;
            }

            if (!_hitImpactFired && _armedElapsed >= _timing.FallbackHitImpact)
            {
                if (TryMarkHitImpact(_activeToken))
                    result.FireHitImpact = true;
            }

            if (!_swingEnded && _armedElapsed >= _timing.FallbackSwingEnd)
            {
                if (TryMarkSwingEnd(_activeToken))
                    result.FireSwingEnd = true;
            }

            if (!_cancelOpened && _armedElapsed >= _timing.FallbackCancelOpen)
            {
                if (TryMarkCancelOpen(_activeToken))
                    result.FireCancelOpen = true;
            }

            if (_phase == CombatPhase.CancelWindow || _phase == CombatPhase.Recovery)
            {
                _cancelElapsed += dt;

                if (!_moveCancelNotified && CanMoveCancel)
                {
                    _moveCancelNotified = true;
                    result.MoveCancelJustOpened = true;
                }

                if (_phase == CombatPhase.CancelWindow && _cancelElapsed >= Mathf.Max(0.08f, _timing.MoveCancelDelayAfterCancelOpen + 0.06f))
                {
                    _phase = CombatPhase.Recovery;
                }
            }

            if (_armedElapsed >= _timing.MaxSafetyDuration)
            {
                FinishToIdle(comboResetWindow);
                result.FinishedToIdle = true;
            }

            return result;
        }

        public void CancelForMovement(float comboResetWindow)
        {
            if (_phase == CombatPhase.Idle || !CanMoveCancel)
                return;

            FinishToIdle(comboResetWindow);
        }

        public void CancelForDash()
        {
            ClearBuffer();
            _phase = CombatPhase.Idle;
            _activeToken = 0;
            _isSkill = false;
            _armedElapsed = 0f;
            _cancelElapsed = 0f;
            _armedComboStep = 0;
            _currentComboStep = 0;
            _comboResetTimer = 0f;
            _finisherCommitTimer = 0f;
            _swingStarted = false;
            _hitImpactFired = false;
            _swingEnded = false;
            _cancelOpened = false;
            _moveCancelNotified = false;
        }

        public void CancelForStagger(float recoveryLockSeconds = 0.14f)
        {
            ClearBuffer();
            _phase = CombatPhase.Idle;
            _activeToken = 0;
            _isSkill = false;
            _armedElapsed = 0f;
            _cancelElapsed = 0f;
            _armedComboStep = 0;
            _currentComboStep = 0;
            _comboResetTimer = 0f;
            _finisherCommitTimer = 0f;
            _staggerRecoveryTimer = Mathf.Max(_staggerRecoveryTimer, recoveryLockSeconds);
            _swingStarted = false;
            _hitImpactFired = false;
            _swingEnded = false;
            _cancelOpened = false;
            _moveCancelNotified = false;
        }

        public void ResetAll()
        {
            CancelForDash();
            _staggerRecoveryTimer = 0f;
        }

        private void FinishToIdle(float comboResetWindow)
        {
            bool preserveChain = !_isSkill && _armedComboStep >= 1 && _armedComboStep < 3;
            _phase = CombatPhase.Idle;
            _activeToken = 0;
            _isSkill = false;
            _armedElapsed = 0f;
            _cancelElapsed = 0f;
            _armedComboStep = 0;
            _swingStarted = false;
            _hitImpactFired = false;
            _swingEnded = false;
            _cancelOpened = false;
            _moveCancelNotified = false;

            if (preserveChain)
            {
                _comboResetTimer = Mathf.Max(0.20f, comboResetWindow);
            }
            else
            {
                _currentComboStep = 0;
                _comboResetTimer = 0f;
            }
        }

        private bool IsTokenValid(int token)
        {
            return _phase != CombatPhase.Idle && token > 0 && token == _activeToken;
        }

        private static int GetPriority(BufferedActionType type)
        {
            switch (type)
            {
                case BufferedActionType.Dash: return 3;
                case BufferedActionType.Skill: return 2;
                case BufferedActionType.LightAttack: return 1;
                default: return 0;
            }
        }
    }
}
