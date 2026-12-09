// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia.Controls;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>A slider per blend shape of the renderer's model mesh (0-1), and Reset back to the model's defaults.</summary>
internal sealed class BlendShapesTool : ComponentTool
{
    private readonly EditorApp _editor;
    private readonly MeshRenderer _renderer;
    private readonly List<Slider> _sliders = [];
    private object? _mesh;
    private bool _dragging;

    public BlendShapesTool(EditorApp editor, MeshRenderer renderer) => (_editor, _renderer) = (editor, renderer);

    public override void Refresh()
    {
        var mesh = _editor.ShellContext.Resources.GetModelMesh(_renderer.Mesh);
        if (!ReferenceEquals(mesh, _mesh))
        {
            _mesh = mesh;
            Build();
        }

        if (mesh is null || _dragging)
        {
            return;
        }

        for (var i = 0; i < _sliders.Count; i++)
        {
            _sliders[i].Value = _renderer.GetBlendShapeWeightOrDefault(i, mesh.DefaultBlendShapeWeights);
        }
    }

    private void Build()
    {
        Children.Clear();
        _sliders.Clear();
        if (_editor.ShellContext.Resources.GetModelMesh(_renderer.Mesh) is not { BlendShapes.Count: > 0 } mesh)
        {
            IsVisible = false;
            return;
        }

        IsVisible = true;
        Children.Add(Heading($"Blend shapes ({mesh.BlendShapes.Count})"));
        for (var i = 0; i < mesh.BlendShapes.Count; i++)
        {
            var index = i;
            var slider = new Slider { Minimum = 0, Maximum = 1, Width = 160 };
            slider.ValueChanged += (_, e) =>
            {
                if (_dragging)
                {
                    Set(mesh, index, (float)e.NewValue, record: false);
                }
            };
            slider.PointerPressed += (_, _) => _dragging = true;
            slider.PointerCaptureLost += (_, _) =>
            {
                _dragging = false;
                Set(mesh, index, (float)slider.Value, record: true);
            };
            _sliders.Add(slider);
            Children.Add(Dialogs.SettingsRows.Labelled(mesh.BlendShapes[i].Name, slider));
        }

        Children.Add(Button("Reset to model defaults", () => _editor.ShellEdit("Blend Shape", _renderer.ResetBlendShapeWeights)));
    }

    /// <summary>Sets one weight; unset shapes before it keep their defaults. Recorded for undo when the drag ends.</summary>
    private void Set(Borealise.Engine.Assets.Models.ModelMesh mesh, int index, float weight, bool record)
    {
        void Apply()
        {
            for (var s = _renderer.BlendShapeWeights.Count; s < index; s++)
            {
                _renderer.SetBlendShapeWeight(s, _renderer.GetBlendShapeWeightOrDefault(s, mesh.DefaultBlendShapeWeights));
            }

            _renderer.SetBlendShapeWeight(index, weight);
        }

        if (record)
        {
            _editor.ShellEdit("Blend Shape", Apply);
        }
        else
        {
            Apply(); // live while dragging, on the frame thread
        }
    }
}
