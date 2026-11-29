using System.Collections;
using System.Resources;
using Xunit;

namespace Myria.Wpf.Tests;

/// <summary>
/// The painted art (v0.3, 2026-11-29) is compiled into the app as WPF resources - loose files break under
/// PublishSingleFile - so GameArt finds it by pack URI. These check the files actually got in.
/// </summary>
public class GameArtTests
{
    private static List<string> ResourceKeys()
    {
        var asm = typeof(Myria.Wpf.Services.GameArt).Assembly;
        using var stream = asm.GetManifestResourceStream(asm.GetName().Name + ".g.resources")!;
        using var reader = new ResourceReader(stream);
        var keys = new List<string>();
        foreach (DictionaryEntry e in reader) keys.Add((string)e.Key);
        return keys;
    }

    [Fact]
    public void EverySkillHasAnIcon_InTheApp()
    {
        var keys = ResourceKeys();
        string[] skills =
        {
            "quick_shot", "venomous_shot", "volley", "crippling_shot", "eagle_eye", "swift_strike", "mark_prey", "snare", "feral_slash",
            "hunters_focus", "guard_strike", "holy_strike", "shield_wall", "challenge", "crusader_strike", "heavy_blow", "double_strike",
            "war_cry", "slam", "battle_rush", "berserk_blow", "cleave", "battle_roar", "reckless_strike", "primal_fury", "holy_light",
            "minor_heal", "divine_protection", "blessing", "smite", "quick_slash", "backstab", "poison_dagger", "evasive_strike",
            "exploit_weakness", "flame_bolt", "frost_shard", "spark", "elemental_wave", "mana_barrier", "arcane_bolt", "mana_drain",
            "arcane_blast", "void_spike", "arcane_surge", "thorn_lash", "nature_bolt", "barkskin", "wind_gust", "natures_healing",
            "verdant_vigor", "dark_slash", "soul_drain", "dark_shield", "necrotic_strike", "shadow_veil",
            // the three new skills per class (2026-11-29)
            "bulwark", "judgement", "rallying_banner", "bloodletting", "whirlwind", "unbound_rage", "shield_bash", "sundering_strike",
            "second_wind", "grave_pact", "dread_aura", "undying_will", "shadowstep", "garrote", "death_mark", "piercing_arrow",
            "rain_of_arrows", "hawks_focus", "pack_howl", "bear_trap", "predators_strike", "purify", "sanctuary", "resurrection_prayer",
            "arcane_missiles", "mana_shield", "singularity", "chain_lightning", "glacial_spike", "meteor", "entangling_roots",
            "rejuvenation", "wrath_of_the_wild",
        };
        Assert.All(skills, id => Assert.Contains($"data/images/icons/skills/{id}.png", keys));
    }

    [Fact]
    public void PortraitsAndItemIcons_AreInTheApp()
    {
        var keys = ResourceKeys();
        Assert.Equal(19, keys.Count(k => k.StartsWith("data/images/portraits/monsters/") && k.EndsWith(".jpg")));
        foreach (var name in new[] { "helmet", "glove", "legarmor", "boots", "ringmagic", "shield", "sword", "crossbow", "axe", "armor", "potionred", "potionblue" })
            Assert.Contains($"data/images/icons/items/{name}.png", keys);
    }
}
