using System.Reflection;
using dc.pr;
using dc.ui;
using Hashlink.Marshaling;
using Hashlink.Reflection.Members;
using HaxeProxy.Runtime.Internals;
using HashlinkHooks = ModCore.Modules.HashlinkHooks;

namespace MeatGrinder;

internal static class LegendaryAffixDisplay
{
    private delegate bool orig_isLegendaryAffix(NewItemDesc panel, dc.String affix);
    private delegate bool hook_isLegendaryAffix(orig_isLegendaryAffix orig, NewItemDesc panel, dc.String affix);

    internal static void Install()
    {
        // The generated predicate controls both row styling and ordering.
        // Resolve its live index from GameProxy because it varies by build.
        var method = typeof(NewItemDesc).GetMethod(
            nameof(NewItemDesc.ArrowFunction_onResize_L332_LC92), [typeof(dc.String)]);
        if (method?.GetCustomAttribute<HashlinkFIndexAttribute>() is { } index &&
            HashlinkMarshal.Module?.GetFunctionByFIndex(index.Index) is HashlinkFunction predicate)
        {
            HashlinkHooks.Instance.CreateHook(predicate, (hook_isLegendaryAffix)IsLegendaryAffix);
        }
    }

    private static bool IsLegendaryAffix(orig_isLegendaryAffix orig, NewItemDesc panel, dc.String affix) =>
        orig(panel, affix) ||
        (WeaponTuning.IsActive(Game.Class.ME) && panel.ii is { } item &&
            item.hasAffix(affix) && GearAffixes.IsLegendary(item, affix));
}
