// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>Build > Publish for Android: an APK to send to a phone.</summary>
internal sealed class AndroidPublishDialog : PublishDialog
{
    private readonly EditorApp _editor;

    public AndroidPublishDialog(EditorApp editor)
        : base(editor, editor.ShellBuild.Android, "Publish for Android", "I Agree, Install and Go On", "Your APK is ready",
            "Put it on a phone",
            "1. Send the APK to the phone: by cable, mail or a chat.",
            "2. Open it there. Android asks whether to trust the app it came from: allow it.",
            "3. Play it with your fingers. Without buttons on the screen most games cannot be controlled.")
    {
        _editor = editor;
        ShowState();
    }

    protected override IReadOnlyList<(string, Action)> Finished() => [("Show the APK", ShowFile)];

    protected override void Again() => _editor.ShellPublishForAndroid();
}
