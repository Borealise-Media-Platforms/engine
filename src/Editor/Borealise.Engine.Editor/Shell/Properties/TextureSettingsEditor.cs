// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Assets;
using Borealise.Engine.Graphics;
using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;
using static Borealise.Engine.Editor.Shell.Dialogs.SettingsRows;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>A texture's import settings (filter, wrap, mipmaps, pixels per unit, an SVG's scale) with Apply and Revert.</summary>
internal sealed class TextureSettingsEditor : StackPanel
{
    private readonly EditorContext _context;
    private readonly AssetRecord _record;
    private readonly StackPanel _rows = new() { Spacing = 4 };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private TextureImportSettings _settings = new();

    public TextureSettingsEditor(EditorContext context, AssetRecord record)
    {
        (_context, _record, Spacing) = (context, record, 4);
        _buttons.Children.AddRange([AssetView.Button("Apply", Apply), AssetView.Button("Revert", Load)]);
        Children.AddRange([Section("Import settings"), _rows, _buttons]);
        Load();
    }

    private void Load()
    {
        _settings = _context.Session.Assets.GetTextureSettings(_record.Guid);
        _buttons.IsEnabled = false;
        var s = _settings;
        _rows.Children.Clear();
        _rows.Children.AddRange([
            Combo("Filter", Enum.GetNames<TextureFilter>(), (int)s.Filter, i => Dirty(() => s.Filter = (TextureFilter)i)),
            Combo("Wrap", Enum.GetNames<TextureWrap>(), (int)s.Wrap, i => Dirty(() => s.Wrap = (TextureWrap)i)),
            Check("Generate mipmaps", s.GenerateMipmaps, v => Dirty(() => s.GenerateMipmaps = v)),
            Number("Pixels per unit", s.PixelsPerUnit, 1, 4096, v => Dirty(() => s.PixelsPerUnit = (float)v)),
        ]);
        if (_record.Path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        {
            var scale = Number("SVG scale", s.SvgScale, 0.05, 64, v => Dirty(() => s.SvgScale = (float)v), 0.05);
            ToolTip.SetTip(scale, "Pixels per SVG unit when the vector image is rasterized (2 gives twice the document's size).");
            _rows.Children.Add(scale);
        }
    }

    private void Dirty(Action change)
    {
        change();
        _buttons.IsEnabled = true;
    }

    private void Apply()
    {
        var now = _context.Session.Assets.GetTextureSettings(_record.Guid);
        (_settings.Sprites, _settings.SpritesSize) = (now.Sprites, now.SpritesSize); // they are edited elsewhere, maybe since these rows were read
        foreach (var problem in _context.Session.Assets.UpdateSettings(_record.Guid, JObject.FromObject(_settings, BrlsJson.CreateSerializer())))
        {
            EditorLog.Warning(_context.Logger, $"{_record.Path}: {problem}");
        }

        Load(); // what was actually stored
    }
}
