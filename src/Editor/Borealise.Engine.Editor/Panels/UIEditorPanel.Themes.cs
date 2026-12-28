// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Serialization;
using Borealise.Engine.UI;

namespace Borealise.Engine.Editor.Panels;

/// <summary>The project's UI themes: loaded once, shown on the preview, written a moment after the last change (a color is dragged).</summary>
internal sealed partial class UIEditorPanel
{
    private static readonly TimeSpan ThemesSettle = TimeSpan.FromMilliseconds(400);
    private UIThemeEditing? _themes;
    private UIThemeColors? _themeShown;
    private DateTime _themesChanged;

    public UIThemeEditing Themes
    {
        get
        {
            if (_themes is null)
            {
                _themes = new UIThemeEditing(_context.Session.Assets, _context.Session.Project.AssetsDirectory);
                try
                {
                    _themes.Load();
                }
                catch (Exception ex) when (ex is SerializationException or IOException or UnauthorizedAccessException)
                {
                    _error = $"{UIThemeSet.FileName}: {ex.Message}";
                    EditorLog.ActionFailed(_context.Logger, ex, "Read the UI themes");
                }
            }

            return _themes;
        }
    }

    public void ThemesChanged()
    {
        _themesChanged = DateTime.UtcNow;
        CaptureSoon();
    }

    /// <summary>Writes changes that wait, such as before the game starts.</summary>
    public void SaveThemes()
    {
        try
        {
            _themes?.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _themesChanged = DateTime.UtcNow.AddSeconds(5); // tried again later, not every frame
            _error = ex.Message;
            EditorLog.ActionFailed(_context.Logger, ex, "Save the UI themes");
        }
    }

    /// <summary>Every frame, also when the preview is not drawn: another tab may be in front of it.</summary>
    public void SettleThemes()
    {
        if (_themes?.IsDirty == true && DateTime.UtcNow - _themesChanged > ThemesSettle)
        {
            SaveThemes();
        }
    }

    private void ShowTheme()
    {
        if (Themes.Shown != _themeShown)
        {
            _themeShown = Themes.Shown;
            _preview.Theme = _themeShown is null ? UITheme.Dark : UITheme.Of(_themeShown, _themeShown.Font.IsNone ? null : TryLoadFont(_themeShown.Font));
            CaptureSoon();
        }
    }
}
