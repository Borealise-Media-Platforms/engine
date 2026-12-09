// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

namespace Borealise.Engine.InputActions;

/// <summary>
/// Turns the discovered sources (<see cref="InputProcessorRegistry"/>) into actions once a frame (<see cref="Update"/>):
/// each enabled, present source feeds its bound controls, the sums are shaped per action, the active contexts decide
/// what gets through, and the source used this frame becomes the <see cref="CurrentMethod"/>. Gameplay holds the
/// <see cref="InputAction"/>s it added and reads them; it never asks for a key.
/// </summary>
public sealed class InputManager : IDisposable
{
    private const string FromConfiguration = "configuration";
    private readonly Dictionary<string, InputAction> _actions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<InputBinding>> _defaults = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<InputBinding>> _bySource = new(StringComparer.Ordinal);
    private readonly List<InputProblem> _problems;
    private readonly InputFrame _frame;

    public InputManager(InputProcessorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        Processors = registry.Processors;
        _problems = [.. registry.Problems];
        _frame = new InputFrame(_actions, _bySource);
        Apply(Configuration);
    }

    /// <summary>The sources, highest priority first.</summary>
    public IReadOnlyList<InputProcessor> Processors { get; }

    /// <summary>What discovery and the last configuration could not use.</summary>
    public IReadOnlyList<InputProblem> Problems => _problems;

    public InputContexts Contexts { get; } = new();

    /// <summary>The source used last (null until any input); changes only on meaningful input, not on a device being there.</summary>
    public string? CurrentMethod { get; private set; }

    /// <summary>The source used before <see cref="CurrentMethod"/>.</summary>
    public string? LastMethod { get; private set; }

    public event Action<string>? MethodChanged;

    /// <summary>The configuration in force, to save (bindings the player changed, sources turned on or off).</summary>
    public InputConfiguration Configuration { get; private set; } = new();

    public IEnumerable<InputBinding> Bindings => _bySource.Values.SelectMany(b => b);

    /// <summary>Adds an action with its default bindings (their <see cref="InputBinding.Action"/> is set to <paramref name="id"/>).</summary>
    public InputAction Add(string id, InputActionKind kind, params InputBinding[] defaults)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(defaults);
        if (_actions.ContainsKey(id))
        {
            throw new InvalidOperationException($"Input action '{id}' is already added.");
        }

        var action = _actions[id] = new InputAction(id, kind);
        _defaults[id] = [.. defaults.Select(b => b with { Action = id })];
        Apply(Configuration);
        return action;
    }

    public InputProcessor? Processor(string id) => Processors.FirstOrDefault(p => p.Id == id);

    /// <summary>
    /// Uses a configuration: its bindings replace an action's defaults; those naming no known action, source or control
    /// (or a bad component or scale) are dropped and reported, as is a control driving two actions. A required source
    /// cannot be turned off, and an unsupported one cannot be turned on.
    /// </summary>
    public void Apply(InputConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _problems.RemoveAll(p => p.Source == FromConfiguration);
        var valid = configuration.Bindings.Where(Fits).ToList();
        foreach (var bad in configuration.Bindings.Except(valid))
        {
            _problems.Add(new InputProblem(FromConfiguration, $"Binding {bad.Processor}:{bad.Control} for '{bad.Action}' does not fit; left out."));
        }

        foreach (var clash in valid.GroupBy(b => (b.Processor, b.Control)).Where(g => g.Select(b => b.Action).Distinct().Count() > 1))
        {
            _problems.Add(new InputProblem(FromConfiguration, $"{clash.Key.Processor}:{clash.Key.Control} drives {string.Join(", ", clash.Select(b => b.Action).Distinct())}."));
        }

        Configuration = new InputConfiguration { Bindings = valid, Processors = new(configuration.Processors) };
        var rebound = valid.Select(b => b.Action).ToHashSet();
        _bySource.Clear();
        foreach (var binding in _defaults.Where(d => !rebound.Contains(d.Key)).SelectMany(d => d.Value).Concat(valid))
        {
            if (!_bySource.TryGetValue(binding.Processor, out var list))
            {
                _bySource[binding.Processor] = list = [];
            }

            list.Add(binding);
        }

        foreach (var processor in Processors)
        {
            var wanted = configuration.Processors.TryGetValue(processor.Id, out var on) ? on : processor.EnabledByDefault;
            processor.Enabled = processor.Supported && (wanted || processor.Required);
        }
    }

    /// <summary>Back to every action's default bindings and every source's default state.</summary>
    public void ResetToDefaults() => Apply(new InputConfiguration());

    /// <summary>Releases every action: nothing held counts until let go (focus lost, a scene change).</summary>
    public void Reset()
    {
        foreach (var action in _actions.Values)
        {
            action.Reset();
        }
    }

    /// <summary>One frame: sources feed, actions are shaped and filtered by context, the current method follows real input.</summary>
    public void Update(InputState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        foreach (var processor in Processors)
        {
            processor.BeginFrame();
            if (processor.Enabled && processor.Present)
            {
                processor.Process(state, _frame);
            }
        }

        foreach (var action in _actions.Values)
        {
            action.Publish(Contexts.Allows(action.Id));
        }

        if (Processors.FirstOrDefault(p => p.ReceivedInput) is { } used && used.Id != CurrentMethod)
        {
            (LastMethod, CurrentMethod) = (CurrentMethod, used.Id);
            MethodChanged?.Invoke(used.Id);
        }
    }

    public void Dispose()
    {
        foreach (var processor in Processors)
        {
            processor.Dispose();
        }
    }

    private bool Fits(InputBinding b) => _actions.ContainsKey(b.Action) && Processor(b.Processor) is { } p && p.Accepts(b.Control)
        && b.Component is 0 or 1 && float.IsFinite(b.Scale);
}
