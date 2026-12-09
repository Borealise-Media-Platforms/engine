// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Browser;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// A browser surface's checks (is the URL allowed by its profile, does the mnvt:// file exist) and, in Play mode, its
/// live state: page, texture, paints and uploads, the browser host, and Reload / crash test buttons.
/// </summary>
internal sealed class BrowserSurfaceTool : ComponentTool
{
    private readonly EditorApp _editor;
    private readonly BrowserSurface _surface;
    private readonly TextBlock _problem = new() { FontSize = 12, Foreground = ShellTheme.Warning, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _state = Note("");
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6 };

    public BrowserSurfaceTool(EditorApp editor, BrowserSurface surface)
    {
        (_editor, _surface) = (editor, surface);
        _buttons.Children.AddRange([
            Button("Reload", () => _surface.Browser?.Reload(ignoreCache: true)),
            Button("Crash renderer", () => _surface.Browser?.SimulateRendererCrash()),
        ]);
        Children.AddRange([Heading("Browser"), _problem, _state, _buttons]);
    }

    public override void Refresh()
    {
        var options = _surface.CreateOptions();
        _problem.Text = !options.Policy.IsNavigationAllowed(_surface.Url) ? $"The {_surface.Profile} profile does not allow loading this URL."
            : BrowserHosting.BrowserSecurityPolicy.TryGetGameAssetPath(_surface.Url, out var asset) && !_editor.ShellContext.Session.Assets.TryGetGuid(asset, out _) ? $"Assets/{asset} does not exist."
            : null;
        _problem.IsVisible = _problem.Text is not null;
        _buttons.IsVisible = _surface.Browser is not null;
        if (_surface.Browser is not { } browser)
        {
            _state.Text = "The page opens in Play mode (MNVTBrowserHost.exe, Chromium).";
            return;
        }

        var text = $"{browser.State}{(browser.Error is { } error ? ": " + error : "")}\n{browser.Title}  {browser.Url}\n"
            + $"Texture {browser.TextureWidth}x{browser.TextureHeight}, {browser.FramesPainted} paints, {browser.FramesUploaded} uploads{(browser.IsLoading ? ", loading" : "")}";
        if (_surface.GameObject.Scene.GetService<BrowserService>() is { } service)
        {
            text += $"\nHost {service.HostState}, Chromium {service.ChromiumVersion ?? "-"}, process {service.HostProcessId?.ToString(CultureInfo.InvariantCulture) ?? "-"}";
        }

        _state.Text = text;
    }
}
