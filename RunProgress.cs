namespace MeatGrinder;

public sealed class RunProgress
{
    internal const int KillsPerLevel = 50;
    internal const int LevelsPerLegendary = 3;

    public int RunId { get; set; } = -1;
    public int Seed { get; set; }
    public int Kills { get; set; }
    public int Stars { get; set; }
    public int Legends { get; set; }
    public bool VerifiedLegacyLegends { get; set; }
    public Dictionary<int, ItemRewards>? RewardsByItem { get; set; }

    internal int GetLevel() => Kills / KillsPerLevel;
    internal int GetEarnedLegends() => GetLevel() / LevelsPerLegendary;
    internal int KillsToNextLevel() => KillsPerLevel - Kills % KillsPerLevel;

    internal bool HasPendingRewards() =>
        !VerifiedLegacyLegends || Stars < GetLevel() || Legends < GetEarnedLegends();

    internal ItemRewards RewardsFor(int itemId)
    {
        var tracked = RewardsByItem ??= [];
        if (!tracked.TryGetValue(itemId, out var rewards))
            tracked[itemId] = rewards = new();
        return rewards;
    }

    internal void VerifyLegacyLegends(int existingLegends)
    {
        if (VerifiedLegacyLegends)
            return;
        // Earlier saves advanced this cursor without checking the result of addAffix.
        Legends = System.Math.Min(Legends, existingLegends);
        VerifiedLegacyLegends = true;
    }

    internal void BindToRun(int runId, int seed)
    {
        if (RunId == runId && Seed == seed)
            return;
        RunId = runId;
        Seed = seed;
        Kills = 0;
        Stars = 0;
        Legends = 0;
        VerifiedLegacyLegends = true;
        RewardsByItem = [];
    }

    internal bool RecordKill()
    {
        if (Kills == int.MaxValue)
            return false;
        Kills++;
        return Kills % KillsPerLevel == 0;
    }
}

public sealed class ItemRewards
{
    public List<string> Stars { get; set; } = [];
    public List<string> Legends { get; set; } = [];

    internal bool IsEmpty => Stars.Count == 0 && Legends.Count == 0;
}
