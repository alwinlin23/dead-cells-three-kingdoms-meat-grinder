using dc.en;
using dc.en.mob;
using dc.pr;
using Mob = dc.en.Mob;
using Spawn = dc.level.Mob;

namespace MeatGrinder;

internal static class Reinforcements
{
    private const int EnemyMultiplier = 10;
    private static readonly int[] NearbyColumns = [-1, 1, -2, 2, -3, 3, -4, 4];
    [ThreadStatic] private static nint attachingLevel;

    internal static void Install()
    {
        Hook_Level.attachMobs += (orig, level) =>
        {
            var previous = attachingLevel;
            if (WeaponTuning.IsActive(level.game))
                attachingLevel = level.HashlinkPointer;
            try { orig(level); }
            finally { attachingLevel = previous; }
        };
        Hook_Level.attachMob += AttachMob;
    }

    private static Mob AttachMob(Hook_Level.orig_attachMob orig, Level level, Spawn source)
    {
        var first = orig(level, source);
        if (attachingLevel != level.HashlinkPointer || first is null ||
            source.boss || source.elite || source.inEgg || source.inStone || source.inShrine ||
            first is Boss || first.isTrashMob() || first._infos?.group is not (>= 0 and <= 3))
            return first!;

        // Use native map enemies as templates. Scripted spawns after attachment,
        // elite shrines, boss phases and original loot are handled by the game.
        var map = level.map;
        var room = map.getRoomAt(source.cx, source.cy);
        var floor = map.getGroundY(source.cx, source.cy);
        int[] columns = NearbyColumns
            .Select(offset => source.cx + offset)
            .Where(x => x >= 0 && x < map.wid && room is not null &&
                map.getRoomAt(x, source.cy)?.HashlinkPointer == room.HashlinkPointer &&
                map.checkCollRect(x, source.cy, 1, 1, false) &&
                map.getGroundY(x, source.cy) == floor)
            .Prepend(source.cx)
            .ToArray();

        for (int i = 0; i < EnemyMultiplier - 1; i++)
        {
            var copy = new Spawn(source.kind, columns[i % columns.Length], source.cy,
                source.dmgTier, source.lifeTier, null)
            {
                dir = source.dir,
            };
            var extra = orig(level, copy);
            if (extra is not null)
                extra.xr = 0.2 + 0.15 * ((i / columns.Length) % 5);
        }

        return first;
    }
}
