using UnityEngine;

[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(MeleeFighter))]
public sealed class TrainingTarget : MonoBehaviour
{
    [SerializeField] private Rigidbody2D player;
    [SerializeField, Min(0.1f)] private float attackInterval = 3f;
    [SerializeField] private bool forceBaseline;

    private MeleeFighter fighter;
    private MeleeFighter playerFighter;
    private Rigidbody2D body;
    private ArenaRound round;
    private double nextAttackAt;
    private string evaluationMode = "baseline";
    private bool baselineBot;
    private bool nextAttackIsHeavy;
    public bool IsBaseline => baselineBot;

    public void ResetBaselineTactics()
    {
        evaluationMode = "baseline";
        baselineBot = true;
        ResetTactics();
    }

    // Called only by frozen evaluation; normal gameplay retains the baseline controller.
    public void ResetEvaluationTactics(string mode)
    {
        if(mode != "baseline" && mode != "stationary" && mode != "approaching")
            throw new System.ArgumentException("Unknown evaluation opponent.");
        ResetBaselineTactics(); evaluationMode = mode;
    }

    private void Awake()
    {
        fighter = GetComponent<MeleeFighter>();
        playerFighter = player.GetComponent<MeleeFighter>();
        round = player.GetComponent<ArenaRound>();
        body = GetComponent<Rigidbody2D>();
        baselineBot = forceBaseline || ArenaMainMenu.UseBaselineBot;
        ResetTactics();
    }

    private void OnEnable() => round.RoundReset += ResetTactics;
    private void OnDisable() => round.RoundReset -= ResetTactics;

    private void ResetTactics()
    {
        nextAttackAt = 0f;
        nextAttackIsHeavy = !baselineBot;
    }

    private void FixedUpdate()
    {
        Vector2 direction = player.position - body.position;
        fighter.Face(direction);
        if(evaluationMode != "baseline")
        {
            float stop = fighter.GetAttackReach(false) * .85f;
            Vector2 move = evaluationMode == "approaching" && direction.sqrMagnitude > stop * stop
                ? direction.normalized : Vector2.zero;
            body.linearVelocity = fighter.GetMovementVelocity(move);
            return;
        }

        if (baselineBot && !fighter.IsHealing
            && playerFighter.IsAboutToHit(body.position, 0.12f))
            fighter.TryDodge(-direction);

        if (baselineBot)
        {
            bool wantsHeal = fighter.Health <= fighter.MaxHealth * 0.5f && fighter.HealCharges > 0;
            if (wantsHeal && direction.sqrMagnitude > playerFighter.MaxAttackReach * playerFighter.MaxAttackReach)
                fighter.TryHeal();

            if (fighter.IsHealing || (wantsHeal && !fighter.IsWindingUp))
            {
                body.linearVelocity = fighter.GetMovementVelocity(-direction.normalized);
                return;
            }
        }

        float reach = fighter.GetAttackReach(nextAttackIsHeavy);
        float stopDistance = reach * 0.85f;
        bool shouldApproach = !fighter.IsWindingUp && direction.sqrMagnitude > stopDistance * stopDistance;
        body.linearVelocity = fighter.GetMovementVelocity(
            shouldApproach ? direction.normalized : Vector2.zero);

        if (Time.fixedTimeAsDouble + 0.000001 >= nextAttackAt
            && direction.sqrMagnitude <= reach * reach
            && fighter.TryAttack(nextAttackIsHeavy, direction))
        {
            body.linearVelocity = Vector2.zero;
            nextAttackAt = Time.fixedTimeAsDouble + (baselineBot ? 1.35f : attackInterval);
            if (baselineBot)
                nextAttackIsHeavy = !nextAttackIsHeavy;
        }
    }
}
