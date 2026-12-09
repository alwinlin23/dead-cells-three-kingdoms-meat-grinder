using dc.en;
using dc.pr;
using dc.tool;
using dc.ui;
using ModCore.Utilities;

namespace MeatGrinder;

internal static class AffixReforge
{
    private static readonly int[] RollOrder = [GearAffixes.Legendary, GearAffixes.Starred, GearAffixes.Ordinary];

    [ThreadStatic]
    private static Action? beforeEquipmentRefresh;

    internal static void Install()
    {
        Hook_ForgeUnderground.reforge += Reroll;
        Hook_Hero.onEquipedItemsChange += (orig, hero, updateHud, left, right) =>
        {
            var finish = beforeEquipmentRefresh;
            beforeEquipmentRefresh = null;
            finish?.Invoke();
            orig(hero, updateHud, left, right);
        };
    }

    private static void Reroll(Hook_ForgeUnderground.orig_reforge orig, ForgeUnderground forge,
        InventItem item, int? upgrade)
    {
        if (upgrade.GetValueOrDefault() != 0 || !WeaponTuning.IsActive(Game.Class.ME))
        {
            orig(forge, item, upgrade);
            return;
        }

        var previous = GearAffixes.ReadKeys(item);
        int ammo = item.ammo;
        var outerRefresh = beforeEquipmentRefresh;
        // The forge rolls vanilla stats first, then rebuilds the equipped weapon and HUD.
        beforeEquipmentRefresh = () => RestoreCounts(item, previous, ammo);
        try
        {
            orig(forge, item, upgrade);
            beforeEquipmentRefresh?.Invoke();
        }
        finally
        {
            beforeEquipmentRefresh = outerRefresh;
        }
    }

    private static void RestoreCounts(InventItem item, string[] previous, int ammo)
    {
        if (item.affixes is not { } affixes)
            return;

        var nativeKeys = GearAffixes.ReadNativeLegends(item).ToArray();
        var native = nativeKeys.ToHashSet(StringComparer.Ordinal);
        var rolled = GearAffixes.ReadKeys(item);
        foreach (string id in rolled)
            if (GearAffixes.RollGroup(id, native) != 0)
                item.removeOneAffix(id.AsHaxeString());

        // Preserve fixed effects and all vanilla bookkeeping such as rarity and reroll cost.
        var oldEffects = previous.Where(id => GearAffixes.RollGroup(id, native) != 0).ToArray();
        var fixedEffects = oldEffects.Where(GearAffixes.KeepOnReroll).ToHashSet(StringComparer.Ordinal);
        foreach (string id in oldEffects)
            if (fixedEffects.Contains(id))
                affixes.push(id.AsHaxeString());

        var oldKeys = oldEffects.ToHashSet(StringComparer.Ordinal);
        foreach (int group in RollOrder)
        {
            string[] oldGroup = oldEffects.Where(id => !fixedEffects.Contains(id) &&
                GearAffixes.RollGroup(id, native) == group).ToArray();
            int remaining = oldGroup.Length;
            if (remaining == 0)
                continue;

            if (group == GearAffixes.Legendary)
                remaining -= GearAffixes.FillUnique(item, nativeKeys, remaining, force: true);
            if (remaining != 0)
            {
                var candidates = rolled.Concat(GearAffixes.RollCandidates(group)).Where(id =>
                    !oldKeys.Contains(id) && !GearAffixes.KeepOnReroll(id) && GearAffixes.RollGroup(id, native) == group);
                remaining -= GearAffixes.FillUnique(item, candidates, remaining);
            }
            remaining -= GearAffixes.FillUnique(item, oldGroup, remaining);
            remaining -= GearAffixes.FillUnique(item, oldGroup, remaining, force: true);

            // A legacy item can have more slots than there are distinct effects of this type.
            // At that point, retain previous effects to preserve the exact slot count.
            if (remaining != 0)
            {
                var oldDuplicates = oldGroup.GroupBy(id => id).SelectMany(copies => copies.Skip(1));
                foreach (string id in oldDuplicates.Concat(oldGroup).Take(remaining))
                    affixes.push(id.AsHaxeString());
            }
        }

        // The intermediate rolls can temporarily lower the ammo capacity.
        if (ammo > 0 && item.kind is InventItemKind.Weapon)
            item.ammo = Math.Min(ammo, item.getMaxAmmo());

        KillProgression.TrackReforgedRewards(item);
    }
}
