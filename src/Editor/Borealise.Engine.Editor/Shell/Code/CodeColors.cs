// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Code;

/// <summary>
/// Paints the Script Editor's text in VS Code's Dark+ colours, from the engine's own <see cref="SyntaxHighlighter"/>: C# and mission scripts
/// each by their own words; JSON, shaders and the like read well as C#. Other files stay plain. The text is split anew once per redraw after a
/// change, in a very long file only when typing stops.
/// </summary>
internal sealed class CodeColors : DocumentColorizingTransformer
{
    private const int Long = 300_000; // characters; below that splitting takes a few milliseconds

    private static readonly IBrush?[] Brushes = [.. Enum.GetValues<TokenClass>().Select(t => ColorOf(t) is { } color ? new SolidColorBrush(color) : null)];

    private readonly TextView _view;
    private readonly ScriptLanguage? _language;
    private HighlightedText? _text;
    private ITextSourceVersion? _version;

    public CodeColors(TextView view, string path, string text)
    {
        (_view, _language) = (view, LanguageOf(path));
        if (_language is { } language)
        {
            _text = SyntaxHighlighter.Highlight(text, language);
        }
    }

    /// <summary>How a file's words are told apart; null: not at all.</summary>
    public static ScriptLanguage? LanguageOf(string path) => SyntaxHighlighter.LanguageOf(path) ?? Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".json" or ".glsl" or ".vert" or ".frag" or ".js" or ".css" => ScriptLanguage.CSharp,
        _ => null,
    };

    /// <summary>The colour of a kind of word; null: as all text.</summary>
    public static Color? ColorOf(TokenClass token) => token switch
    {
        TokenClass.Keyword => Color.FromRgb(0x56, 0x9C, 0xD6),
        TokenClass.Control => Color.FromRgb(0xC5, 0x86, 0xC0),
        TokenClass.Type => Color.FromRgb(0x4E, 0xC9, 0xB0),
        TokenClass.Function => Color.FromRgb(0xDC, 0xDC, 0xAA),
        TokenClass.Variable => Color.FromRgb(0x9C, 0xDC, 0xFE),
        TokenClass.String => Color.FromRgb(0xCE, 0x91, 0x78),
        TokenClass.Number => Color.FromRgb(0xB5, 0xCE, 0xA8),
        TokenClass.Comment => Color.FromRgb(0x6A, 0x99, 0x55),
        TokenClass.Preprocessor => Color.FromRgb(0x9B, 0x9B, 0x9B),
        _ => null,
    };

    /// <summary>Typing stopped: a comment opened or closed may have changed the lines after it too.</summary>
    public void Follow(string text)
    {
        if (_language is { } language)
        {
            (_text, _version) = (SyntaxHighlighter.Highlight(text, language), _view.Document?.Version);
            _view.Redraw();
        }
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (_language is not { } language || CurrentContext.Document is not { } document)
        {
            return;
        }

        if (_version != document.Version && document.TextLength <= Long)
        {
            (_text, _version) = (SyntaxHighlighter.Highlight(document.Text, language), document.Version);
        }

        if (_text is null || line.LineNumber > _text.LineCount)
        {
            return;
        }

        foreach (var (column, length, token) in _text.Segments(line.LineNumber - 1))
        {
            var (from, to) = (line.Offset + column, Math.Min(line.EndOffset, line.Offset + column + length));
            if (Brushes[(int)token] is { } brush && from < to)
            {
                ChangeLinePart(from, to, part => part.TextRunProperties.SetForegroundBrush(brush));
            }
        }
    }
}
