using Spectre.Console;

namespace Builder.UI.Theming;

// The shipped visual identities. Mint is the factory default and matches the
// web app's default look; Papyrus, Aurora and Sakura stay as alternatives.
// Each comes twice: once for a dark terminal and once for a light one, where
// the dark looks' pale accents and grey text would wash out. The terminal
// keeps its own background either way.
public static class Themes
{
    public static readonly ThemeDefinition Mint = new()
    {
        Id = "mint",
        DisplayName = "Mint",
        Tagline = "emerald on cream - fresh ink, quiet shelves",
        Accent = new Color(52, 211, 153),
        AccentSecondary = new Color(167, 243, 208),
        SuccessColor = Color.Green3_1,
        WarningColor = Color.DarkOrange,
        ErrorColor = Color.IndianRed1,
        MutedColor = Color.Grey62,
        BorderColor = Color.Grey37,
        WaterFill = new Color(14, 52, 48),
        WaterColor = new Color(45, 212, 191),
        ChartColors =
        [
            new Color(52, 211, 153),
            new Color(167, 243, 208),
            Color.SkyBlue1,
            Color.Tan,
            Color.Plum2,
            Color.LightSalmon1,
        ],
    };

    public static readonly ThemeDefinition Papyrus = new()
    {
        Id = "papyrus",
        DisplayName = "Papyrus",
        Tagline = "warm gold on slate - old library, new shelves",
        Accent = Color.Gold1,
        AccentSecondary = Color.Tan,
        SuccessColor = Color.Green3_1,
        WarningColor = Color.DarkOrange,
        ErrorColor = Color.IndianRed1,
        MutedColor = Color.Grey62,
        BorderColor = Color.Grey37,
        WaterFill = new Color(16, 52, 62),
        WaterColor = Color.CadetBlue,
        // Six distinct colors, one per feature that brings its own services;
        // grey stays free for the core that always runs
        ChartColors =
        [
            Color.Gold1,
            Color.Tan,
            Color.SandyBrown,
            Color.DarkGoldenrod,
            Color.PaleGreen1,
            Color.CadetBlue,
        ],
    };

    public static readonly ThemeDefinition Aurora = new()
    {
        Id = "aurora",
        DisplayName = "Aurora",
        Tagline = "violet and ice - modern console nights",
        Accent = Color.MediumPurple2,
        AccentSecondary = Color.SteelBlue1,
        SuccessColor = Color.Green3_1,
        WarningColor = Color.DarkOrange,
        ErrorColor = Color.IndianRed1,
        MutedColor = Color.Grey62,
        BorderColor = Color.Grey37,
        WaterFill = new Color(22, 30, 70),
        WaterColor = Color.SteelBlue1,
        ChartColors =
        [
            Color.MediumPurple2,
            Color.SteelBlue1,
            Color.Plum2,
            Color.SkyBlue1,
            Color.PaleGreen1,
            Color.LightSalmon1,
        ],
    };

    public static readonly ThemeDefinition Sakura = new()
    {
        Id = "sakura",
        DisplayName = "Sakura",
        Tagline = "blossom pink on plum - spring between the stacks",
        Accent = new Color(251, 207, 232),
        AccentSecondary = new Color(244, 114, 182),
        SuccessColor = Color.Green3_1,
        WarningColor = Color.DarkOrange,
        ErrorColor = Color.IndianRed1,
        MutedColor = Color.Grey62,
        BorderColor = new Color(112, 82, 104),
        WaterFill = new Color(46, 26, 48),
        WaterColor = new Color(196, 181, 253),
        ChartColors =
        [
            new Color(251, 207, 232),
            new Color(244, 114, 182),
            new Color(196, 181, 253),
            new Color(134, 239, 172),
            new Color(253, 186, 116),
            new Color(125, 211, 252),
        ],
    };

    // Light variants: accents dark enough to read on white, and muted text
    // well short of the background so notes and hints stay legible.
    private static readonly Color LightMuted = new(75, 85, 99);
    private static readonly Color LightSuccess = new(21, 128, 61);
    private static readonly Color LightWarning = new(194, 65, 12);
    private static readonly Color LightError = new(185, 28, 28);

    public static readonly ThemeDefinition MintLight = new()
    {
        Id = "mint-light",
        DisplayName = "Mint",
        Tagline = "emerald ink on paper",
        Light = true,
        Accent = new Color(4, 120, 87),
        AccentSecondary = new Color(15, 118, 110),
        SuccessColor = LightSuccess,
        WarningColor = LightWarning,
        ErrorColor = LightError,
        MutedColor = LightMuted,
        BorderColor = new Color(156, 163, 175),
        WaterFill = new Color(209, 240, 230),
        WaterColor = new Color(13, 148, 136),
        ChartColors =
        [
            new Color(5, 150, 105),
            new Color(15, 118, 110),
            new Color(2, 132, 199),
            new Color(180, 83, 9),
            new Color(162, 28, 175),
            new Color(225, 29, 72),
        ],
    };

    public static readonly ThemeDefinition PapyrusLight = new()
    {
        Id = "papyrus-light",
        DisplayName = "Papyrus",
        Tagline = "amber and umber on parchment",
        Light = true,
        Accent = new Color(180, 83, 9),
        AccentSecondary = new Color(133, 77, 14),
        SuccessColor = LightSuccess,
        WarningColor = LightWarning,
        ErrorColor = LightError,
        MutedColor = LightMuted,
        BorderColor = new Color(190, 170, 140),
        WaterFill = new Color(214, 232, 236),
        WaterColor = new Color(14, 116, 144),
        ChartColors =
        [
            new Color(180, 83, 9),
            new Color(133, 77, 14),
            new Color(194, 65, 12),
            new Color(161, 98, 7),
            new Color(77, 124, 15),
            new Color(14, 116, 144),
        ],
    };

    public static readonly ThemeDefinition AuroraLight = new()
    {
        Id = "aurora-light",
        DisplayName = "Aurora",
        Tagline = "violet and cobalt on frost",
        Light = true,
        Accent = new Color(109, 40, 217),
        AccentSecondary = new Color(29, 78, 216),
        SuccessColor = LightSuccess,
        WarningColor = LightWarning,
        ErrorColor = LightError,
        MutedColor = LightMuted,
        BorderColor = new Color(165, 160, 200),
        WaterFill = new Color(224, 231, 255),
        WaterColor = new Color(37, 99, 235),
        ChartColors =
        [
            new Color(109, 40, 217),
            new Color(29, 78, 216),
            new Color(162, 28, 175),
            new Color(2, 132, 199),
            new Color(77, 124, 15),
            new Color(194, 65, 12),
        ],
    };

    public static readonly ThemeDefinition SakuraLight = new()
    {
        Id = "sakura-light",
        DisplayName = "Sakura",
        Tagline = "deep pink and plum on rice paper",
        Light = true,
        // A pink that still reads as pink at full contrast; paler ones wash out on white
        Accent = new Color(199, 21, 133),
        AccentSecondary = new Color(134, 25, 143),
        SuccessColor = LightSuccess,
        WarningColor = LightWarning,
        ErrorColor = LightError,
        MutedColor = LightMuted,
        BorderColor = new Color(219, 95, 150),
        WaterFill = new Color(252, 231, 243),
        WaterColor = new Color(199, 21, 133),
        ChartColors =
        [
            new Color(199, 21, 133),
            new Color(134, 25, 143),
            new Color(109, 40, 217),
            new Color(21, 128, 61),
            new Color(194, 65, 12),
            new Color(2, 132, 199),
        ],
    };

    public static readonly IReadOnlyList<ThemeDefinition> All =
        [Mint, Papyrus, Aurora, Sakura, MintLight, PapyrusLight, AuroraLight, SakuraLight];

    public static ThemeDefinition Default => Mint;

    // The look to start in when none was saved, from what the terminal says about its background
    public static ThemeDefinition DefaultFor(bool? lightBackground) => lightBackground == true ? MintLight : Mint;

    public static ThemeDefinition Resolve(string? id)
    {
        return All.FirstOrDefault(t =>
            string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Default;
    }

    // T stays among the looks made for the same background, so it never
    // jumps to one the terminal cannot show well
    public static ThemeDefinition After(ThemeDefinition current)
    {
        var family = All.Where(theme => theme.Light == current.Light).ToList();

        for (var i = 0; i < family.Count; i++)
        {
            if (ReferenceEquals(family[i], current))
            {
                return family[(i + 1) % family.Count];
            }
        }

        return Default;
    }

    public static int IndexOf(ThemeDefinition theme)
    {
        for (var i = 0; i < All.Count; i++)
        {
            if (ReferenceEquals(All[i], theme))
            {
                return i;
            }
        }

        return 0;
    }
}
