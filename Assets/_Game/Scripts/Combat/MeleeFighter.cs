using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer))]
public sealed class MeleeFighter : MonoBehaviour
{
    [System.Serializable]
    private struct Attack
    {
        [Min(1)] public int damage;
        [Min(0.1f)] public float reach;
        [Range(1f, 180f)] public float coneAngle;
        [Min(0.02f)] public float windup;
        [Min(0f)] public float recovery;
    }

    [SerializeField, Min(1)] private int maxHealth = 100;
    [SerializeField] private Attack light = new Attack
    {
        damage = 15, reach = 1.75f, coneAngle = 55f, windup = 0.15f, recovery = 0.25f
    };
    [SerializeField] private Attack heavy = new Attack
    {
        damage = 30, reach = 1.75f, coneAngle = 110f, windup = 0.45f, recovery = 0.55f
    };
    [SerializeField] private MeleeFighter opponent;
    [SerializeField, Min(0.02f)] private float dodgeDuration = 0.2f;
    [SerializeField, Min(0f)] private float dodgeCooldown = 1f;
    [SerializeField, Min(0f)] private float dodgeSpeed = 12f;

    private const int HealAmount = 50;
    private const int MaxHealCharges = 2;
    private const float HealDuration = 1.25f;
    private const float HealSpeedMultiplier = 0.5f;
    private const float MoveSpeed = 5f;
    private const float KnockbackDuration = 0.18f;

    // Ignore sub-microsecond duration rounding at exact physics-tick boundaries.
    private const double TimerTolerance = 0.000001;
    private static bool BeforeDeadline(double deadline) => Time.timeAsDouble + TimerTolerance < deadline;

    private Rigidbody2D body;
    private Vector2 spawnPosition;
    private float spawnRotation;
    private FighterEffects effects;
    private Attack activeAttack;
    private int attackSerial;
    private bool activeHeavy;
    private float attackStartedAt;
    private Vector2 attackOwnStart, attackOtherStart, attackAxis;
    private float windupRemaining;
    private float recoveryRemaining;
    private double dodgeEndsAt;
    private double dodgeReadyAt;
    private Vector2 dodgeDirection;
    private float healRemaining;
    private bool roundEnded;
    private Vector2 knockbackVelocity;
    private double knockbackEndsAt;

    public int Health { get; private set; }
    public int MaxHealth => maxHealth;
    public int HealCharges { get; private set; } = MaxHealCharges;
    public bool IsAlive => Health > 0;
    public bool IsWindingUp => windupRemaining > 0f;
    // Visible sword windup cues only; no recovery, queued intent or future action.
    public float VisibleAttackType => IsWindingUp ? (activeHeavy ? -1f : 1f) : 0f;
    public float VisibleWindupProgress => IsWindingUp && activeAttack.windup > 0f
        ? Mathf.Clamp01(1f - windupRemaining / activeAttack.windup) : 0f;
    public bool IsDodging => BeforeDeadline(dodgeEndsAt);
    public bool IsHealing => healRemaining > 0f;
    public bool IsDodgeReady => !roundEnded && !BeforeDeadline(dodgeReadyAt);
    public float GetAttackReach(bool isHeavy) => isHeavy ? heavy.reach : light.reach;
    public float MaxAttackReach => Mathf.Max(light.reach, heavy.reach);
    public Vector2 FacingDirection { get; private set; } = Vector2.right;
    public event System.Action<string, int> RecordedAction;
    [System.Serializable] public sealed class AttackSample {
        public int attackId, damage;
        public string stage, reason;
        public bool heavy, inRange, inCone, opponentDodging;
        public float age, distance, angle, reach, halfCone, aimX, aimY;
        public float ownRetreatDisplacement, opponentRetreatDisplacement;
    }
    public event System.Action<AttackSample> AttackObserved;
    private void ObserveAttack(string stage, string reason, int damage = 0) {
        if(AttackObserved == null) return;
        Vector2 offset=opponent.body.position-body.position;
        AttackObserved(new AttackSample { attackId=attackSerial,stage=stage,reason=reason,heavy=activeHeavy,
            age=Time.fixedTime-attackStartedAt,distance=offset.magnitude,angle=Vector2.Angle(FacingDirection,offset),
            reach=activeAttack.reach,halfCone=activeAttack.coneAngle*.5f,
            ownRetreatDisplacement=-Vector2.Dot(body.position-attackOwnStart,attackAxis),
            opponentRetreatDisplacement=Vector2.Dot(opponent.body.position-attackOtherStart,attackAxis),
            inRange=offset.sqrMagnitude<=activeAttack.reach*activeAttack.reach,
            inCone=Vector2.Angle(FacingDirection,offset)<=activeAttack.coneAngle*.5f,
            opponentDodging=opponent.IsDodging,damage=damage,aimX=FacingDirection.x,aimY=FacingDirection.y });
    }
    public Vector2 LastMovementInput { get; private set; }

    public void Face(Vector2 direction)
    {
        if (direction.sqrMagnitude > 0.0001f)
            FacingDirection = direction.normalized;
    }

    private bool CanAct => !roundEnded && IsAlive && opponent.IsAlive && !IsWindingUp
        && recoveryRemaining <= 0f && !IsDodging && !IsHealing;

    private void Awake()
    {
        Health = maxHealth;
        body = GetComponent<Rigidbody2D>();
        spawnPosition = body.position;
        spawnRotation = body.rotation;
        effects = gameObject.AddComponent<FighterEffects>();
        effects.Initialize(GetComponent<SpriteRenderer>());
    }

    public bool TryAttack(bool isHeavy, Vector2 direction)
    {
        if (!CanAct || direction.sqrMagnitude < 0.0001f)
            return false;

        activeAttack = isHeavy ? heavy : light;
        attackSerial++; activeHeavy=isHeavy; attackStartedAt=Time.fixedTime;
        attackOwnStart=body.position; attackOtherStart=opponent.body.position;
        attackAxis=(attackOtherStart-attackOwnStart).normalized;
        Face(direction);
        windupRemaining = activeAttack.windup;
        effects.WindUp(activeAttack.reach, activeAttack.coneAngle,
            activeAttack.windup, isHeavy);
        ObserveAttack("start", "accepted");
        RecordedAction?.Invoke(isHeavy ? "heavy" : "light", 0);
        return true;
    }

    public bool TryDodge(Vector2 direction)
    {
        if (!IsAlive || !opponent.IsAlive || !IsDodgeReady || IsDodging
            || direction.sqrMagnitude < 0.0001f)
            return false;

        if (IsWindingUp) { ObserveAttack("cancel", "dodge"); RecordedAction?.Invoke("attack_cancel", 0); }
        if (IsHealing) RecordedAction?.Invoke("heal_cancel", 0);
        windupRemaining = 0f;
        recoveryRemaining = 0f;
        healRemaining = 0f;
        effects.CancelAttack();
        dodgeDirection = direction.normalized;
        knockbackEndsAt = 0f;
        dodgeEndsAt = Time.timeAsDouble + dodgeDuration;
        dodgeReadyAt = dodgeEndsAt + dodgeCooldown;
        RecordedAction?.Invoke("dodge", 0);
        return true;
    }

    public bool TryHeal()
    {
        if (!CanAct || HealCharges == 0 || Health == maxHealth)
            return false;

        HealCharges--;
        healRemaining = HealDuration;
        RecordedAction?.Invoke("heal", 0);
        return true;
    }

    public bool IsAboutToHit(Vector2 position, float reactionWindow)
    {
        return IsWindingUp && windupRemaining <= reactionWindow
            && IsInsideAttack(position - body.position);
    }

    public Vector2 GetMovementVelocity(Vector2 input)
    {
        LastMovementInput = Vector2.ClampMagnitude(input, 1f);
        if (BeforeDeadline(knockbackEndsAt))
            return knockbackVelocity * Mathf.Clamp01((float)((knockbackEndsAt - Time.timeAsDouble) / KnockbackDuration));
        if (roundEnded || !IsAlive)
            return Vector2.zero;
        if (IsDodging)
            return dodgeDirection * dodgeSpeed;

        float speed = IsHealing ? MoveSpeed * HealSpeedMultiplier : MoveSpeed;
        return Vector2.ClampMagnitude(input, 1f) * speed;
    }

    private void FixedUpdate()
    {
        if (roundEnded)
            return;

        if (IsHealing)
        {
            healRemaining = Mathf.Max(0f, healRemaining - Time.fixedDeltaTime);
            if (!IsHealing)
            {
                int restored = Mathf.Min(maxHealth - Health, HealAmount);
                Health += restored;
                RecordedAction?.Invoke("heal_complete", restored);
                effects.HealComplete();
            }
        }

        if (!IsWindingUp)
        {
            recoveryRemaining = Mathf.Max(0f, recoveryRemaining - Time.fixedDeltaTime);
            return;
        }

        windupRemaining = Mathf.Max(0f, windupRemaining - Time.fixedDeltaTime);
        if (IsWindingUp)
            return;

        effects.Swing();
        recoveryRemaining = activeAttack.recovery;
        Vector2 offset = opponent.body.position - body.position;
        if (opponent.IsAlive && IsInsideAttack(offset))
        {
            Vector2 pushDirection = offset.sqrMagnitude > 0.0001f ? offset.normalized : FacingDirection;
            int dealt = opponent.TakeDamage(activeAttack.damage, pushDirection);
            ObserveAttack("resolve", dealt > 0 ? "hit" : "invulnerable", dealt);
            if (dealt > 0) RecordedAction?.Invoke("hit", dealt);
        }
        else ObserveAttack("resolve", !opponent.IsAlive ? "opponent_dead" : "miss");
    }

    private bool IsInsideAttack(Vector2 offset)
    {
        return offset.sqrMagnitude <= activeAttack.reach * activeAttack.reach
            && Vector2.Angle(FacingDirection, offset) <= activeAttack.coneAngle * 0.5f;
    }

    public void ResetForRound(Vector2 facing)
    {
        Health = maxHealth;
        LastMovementInput = Vector2.zero;
        HealCharges = MaxHealCharges;
        roundEnded = false;
        activeAttack = default;
        windupRemaining = recoveryRemaining = healRemaining = 0f;
        dodgeEndsAt = dodgeReadyAt = knockbackEndsAt = 0f;
        dodgeDirection = knockbackVelocity = Vector2.zero;
        FacingDirection = facing;
        body.position = spawnPosition;
        body.rotation = spawnRotation;
        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
        effects.ResetForRound();
    }

    public void EndRound()
    {
        if(IsWindingUp) ObserveAttack("cancel", "round_end");
        roundEnded = true;
        windupRemaining = 0f;
        healRemaining = 0f;
        dodgeEndsAt = 0f;
        effects.CancelWindup();
        body.linearVelocity = Vector2.zero;
    }

    private int TakeDamage(int damage, Vector2 pushDirection)
    {
        if (IsDodging)
        {
            RecordedAction?.Invoke("attack_dodged", 0);
            return 0;
        }

        int damageDealt = Mathf.Min(Health, damage);
        Health -= damageDealt;
        RecordedAction?.Invoke("damage", damageDealt);
        knockbackVelocity = pushDirection * (4f + damage * 0.12f);
        knockbackEndsAt = Time.timeAsDouble + KnockbackDuration;
        effects.Hit();
        if (IsAlive)
            return damageDealt;

        if (IsWindingUp) { ObserveAttack("cancel", "knockout"); RecordedAction?.Invoke("attack_cancel", 0); }
        if (IsHealing) RecordedAction?.Invoke("heal_cancel", 0);
        windupRemaining = 0f;
        healRemaining = 0f;
        effects.CancelWindup();
        body.linearVelocity = Vector2.zero;
        return damageDealt;
    }
}
