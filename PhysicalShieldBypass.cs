using dc.en;
using dc.tool;
using dc.tool.atk;

namespace MeatGrinder;

internal static class PhysicalShieldBypass
{
    internal static void Install()
    {
        // These predicates handle directional shield blocks. The force-field
        // check still runs in AttackTargetImpl.updateHitResult after them.
        Hook_AttackTargetImpl.isFrontBlockingAttack += (orig, target, attack) =>
            !BypassesShield(target, attack) && orig(target, attack);
        Hook_AttackTargetImpl.isBackBlockingAttack += (orig, target, attack) =>
            !BypassesShield(target, attack) && orig(target, attack);
    }

    private static bool BypassesShield(AttackTargetImpl target, AttackData attack) =>
        target.parent is Mob &&
        attack.source is Hero hero && WeaponTuning.IsActive(hero._level?.game) &&
        (attack.sourceItem ?? attack.sourceWeapon?.item)?.kind is InventItemKind.Weapon;
}
