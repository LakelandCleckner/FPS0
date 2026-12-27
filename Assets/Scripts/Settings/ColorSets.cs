using System;
using UnityEngine;
using Combat.Core;
using Combat.Enemies;
using Combat.Perks;

// The colors of rarity, damage elements, enemy ranks and better or worse stats in the player's color set.
// Normal uses the colors of the project's own assets, which the caller passes in.
public static class ColorSets
{
    private sealed class Palette
    {
        // In the order of Rarity, EnemyRank and Elements
        public Color[] Rarities, Ranks, Elements;
        public Color Better, Worse, Kill;
    }

    // Ids of the damage types: Ballistic, Fire, Frost, Shock, Toxic
    private static readonly string[] Elements = { "physical", "fire", "ice", "lightning", "poison" };

    // Every pair within a group stays clearly different with red weak and green weak vision
    private static readonly Palette RedGreen = new Palette
    {
        Rarities = new[] { new Color(0.73f, 0.76f, 0.8f), new Color(0.38f, 0.68f, 0.45f), new Color(0.38f, 0.62f, 1f), new Color(0.73f, 0.33f, 0.57f), new Color(1f, 0.86f, 0.27f) },
        Ranks = new[] { new Color(0.74f, 0.31f, 0.36f), new Color(0.84f, 0.52f, 0.01f), new Color(0.78f, 0.42f, 1f), new Color(1f, 0.92f, 0.5f), new Color(0.97f, 0.97f, 0.97f) },
        Elements = new[] { new Color(0.91f, 0.89f, 0.86f), new Color(0.86f, 0.36f, 0f), new Color(0.54f, 0.85f, 1f), new Color(0.57f, 0.48f, 0.99f), new Color(0.46f, 0.96f, 0.32f) },
        Better = new Color(0.4f, 0.8f, 1f),
        Worse = new Color(1f, 0.55f, 0.15f),
        Kill = new Color(0.88f, 0.5f, 0.62f)
    };

    // The same with blue weak vision
    private static readonly Palette BlueYellow = new Palette
    {
        Rarities = new[] { new Color(0.76f, 0.79f, 0.84f), new Color(0.44f, 0.93f, 0.54f), new Color(0.08f, 0.55f, 1f), new Color(0.7f, 0.45f, 1f), new Color(1f, 0.85f, 0.35f) },
        Ranks = new[] { new Color(0.94f, 0.03f, 0.16f), new Color(1f, 0.63f, 0.03f), new Color(0.74f, 0.42f, 0.96f), new Color(1f, 0.91f, 0.43f), new Color(0.95f, 0.98f, 0.99f) },
        Elements = new[] { new Color(0.83f, 0.82f, 0.81f), new Color(1f, 0.44f, 0.09f), new Color(0.34f, 0.88f, 0.99f), new Color(0.61f, 0.52f, 0.95f), new Color(0.39f, 0.66f, 0.21f) },
        Better = new Color(0.5f, 0.86f, 0.58f),
        Worse = new Color(0.96f, 0.44f, 0.4f),
        Kill = new Color(1f, 0.88f, 0.12f)
    };

    private static readonly ChoiceSetting<GameSettings.NamedColor>[] CustomRarities =
        { GameSettings.CommonColor, GameSettings.UncommonColor, GameSettings.RareColor, GameSettings.LegendaryColor, GameSettings.MythicColor };
    private static readonly ChoiceSetting<GameSettings.NamedColor>[] CustomRanks =
        { GameSettings.MinorColor, GameSettings.MajorColor, GameSettings.EliteColor, GameSettings.MinibossColor, GameSettings.BossColor };
    private static readonly ChoiceSetting<GameSettings.NamedColor>[] CustomElements =
        { GameSettings.BallisticColor, GameSettings.FireColor, GameSettings.FrostColor, GameSettings.ShockColor, GameSettings.ToxicColor };

    // Set only while the settings screen builds its preview of the custom colors
    private static bool previewingCustom;
    private static GameSettings.ColorSetKind Kind => previewingCustom ? GameSettings.ColorSetKind.Custom : GameSettings.ColorSet.Value;

    // Edit mode always shows the assets as they were made
    public static bool Normal => Kind == GameSettings.ColorSetKind.Normal || !Application.isPlaying;
    private static bool Custom => Kind == GameSettings.ColorSetKind.Custom;
    private static Palette Shown => Kind == GameSettings.ColorSetKind.RedGreen ? RedGreen : BlueYellow;

    // Runs it with the custom colors, whatever the color set is.
    public static void WithCustom(Action show)
    {
        previewingCustom = true;
        try { show(); }
        finally { previewingCustom = false; }
    }

    // ------------------------------------------------------------------ colors

    public static Color Of(Rarity rarity, Color normal) => Pick(p => p.Rarities, CustomRarities, (int)rarity, normal);

    public static Color Of(EnemyRank rank, Color normal) => Pick(p => p.Ranks, CustomRanks, (int)rank, normal);

    // By the damage type's id; types the sets don't know keep their own color.
    public static Color Element(string id, Color normal) => Normal ? normal : Pick(p => p.Elements, CustomElements, Array.IndexOf(Elements, id), normal);

    public static Color Better(Color normal) => Normal ? normal : Custom ? Of(GameSettings.BetterColor.Value) : Shown.Better;

    public static Color Worse(Color normal) => Normal ? normal : Custom ? Of(GameSettings.WorseColor.Value) : Shown.Worse;

    // The hit marker of a kill, unlike every element's hit marker.
    public static Color Kill(Color normal) => Normal ? normal : Custom ? Of(GameSettings.BetterColor.Value) : Shown.Kill;

    // Keywords made in an element's color follow that element.
    public static Color Keyword(Color normal)
    {
        if (Normal) return normal;
        foreach (var type in DamageTypeSO.Loaded)
            if (type != null && Same(type.authoredColor, normal)) return type.color;
        return normal;
    }

    private static Color Pick(Func<Palette, Color[]> group, ChoiceSetting<GameSettings.NamedColor>[] custom, int at, Color normal)
    {
        if (Normal || at < 0 || at >= custom.Length) return normal;
        return Custom ? Of(custom[at].Value) : group(Shown)[at];
    }

    private static bool Same(Color a, Color b) => Mathf.Approximately(a.r, b.r) && Mathf.Approximately(a.g, b.g) && Mathf.Approximately(a.b, b.b);

    private static Color Of(GameSettings.NamedColor color)
    {
        switch (color)
        {
            case GameSettings.NamedColor.Red: return new Color(0.95f, 0.25f, 0.22f);
            case GameSettings.NamedColor.Orange: return new Color(1f, 0.55f, 0.12f);
            case GameSettings.NamedColor.Brown: return new Color(0.65f, 0.42f, 0.22f);
            case GameSettings.NamedColor.Yellow: return new Color(1f, 0.88f, 0.3f);
            case GameSettings.NamedColor.Lime: return new Color(0.66f, 0.95f, 0.25f);
            case GameSettings.NamedColor.Green: return new Color(0.3f, 0.75f, 0.35f);
            case GameSettings.NamedColor.Teal: return new Color(0.1f, 0.7f, 0.62f);
            case GameSettings.NamedColor.Cyan: return new Color(0.35f, 0.88f, 1f);
            case GameSettings.NamedColor.Blue: return new Color(0.3f, 0.55f, 1f);
            case GameSettings.NamedColor.Purple: return new Color(0.7f, 0.42f, 1f);
            case GameSettings.NamedColor.Pink: return new Color(1f, 0.5f, 0.8f);
            case GameSettings.NamedColor.Gray: return new Color(0.6f, 0.63f, 0.67f);
            default: return new Color(0.95f, 0.95f, 0.95f);
        }
    }

    // ------------------------------------------------------------------ changes

    // Is this one of the settings the colors come from?
    public static bool Uses(GameSetting s) =>
        s == GameSettings.ColorSet || s == GameSettings.BetterColor || s == GameSettings.WorseColor ||
        Array.IndexOf(CustomRarities, s) >= 0 || Array.IndexOf(CustomRanks, s) >= 0 || Array.IndexOf(CustomElements, s) >= 0;

    public static bool IsCustomColor(GameSetting s) => s != GameSettings.ColorSet && Uses(s);

    // Calls it when any color changes, for things that are only colored once.
    public static void Watch(Action changed)
    {
        foreach (var s in GameSettings.All) if (Uses(s)) s.Changed += changed;
    }

    public static void Unwatch(Action changed)
    {
        foreach (var s in GameSettings.All) if (Uses(s)) s.Changed -= changed;
    }
}
