// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia.Controls;
using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>Under a Sprite Animator and the animator controllers: a button to the file they play, or to a new one, in its editor.</summary>
internal sealed class AnimationTool : ComponentTool
{
    private readonly EditorApp _editor;
    private readonly Component _component;
    private readonly Button _open;
    private readonly StackPanel _missing;

    public AnimationTool(EditorApp editor, Component component)
    {
        (_editor, _component) = (editor, component);
        _open = Button("", () => _editor.Shell(Open));
        _open.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        _missing = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                Note("It needs a Sprite Animator on the same object, which shows the clips."),
                Button("Add a Sprite Animator", () => _editor.ShellEdit("Add Sprite Animator", () => component.GameObject.AddComponent<SpriteAnimator>())),
            },
        };
        Children.AddRange([_missing, _open]);
    }

    private AssetRef Asset => _component switch { SpriteAnimator animator => animator.Clip, AnimatorStates states => states.Controller, _ => AssetRef.None };

    public override void Refresh()
    {
        var there = _editor.ShellContext.Session.Assets.TryGetPath(Asset.Guid, out var path);
        _open.Content = there ? $"Edit {Path.GetFileNameWithoutExtension(path)}" : _component is SpriteAnimator ? "New animation" : "New controller";
        _missing.IsVisible = _component is SpriteAnimatorController && _component.GameObject.GetComponent<SpriteAnimator>() is null;
    }

    private void Open()
    {
        var context = _editor.ShellContext;
        var assets = context.Session.Assets;
        var asset = Asset;
        if (!assets.TryGetPath(asset.Guid, out _))
        {
            var actions = new ProjectActions(context);
            var name = _component.GameObject.Name;
            var texture = _component.GameObject.GetComponent<SpriteRenderer>()?.Texture.Guid ?? Guid.Empty;
            var made = _component is SpriteAnimator ? actions.CreateAnimation("Animations", name, SpriteAnimationDocument.NewJson(actions.Cut(texture)))
                : actions.CreateController("Animations", name, _component.GameObject.GetComponent<SpriteAnimator>()?.Clip ?? AssetRef.None);
            if (made is not { } guid)
            {
                return;
            }

            asset = new AssetRef(guid);
            if (_component is SpriteAnimator animator)
            {
                animator.Clip = asset;
            }
            else if (_component is AnimatorStates states)
            {
                states.Controller = asset;
            }

            context.Changed("New Animation");
        }

        if (_component is SpriteAnimator)
        {
            context.OpenSpriteAnimationRequest = assets.FullPath(asset.Guid);
        }
        else
        {
            context.OpenAnimatorRequest = assets.FullPath(asset.Guid);
        }
    }
}
