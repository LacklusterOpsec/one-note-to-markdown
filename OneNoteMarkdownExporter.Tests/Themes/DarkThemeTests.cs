using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;

namespace OneNoteMarkdownExporter.Tests.Themes;

public class DarkThemeTests
{
    private static readonly XNamespace PresentationNamespace = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static Dictionary<string, (byte R, byte G, byte B)> LoadPalette()
    {
        var themePath = Path.Combine(AppContext.BaseDirectory, "Themes", "DarkTheme.xaml");
        var document = XDocument.Load(themePath);
        var palette = new Dictionary<string, (byte R, byte G, byte B)>();

        foreach (var brush in document.Descendants(PresentationNamespace + "SolidColorBrush"))
        {
            var key = brush.Attribute(XamlNamespace + "Key")?.Value;
            var color = brush.Attribute("Color")?.Value;
            if (key == null || color == null)
            {
                continue;
            }

            palette[key] = ParseHexColor(color);
        }

        return palette;
    }

    private static (byte R, byte G, byte B) ParseHexColor(string color)
    {
        color.Should().MatchRegex("^#[0-9A-Fa-f]{6}$");
        return (
            byte.Parse(color.Substring(1, 2), NumberStyles.HexNumber),
            byte.Parse(color.Substring(3, 2), NumberStyles.HexNumber),
            byte.Parse(color.Substring(5, 2), NumberStyles.HexNumber));
    }

    [Fact]
    public void App_LoadsDarkThemeByDefault()
    {
        var appXamlPath = Path.Combine(AppContext.BaseDirectory, "App.xaml");
        var document = XDocument.Load(appXamlPath);
        var mergedSources = document.Descendants(PresentationNamespace + "ResourceDictionary")
            .Select(element => element.Attribute("Source")?.Value)
            .Where(source => source != null)
            .ToList();

        mergedSources.Should().Contain("Themes/DarkTheme.xaml");
    }

    [Fact]
    public void MainWindow_OnlyReferencesThemeBrushesThatExist()
    {
        var palette = LoadPalette();
        var windowXamlPath = Path.Combine(AppContext.BaseDirectory, "MainWindow.xaml");
        var document = XDocument.Load(windowXamlPath);
        var referencedKeys = document.Descendants()
            .SelectMany(element => element.Attributes())
            .Select(attribute => attribute.Value)
            .Where(value => value.StartsWith("{DynamicResource ", StringComparison.Ordinal) && value.EndsWith("}", StringComparison.Ordinal))
            .Select(value => value.Substring("{DynamicResource ".Length, value.Length - "{DynamicResource ".Length - 1).Trim())
            .Distinct()
            .ToList();

        referencedKeys.Should().NotBeEmpty();
        foreach (var key in referencedKeys)
        {
            palette.Should().ContainKey(key, $"MainWindow.xaml references theme brush '{key}'");
        }

        document.ToString().Should().NotMatchRegex("#[0-9A-Fa-f]{6}", "the window XAML should use theme brushes instead of hard-coded colors");
    }

    [Fact]
    public void DarkTheme_DefinesAllBrushesUsedByTheApp()
    {
        var palette = LoadPalette();
        var requiredKeys = new[]
        {
            "WindowBackgroundBrush",
            "SurfaceBrush",
            "SurfaceAltBrush",
            "InputBackgroundBrush",
            "InputReadOnlyBackgroundBrush",
            "HoverBackgroundBrush",
            "PressedBackgroundBrush",
            "BorderBrush",
            "BorderStrongBrush",
            "TextPrimaryBrush",
            "TextSecondaryBrush",
            "TextMutedBrush",
            "AccentBrush",
            "AccentHoverBrush",
            "AccentPressedBrush",
            "AccentForegroundBrush",
            "SelectionBrush",
            "ScrollBarThumbBrush",
            "ScrollBarThumbHoverBrush",
            "ScrollBarThumbPressedBrush",
            "TreeSelectedBackgroundBrush",
            "StatusInfoBrush",
            "StatusSuccessBrush",
            "StatusWarningBrush",
            "StatusErrorBrush",
            "SelectionStatusSelectedBackgroundBrush",
            "SelectionStatusSelectedBorderBrush",
            "SelectionStatusEmptyBackgroundBrush",
            "SelectionStatusEmptyBorderBrush"
        };

        foreach (var key in requiredKeys)
        {
            palette.Should().ContainKey(key, $"theme brush '{key}' should exist");
        }
    }

    [Fact]
    public void DarkTheme_WindowAndSurfaceBackgroundsAreDark()
    {
        var palette = LoadPalette();

        RelativeLuminance(palette["WindowBackgroundBrush"]).Should().BeLessThan(0.05);
        RelativeLuminance(palette["SurfaceBrush"]).Should().BeLessThan(0.05);
        RelativeLuminance(palette["SurfaceAltBrush"]).Should().BeLessThan(0.05);
        RelativeLuminance(palette["InputBackgroundBrush"]).Should().BeLessThan(0.05);
    }

    [Fact]
    public void DarkTheme_PrimaryTextMeetsAaaContrastOnAllSurfaces()
    {
        var palette = LoadPalette();

        ContrastRatio(palette, "WindowBackgroundBrush", "TextPrimaryBrush").Should().BeGreaterThanOrEqualTo(7.0);
        ContrastRatio(palette, "SurfaceBrush", "TextPrimaryBrush").Should().BeGreaterThanOrEqualTo(7.0);
        ContrastRatio(palette, "SurfaceAltBrush", "TextPrimaryBrush").Should().BeGreaterThanOrEqualTo(7.0);
        ContrastRatio(palette, "InputBackgroundBrush", "TextPrimaryBrush").Should().BeGreaterThanOrEqualTo(7.0);
    }

    [Fact]
    public void DarkTheme_SecondaryAndMutedTextMeetAaContrast()
    {
        var palette = LoadPalette();

        ContrastRatio(palette, "WindowBackgroundBrush", "TextSecondaryBrush").Should().BeGreaterThanOrEqualTo(4.5);
        ContrastRatio(palette, "SurfaceBrush", "TextSecondaryBrush").Should().BeGreaterThanOrEqualTo(4.5);
        ContrastRatio(palette, "SurfaceBrush", "TextMutedBrush").Should().BeGreaterThanOrEqualTo(4.5);
        ContrastRatio(palette, "InputBackgroundBrush", "TextSecondaryBrush").Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Fact]
    public void DarkTheme_StatusColorsMeetAaContrastOnWindowBackground()
    {
        var palette = LoadPalette();

        ContrastRatio(palette, "WindowBackgroundBrush", "StatusInfoBrush").Should().BeGreaterThanOrEqualTo(4.5);
        ContrastRatio(palette, "WindowBackgroundBrush", "StatusSuccessBrush").Should().BeGreaterThanOrEqualTo(4.5);
        ContrastRatio(palette, "WindowBackgroundBrush", "StatusWarningBrush").Should().BeGreaterThanOrEqualTo(4.5);
        ContrastRatio(palette, "WindowBackgroundBrush", "StatusErrorBrush").Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Fact]
    public void DarkTheme_AccentButtonAndControlBordersMeetContrastRequirements()
    {
        var palette = LoadPalette();

        ContrastRatio(palette, "AccentBrush", "AccentForegroundBrush").Should().BeGreaterThanOrEqualTo(4.5);
        ContrastRatio(palette, "InputBackgroundBrush", "BorderStrongBrush").Should().BeGreaterThanOrEqualTo(3.0);
        ContrastRatio(palette, "InputBackgroundBrush", "AccentBrush").Should().BeGreaterThanOrEqualTo(3.0);
    }

    private static double ContrastRatio(Dictionary<string, (byte R, byte G, byte B)> palette, string firstKey, string secondKey)
    {
        var first = RelativeLuminance(palette[firstKey]);
        var second = RelativeLuminance(palette[secondKey]);
        var lighter = Math.Max(first, second);
        var darker = Math.Min(first, second);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance((byte R, byte G, byte B) color)
    {
        return 0.2126 * ToLinear(color.R) + 0.7152 * ToLinear(color.G) + 0.0722 * ToLinear(color.B);
    }

    private static double ToLinear(byte channel)
    {
        var value = channel / 255.0;
        return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
