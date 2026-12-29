// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using ImGuiNET;
using Borealise.Engine.Build;
using Borealise.Engine.DebugUI.ImGuiBackend;
using Borealise.Engine.Editor.Services;
using SysVector2 = System.Numerics.Vector2;
using SysVector4 = System.Numerics.Vector4;

namespace Borealise.Engine.Editor;

/// <summary>
/// File > Import Package... (docs/editor/packages.md): choose an editor package (<c>.brlsbundle</c> of kind
/// <c>brls.package</c>), see what it adds, replaces and removes and that its code will run here, then import it.
/// </summary>
internal sealed class PackageImportDialog(EditorContext context, ScriptReloadController scripts) : IDisposable
{
    private const string Title = "Import package";
    private static readonly SysVector4 Red = new(1f, 0.45f, 0.4f, 1f);
    private static readonly SysVector4 Amber = new(1f, 0.78f, 0.35f, 1f);

    private readonly PackageImportSession _session = new(context, scripts);
    private bool _open;
    private string _path = "";
    private List<string> _found = [];

    public void Open()
    {
        _open = true;
        Close();
        _found = [.. Candidates()];
    }

    public void Draw()
    {
        if (_open)
        {
            ImGui.OpenPopup(Title);
            _open = false;
        }

        var open = true;
        ImGui.SetNextWindowSize(new SysVector2(640f, 0f), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal(Title, ref open))
        {
            return;
        }

        if (_session.Plan is not { } plan)
        {
            DrawChoose();
        }
        else
        {
            DrawPlan(plan);
        }

        if (!open)
        {
            Close();
        }

        ImGui.EndPopup();
    }

    public void Dispose() => Close();

    private void DrawChoose()
    {
        ImGui.TextUnformatted("Package file (.brlsbundle):");
        ImGui.SetNextItemWidth(-90f);
        var submitted = ImGui.InputText("##package", ref _path, 1024, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        var path = _path.Trim().Trim('"');
        ImGui.BeginDisabled(path.Length == 0);
        if ((ImGui.Button("Open", new SysVector2(80f, 0f)) || submitted) && path.Length > 0)
        {
            Load(path);
        }

        ImGui.EndDisabled();

        if (_found.Count > 0)
        {
            Gui.Muted("In Downloads and on the Desktop:");
            foreach (var file in _found)
            {
                if (ImGui.Selectable(file))
                {
                    _path = file;
                    Load(file);
                }
            }
        }

        DrawErrors();
        ImGui.Spacing();
        if (ImGui.Button("Cancel", new SysVector2(110f, 0f)))
        {
            Close();
            ImGui.CloseCurrentPopup();
        }
    }

    private void DrawPlan(EditorPackageImportPlan plan)
    {
        var manifest = plan.Manifest;
        ImGui.TextUnformatted($"{manifest.Name} {manifest.Version}" + (plan.InstalledVersion is { } installed ? $"   (this project has {installed}: it is replaced)" : ""));
        if (manifest.Description is { Length: > 0 } description)
        {
            Gui.TextWrapped(description);
        }

        if (plan.HasCode)
        {
            ImGui.Spacing();
            Gui.TextColored(Amber, "This package contains C# code. It is compiled into your project and runs in this editor with your rights.");
            Gui.TextColored(Amber, "Import it only if you trust where it came from.");
        }

        ImGui.Spacing();
        ImGui.TextUnformatted(plan.Summary);
        if (plan.CreatesScriptsProject)
        {
            Gui.Muted("Creates Scripts/<project>.Scripts.csproj for its code (set as scripts.project).");
        }

        if (plan.CreatesEditorProject)
        {
            Gui.Muted("Creates Editor/<project>.Editor.csproj for its editor code (set as scripts.editorProject).");
        }

        if (ImGui.BeginChild("files", new SysVector2(0f, 260f), ImGuiChildFlags.Borders))
        {
            foreach (var (file, why) in plan.Files.Where(f => f.Question is not null).Select(f => (f.Target, f.Question!)).Concat(plan.Kept.Select(f => (f, "no longer in the package"))))
            {
                var take = _session.TakeNew.Contains(file);
                if (ImGui.Checkbox($"take the package's {file} ({why})", ref take))
                {
                    _ = take ? _session.TakeNew.Add(file) : _session.TakeNew.Remove(file);
                }
            }

            foreach (var file in plan.Files.Where(f => f.Question is null))
            {
                if (file.KeepsMine)
                {
                    ImGui.TextUnformatted("keeps     " + file.Target);
                }
                else if (file.ReplacesOtherFile)
                {
                    Gui.TextColored(Amber, "replaces  " + file.Target);
                }
                else
                {
                    ImGui.TextUnformatted("          " + file.Target);
                }
            }

            foreach (var removed in plan.Removed)
            {
                Gui.TextDisabled("removes   " + removed);
            }
        }

        ImGui.EndChild();
        DrawErrors();
        ImGui.Spacing();
        ImGui.BeginDisabled(!plan.CanImport);
        if (ImGui.Button("Import", new SysVector2(110f, 0f)) && Import())
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button("Back", new SysVector2(110f, 0f)))
        {
            Close();
            _found = [.. Candidates()];
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel", new SysVector2(110f, 0f)))
        {
            Close();
            ImGui.CloseCurrentPopup();
        }
    }

    private void DrawErrors()
    {
        foreach (var error in _session.Errors)
        {
            Gui.TextColored(Red, error);
        }
    }

    private void Load(string file) => _session.Load(file);

    private bool Import() => _session.Import();

    private void Close() => _session.Close();

    private static IEnumerable<string> Candidates() => PackageImportSession.Candidates();
}
