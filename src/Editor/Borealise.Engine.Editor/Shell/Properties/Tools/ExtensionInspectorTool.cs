// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Borealise.Engine.Editor.Shell.Extensions;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>The sections the project's editor extensions draw for a component, under its rows in Properties.</summary>
internal sealed class ExtensionInspectorTool : ComponentTool
{
    private readonly ExtensionHost _host;
    private readonly Component _component;
    private readonly AvaloniaEditorGui _gui = new();
    private readonly int _generation;

    public ExtensionInspectorTool(ExtensionHost host, Component component)
    {
        (_host, _component, _generation) = (host, component, host.Generation);
        _gui.Interacted += Refresh;
        Children.Add(_gui.View);
    }

    public override void Refresh()
    {
        // After the extensions reloaded the old inspectors are gone; the panel builds new tools on its next rebuild.
        if (_host.Generation != _generation || !_host.HasInspector(_component))
        {
            IsVisible = false;
            return;
        }

        IsVisible = true;
        _gui.Begin();
        _host.RunInspectors(_component, _gui);
        _gui.End();
    }
}
