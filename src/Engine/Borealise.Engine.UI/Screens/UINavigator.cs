// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Reactivity;

namespace Borealise.Engine.UI;

/// <summary>
/// A stack of screens from one registry, and what each operation does to it:
/// <list type="bullet">
/// <item><b>Open</b>: a top-level page, chosen (<see cref="UIScreen.OnChosen"/>); the stack becomes just that screen.</item>
/// <item><b>Push</b>: a nested page over the current one (a profile from the friends list); pushing a screen already
/// in the stack goes back to it.</item>
/// <item><b>Replace</b>: swaps the top screen, keeping what is under it.</item>
/// <item><b>Back</b>: the top screen steps back on its own (<see cref="UIScreen.OnBack"/>), else it is popped; false
/// at the root, where the owner closes.</item>
/// <item><b>Close</b>: hides the current screen and empties the stack (screens are kept to show again).</item>
/// </list>
/// Exactly one screen is active while the stack is not empty; the one leaving exits before the next enters.
/// </summary>
public sealed class UINavigator<TScreen>(UIScreenRegistry<TScreen> registry)
    where TScreen : UIScreen
{
    private readonly List<TScreen> _stack = [];
    private readonly Signal<TScreen?> _current = Signal.Create<TScreen?>(null);

    /// <summary>The screen showing, readable reactively; null when closed.</summary>
    public IReadable<TScreen?> Current => _current;

    public IReadOnlyList<TScreen> Stack => _stack;

    public UIScreenRegistry<TScreen> Registry => registry;

    /// <summary>Raised after each change with the screen now showing (null: closed), for diagnostics.</summary>
    public event Action<TScreen?>? Navigated;

    public bool Open(string id)
    {
        if (Resolve(id) is not { } screen)
        {
            return false;
        }

        screen.OnChosen();
        if (_stack is [var only] && only == screen)
        {
            return true;
        }

        Leave();
        _stack.Clear();
        _stack.Add(screen);
        Arrive();
        return true;
    }

    public bool Push(string id)
    {
        if (Resolve(id) is not { } screen)
        {
            return false;
        }

        var at = _stack.IndexOf(screen);
        if (at == _stack.Count - 1 && at >= 0)
        {
            return true;
        }

        Leave();
        if (at >= 0)
        {
            _stack.RemoveRange(at + 1, _stack.Count - at - 1);
        }
        else
        {
            _stack.Add(screen);
        }

        Arrive();
        return true;
    }

    public bool Replace(string id)
    {
        if (Resolve(id) is not { } screen)
        {
            return false;
        }

        Leave();
        if (_stack.Count > 0)
        {
            _stack.RemoveAt(_stack.Count - 1);
        }

        _stack.Remove(screen);
        _stack.Add(screen);
        Arrive();
        return true;
    }

    public bool Back()
    {
        if (_stack.Count == 0)
        {
            return false;
        }

        if (_stack[^1].OnBack())
        {
            return true;
        }

        if (_stack.Count == 1)
        {
            return false;
        }

        Leave();
        _stack.RemoveAt(_stack.Count - 1);
        Arrive();
        return true;
    }

    public void Close()
    {
        if (_stack.Count == 0)
        {
            return;
        }

        Leave();
        _stack.Clear();
        _current.Value = null;
        Navigated?.Invoke(null);
    }

    private TScreen? Resolve(string id) => registry.Find(id);

    private void Leave()
    {
        if (_stack.Count > 0 && _stack[^1].State == UIScreenState.Active)
        {
            _stack[^1].Exit();
        }
    }

    private void Arrive()
    {
        var top = _stack[^1];
        top.Enter();
        _current.Value = top;
        Navigated?.Invoke(top);
    }
}
