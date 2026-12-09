using dc.pr;
using dc.ui;
using HaxeProxy.Runtime;
using ModCore.Menu;
using ModCore.Mods;
using ModCore.Storage;
using ModCore.Utilities;

namespace MeatGrinder;

public sealed class MeatGrinderMod(ModInfo info) : ModBase(info), IModMenu
{
    internal const string Title = "三国无双-绞肉机-越杀越勇";
    private static readonly Config<PlayerOptions> Settings = new("MeatGrinder");

    public override void Initialize()
    {
        WeaponTuning.Install();
        PhysicalShieldBypass.Install();
        Reinforcements.Install();
        KillProgression.Install();
        LegendaryAffixDisplay.Install();
        AffixReforge.Install();
    }

    // Use the supported DCCM options screen on both Steam and non-Steam builds.
    // The choice is sampled when the game starts or reloads a run.
    internal static bool EnabledFor(Game? game) =>
        game?.data is not null && Settings.Value.Enabled &&
        !game.isScoring() && !game.isTraining() && !game.isBossRush();

    string IModMenu.GetName() => Title;

    void IModMenu.BuildMenu(Options options)
    {
        options.title.set_text(Title.AsHaxeString());
        options.createScroller(1);
        options.addToggleWidget(
            "启用模组".AsHaxeString(),
            "开新局或继续存档时生效".AsHaxeString(),
            () =>
            {
                var settings = Settings.Value;
                settings.Enabled = !settings.Enabled;
                Settings.Save();
                return settings.Enabled;
            },
            Ref<bool>.In(Settings.Value.Enabled),
            options.scrollerFlow);
    }

    public sealed class PlayerOptions
    {
        public bool Enabled { get; set; }
    }
}
