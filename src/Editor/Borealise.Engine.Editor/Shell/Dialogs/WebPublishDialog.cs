// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Net;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>Build > Publish for the Browser: a ZIP for itch.io, tried here first.</summary>
internal sealed class WebPublishDialog : PublishDialog
{
    private static readonly Uri NewGame = new("https://itch.io/game/new");

    private readonly EditorApp _editor;

    public WebPublishDialog(EditorApp editor)
        : base(editor, editor.ShellBuild.Web, "Publish for the Browser", "Install and Go On", "Your game is ready for the browser",
            "Put it on itch.io",
            "1. Create a new project there. For \"Kind of project\" choose HTML.",
            "2. Upload the ZIP and tick \"This file will be played in the browser\".",
            "3. Under \"Embed options\" set 1280 x 720 and tick the fullscreen button.",
            "4. Save, open the page and send the link.",
            "Any other web space works too: unpack the ZIP there. The address has to begin with https.")
    {
        _editor = editor;
        ShowState();
    }

    protected override IReadOnlyList<(string, Action)> Finished() => [("Try It", TryIt), ("Show the ZIP", ShowFile), ("Open itch.io", () => Browse(NewGame))];

    protected override void Again() => _editor.ShellPublishForTheBrowser();

    private void TryIt()
    {
        try
        {
            Browse(_editor.ShellBuild.Web.Try());
        }
        catch (HttpListenerException ex)
        {
            Say($"The game could not be served on this computer: {ex.Message}");
        }
    }
}
