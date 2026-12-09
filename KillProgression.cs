using dc.en;
using dc.pr;
using dc.tool;
using HaxeProxy.Runtime;
using ModCore.Storage;
using ModCore.Utilities;

namespace MeatGrinder;

internal static class KillProgression
{
    private static SaveData<RunProgress> saved = null!;

    internal static void Install()
    {
        // Subscribe to the framework's save events before any game is loaded.
        saved = new("MeatGrinder.KillProgression");
        Hook_Hero.onMobDeath += OnKill;
        Hook_Hero.onAfterPickItem += (orig, hero, item) =>
        {
            orig(hero, item);
            if (!WeaponInheritance.IsReplacing)
                GrantOnPickup(hero, item);
        };
        Hook_Game.initHero += (orig, game, level, x, y, body, intro, previous) =>
        {
            var hero = orig(game, level, x, y, body, intro, previous);
            if (hero is not null && WeaponTuning.IsActive(game))
                GrantPending(hero, PreferredItem(hero, null), GetProgress(game.data), notify: false);
            return hero;
        };
        WeaponInheritance.Install();
        Hook_InventItem.getGameplayDesc += (orig, item, tier) =>
        {
            var original = orig(item, tier);
            var game = Game.Class.ME;
            if (!WeaponTuning.IsActive(game) || !IsEquipment(item))
                return original;
            var state = GetProgress(game.data);
            return $"{original}\n无双等级 Lv.{state.GetLevel()}  ·  击杀 {state.Kills}  ·  再杀 {state.KillsToNextLevel()} 只升级"
                .AsHaxeString();
        };
    }

    private static void OnKill(Hook_Hero.orig_onMobDeath orig, Hero hero, Mob mob)
    {
        var game = hero._level?.game;
        if (!WeaponTuning.IsActive(game) || mob is null)
        {
            orig(hero, mob);
            return;
        }

        // Read vanilla eligibility at the mob-death boundary. Some weapons
        // add multiple streak kills for one mob, so count events, not the delta.
        var data = game!.data;
        int before = data.killCount;
        var attack = mob.lastAtkData;
        var finishingItem = attack?.sourceItem ?? attack?.sourceWeapon?.item;
        orig(hero, mob);
        if (data.killCount <= before)
            return;

        var state = GetProgress(data);
        state.RecordKill();
        if (state.HasPendingRewards())
            GrantPending(hero, PreferredItem(hero, finishingItem), state);
    }

    private static RunProgress GetProgress(GameData data)
    {
        // SaveData is written alongside the same save checkpoint as the items
        // with the awarded affixes. A new run can reuse the same map seed.
        var state = saved.Value;
        state.BindToRun(data.curRunId, data.gameSeed);
        return state;
    }

    private static bool IsEquipment(InventItem? item) =>
        item?.kind is InventItemKind.Weapon or InventItemKind.Active;

    internal static void GrantOnPickup(Hero hero, InventItem? incoming)
    {
        var game = hero._level?.game;
        if (WeaponTuning.IsActive(game) && FindOwned(hero.inventory, incoming) is { } item)
            GrantPending(hero, item, GetProgress(game!.data));
    }

    private static void GrantPending(Hero hero, InventItem? item, RunProgress state, bool notify = true)
    {
        TrackLegacyRewards(hero.inventory, hero._level?.game?.data, state);
        if (item is null || !state.HasPendingRewards())
            return;

        if (item.permanentId < 0 && hero._level?.game?.data is { } data)
            item.permanentId = data.getNextItemPermanentId();

        int level = state.GetLevel();
        int stars = state.Stars;
        int legends = state.Legends;
        while (state.Stars < level && GearAffixes.RollReward(item, legendary: false) is { } star)
        {
            state.RewardsFor(item.permanentId).Stars.Add(star);
            state.Stars++;
        }
        while (state.Legends < state.GetEarnedLegends() && GearAffixes.RollReward(item, legendary: true) is { } legend)
        {
            state.RewardsFor(item.permanentId).Legends.Add(legend);
            state.Legends++;
        }

        if (!notify || (state.Stars == stars && state.Legends == legends))
            return;

        hero.hudInitItems();
        string text = $"无双等级 Lv.{level}  ★ +{state.Stars - stars}";
        if (state.Legends > legends)
            text += $"  传说 +{state.Legends - legends}";
        hero.popText(text.AsHaxeString(), state.Legends > legends ? 0xFFB04A : 0xFFDF94);
    }

    private static InventItem? PreferredItem(Hero hero, InventItem? finishingItem) =>
        FindOwned(hero.inventory, finishingItem) ??
        FindOwned(hero.inventory, hero.weaponsManager?.lastWeaponUsed?.item) ??
        HeldEquipment(hero.inventory).FirstOrDefault();

    private static InventItem? FindOwned(Inventory? inventory, InventItem? candidate)
    {
        if (candidate is null || !IsEquipment(candidate))
            return null;
        var owned = inventory?.getByPermanentId(candidate.permanentId);
        if (owned is null || !IsEquipment(owned))
            return null;
        if (owned.HashlinkPointer == candidate.HashlinkPointer)
            return owned;
        return candidate.permanentId >= 0 && owned.getItemKind()?.ToString() == candidate.getItemKind()?.ToString()
            ? owned : null;
    }

    private static IEnumerable<InventItem> HeldEquipment(Inventory? inventory)
    {
        if (inventory is null)
            yield break;
        for (int i = 0; i < inventory.nbWeapons; i++)
            if (inventory.getEquippedWeaponOn(i) is { } weapon && IsEquipment(weapon))
                yield return weapon;
        if (inventory.getBackpackWeapon() is { } backpack && IsEquipment(backpack))
            yield return backpack;
        for (int i = 0; i < inventory.nbActives; i++)
            if (inventory.getActiveOn(i) is { } active && IsEquipment(active))
                yield return active;
    }

    internal static RunProgress TrackRewards(Hero hero, GameData data)
    {
        var state = GetProgress(data);
        TrackLegacyRewards(hero.inventory, data, state);
        return state;
    }

    internal static void TrackReforgedRewards(InventItem item)
    {
        var game = Game.Class.ME;
        if (game?.hero is not { } hero)
            return;

        var state = TrackRewards(hero, game.data);
        if (state.RewardsByItem is { } tracked && tracked.TryGetValue(item.permanentId, out var rewards))
        {
            var rerolled = GearAffixes.IdentifyRewards(item, rewards.Stars.Count, rewards.Legends.Count);
            if (rerolled.Stars.Count == rewards.Stars.Count)
                rewards.Stars = rerolled.Stars;
            if (rerolled.Legends.Count == rewards.Legends.Count)
                rewards.Legends = rerolled.Legends;
        }
    }

    private static void TrackLegacyRewards(Inventory? inventory, GameData? data, RunProgress state)
    {
        if (inventory is null || data is null || state.RewardsByItem is not null)
            return;

        var tracked = new Dictionary<int, ItemRewards>();
        int stars = state.Stars;
        int legends = state.Legends;
        var seen = new HashSet<int>();
        var candidates = new List<(int ItemId, ItemRewards Rewards)>();
        foreach (var item in HeldEquipment(inventory))
        {
            if (item.permanentId < 0)
                item.permanentId = data.getNextItemPermanentId();
            if (!seen.Add(item.permanentId))
                continue;
            var rewards = GearAffixes.IdentifyRewards(item, stars, legends);
            if (!rewards.IsEmpty)
                candidates.Add((item.permanentId, rewards));
        }
        // Prefer gear carrying a pile of rewards over another item's single stock star.
        foreach (var (itemId, rewards) in candidates.OrderByDescending(c => c.Rewards.Stars.Count + c.Rewards.Legends.Count))
        {
            if (rewards.Stars.Count > stars)
                rewards.Stars.RemoveRange(stars, rewards.Stars.Count - stars);
            if (rewards.Legends.Count > legends)
                rewards.Legends.RemoveRange(legends, rewards.Legends.Count - legends);
            if (!rewards.IsEmpty)
                tracked[itemId] = rewards;
            stars -= rewards.Stars.Count;
            legends -= rewards.Legends.Count;
        }

        // Earlier saves only recorded how many rewards had been paid. Match
        // the surviving effects and make missing rewards claimable once.
        state.RewardsByItem = tracked;
        state.Stars -= stars;
        state.Legends -= legends;
        state.VerifyLegacyLegends(state.Legends);
    }
}
