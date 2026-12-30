// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Reactivity;

namespace Borealise.Engine.UI;

/// <summary>
/// One row of a list made from data (<see cref="UIData.SetList{T}"/>): what the names in it mean and what its buttons do. The values are asked for every frame
/// while the row is there, so plain fields of the game will do.
/// </summary>
public sealed class UIRow
{
    private readonly List<Func<bool>> _polls = [];
    private readonly Dictionary<string, Action> _actions = new(StringComparer.Ordinal);

    internal UIRow(UIData screen) => Data = new UIData(screen);

    /// <summary>Its place in the list now, from 0.</summary>
    public int Index { get; internal set; }

    /// <summary>The row on the screen: a copy of the list's first element.</summary>
    public UIElement Element { get; internal set; } = null!;

    /// <summary>The names of this row; one it does not have is looked up in the screen's.</summary>
    public UIData Data { get; }

    /// <summary>What a name in the row shows.</summary>
    public UIRow Set<T>(string name, Func<T> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var last = value();
        var signal = Signal.Create(last);
        _polls.Add(() =>
        {
            var now = value();
            if (EqualityComparer<T>.Default.Equals(now, last))
            {
                return false;
            }

            (last, signal.Value) = (now, now);
            return true;
        });
        Data.Set(name, () => signal.Value);
        return this;
    }

    /// <summary>What happens when something in the row with this <see cref="UIElement.Action"/> is pressed. The screen's own actions do not hear of it.</summary>
    public UIRow On(string action, Action pressed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentNullException.ThrowIfNull(pressed);
        _actions[action] = pressed;
        return this;
    }

    /// <summary>A list inside the row, such as the materials of a recipe.</summary>
    public UIRow SetList<T>(string name, Func<IReadOnlyList<T>?> items, Func<T, object> key, Action<UIRow, T> fill)
    {
        Data.SetList(name, items, key, fill);
        return this;
    }

    internal void Forget()
    {
        _polls.Clear();
        _actions.Clear();
    }

    internal void Poll()
    {
        for (var i = 0; i < _polls.Count; i++)
        {
            _polls[i]();
        }
    }

    internal bool Do(string action)
    {
        if (!_actions.TryGetValue(action, out var pressed))
        {
            return false;
        }

        pressed();
        return true;
    }
}

/// <summary>A list of the game as one <see cref="Widgets.DataList"/> reads it: what was in it last time.</summary>
internal abstract class UIListReader
{
    public abstract int Count { get; }

    /// <summary>Reads the list again; false when it has the same things in the same order.</summary>
    public abstract bool Read();

    /// <summary>What tells a thing from the others, the same one as long as it is in the list.</summary>
    public abstract object KeyOf(int index);

    public abstract void Fill(UIRow row, int index);

    /// <summary>Whether what has this row's key now is another object than the one it was filled with.</summary>
    public abstract bool IsStale(UIRow row, int index);
}

internal sealed class UIListReader<T>(Func<IReadOnlyList<T>?> items, Func<T, object> key, Action<UIRow, T> fill) : UIListReader
{
    private readonly List<T> _seen = [];
    private readonly List<object> _keys = [];
    private readonly Dictionary<UIRow, T> _filled = new(ReferenceEqualityComparer.Instance as IEqualityComparer<UIRow>);
    private bool _read;

    public override int Count => _keys.Count;

    public override bool Read()
    {
        var now = items();
        var count = now?.Count ?? 0;
        var same = _read && count == _seen.Count;
        for (var i = 0; same && i < count; i++)
        {
            same = EqualityComparer<T>.Default.Equals(now![i], _seen[i]);
        }

        if (same)
        {
            return false;
        }

        _read = true;
        _seen.Clear();
        _keys.Clear();
        var used = new HashSet<object>(count);
        for (var i = 0; i < count; i++)
        {
            var item = now![i];
            var name = key(item) ?? throw new InvalidOperationException("A thing in a list has no key.");
            for (var again = 2; !used.Add(name); again++)
            {
                name = (key(item), again); // two with one key are still two rows
            }

            _seen.Add(item);
            _keys.Add(name);
        }

        return true;
    }

    public override object KeyOf(int index) => _keys[index];

    public override void Fill(UIRow row, int index)
    {
        _filled[row] = _seen[index];
        row.Element?.OnCleanup(() => _filled.Remove(row));
        fill(row, _seen[index]);
    }

    public override bool IsStale(UIRow row, int index) => !_filled.TryGetValue(row, out var item) || !EqualityComparer<T>.Default.Equals(item, _seen[index]);
}
