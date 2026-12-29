// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using System.Reflection;
using Borealise.Engine.Reactivity;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI;

/// <summary>
/// Named values for layout documents. An element's <c>bind</c> block in a <c>.brlsui</c> file maps its properties to
/// names (<c>"bind": { "text": "playerName", "visible": "menuOpen" }</c>); game code provides the names here:
/// <code>
/// var data = GetComponent&lt;UIDocument&gt;().Data;
/// data.Set("playerName", name);                 // Signal&lt;string&gt;: two-way for text fields
/// data.Set("menuOpen", () => !paused.Value);    // computed, one-way
/// </code>
/// Names can be set before or after the layout loads, and replaced later; a property whose name is not set keeps its
/// authored value. Values are converted to the property's type (numbers, text, booleans, enums). A writable
/// <see cref="Signal{T}"/> bound to the value of a text field, checkbox, toggle, slider or dropdown also receives the
/// user's edits.
/// </summary>
public sealed class UIData
{
    private readonly Dictionary<string, Source> _sources = new(StringComparer.Ordinal);
    private readonly Signal<int> _version = Signal.Create(0);
    private readonly HashSet<UIElement> _bound = [];
    private readonly Dictionary<string, ListSource> _lists = new(StringComparer.Ordinal);
    private readonly List<DataList> _shown = [];
    private readonly UIData? _screen;

    public UIData()
    {
    }

    /// <summary>The data of one row, which has the screen's names too.</summary>
    internal UIData(UIData screen) => _screen = screen;

    public IReadOnlyCollection<string> Names => _sources.Keys;

    /// <summary>A signal: read by bound properties, and written by edits of bound inputs.</summary>
    public UIData Set<T>(string name, Signal<T> signal)
    {
        ArgumentNullException.ThrowIfNull(signal);
        return Add(name, new Source(() => signal.Value, typeof(T), value => signal.Value = (T)value!));
    }

    /// <summary>A read-only reactive value.</summary>
    public UIData Set<T>(string name, IReadable<T> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Add(name, new Source(() => value.Value, typeof(T), null));
    }

    /// <summary>A computed value: bound properties follow the signals it reads.</summary>
    public UIData Set<T>(string name, Func<T> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Add(name, new Source(() => value(), typeof(T), null));
    }

    /// <summary>
    /// A list for a <see cref="DataList"/> whose <see cref="DataList.Items"/> has this name: one row for each thing.
    /// <code>
    /// Data.SetList("items", () => _bag, item => item.Id, (row, item) =>
    /// {
    ///     row.Set("name", () => item.Name);
    ///     row.On("use", () => Use(item));
    /// });
    /// </code>
    /// The list is looked at every frame, so a plain <c>List</c> will do.
    /// </summary>
    /// <param name="key">What tells one thing from the others. A row stays the same, with its focus and animations, as long as its key is in the list.</param>
    /// <param name="fill">Says once what the names in the row are and what its buttons do; again when another object comes with the same key.</param>
    public UIData SetList<T>(string name, Func<IReadOnlyList<T>?> items, Func<T, object> key, Action<UIRow, T> fill)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(fill);
        _lists[name] = new ListSource(() => new UIListReader<T>(items, key, fill));
        foreach (var list in _shown.ToArray())
        {
            list.Update();
        }

        return this;
    }

    internal sealed class ListSource(Func<UIListReader> open)
    {
        /// <summary>Every list on the screen reads it for itself.</summary>
        public UIListReader Open() => open();
    }

    internal ListSource? ListNamed(string name) => _lists.TryGetValue(name, out var list) ? list : _screen?.ListNamed(name);

    private bool TryGet(string name, out Source source)
    {
        _ = _version.Value;
        return _sources.TryGetValue(name, out source!) || _screen?.TryGet(name, out source) == true;
    }

    /// <summary>A value linked in the editor: its type is only known when it is read, and texts show it rounded.</summary>
    internal void SetLinked(string name, Signal<object?> value, Action<object?>? write) => Add(name, new Source(() => value.Value, typeof(object), write is null ? null : edited =>
    {
        write(edited);
        value.Value = edited;
    }, UILinks.Text));

    public bool Remove(string name)
    {
        if (!(_sources.Remove(name) | _lists.Remove(name)))
        {
            return false;
        }

        _version.Value++;
        return true;
    }

    /// <summary>
    /// Binds the <see cref="UIElement.DataBindings"/> of <paramref name="root"/> and its descendants (once per element;
    /// <see cref="UIDocument"/> does this for its layout). Bindings stop when the elements are disposed.
    /// </summary>
    /// <exception cref="InvalidOperationException">An element binds a property that does not exist.</exception>
    public void Apply(UIElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        foreach (var element in OwnElements(root))
        {
            if (element.HasDataBindings && _bound.Add(element))
            {
                element.OnCleanup(() => _bound.Remove(element));
                foreach (var (property, name) in element.DataBindings)
                {
                    var info = UILayoutSerializer.BindableProperty(element.GetType(), property)
                        ?? throw new InvalidOperationException($"{element.GetType().Name} '{element.Name}' binds '{property}', which is not a settable property.");
                    Bind(element, info, name);
                }
            }
        }
    }

    /// <summary>All of them but the rows of lists, which have data of their own.</summary>
    private List<UIElement> OwnElements(UIElement root)
    {
        var elements = new List<UIElement>();
        void Walk(UIElement element)
        {
            elements.Add(element);
            if (element is DataList { Items.Length: > 0 } list)
            {
                if (!_shown.Contains(list))
                {
                    _shown.Add(list);
                    list.OnCleanup(() => _shown.Remove(list));
                    list.Take(this);
                }

                return;
            }

            foreach (var child in element.Children.ToArray())
            {
                Walk(child);
            }
        }

        Walk(root);
        return elements;
    }

    private UIData Add(string name, Source source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _sources[name] = source;
        _version.Value++;
        return this;
    }

    private void Bind(UIElement element, PropertyInfo info, string name)
    {
        element.Effect(
            () =>
            {
                if (!TryGet(name, out var source))
                {
                    return;
                }

                var read = source.Read();
                var value = source.Text is { } text && info.PropertyType == typeof(string) ? text(read) : Convert(read, info.PropertyType, name);
                Reactive.Untrack(() =>
                {
                    if (!Equals(info.GetValue(element), value))
                    {
                        info.SetValue(element, value);
                    }
                });
            },
            "bind " + name);

        void Write(object? edited)
        {
            if (TryGet(name, out var source) && source.Write is { } write)
            {
                write(Convert(edited, source.Type, name));
            }
        }

        switch (element)
        {
            case TextInputBase field when info.Name == nameof(TextInputBase.Text):
                field.TextChanged += t => Write(t);
                break;
            case Checkbox box when info.Name == nameof(Checkbox.Checked):
                box.CheckedChanged += v => Write(v);
                break;
            case Slider slider when info.Name == nameof(Slider.Value):
                slider.ValueChanged += v => Write(v);
                break;
            case Dropdown dropdown when info.Name == nameof(Dropdown.SelectedIndex):
                dropdown.SelectionChanged += v => Write(v);
                break;
        }
    }

    private static object? Convert(object? value, Type target, string name)
    {
        var type = Nullable.GetUnderlyingType(target) ?? target;
        if (value is null)
        {
            return type == typeof(string) ? "" : !target.IsValueType || type != target ? null : Activator.CreateInstance(target);
        }

        if (type.IsInstanceOfType(value))
        {
            return value;
        }

        try
        {
            return type == typeof(string) ? System.Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
                : type.IsEnum ? Enum.Parse(type, value.ToString()!, ignoreCase: true)
                : System.Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            throw new InvalidOperationException($"UI data '{name}': {value.GetType().Name} '{value}' cannot be converted to {type.Name}.", ex);
        }
    }

    private sealed record Source(Func<object?> Read, Type Type, Action<object?>? Write, Func<object?, string>? Text = null);
}
