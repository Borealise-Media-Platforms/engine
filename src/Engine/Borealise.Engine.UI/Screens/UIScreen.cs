// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-11.

namespace Borealise.Engine.UI;

/// <summary>
/// One screen of a navigation (a menu page, a settings panel). Its view is built once, on first show, and kept: hiding a
/// screen does not destroy it. The navigator drives its lifecycle (<see cref="UIScreenState"/>): initialized once,
/// entered each time it shows, exited each time it hides, disposed with its registry. A transition the state does not
/// allow throws, so a screen is never entered twice or shown after disposal.
/// </summary>
public abstract class UIScreen : IDisposable
{
    private UIElement? _view;

    public string Id => Info.Id;

    /// <summary>The attribute it was found by (or registered with): title, group, order, icon, key.</summary>
    public UIScreenAttribute Info { get; internal set; } = new("");

    public UIScreenState State { get; private set; }

    /// <summary>The screen's elements, built on first use and reused after.</summary>
    public UIElement View => _view ??= Build();

    /// <summary>
    /// Drops the built view so the next <see cref="View"/> builds it again: after what the view was built from changed
    /// for good, such as the interface's language. Its state lives on in the screen, not in the old elements.
    /// </summary>
    public void Rebuild()
    {
        _view?.Dispose();
        _view = null;
    }

    /// <summary>
    /// Escape inside the screen, before the navigator pops it: true when the screen stepped back on its own (a
    /// conversation back to the lists, an edit cancelled).
    /// </summary>
    public virtual bool OnBack() => false;

    /// <summary>Opened as a top-level page (<see cref="UINavigator{TScreen}.Open"/>, also when already showing): a fresh start, such as your own profile.</summary>
    public virtual void OnChosen()
    {
    }

    internal void Initialize()
    {
        Move(UIScreenState.Created, UIScreenState.Ready);
        OnInitialize();
    }

    internal void Enter()
    {
        if (State is not (UIScreenState.Ready or UIScreenState.Inactive))
        {
            throw new InvalidOperationException($"Screen '{Id}' cannot be entered while {State}.");
        }

        State = UIScreenState.Active;
        OnEnter();
    }

    internal void Exit()
    {
        Move(UIScreenState.Active, UIScreenState.Inactive);
        OnExit();
    }

    public void Dispose()
    {
        if (State == UIScreenState.Disposed)
        {
            return;
        }

        if (State == UIScreenState.Active)
        {
            Exit();
        }

        State = UIScreenState.Disposed;
        Dispose(true);
        _view?.Dispose();
        GC.SuppressFinalize(this);
    }

    protected abstract UIElement Build();

    /// <summary>Once, before the first show.</summary>
    protected virtual void OnInitialize()
    {
    }

    /// <summary>Each time it shows: refresh what it lists, start what it watches.</summary>
    protected virtual void OnEnter()
    {
    }

    /// <summary>Each time it hides: stop watching.</summary>
    protected virtual void OnExit()
    {
    }

    protected virtual void Dispose(bool disposing)
    {
    }

    private void Move(UIScreenState from, UIScreenState to)
    {
        if (State != from)
        {
            throw new InvalidOperationException($"Screen '{Id}' cannot go from {State} to {to}.");
        }

        State = to;
    }
}
