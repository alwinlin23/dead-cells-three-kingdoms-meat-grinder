using dc;
using dc.hl.types;
using dc.tool;
using ModCore.Utilities;

namespace MeatGrinder;

internal static class GearAffixes
{
    internal const int Ordinary = 2;
    internal const int Starred = 3;
    internal const int Legendary = 4;
    private const string ForceFieldBypass = "IgnoreGlobalShield";
    private static readonly string[] Stars =
    [
        "HeavyDamageRare", "HeavyStun", "SuperPierce",
        "RunSpeedOnUse", "RunSpeedOnCrit", "StrongIce", "ExtraAmmoFew", "RunSpeedOnKill",
        "PoisonOnHit", "BleedOnHit", "OilAndFireOnUse", "OilAndFireOnDestroy",
        "FireBullet", "PoisonBullet", "PoisonCloudOnHit", "CounterAttack",
        "ArrowSalve", "MoreDamage", "BleedPoison", "BleedPropagation",
        "GlobalShieldOnUse", "PushOnStop", "ExtendedDuration",
    ];

    // These legendary effects are driven by hits, kills or damage rules and
    // can work on a different weapon. Mechanics unique to a weapon stay there.
    private static readonly string[] PortableLegends =
    [
        "DeathRoot", "FireOnHit", "GlobalShieldOnKill", "GoldDamageBuff",
        "RootOnHit", "RandomEffect", "OilOnKill", "OmaeWaMou", "SuperBackDamage",
    ];

    private static readonly HashSet<string> KnownProgressionLegends = new(
        PortableLegends.Concat([
            "MegaCrit", "SuperBleedOnCrit", "OvershieldOnCrit", "DoubleStack",
            "BiggerExplosion", "HealMidLife", "SuperBump",
        ]), StringComparer.Ordinal);

    internal static string? RollReward(InventItem item, bool legendary, string? preferred = null)
    {
        var native = ReadNativeLegends(item).ToHashSet(StringComparer.Ordinal);
        if (legendary && native.FirstOrDefault(id => TryAppendUnique(item, id, force: true)) is { } signature)
            return signature;

        int group = legendary ? Legendary : Starred;
        if (preferred is not null && RollGroup(preferred, native) == group &&
            (!legendary || PortableLegends.Contains(preferred, StringComparer.Ordinal)) &&
            !KeepOnReroll(preferred) && TryAppendUnique(item, preferred))
            return preferred;

        var pool = legendary ? Shuffle(PortableLegends) : Shuffle(Stars.Except(native, StringComparer.Ordinal));
        if (pool.FirstOrDefault(id => TryAppendUnique(item, id)) is { } fresh)
            return fresh;

        // A weapon can accumulate more rewards than its pool has unique effects.
        if (legendary && item.kind is not InventItemKind.Weapon)
            return null;
        string fallback = legendary ? "FireOnHit" : "MoreDamage";
        return TryAppend(item, fallback.AsHaxeString(), force: true) ? fallback : null;
    }

    internal static ItemRewards IdentifyRewards(InventItem item, int stars, int legends)
    {
        var native = ReadNativeLegends(item).ToHashSet(StringComparer.Ordinal);
        var stockLegends = item.hasAffix("Legendary".AsHaxeString())
            ? new HashSet<string>(native, StringComparer.Ordinal)
            : [];
        var rewards = new ItemRewards();
        // Rewards on pre-v1.2.3 gear and the additional slots after a reforge
        // follow the stock effects within their respective groups.
        foreach (string id in ReadKeys(item).Reverse())
        {
            if (rewards.Stars.Count == stars && rewards.Legends.Count == legends)
                break;
            if (KeepOnReroll(id) || stockLegends.Remove(id))
                continue;
            int group = RollGroup(id, native);
            if (group == Starred && rewards.Stars.Count < stars)
                rewards.Stars.Add(id);
            if (group == Legendary && rewards.Legends.Count < legends)
                rewards.Legends.Add(id);
        }
        return rewards;
    }

    internal static int MoveRewards(InventItem from, InventItem? dropped, InventItem to,
        ItemRewards source, ItemRewards destination)
    {
        return MoveGroup(source.Legends, destination.Legends, legendary: true) +
            MoveGroup(source.Stars, destination.Stars, legendary: false);

        int MoveGroup(List<string> oldKeys, List<string> newKeys, bool legendary)
        {
            int moved = 0;
            for (int i = oldKeys.Count - 1; i >= 0; i--)
            {
                string old = oldKeys[i];
                if (RollReward(to, legendary, old) is not { } granted)
                    continue;
                newKeys.Add(granted);
                var key = old.AsHaxeString();
                from.removeOneAffix(key);
                if (dropped is not null && dropped.HashlinkPointer != from.HashlinkPointer)
                    dropped.removeOneAffix(key);
                oldKeys.RemoveAt(i);
                moved++;
            }
            return moved;
        }
    }

    internal static bool IsLegendary(InventItem item, dc.String key) =>
        GetGroup(key) == Legendary || ReadNativeLegends(item).Contains(key.ToString(), StringComparer.Ordinal);

    internal static IEnumerable<string> ReadNativeLegends(InventItem item)
    {
        if (item.getItemKind() is not { } kind ||
            Data.Class.item?.byId?.get(kind) is not object data ||
            ReadField(data, "legendAffixes") is not ArrayObj entries)
            yield break;

        // Some weapon-specific legendary effects use the ordinary or starred group in CastleDB.
        for (int i = 0; i < entries.length; i++)
            if (entries.getDyn(i) is object entry &&
                ReadField(entry, "affix")?.ToString() is { Length: > 0 } id &&
                id != ForceFieldBypass && GetGroup(id.AsHaxeString()) is >= Ordinary and <= Legendary)
                yield return id;
    }

    internal static int RollGroup(string id, IReadOnlySet<string> native)
    {
        if (native.Contains(id))
            return Legendary;
        int? group = GetGroup(id.AsHaxeString());
        return group is >= Ordinary and <= Legendary ? group.Value : 0;
    }

    internal static bool KeepOnReroll(string id) =>
        id == ForceFieldBypass ||
        (FindAffix(id.AsHaxeString()) is { } data &&
            ReadField(data, "keepOnReroll") is true);

    internal static IEnumerable<string> RollCandidates(int group) =>
        group == Legendary ? Shuffle(PortableLegends) : Shuffle(RollableStats(group));

    internal static int FillUnique(InventItem item, IEnumerable<string> candidates, int count, bool force = false)
    {
        if (count == 0)
            return 0;

        int added = 0;
        foreach (string id in candidates)
        {
            if (TryAppendUnique(item, id, force) && ++added == count)
                break;
        }
        return added;
    }

    private static bool TryAppendUnique(InventItem item, string id, bool force = false)
    {
        var key = id.AsHaxeString();
        return !item.hasAffix(key) && (force || item.canReceiveAffix(key)) && TryAppend(item, key, force);
    }

    private static string[] Shuffle(IEnumerable<string> candidates)
    {
        var shuffled = candidates.ToArray();
        Random.Shared.Shuffle(shuffled);
        return shuffled;
    }

    private static IEnumerable<string> RollableStats(int group)
    {
        if (Data.Class.affix?.byIndex is not { } rows)
            yield break;

        for (int i = 0; i < rows.get_length(); i++)
            if (rows.getDyn(i) is object row &&
                ReadField(row, "group") is int candidateGroup && candidateGroup == group &&
                ReadField(row, "chance") is int chance && chance > 0 &&
                ReadField(row, "id")?.ToString() is { Length: > 0 } id)
                yield return id;
    }

    internal static string[] ReadKeys(InventItem item)
    {
        var keys = new List<string>();
        if (item.affixes is { } affixes)
        {
            for (int i = 0; i < affixes.length; i++)
            {
                object? value = affixes.getDyn(i);
                if (value?.ToString() is { Length: > 0 } key)
                    keys.Add(key);
            }
        }
        return keys.ToArray();
    }

    internal static int CopyCompatible(InventItem target, string[] keys, bool sameWeapon)
    {
        int copied = 0;
        foreach (string id in keys.Distinct(StringComparer.Ordinal))
        {
            if (id == ForceFieldBypass)
                continue;

            var key = id.AsHaxeString();
            if (target.hasAffix(key))
                continue;

            // Stock stat and special affixes use groups 2 through 4. Rarity,
            // quality, starter and inventory markers belong to other groups.
            if (GetGroup(key) is not int group || group is < Ordinary or > Legendary ||
                (group == Legendary && !sameWeapon && !KnownProgressionLegends.Contains(id)))
                continue;

            if (target.canReceiveAffix(key) && TryAppend(target, key, force: false))
                copied++;
        }
        return copied;
    }

    private static object? FindAffix(dc.String key) => Data.Class.affix?.byId?.get(key);

    private static int? GetGroup(dc.String key) =>
        FindAffix(key) is { } row && ReadField(row, "group") is int group ? group : null;

    private static object? ReadField(object row, string name) => _Reflect.s_field(row, name.AsHaxeString());

    private static bool TryAppend(InventItem item, dc.String key, bool force)
    {
        int before = item.affixes?.length ?? 0;
        item.addAffix(key, new(ref force));
        return item.affixes is { } applied && applied.length > before && item.hasAffix(key);
    }
}
