using dc;
using dc.en;
using dc.hl.types;
using dc.pr;
using dc.tool;
using dc.tool.skill;
using dc.tool.weap;
using ModCore.Utilities;

namespace MeatGrinder;

internal static class WeaponTuning
{
    private const double AttackSpeedMultiplier = 4;
    private const double AttackRangeMultiplier = 4;
    private static nint activeGame;
    private static nint patchedWeapons;
    private static readonly List<(object Row, dc.String Key, object Value)> OriginalValues = [];
    private static readonly Dictionary<string, dc.String> Keys = new(StringComparer.Ordinal);

    // The CDB props records reuse names such as range and distance for angles,
    // critical-hit conditions and durations. Only scale actual reach here.
    private static readonly Dictionary<string, string[]> ItemReach = new(StringComparer.Ordinal)
    {
        ["SnakeFang"] = ["range", "width"],
        ["TPSword"] = ["range", "width"],
        ["Starfury"] = ["range"],
        ["TickScytheLeft"] = ["distance"],
        ["TickScytheRight"] = ["distance"],
        ["VampireKiller"] = ["range"],
        ["LightningWhip"] = ["range"],
        ["MagicSalve"] = ["range"],
        ["Boomerang"] = ["range"],
        ["Cross"] = ["range"],
        ["ThunderShield"] = ["range", "width"],
        ["IceShield"] = ["range"],
    };

    private static readonly HashSet<string> StrikeReach = new(StringComparer.Ordinal)
    {
        "Burner", "ExplosiveCrossBow", "ExplosiveCrossBowOffHand", "FireBall",
        "LightningWhip", "SismicBlade", "TentacleWhip", "Whip", "WiggleWhip",
        "AreaShield", "BloodShield", "Tombstone", "RichterVampireKiller",
    };

    internal static void Install()
    {
        Hook_Game.gameGenData += (orig, game) =>
        {
            BeginRun(game);
            orig(game);
        };
        Hook_Game.init += (orig, game) =>
        {
            BeginRun(game);
            orig(game);
        };
        Hook_Game.onReload += (orig, game) =>
        {
            BeginRun(game);
            orig(game);
        };
        Hook_Game.onDispose += (orig, game) =>
        {
            if (IsActive(game))
            {
                activeGame = 0;
                RestoreDatabase();
            }
            orig(game);
        };
        Hook__Weapon.create += (orig, hero, item) =>
        {
            if (IsActive(hero._level?.game ?? Game.Class.ME))
                ApplyDatabase();
            return orig(hero, item);
        };
        // Every WeaponSkill reads this multiplier, including attacks made
        // by the backpack paths that set the base speed themselves.
        Hook_Weapon.get_attackSpeed += (orig, weapon) =>
            orig(weapon) * (IsActive(weapon.owner?._level?.game) ? AttackSpeedMultiplier : 1);
        Hook_OldSkill.getCooldownSpeed += (orig, skill) =>
            orig(skill) * (skill is WeaponSkill && IsActive(skill.owner?._level?.game)
                ? AttackSpeedMultiplier : 1);
        // A chargeable bow also has its own counter, independent of WeaponSkill.
        Hook_BaseBow.getBowElapsedChargeS += (orig, bow) =>
            orig(bow) * (IsActive(bow.owner?._level?.game) ? AttackSpeedMultiplier : 1);
        Hook_KingScepter.checkHit += (orig, weapon, target) =>
        {
            var hero = weapon.owner;
            if (!IsActive(hero?._level?.game) || target is null)
            {
                orig(weapon, target);
                return;
            }

            // The dash tests the sum of both contact radii and then performs
            // the normal wall and hit checks. Expand that sum for this call.
            double radius = hero!.radius;
            hero.radius = radius + (radius + target.radius) * (AttackRangeMultiplier - 1);
            try { orig(weapon, target); }
            finally { hero.radius = radius; }
        };
        Hook_Bullet.fixedUpdate += UpdateBullet;
        Hook_Fx.playWeaponAnim += (orig, fx, owner, strike, speed, spriteName, color, frame) =>
        {
            var sprite = orig(fx, owner, strike, speed, spriteName, color, frame);
            if (sprite is not null && owner is Hero && IsActive(owner._level?.game) &&
                strike?.area?.width > 0)
            {
                sprite.scaleX *= AttackRangeMultiplier;
                sprite.scaleY *= AttackRangeMultiplier;
            }
            return sprite;
        };
    }

    internal static bool IsActive(Game? game) =>
        activeGame != 0 && game?.HashlinkPointer == activeGame;

    private static void BeginRun(Game game)
    {
        nint next = MeatGrinderMod.EnabledFor(game) ? game.HashlinkPointer : 0;
        if (activeGame != next)
        {
            RestoreDatabase();
            activeGame = next;
        }
        if (activeGame != 0)
            ApplyDatabase();
    }

    private static void ApplyDatabase()
    {
        var weapons = Data.Class.weapon?.all;
        if (weapons is null || weapons.HashlinkPointer == patchedWeapons)
            return;

        RestoreDatabase();
        try
        {
            foreach (var row in Elements(weapons))
            {
                string id = Field(row, "item")?.ToString() ?? "";
                foreach (var strike in Elements(Field(row, "strikeChain")))
                {
                    // This control lock is applied separately from cast speed.
                    Scale(strike, "lockCtrlAfter", 1 / AttackSpeedMultiplier);
                    Scale(strike, "earlyCombo", 1 / AttackSpeedMultiplier);
                    if (Field(strike, "area") is { } area && Number(Field(area, "width")) > 0)
                    {
                        Scale(area, "width");
                        Scale(area, "offsetCaseX");
                        Scale(area, "offsetCaseY");
                        if (Number(Field(area, "shape")) == 1)
                            Scale(area, "height");
                    }
                    if (StrikeReach.Contains(id) && Field(strike, "props") is { } props)
                        Scale(props, "range", builtInDistance: id == "LightningWhip" ? 3 : 0);
                }
            }

            foreach (var row in Elements(Data.Class.item?.all))
            {
                string id = Field(row, "id")?.ToString() ?? "";
                if (!ItemReach.TryGetValue(id, out var fields) || Field(row, "props") is not { } props)
                    continue;
                foreach (string name in fields)
                    Scale(props, name, builtInDistance: id == "LightningWhip" ? 3 : 0);
            }
            patchedWeapons = weapons.HashlinkPointer;
        }
        catch
        {
            RestoreDatabase();
            throw;
        }
    }

    private static void UpdateBullet(Hook_Bullet.orig_fixedUpdate orig, Bullet bullet)
    {
        var attack = bullet.atk;
        // Magic Missiles sets its flight limit from its already scaled item
        // range. Other weapon bullets use their original individual limits.
        if (!IsActive(bullet._level?.game) || bullet is dc.en.bu.MagicSalve ||
            attack?.source is not Hero ||
            (attack.sourceItem ?? attack.sourceWeapon?.item)?.kind is not InventItemKind.Weapon ||
            bullet.maxDist <= 0)
        {
            orig(bullet);
            return;
        }

        // Keep walls, piercing and ammo rules native. Use the expanded limit
        // during movement without baking a second multiplier into saves.
        double distance = bullet.maxDist;
        double expanded = distance * AttackRangeMultiplier;
        bullet.maxDist = expanded;
        try { orig(bullet); }
        finally
        {
            if (!bullet.destroyed && bullet.maxDist == expanded)
                bullet.maxDist = distance;
        }
    }

    private static void RestoreDatabase()
    {
        for (int i = OriginalValues.Count - 1; i >= 0; i--)
        {
            var (row, key, value) = OriginalValues[i];
            _Reflect.s_setField(row, key, value);
        }
        OriginalValues.Clear();
        patchedWeapons = 0;
    }

    private static void Scale(object row, string name, double factor = AttackRangeMultiplier,
        double builtInDistance = 0)
    {
        var key = Key(name);
        object? old = _Reflect.s_field(row, key);
        if (old is null || Number(old) is not { } distance)
            return;
        double scaled = (distance + builtInDistance) * factor - builtInDistance;
        if (distance == scaled)
            return;
        object value = old is int && scaled == System.Math.Truncate(scaled) ? (object)(int)scaled : scaled;
        _Reflect.s_setField(row, key, value);
        OriginalValues.Add((row, key, old));
    }

    private static IEnumerable<object> Elements(object? array)
    {
        if (array is ArrayDyn dynamicArray)
        {
            for (int i = 0; i < dynamicArray.get_length(); i++)
                if (dynamicArray.getDyn(i) is { } value)
                    yield return value;
        }
        else if (array is ArrayObj objectArray)
        {
            for (int i = 0; i < objectArray.length; i++)
                if (objectArray.getDyn(i) is { } value)
                    yield return value;
        }
    }

    private static object? Field(object row, string name) => _Reflect.s_field(row, Key(name));

    private static double? Number(object? value) => value switch
    {
        double number => number,
        float number => number,
        int number => number,
        _ => null,
    };

    private static dc.String Key(string name)
    {
        if (!Keys.TryGetValue(name, out var key))
        {
            key = name.AsHaxeString();
            Keys.Add(name, key);
        }
        return key;
    }
}
