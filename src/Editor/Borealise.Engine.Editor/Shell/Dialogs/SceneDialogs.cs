// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>File > Open Scene: the project's scenes, with a field that narrows them; Enter or a double click opens one.</summary>
internal sealed class OpenSceneDialog : ShellDialog
{
    public OpenSceneDialog(EditorApp editor)
        : base("Open scene", 520)
    {
        var scenes = editor.ShellScenes();
        var search = new TextBox { PlaceholderText = "Search" };
        var list = new ListBox { Height = 320, ItemsSource = scenes, SelectedIndex = scenes.Count > 0 ? 0 : -1 };
        void Open()
        {
            if (list.SelectedItem is string scene)
            {
                Close();
                editor.ShellOpenScene(scene);
            }
        }

        search.TextChanged += (_, _) =>
        {
            list.ItemsSource = scenes.Where(s => s.Contains((search.Text ?? "").Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            list.SelectedIndex = 0;
        };
        list.DoubleTapped += (_, _) => Open();
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                Open();
            }
            else if (e.Key == Avalonia.Input.Key.Down && search.IsFocused)
            {
                list.Focus();
            }
        };
        Content = Body(search, scenes.Count > 0 ? list : Note("The project has no scenes yet: File > Save Scene makes one of what you have."), Buttons(this, ("Open", Open)));
        Opened += (_, _) => search.Focus();
    }
}

/// <summary>File > Save Scene As, and the first save of a new scene.</summary>
internal sealed class SaveSceneDialog : ShellDialog
{
    /// <param name="saved">Runs once it is saved, for what waited for that.</param>
    public SaveSceneDialog(EditorApp editor, Action? saved)
        : base("Save scene as", 460)
    {
        var path = new TextBox { Text = editor.ShellSceneName };
        var error = new TextBlock { Foreground = ShellTheme.Error, TextWrapping = TextWrapping.Wrap };
        void Save()
        {
            var typed = (path.Text ?? "").Trim().Replace('\\', '/');
            if (typed.Length == 0)
            {
                return;
            }

            if (editor.ShellSaveSceneAs(typed.EndsWith(".brls", StringComparison.OrdinalIgnoreCase) ? typed : typed + ".brls"))
            {
                Close();
                saved?.Invoke();
            }
            else
            {
                error.Text = "It could not be saved there; the Console says why.";
            }
        }

        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                Save();
            }
        };
        Content = Body(Note("In the project's Assets:"), path, error, Buttons(this, ("Save", Save)));
        Opened += (_, _) =>
        {
            path.Focus();
            path.SelectAll();
        };
    }
}

/// <summary>Before something that would lose the scene's changes: save them, drop them, or go back to it.</summary>
internal sealed class UnsavedDialog : ShellDialog
{
    public UnsavedDialog(EditorApp editor)
        : base("Unsaved changes", 460) =>
        Content = Body(
            new TextBlock { Text = $"'{editor.ShellSceneTitle}' has unsaved changes.", TextWrapping = TextWrapping.Wrap },
            Buttons(this, ("Save", () =>
            {
                Close();
                editor.ShellFinishPending(save: true);
            }
            ), ("Don't save", () =>
            {
                Close();
                editor.ShellFinishPending(save: false);
            }
            )));
}

/// <summary>Before files open in the editor's tabs would be lost: save them, drop them, or go back to them.</summary>
internal sealed class UnsavedFilesDialog : ShellDialog
{
    public UnsavedFilesDialog(EditorApp editor)
        : base("Unsaved files", 460)
    {
        void Answer(bool save)
        {
            Close();
            editor.ShellFinishDrafts(save);
        }

        var names = editor.ShellAskedDrafts.Select(d => d.Name).ToArray();
        Content = Body(
            new TextBlock { Text = names.Length == 1 ? $"'{names[0]}' has unsaved changes." : $"These files have unsaved changes:\n{string.Join('\n', names)}", TextWrapping = TextWrapping.Wrap },
            Buttons(this, (names.Length == 1 ? "Save" : "Save all", () => Answer(true)), ("Don't save", () => Answer(false))));
    }
}

/// <summary>The editor is to be closed while it builds the game.</summary>
internal sealed class BuildRunningDialog : ShellDialog
{
    public BuildRunningDialog(EditorApp editor)
        : base("A build is running", 460) =>
        Content = Body(
            new TextBlock { Text = "The game is still being built. Closing the editor stops that; the game built before stays as it is.", TextWrapping = TextWrapping.Wrap },
            Buttons(this, ("Stop it and close", () =>
            {
                Close();
                editor.ShellCloseNow();
            })));
}

/// <summary>At the start: the last editor of this project went down with unsaved work.</summary>
internal sealed class RecoverDialog : ShellDialog
{
    public RecoverDialog(EditorApp editor)
        : base("Unsaved work", 480)
    {
        var work = editor.ShellRecovered!;
        Closed += (_, _) => editor.ShellFinishRecovery(putBack: false); // nothing happens when it was answered
        void Answer(bool putBack)
        {
            editor.ShellFinishRecovery(putBack);
            Close();
        }

        Content = Body(
            new TextBlock { Text = $"The editor did not close properly. This work was not saved ({work.SavedAt.ToLocalTime():g}):\n{string.Join('\n', work.Files.Select(f => f.File))}", TextWrapping = TextWrapping.Wrap },
            Note("The files as they are now are kept in Library/Recovery/Before."),
            Buttons(this, ("Put it back", () => Answer(true)), ("Leave it", () => Answer(false))));
    }
}
