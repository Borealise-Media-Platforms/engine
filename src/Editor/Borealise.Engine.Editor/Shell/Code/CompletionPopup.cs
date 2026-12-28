// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;

namespace Borealise.Engine.Editor.Shell.Code;

/// <summary>
/// The list of what can be written, in the Script Editor's C# files: it opens after a dot, with the first letter of a word, after
/// <c>override </c>, and with Ctrl+Space. Enter or Tab writes the marked one. The compiler works beside the editor's frames.
/// </summary>
internal sealed class CompletionPopup
{
    private readonly TextEditor _editor;
    private readonly Func<IReadOnlyList<string>> _others;
    private int _asked;
    private CompletionWindow? _window;

    /// <param name="others">The texts of the project's other scripts.</param>
    public CompletionPopup(TextEditor editor, Func<IReadOnlyList<string>> others)
    {
        (_editor, _others) = (editor, others);
        editor.TextArea.TextEntered += (_, e) =>
        {
            var typed = e.Text is { Length: > 0 } text ? text[^1] : '\0';
            var at = editor.CaretOffset;
            var before = at > 1 ? editor.Document.GetCharAt(at - 2) : ' ';
            if (typed == '.' || (_window is null && (char.IsLetter(typed) || typed == '_') && !char.IsLetterOrDigit(before) && before != '_') || (typed == ' ' && Before(at - 1).EndsWith("override", StringComparison.Ordinal)))
            {
                Ask();
            }
        };
        editor.TextArea.TextEntering += (_, e) =>
        {
            // A sign that cannot be a part of a name takes the marked entry, as other editors do: "tra." writes "Transform.".
            if (_window is { } window && e.Text is { Length: > 0 } text && text[0] is '.' or '(' or ';' or ',' or ')' && _window?.CompletionList.SelectedItem is not null && _window.EndOffset > _window.StartOffset)
            {
                _window.CompletionList.RequestInsertion(e);
            }
        };
        editor.TextArea.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e is { Key: Avalonia.Input.Key.Space, KeyModifiers: KeyModifiers.Control })
            {
                e.Handled = true;
                Ask();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private string Before(int at) => _editor.Document.GetText(Math.Max(0, at - 8), Math.Min(8, at));

    /// <summary>The assemblies a script is compiled against, of those the editor runs with: .NET's and the engine's gameplay modules (src/Sdk/GameplayReferences.props).</summary>
    private static readonly Lazy<IReadOnlyList<string>> References = new(() =>
    {
        string[] notForGames = ["Editor", "Build", "Runtime", "Platform", "GameHost", "GameAssemblies", "DebugUI", "CrashHandler", "Graphics.Vulkan", "Graphics.OpenGL", "Graphics.WebGL", "Audio.OpenAL", "World2D.Rendering", "World3D.Rendering", "Versioning", "Browser.Host", "Galaxy.Server", "WebHost"];
        const string engine = "Borealise.Engine.";
        return [.. ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Where(f =>
        {
            var name = Path.GetFileNameWithoutExtension(f);
            return name.StartsWith("System", StringComparison.Ordinal)
                || (name.StartsWith(engine, StringComparison.Ordinal) && !notForGames.Any(n => name[engine.Length..] == n || name[engine.Length..].StartsWith(n + ".", StringComparison.Ordinal)));
        })];
    });

    private async void Ask()
    {
        var (text, at, asked) = (_editor.Document.Text, _editor.CaretOffset, ++_asked);
        CodeChoices found;
        try
        {
            found = await Task.Run(() => SdkCompiler.IsAvailable ? Find(text, at, _others()) : new CodeChoices(at, [])).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or TypeLoadException or MissingMemberException)
        {
            return; // a script file just being written, or an SDK whose compiler is not like the one this was built with: no list, the editor goes on
        }

        // What was typed meanwhile narrows the list; a cursor that went elsewhere ends it.
        var now = _editor.CaretOffset;
        if (asked != _asked || now < at || !_editor.IsKeyboardFocusWithin || found.Choices.Count == 0
            || _editor.Document.GetText(found.From, now - found.From) is var word && word.Skip(at - found.From).Any(c => !char.IsLetterOrDigit(c) && c != '_'))
        {
            return;
        }

        _window?.Close();
        var window = _window = new CompletionWindow(_editor.TextArea) { StartOffset = found.From, EndOffset = now, CloseWhenCaretAtBeginning = false, Width = 340, MaxHeight = 260 };
        foreach (var choice in found.Choices)
        {
            window.CompletionList.CompletionData.Add(new Entry(choice));
        }

        window.Closed += (_, _) => _window = ReferenceEquals(_window, window) ? null : _window;
        window.Show();
        if (word.Length > 0)
        {
            window.CompletionList.SelectItem(word);
            if (window.CompletionList.ListBox?.ItemCount == 0)
            {
                window.Close();
            }
        }
        else if (found.Choices[0].Insert is not null)
        {
            window.CompletionList.SelectedItem = window.CompletionList.CompletionData[0]; // an event to override
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] // compiled after the compiler was found
    private static CodeChoices Find(string text, int at, IReadOnlyList<string> others) => CodeCompletion.Complete(text, at, others, References.Value);

    /// <summary>One line of the list.</summary>
    private sealed class Entry(CodeChoice choice) : ICompletionData
    {
        public IImage? Image => null;

        public string Text => choice.Name;

        public object Content
        {
            get
            {
                var line = new DockPanel();
                var kind = new TextBlock { Text = choice.Kind, FontSize = 11, Foreground = ShellTheme.Muted, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Margin = new Avalonia.Thickness(10, 0, 4, 0) };
                DockPanel.SetDock(kind, Dock.Right);
                line.Children.AddRange([kind, new TextBlock { Text = choice.Name, FontSize = 12, FontFamily = ShellTheme.CodeFont, Foreground = ShellTheme.Text }]);
                return line;
            }
        }

        public object Description
        {
            get
            {
                var about = choice.About.Length > 0 || choice.Id.Length < 3 ? choice.About : ComponentCatalog.EngineDoc(choice.Assembly, choice.Id[2..]);
                var text = string.Join("\n\n", new[] { choice.Sign, about }.Where(t => t.Length > 0));
                return new TextBlock { Text = text.Length > 0 ? text : choice.Kind, FontSize = 12, MaxWidth = 380, TextWrapping = TextWrapping.Wrap };
            }
        }

        /// <summary>The project's own and the engine's names before .NET's.</summary>
        public double Priority => choice.Assembly.StartsWith("System", StringComparison.Ordinal) ? 0 : 1;

        public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
        {
            ArgumentNullException.ThrowIfNull(textArea);
            ArgumentNullException.ThrowIfNull(completionSegment);
            var text = choice.Insert ?? choice.Name;
            var cursor = choice.Insert?.IndexOf('|', StringComparison.Ordinal) ?? -1;
            var from = completionSegment.Offset;
            textArea.Document.Replace(completionSegment, cursor < 0 ? text : text.Remove(cursor, 1));
            if (cursor >= 0)
            {
                Dispatcher.UIThread.Post(() => textArea.Caret.Offset = Math.Min(from + cursor, textArea.Document.TextLength)); // after the list has put it at the end
            }
        }
    }
}
