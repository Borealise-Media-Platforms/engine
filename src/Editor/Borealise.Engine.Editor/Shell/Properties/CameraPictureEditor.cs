// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia.Controls;
using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;
using static Borealise.Engine.Editor.Shell.Dialogs.SettingsRows;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>The size of a picture that a camera draws into, with Apply.</summary>
internal sealed class CameraPictureEditor : StackPanel
{
    public CameraPictureEditor(EditorContext context, AssetRecord record)
    {
        Spacing = 4;
        var assets = context.Session.Assets;
        CameraPicture picture;
        try
        {
            picture = CameraPicture.Parse(System.IO.File.ReadAllText(assets.FullPath(record.Guid)), record.Path);
        }
        catch (Exception ex) when (ex is SerializationException or IOException or UnauthorizedAccessException)
        {
            picture = new CameraPicture(); // what is wrong with it stands above
        }

        var apply = AssetView.Button("Apply", () => assets.WriteText(record.Path, picture.ToJson()));
        apply.IsEnabled = false;
        Children.AddRange([
            Section("Picture of a camera"),
            Number("Width", picture.Width, 1, CameraPicture.Largest, v => Dirty(() => picture.Width = (int)v)),
            Number("Height", picture.Height, 1, CameraPicture.Largest, v => Dirty(() => picture.Height = (int)v)),
            Check("Smooth when it is stretched", picture.Smooth, v => Dirty(() => picture.Smooth = v)),
            apply,
            AssetView.Note("Choose it as the Picture of a camera, then as the texture of a sprite, an image or a material."),
        ]);

        void Dirty(Action change)
        {
            change();
            apply.IsEnabled = true;
        }
    }
}
