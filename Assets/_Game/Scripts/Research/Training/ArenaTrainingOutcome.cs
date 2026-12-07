public sealed class ArenaTrainingOutcome
{
    public string label;
    public float firstReward, secondReward;
    public static ArenaTrainingOutcome Resolve(int firstHp, int secondHp, float seconds, ArenaExperimentSettings settings)
    {
        bool knockout = firstHp <= 0 || secondHp <= 0;
        if (!knockout && seconds < settings.trainingEpisodeSeconds) return null;
        bool both = firstHp <= 0 && secondHp <= 0;
        return new ArenaTrainingOutcome {
            label = !knockout ? "TimeoutBothLose" : both ? "DoubleKnockoutBothWin" : firstHp > 0 ? "Team0Win" : "Team1Win",
            firstReward = knockout ? (both || firstHp > 0 ? settings.winReward : settings.lossReward) : settings.timeoutReward,
            secondReward = knockout ? (both || secondHp > 0 ? settings.winReward : settings.lossReward) : settings.timeoutReward
        };
    }
}
