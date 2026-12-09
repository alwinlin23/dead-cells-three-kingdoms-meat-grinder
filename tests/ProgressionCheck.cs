using System.Text.Json;
using MeatGrinder;

var progress = new RunProgress();
progress.BindToRun(17, 9);
for (int kill = 1; kill <= 302; kill++)
{
    bool leveled = progress.RecordKill();
    Require(leveled == (kill % 50 == 0), $"Unexpected level-up at {kill} kills");
    Require(progress.GetLevel() == kill / 50, $"Wrong level at {kill} kills");
    Require(progress.GetEarnedLegends() == kill / 150, $"Wrong legendary count at {kill} kills");
    Require(progress.KillsToNextLevel() == 50 - kill % 50, $"Wrong next threshold at {kill} kills");
}

progress.Stars = 6;
progress.Legends = 2;
progress.RewardsFor(0).Stars.Add("PoisonOnHit");
progress.RewardsFor(0).Legends.Add("FireOnHit");
progress.RewardsFor(14).Stars.Add("RunSpeedOnKill");
var resumed = JsonSerializer.Deserialize<RunProgress>(JsonSerializer.Serialize(progress))!;
resumed.BindToRun(17, 9);
Require(resumed.Kills == 302 && resumed.Stars == 6 && resumed.Legends == 2,
    "Reload must retain the kill count and all reward cursors");
Require(!resumed.HasPendingRewards(), "Reload must not award the same affixes again");
Require(resumed.RewardsByItem?.Count == 2 &&
    resumed.RewardsFor(0).Stars.SequenceEqual(new[] { "PoisonOnHit" }) &&
    resumed.RewardsFor(0).Legends.SequenceEqual(new[] { "FireOnHit" }) &&
    resumed.RewardsFor(14).Stars.SequenceEqual(new[] { "RunSpeedOnKill" }),
    "Reward ownership must round-trip, including the first native item ID zero");
resumed.BindToRun(18, 9);
Require(resumed.Kills == 0 && resumed.Stars == 0 && resumed.Legends == 0,
    "A new run with the same map seed must reset progress");
Require(resumed.RewardsByItem?.Count == 0, "A new run cannot inherit another run's reward ownership");
resumed.Kills = int.MaxValue;
Require(!resumed.RecordKill() && resumed.Kills == int.MaxValue, "Kill count must never overflow");

var oldGearLevelSave = JsonSerializer.Deserialize<RunProgress>(
    """{"RunId":17,"Seed":9,"Kills":150,"Stars":3,"Legends":1,"GearLevels":2,"VerifiedLegacyLegends":true}""")!;
oldGearLevelSave.BindToRun(17, 9);
Require(oldGearLevelSave.GetLevel() == 3 && !oldGearLevelSave.HasPendingRewards(),
    "A v1.2.0 save must retain the run level and discard pending equipment levels");
for (int kill = 0; kill < 50; kill++)
    oldGearLevelSave.RecordKill();
Require(oldGearLevelSave.GetLevel() == 4 && oldGearLevelSave.HasPendingRewards(),
    "A resumed run must keep earning starred affixes");

var oldSave = JsonSerializer.Deserialize<RunProgress>(
    """{"RunId":17,"Seed":9,"Kills":150,"Stars":3,"Legends":1}""")!;
oldSave.BindToRun(17, 9);
Require(oldSave.GetLevel() == 3 && oldSave.HasPendingRewards(),
    "A v1.0.0 save must retain the kills and trigger legendary verification");
oldSave.VerifyLegacyLegends(existingLegends: 0);
Require(oldSave.Legends == 0 && oldSave.GetEarnedLegends() == 1,
    "A missing legendary affix must be made claimable again");
oldSave.Legends = 1;
oldSave.VerifyLegacyLegends(existingLegends: 0);
Require(!oldSave.HasPendingRewards(), "Legacy confirmation must happen only once");
System.Console.WriteLine("Progression, legacy rewards, save round trip and new-run reset passed.");

static void Require(bool passed, string description)
{
    if (!passed)
        throw new System.InvalidOperationException(description);
}
