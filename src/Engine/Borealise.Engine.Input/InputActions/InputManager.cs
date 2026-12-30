// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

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
    private const string FromProject = "project";
    private readonly Dictionary<string, InputAction> _actions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<InputBinding>> _defaults = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<InputBinding>> _bySource = new(StringComparer.Ordinal);
    private readonly List<InputProblem> _problems;
    private readonly InputFrame _frame;
    private readonly HashSet<string> _declared = new(StringComparer.Ordinal);
    private readonly List<InputPlayer> _players = [];
    private InputConfiguration _wanted = new(); // as given, with bindings of actions that are not added yet
    private InputListening? _listening;
    private InputState? _state;

    internal InputState? State => _state;


    public InputManager(InputProcessorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        Processors = registry.Processors;
        _problems = [.. registry.Problems];
        _frame = new InputFrame(_actions, _bySource);
        Use(_wanted);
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

    /// <summary>
    /// What to keep of the player's choices: <see cref="Configuration"/> and also what was asked for actions that are not added now.
    /// The engine's hosts keep it by themselves and give it back at the next start.
    /// </summary>
    public InputConfiguration ToSave => new() { Bindings = [.. _wanted.Bindings], Processors = new(_wanted.Processors) };

    /// <summary>The player's choices changed (<see cref="Rebind"/>, <see cref="ResetToDefaults()"/>, <see cref="Apply"/>).</summary>
    public event Action? Changed;

    /// <summary>Every action, the project's and those added by code.</summary>
    public IReadOnlyCollection<InputAction> Actions => _actions.Values;

    /// <summary>An action by its name.</summary>
    /// <exception cref="KeyNotFoundException">There is no such action.</exception>
    public InputAction this[string id] => _actions.TryGetValue(id, out var action) ? action
        : throw new KeyNotFoundException($"There is no input action '{id}'. {(_actions.Count == 0 ? "The project has none: open Input in the editor." : $"There are: {string.Join(", ", _actions.Keys.Order(StringComparer.Ordinal))}.")}");

    /// <summary>The action, or null when there is none of that name.</summary>
    public InputAction? Find(string id) => _actions.GetValueOrDefault(id);

    /// <summary>A player of several at one computer, 0 for the first; made when it is asked for the first time.</summary>
    public InputPlayer Player(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        while (_players.Count <= index)
        {
            _players.Add(new InputPlayer(this, _players.Count));
        }

        return _players[index];
    }

    public IEnumerable<InputBinding> Bindings => _bySource.Values.SelectMany(b => b);

    /// <summary>
    /// The project's actions, made in the editor. Again while the game runs, it changes the default controls and kinds of those that are
    /// there and adds new ones; the objects the game holds stay the same.
    /// </summary>
    public void Declare(IEnumerable<InputActionDefinition> actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        foreach (var definition in actions)
        {
            if (!_actions.TryGetValue(definition.Name, out var action))
            {
                _actions[definition.Name] = action = new InputAction(definition.Name, definition.Kind);
            }

            action.Become(definition.Kind);
            foreach (var player in _players)
            {
                player.Actions.FirstOrDefault(a => a.Id == definition.Name)?.Become(definition.Kind);
            }

            _declared.Add(definition.Name);
            _defaults[definition.Name] = [.. definition.Defaults];
        }

        Use(_wanted);
    }

    /// <summary>
    /// Adds an action with its default bindings (their <see cref="InputBinding.Action"/> is set to <paramref name="id"/>). One the project
    /// has already is returned as it is there, with the project's controls.
    /// </summary>
    public InputAction Add(string id, InputActionKind kind, params InputBinding[] defaults)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(defaults);
        if (_declared.Contains(id) && _actions[id].Kind == kind)
        {
            return _actions[id];
        }

        if (_actions.ContainsKey(id))
        {
            throw new InvalidOperationException($"Input action '{id}' is already added.");
        }

        var action = _actions[id] = new InputAction(id, kind);
        _defaults[id] = [.. defaults.Select(b => b with { Action = id })];
        Use(_wanted);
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
        Use(configuration);
        Changed?.Invoke();
    }

    private void Use(InputConfiguration configuration)
    {
        _wanted = configuration;
        _problems.RemoveAll(p => p.Source == FromConfiguration);
        _problems.RemoveAll(p => p.Source == FromProject);
        foreach (var bad in _defaults.Where(d => _declared.Contains(d.Key)).SelectMany(d => d.Value).Where(b => !Fits(b)))
        {
            _problems.Add(new InputProblem(FromProject, $"There is no {bad.Processor}/{bad.Control} for '{bad.Action}'."));
        }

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

    /// <summary>The player chose controls of their own for this action, so its default ones do not count.</summary>
    public bool IsRebound(string action) => Configuration.Bindings.Exists(b => b.Action == action);

    /// <summary>One action back to its default bindings.</summary>
    public void ResetToDefaults(string action) => Apply(new InputConfiguration { Bindings = [.. _wanted.Bindings.Where(b => b.Action != action)], Processors = new(_wanted.Processors) });

    /// <summary>The bindings an action has now, the player's or the defaults, for a rebinding screen.</summary>
    public IReadOnlyList<InputBinding> BindingsOf(string action) =>
        _wanted.Bindings.Exists(b => b.Action == action && Fits(b)) ? [.. Configuration.Bindings.Where(b => b.Action == action)] : _defaults.TryGetValue(action, out var defaults) ? [.. defaults] : [];

    /// <summary>Puts <paramref name="binding"/> in the place of <paramref name="old"/>, one of <see cref="BindingsOf"/>; the action's others stay.</summary>
    /// <exception cref="ArgumentException">The old one is not there, or the new one does not fit.</exception>
    public void Rebind(InputBinding old, InputBinding binding)
    {
        ArgumentNullException.ThrowIfNull(old);
        ArgumentNullException.ThrowIfNull(binding);
        var bindings = BindingsOf(old.Action).ToList();
        var at = bindings.IndexOf(old);
        if (at < 0 || binding.Action != old.Action || !Fits(binding))
        {
            throw new ArgumentException(at < 0 ? $"'{old.Action}' has no binding {old.Processor}/{old.Control}." : $"{binding.Processor}/{binding.Control} does not fit '{old.Action}'.", nameof(binding));
        }

        bindings[at] = binding;
        Apply(new InputConfiguration { Bindings = [.. _wanted.Bindings.Where(b => b.Action != old.Action), .. bindings], Processors = new(_wanted.Processors) });
        Reset(); // the key is still held: it is no press of the action it has just got
    }

    /// <summary>
    /// Waits for the player to press what <paramref name="binding"/> is to be from now on, and changes it. <paramref name="done"/> gets the
    /// new one, or null when it was cancelled. A key's place takes keys and mouse buttons, a gamepad's only the gamepad.
    /// </summary>
    public InputListening Listen(InputBinding binding, Action<InputBinding?>? done = null, bool anyDevice = false)
    {
        ArgumentNullException.ThrowIfNull(binding);
        _listening?.Cancel();
        return _listening = new InputListening(this, binding, done, anyDevice);
    }

    internal void Release(InputListening listening)
    {
        if (_listening == listening)
        {
            _listening = null;
            _state?.EndRebinding();
        }
    }

    /// <summary>The other actions that use the same control, for a warning.</summary>
    public IReadOnlyList<string> AlsoUsedBy(InputBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return [.. Bindings.Where(b => b.Action != binding.Action && b.Processor == binding.Processor && b.Control == binding.Control).Select(b => b.Action).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>A binding's control as the player knows it: "Space", "Left Shift", "A".</summary>
    public string NameOf(InputBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return Processor(binding.Processor)?.NameOf(binding.Control) ?? binding.Control;
    }

    /// <summary>
    /// What to press for an action, for a hint on the screen: "Space", "A", "W A S D". For the device used last unless one is given;
    /// "" when the action has nothing on it.
    /// </summary>
    public string Hint(string action, InputDevice? device = null)
    {
        var kind = this[action].Kind;
        var wanted = device ?? _state?.LastDevice ?? InputDevice.KeyboardAndMouse;
        var bindings = BindingsOf(action).Where(b => InputControls.DeviceOf(b.Processor) == wanted).ToList();
        var whole = bindings.FindIndex(b => b.PartOf(kind) == InputPart.Whole);
        return whole == 0 ? NameOf(bindings[0])
            : string.Join(' ', bindings.Where(b => b.PartOf(kind) != InputPart.Whole).DistinctBy(b => b.PartOf(kind)).OrderBy(b => b.PartOf(kind)).Select(NameOf));
    }

    internal InputFrame FrameFor(Dictionary<string, InputAction> actions, InputPlayer player) => new(actions, _bySource) { Player = player };

    private IEnumerable<InputAction> All => _players.Count == 0 ? _actions.Values : _actions.Values.Concat(_players.SelectMany(p => p.Actions));

    /// <summary>The scene calls it before a physics step's scripts: "pressed" is since the last step then.</summary>
    public void BeginStep()
    {
        foreach (var action in All)
        {
            action.BeginStep();
        }
    }

    public void EndStep()
    {
        foreach (var action in All)
        {
            action.EndStep();
        }
    }

    /// <summary>The next step is not to see what was pressed until now (<see cref="InputState.ForgetForSteps"/>).</summary>
    public void ForgetForSteps()
    {
        foreach (var action in All)
        {
            action.ForgetForSteps();
        }
    }

    /// <summary>Releases every action: nothing held counts until let go (focus lost, a scene change).</summary>
    public void Reset()
    {
        foreach (var action in All)
        {
            action.Reset();
        }
    }

    /// <summary>One frame: sources feed, actions are shaped and filtered by context, the current method follows real input.</summary>
    public void Update(InputState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _state = state;
        _listening?.Update(state);
        foreach (var processor in Processors)
        {
            processor.BeginFrame();
            if (processor.Enabled && processor.Present)
            {
                processor.Process(state, _frame);
                foreach (var player in _players)
                {
                    if (player.UsesKeyboard || processor is GamepadInputProcessor)
                    {
                        processor.Process(state, player.Frame);
                    }
                }
            }
        }

        foreach (var action in All)
        {
            if (state.Rebinding)
            {
                action.Reset(); // what is held meanwhile is no press afterwards
            }
            else
            {
                action.Publish(Contexts.Allows(action.Id));
            }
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
