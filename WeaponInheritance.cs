using dc.en;
using dc.pr;
using dc.tool;
using dc.ui;
using HaxeProxy.Runtime;
using ModCore.Utilities;

namespace MeatGrinder;

internal static class WeaponInheritance
{
    private static readonly string[] Colors = ["Brutality", "Tactic", "Survival"];
    private sealed record EquippedWeapon(int Slot, InventItem Item, int Level, int Colors, string[] Affixes);
    private sealed record Replacement(Hero Hero, Dictionary<nint, InventItem> Drops);

    [ThreadStatic]
    private static Replacement? replacement;

    internal static bool IsReplacing => replacement is not null;

    internal static void Install()
    {
        Hook_Hero.pickItem += (orig, hero, source, incoming, complete) =>
            ValidateReplacement(hero, incoming, () => orig(hero, source, incoming, complete));
        Hook_ReplaceItem.onValidate += (orig, dialog) =>
            ValidateReplacement(Game.Class.ME?.hero, dialog.item, () => orig(dialog));
        Hook_ReplaceItemWithDual.onValidate += (orig, dialog) =>
            ValidateReplacement(Game.Class.ME?.hero, dialog.item, () => orig(dialog));
        Hook_ReplaceSingleItem.onValidate += (orig, dialog) =>
            ValidateReplacement(Game.Class.ME?.hero, dialog.item, () => orig(dialog));
        Hook_Hero.dropAndUpdateItem += (orig, hero, item) =>
        {
            var dropped = orig(hero, item);
            if (replacement is { } change && change.Hero.HashlinkPointer == hero.HashlinkPointer &&
                dropped is not null)
                change.Drops[item.HashlinkPointer] = dropped;
            return dropped;
        };
    }

    private static void ValidateReplacement(Hero? hero, InventItem? incoming, Action validate)
    {
        var game = hero?._level?.game;
        if (IsReplacing || !WeaponTuning.IsActive(game) ||
            hero?.inventory is not { } inventory || incoming?.kind is not InventItemKind.Weapon)
        {
            validate();
            return;
        }

        var state = KillProgression.TrackRewards(hero, game!.data);
        var previous = HeldWeapons(inventory).Select(held => new EquippedWeapon(held.Slot, held.Item,
            held.Item.getRawItemLevel(), GetColors(held.Item), GearAffixes.ReadKeys(held.Item))).ToArray();

        // The confirm handler can refresh an empty slot before committing the
        // purchase, and can put a clone of the outgoing weapon on the floor.
        var change = new Replacement(hero, []);
        replacement = change;
        try { validate(); }
        finally { replacement = null; }

        if (hero.inventory is not { } updated)
            return;
        var heldAfter = HeldWeapons(updated).ToArray();
        var (slot, equipped) = heldAfter.FirstOrDefault(held => SameItem(held.Item, incoming));
        if (equipped is null || previous.Any(old => SameItem(old.Item, equipped)))
            return;

        if (equipped.permanentId < 0)
            equipped.permanentId = game.data.getNextItemPermanentId();

        int beforeLevel = equipped.getRawItemLevel();
        int copied = 0;
        int moved = 0;
        int colors = GetColors(equipped);
        foreach (var outgoing in previous)
        {
            bool stillHeld = heldAfter.Any(held => SameItem(held.Item, outgoing.Item));
            bool canInheritStock = slot >= 0 && outgoing.Slot == slot && (outgoing.Colors & colors) != 0;
            if (stillHeld && !canInheritStock)
                continue;

            string[] stockAffixes = outgoing.Affixes;
            if (state.RewardsByItem is { } tracked && tracked.TryGetValue(outgoing.Item.permanentId, out var rewards))
            {
                if (canInheritStock)
                {
                    var baseEffects = stockAffixes.ToList();
                    foreach (string id in rewards.Stars.Concat(rewards.Legends))
                        baseEffects.Remove(id);
                    stockAffixes = baseEffects.ToArray();
                }
                if (!stillHeld)
                {
                    change.Drops.TryGetValue(outgoing.Item.HashlinkPointer, out var dropped);
                    moved += GearAffixes.MoveRewards(outgoing.Item, dropped, equipped, rewards, state.RewardsFor(equipped.permanentId));
                    if (rewards.IsEmpty)
                        tracked.Remove(outgoing.Item.permanentId);
                }
            }

            if (canInheritStock)
            {
                RaiseLevelTo(equipped, outgoing.Level);
                bool sameWeapon = Kind(outgoing.Item) == Kind(equipped);
                copied += GearAffixes.CopyCompatible(equipped, stockAffixes, sameWeapon);
            }
        }

        if (equipped.getRawItemLevel() > beforeLevel || copied > 0 || moved > 0)
        {
            hero.onEquipedItemsChange(Ref<bool>.In(true), default, default);
            string message = moved > 0 ? $"继承无双词条 · +{moved}" :
                $"同色继承 · 武器等级 {equipped.getRawItemLevel()} · 词条 +{copied}";
            hero.popText(message.AsHaxeString(), 0xFFDF94);
        }

        KillProgression.GrantOnPickup(hero, equipped);
    }

    private static IEnumerable<(int Slot, InventItem Item)> HeldWeapons(Inventory inventory)
    {
        for (int slot = 0; slot < inventory.nbWeapons; slot++)
            if (inventory.getEquippedWeaponOn(slot) is { kind: InventItemKind.Weapon } item)
                yield return (slot, item);
        if (inventory.getBackpackWeapon() is { kind: InventItemKind.Weapon } backpack)
            yield return (-1, backpack);
    }

    private static bool SameItem(InventItem left, InventItem right) =>
        left.HashlinkPointer == right.HashlinkPointer ||
        (left.permanentId >= 0 && left.permanentId == right.permanentId && Kind(left) == Kind(right));

    private static string? Kind(InventItem item) => item.getItemKind()?.ToString();

    private static int GetColors(InventItem item)
    {
        int result = 0;
        for (int i = 0; i < Colors.Length; i++)
            if (item.isTierCategory(Colors[i].AsHaxeString()))
                result |= 1 << i;
        return result;
    }

    private static void RaiseLevelTo(InventItem item, int level)
    {
        if (item.getRawItemLevel() < level)
            item.setItemLevel(level);
        if (item.pairedItem is { } paired && paired.getRawItemLevel() < level)
            paired.setItemLevel(level);
    }
}
