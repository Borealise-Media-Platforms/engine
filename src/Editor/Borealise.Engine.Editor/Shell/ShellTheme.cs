// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Borealise.Engine.Editor.Shell;

/// <summary>
/// The shell's look: near-black chrome with one blue accent, big icon buttons in groups, thin separators. The icons are
/// the editor's Lucide font (<see cref="Icons"/>), the same glyphs as the ImGui panels.
/// </summary>
internal static class ShellTheme
{
    public static readonly FontFamily IconFont = new("avares://Borealise.Engine.Editor/Resources/Fonts/lucide.ttf#lucide");

    /// <summary>JetBrains Mono, as in the ImGui panels: logs and code.</summary>
    public static readonly FontFamily CodeFont = new("avares://Borealise.Engine.Editor/Resources/Fonts/JetBrainsMono-Regular.ttf#JetBrains Mono");

    public static readonly IBrush Chrome = Brush(0x1B, 0x1C, 0x20);
    public static readonly IBrush ChromeDark = Brush(0x13, 0x14, 0x17);
    public static readonly IBrush Line = Brush(0x3A, 0x3D, 0x45);
    public static readonly IBrush Text = Brush(0xD6, 0xD8, 0xDE);
    public static readonly IBrush Muted = Brush(0x96, 0x9A, 0xA4);

    /// <summary>In place of <see cref="Muted"/> on a chosen row (<see cref="AccentSoft"/>).</summary>
    public static readonly IBrush MutedOnChosen = Brush(0xC2, 0xC8, 0xD2);
    public static readonly Color AccentColor = Color.FromRgb(0x2F, 0x8F, 0xE0);
    public static readonly IBrush Accent = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(AccentColor);

    /// <summary>The accent behind white words.</summary>
    public static readonly IBrush AccentDeep = Brush(0x25, 0x6D, 0xAD);

    /// <summary>A header inside a panel, a little lighter than the panel.</summary>
    public static readonly IBrush Card = Brush(0x25, 0x27, 0x2D);
    public static readonly IBrush CardOver = Brush(0x2D, 0x30, 0x37);

    /// <summary>Behind pictures that may have clear parts.</summary>
    public static readonly IBrush Behind = Brush(0x2A, 0x2C, 0x32);

    public const double HeaderHeight = 26;
    public static readonly IBrush AccentSoft = Brush(0x1D, 0x4F, 0x7C);

    /// <summary>Around the view while a game plays, and behind what then changes only the game.</summary>
    public static readonly IBrush Playing = Brush(0xE0, 0x86, 0x2F);
    public static readonly IBrush PlayingSoft = Brush(0x3A, 0x2A, 0x1B);
    public static readonly IBrush Warning = Brush(0xF0, 0xC0, 0x5A);
    public static readonly IBrush Error = Brush(0xF2, 0x72, 0x72);
    public static readonly IBrush Success = Brush(0x7F, 0xE0, 0x7F);

    /// <summary>A square icon button of the toolbar; <paramref name="toggle"/> makes it one that shows on/off.</summary>
    public static T IconButton<T>(T button, string icon, string tooltip, double size = 34)
        where T : Button
    {
        button.Content = new TextBlock { Text = icon, FontFamily = IconFont, FontSize = size * 0.56, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        (button.Width, button.Height, button.Padding, button.Margin) = (size, size, new Thickness(0), new Thickness(1, 0));
        button.Focusable = false; // the keyboard stays with the engine's view
        button.Background = Brushes.Transparent;
        button.Foreground = Text;
        button.CornerRadius = new CornerRadius(3);
        ToolTip.SetTip(button, tooltip);
        return button;
    }

    public static Button IconButton(string icon, string tooltip, Action click, double size = 34)
    {
        var button = IconButton(new Button(), icon, tooltip, size);
        button.Click += (_, _) => click();
        return button;
    }

    public static ToggleButton Toggle(string icon, string tooltip, Action click, double size = 34)
    {
        var button = IconButton(new ToggleButton(), icon, tooltip, size);
        button.Click += (_, _) => click(); // the editor decides: the next state refresh sets IsChecked
        return button;
    }

    /// <summary>List rows of one line each, without Fluent's tall padding (the Console, the Project list).</summary>
    public static Style CompactItems() => new(x => x.OfType<ListBoxItem>())
    {
        Setters = { new Setter(ListBoxItem.PaddingProperty, new Thickness(6, 1)), new Setter(Layoutable.MinHeightProperty, 0d) },
    };

    /// <summary>What Fluent asks for by name: foldouts as low as our rows, one look of fields, one color of what is chosen.</summary>
    public static IEnumerable<(string Key, object Value)> Resources() =>
    [
        ("ExpanderMinHeight", HeaderHeight), ("ExpanderHeaderPadding", new Thickness(4, 0, 0, 0)), ("ExpanderContentPadding", new Thickness(6, 4)), ("ExpanderChevronMargin", new Thickness(0)), ("ExpanderChevronButtonSize", 18d),
        ("ExpanderHeaderBackground", Card), ("ExpanderHeaderBackgroundPointerOver", CardOver), ("ExpanderHeaderBackgroundPressed", CardOver), ("ExpanderContentBackground", Brushes.Transparent),
        ("ExpanderHeaderBorderBrush", Brushes.Transparent), ("ExpanderHeaderBorderBrushPointerOver", Brushes.Transparent), ("ExpanderHeaderBorderBrushPressed", Brushes.Transparent), ("ExpanderContentBorderBrush", Brushes.Transparent),
        ("TextControlBackground", ChromeDark), ("TextControlBackgroundPointerOver", ChromeDark), ("TextControlBackgroundFocused", ChromeDark), ("TextControlBorderBrush", Line), ("TextControlBorderBrushPointerOver", Muted),
        ("ComboBoxBackground", ChromeDark), ("ComboBoxBorderBrush", Line), ("ComboBoxBorderBrushPointerOver", Muted), ("CheckBoxMinHeight", 22d),
        ("ToggleButtonBackgroundChecked", AccentDeep), ("ToggleButtonBackgroundCheckedPointerOver", AccentDeep), ("ToggleButtonBackgroundCheckedPressed", AccentSoft),
        ("AccentButtonBackground", AccentDeep), ("AccentButtonBackgroundPointerOver", AccentSoft), ("AccentButtonBackgroundPressed", AccentSoft), ("TextControlThemeMinHeight", 24d), ("ComboBoxMinHeight", 24d),
        ("TreeViewItemBackgroundSelected", AccentSoft), ("TreeViewItemBackgroundSelectedPointerOver", AccentSoft), ("TreeViewItemBackgroundSelectedPressed", AccentSoft),
        ("SystemControlHighlightListAccentLowBrush", AccentSoft), ("SystemControlHighlightListAccentMediumBrush", AccentSoft), ("SystemControlHighlightListAccentHighBrush", AccentSoft),
    ];

    /// <summary>The shell's styles over Fluent's: a disabled icon button only dims, without Fluent's grey box.</summary>
    public static Styles Styles()
    {
        Style Dim<T>()
            where T : Button => new(x => x.OfType<T>().Class(":disabled").Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>())
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Brushes.Transparent),
                new Setter(Visual.OpacityProperty, 0.35),
            },
        };

        // Fluent draws a tab's selection bar over the bottom of its content; the content keeps clear of it.
        Style ClearOfBar<T>()
            where T : Control => new(x => x.OfType<T>().Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"))
        {
            Setters = { new Setter(Layoutable.MarginProperty, new Thickness(0, 0, 0, 6)) },
        };

        // The arrow of a foldout stands before its name, as in Structure.
        // Not(...) is always true here: a condition is what lets a style win over the values in Fluent's own template.
        static Selector InFold(Selector? x) => x.OfType<Expander>().Not(y => y.OfType<Expander>().Class("fluent")).Template().OfType<ToggleButton>().Template();
        Style arrow = new(x => InFold(x).OfType<Border>().Name("ExpandCollapseChevronBorder"))
        {
            Setters = { new Setter(Grid.ColumnProperty, 0), new Setter(Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Left) },
        };
        Style name = new(x => InFold(x).OfType<Avalonia.Controls.Presenters.ContentPresenter>())
        {
            Setters = { new Setter(Layoutable.MarginProperty, new Thickness(20, 0, 0, 0)) },
        };
        Style words = new(x => x.OfType<Expander>())
        {
            Setters = { new Setter(Avalonia.Controls.Primitives.TemplatedControl.FontSizeProperty, 12d) },
        };

        Style list = new(x => x.OfType<ListBox>())
        {
            Setters = { new Setter(Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty, Brushes.Transparent) },
        };

        return [arrow, name, words, list, Dim<Button>(), Dim<ToggleButton>(), ClearOfBar<TabItem>(), ClearOfBar<Avalonia.Controls.Primitives.TabStripItem>()];
    }

    /// <summary>A thin vertical line between groups of the toolbar.</summary>
    public static Control Separator() => new Border { Width = 1, Margin = new Thickness(6, 6), Background = Line };

    /// <summary>Sets a toggle from the editor's state, if it changed.</summary>
    public static void Show(this ToggleButton button, bool on)
    {
        if (button.IsChecked != on)
        {
            button.IsChecked = on;
        }

        var color = on ? Accent : Text;
        if (!ReferenceEquals(button.Foreground, color))
        {
            button.Foreground = color;
        }
    }

    private static Avalonia.Media.Immutable.ImmutableSolidColorBrush Brush(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));
}
