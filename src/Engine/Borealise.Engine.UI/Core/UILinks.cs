// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Globalization;
using System.Reflection;
using Borealise.Engine.Reactivity;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.UI;

/// <summary>What a button of a layout does, chosen in the editor (<see cref="UIActionLink"/>).</summary>
public enum UIDeed
{
    /// <summary>Nothing by itself: only code that listens to the action's name.</summary>
    Nothing,

    /// <summary>Calls a method of a component of the target.</summary>
    Call,

    /// <summary>Shows the target: a UI document's screen, or any object.</summary>
    Show,

    Hide,

    ShowOrHide,

    /// <summary>Goes to a scene; the one that is running starts anew.</summary>
    LoadScene,

    Quit,

    /// <summary>Another look for every screen of the game (<see cref="UIThemeSet"/>): one of them, or the next.</summary>
    ChangeTheme,
}

/// <summary>A data name of a layout and where its value comes from: a property of a component of an object.</summary>
public sealed class UIValueLink
{
    /// <summary>The name in the layout's <c>bind</c> entries.</summary>
    public string Name { get; set; } = "";

    public GameObject? From { get; set; }

    /// <summary>The component and its property ("Player.Health"), or a name it gives a value for ("Inventory2D.coin").</summary>
    public string Value { get; set; } = "";
}

/// <summary>An action name of a layout and what happens when it is pressed.</summary>
public sealed class UIActionLink
{
    public string Action { get; set; } = "";

    public UIDeed Does { get; set; }

    public GameObject? Target { get; set; }

    /// <summary>The component and its method, for <see cref="UIDeed.Call"/>: "Door2D.Open".</summary>
    public string Method { get; set; } = "";

    [AssetType(AssetTypes.Scene)]
    public AssetRef Scene { get; set; }

    /// <summary>For <see cref="UIDeed.ChangeTheme"/>: its name; empty for the next one.</summary>
    public string Theme { get; set; } = "";
}

/// <summary>Which values and methods of components a layout can be linked to without code, and how they are read.</summary>
public static class UILinks
{
    private const BindingFlags Public = BindingFlags.Public | BindingFlags.Instance;

    /// <summary>The properties and fields of a component a layout can show: numbers, texts, switches and choices.</summary>
    /// <param name="texts">Also texts, which only a text can show.</param>
    public static IReadOnlyList<string> ValuesOf(Type component, bool texts = true)
    {
        ArgumentNullException.ThrowIfNull(component);
        return [.. component.GetMembers(Public).Where(m => IsOwn(m) && TypeOf(m) is { } type && IsShown(type) && (texts || type != typeof(string))).Select(m => m.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>The methods a button can call: public, without parameters and result, and not the engine's own calls (Update and the like).</summary>
    public static IReadOnlyList<string> MethodsOf(Type component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return [.. component.GetMethods(Public).Where(IsCallable).Select(m => m.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>Splits "Player.Health" into the component's type name and the name of the value or method.</summary>
    public static (string Component, string Member) Split(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var dot = path.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? ("", path) : (path[..dot], path[(dot + 1)..]);
    }

    /// <summary>Finds what a link reads; null when the object has no such component or it no such value.</summary>
    internal static (Func<object?> Read, Action<object?>? Write)? Reader(GameObject from, string path)
    {
        var (type, member) = Split(path);
        foreach (var component in from.GetComponents<Component>().Where(c => c.GetType().Name == type))
        {
            var found = component.GetType().GetMember(member, Public).FirstOrDefault(m => IsOwn(m) && TypeOf(m) is { } t && IsShown(t));
            switch (found)
            {
                case PropertyInfo property:
                    return (() => property.GetValue(component), property.SetMethod is { IsPublic: true } ? value => property.SetValue(component, As(value, property.PropertyType)) : null);
                case FieldInfo field:
                    return (() => field.GetValue(component), field.IsInitOnly ? null : value => field.SetValue(component, As(value, field.FieldType)));
            }

            if (component is IGivesValues gives && member.Length > 0)
            {
                return (() => gives.Give(member), null);
            }
        }

        return null;
    }

    /// <summary>What the player set, as the property has it: a slider's 3 for a whole number.</summary>
    private static object? As(object? value, Type type) =>
        value is null || type.IsInstanceOfType(value) ? value : type.IsEnum ? Enum.Parse(type, value.ToString()!, ignoreCase: true) : Convert.ChangeType(value, type, CultureInfo.InvariantCulture);

    internal static Action? Method(GameObject target, string path)
    {
        var (type, name) = Split(path);
        foreach (var component in target.GetComponents<Component>().Where(c => c.GetType().Name == type))
        {
            if (component.GetType().GetMethod(name, Public, []) is { } method && IsCallable(method))
            {
                return method.CreateDelegate<Action>(component);
            }
        }

        return null;
    }

    /// <summary>A value as a text shows it: a number with two digits after the point at most.</summary>
    internal static string Text(object? value) => value switch
    {
        null => "",
        float or double or decimal => ((IFormattable)value).ToString("0.##", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    private static bool IsOwn(MemberInfo member) => member.DeclaringType != typeof(Component) && member.DeclaringType != typeof(object);

    private static Type? TypeOf(MemberInfo member) => member switch
    {
        PropertyInfo { CanRead: true, GetMethod.IsPublic: true } p when p.GetIndexParameters().Length == 0 => p.PropertyType,
        FieldInfo f => f.FieldType,
        _ => null,
    };

    private static bool IsShown(Type type) => type.IsEnum || type == typeof(string) || type == typeof(bool) || type == typeof(int) || type == typeof(long) || type == typeof(float) || type == typeof(double);

    private static bool IsCallable(MethodInfo method) =>
        method is { IsSpecialName: false, IsGenericMethod: false } && method.ReturnType == typeof(void) && method.GetParameters().Length == 0
        && IsOwn(method) && method.GetBaseDefinition().DeclaringType != typeof(Component);
}

/// <summary>The values of a document's links while it runs: read once a frame, and passed on when they changed.</summary>
internal sealed class UIValueFeed(UIDocument document, Action<string> warn)
{
    private readonly List<(Signal<object?> Shown, Func<object?> Read, GameObject From)> _values = [];

    public void Connect()
    {
        foreach (var link in document.Values.Where(l => l.Name.Length > 0 && l.From is not null))
        {
            if (UILinks.Reader(link.From!, link.Value) is not { } source)
            {
                warn($"The UI of '{document.GameObject.Name}' shows '{link.Name}' from '{link.From!.Name}', which has no '{link.Value}'.");
                continue;
            }

            var shown = Signal.Create(source.Read());
            _values.Add((shown, source.Read, link.From!));
            document.Data.SetLinked(link.Name, shown, source.Write);
        }
    }

    public void Read()
    {
        foreach (var (shown, read, from) in _values)
        {
            if (!from.IsDestroyed && read() is var value && !Equals(value, shown.Peek()))
            {
                shown.Value = value;
            }
        }
    }
}
