using System.Text.Json;
using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Reactivity;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace {{Identifier}};

/// <summary>
/// The interface. V.Column and V.Row stack things; whatever reads a Signal inside <c>() =></c> follows it, so nothing here
/// refreshes by hand. The window draws only when something changes.
/// </summary>
public sealed class App : Component
{
    private const string Everything = "All tasks", Starred = "Starred", Done = "Done";

    private static readonly FileKind Kind = new("Task lists", "json");

    private readonly Signal<string> _view = Signal.Create(Everything), _search = Signal.Create(""), _new = Signal.Create("");
    private readonly Signal<bool> _narrow = Signal.Create(false);
    private Tasks _tasks = null!;
    private Look _look = null!;
    private UIContext _ui = null!;
    private readonly Signal<float> _barWidth = Signal.Create(0f);
    private TextField? _field;
    private UIElement? _bar;

    public override void Start()
    {
        (_tasks, _look) = (new Tasks(), new Look());
        _ui = UI.CreateContext().UseDesign();
        Measure();
        _ui.Mount(() =>
        {
            var root = V.Keyed(() => _narrow.Value, narrow => narrow ? Phone() : Desktop()).Fill().Background(t => t.Void);
            root.Effect(_look.Apply);
            return root;
        });
        Application.FilesDropped += Dropped;
    }

    public override void OnDestroy() => Application.FilesDropped -= Dropped;

    public override void Update()
    {
        Measure();
        if (!Input.GetKey(Key.ControlLeft) && !Input.GetKey(Key.ControlRight))
        {
            return;
        }

        if (Input.GetKeyDown(Key.N))
        {
            _ui.SetFocus(_field);
        }
        else if (Input.GetKeyDown(Key.Z) && _tasks.Restore())
        {
            Toasts.Show(_ui, "It is back.", ToastKind.Success);
        }
    }

    /// <summary>A phone, or a window made that thin, has its lists on top instead of at the side.</summary>
    private void Measure()
    {
        _narrow.Value = _ui.Size.X is > 0f and < 720f;
        _barWidth.Value = _bar?.Bounds.Width ?? 0f;
    }

    private UIElement Desktop() => V.Row(
        V.Column(
            V.Row(V.Icon(Icons.ListTodo).FontSize(22).Foreground(t => t.Accent), V.Heading("{{Name}}")).Gap(10).Padding(8, 4, 8, 14),
            Choice(Everything, Icons.Inbox), Choice(Starred, Icons.Star), Choice(Done, Icons.CircleCheck),
            V.Label("Lists").Padding(12, 16, 0, 4),
            V.Column([.. Tasks.Lists.Select(l => Choice(l, Icons.Hash))]).Gap(2).FillWidth(),
            V.Spacer(), Tools()).Gap(2).Padding(12).Width(232).FillHeight().Background(t => t.Surface),
        Page(28)).AlignItems(Align.Stretch).Fill();

    private UIElement Phone() => V.Column(
        V.Row(V.Heading("{{Name}}"), V.Spacer(), Tools()).FillWidth().Padding(16, 10, 8, 0),
        V.HorizontalScroll([Choice(Everything, Icons.Inbox), Choice(Starred, Icons.Star), Choice(Done, Icons.CircleCheck), .. Tasks.Lists.Select(l => Choice(l, Icons.Hash))]).FillWidth().Height(56).Padding(12, 6),
        Page(16)).Fill();

    private UIElement Tools() => V.Row(
        V.IconButton(Icons.Palette, "Look", ChooseLook),
        FileDialog.Available ? V.IconButton(Icons.FolderOpen, "Add tasks from a file", Open) : null,
        FileDialog.Available ? V.IconButton(Icons.Download, "Write the tasks to a file", Write) : null).Gap(4);

    /// <summary>One way to look at the tasks, with how many are open.</summary>
    private UIElement Choice(string view, string icon)
    {
        bool Chosen() => _view.Value == view;
        return V.Row(
                V.Icon(icon).FontSize(17).Foreground(t => Chosen() ? t.Accent : t.TextMuted),
                V.Text(view).Foreground(t => Chosen() ? t.Text : t.TextMuted),
                V.Spacer(),
                V.Caption("").Text(() => Count(view) is > 0 and var n ? $"{n}" : "").Foreground(t => t.TextFaint))
            .Gap(10).Padding(12, 0).Height(40).Radius(9).HitTest(true).Focusable()
            .Background(t => Chosen() ? t.AccentSoft : new Color(0f, 0f, 0f, 0f)).HoverBackground(t => t.SurfaceHover)
            .OnClick(() => _view.Value = view).Named(view);
    }

    private UIElement Page(float space) => V.Column(
        V.Row(V.Title("").Text(() => _view.Value), V.Spacer(), V.Muted("").Text(Words)).FillWidth(),
        Progress(),
        V.Row(
            _field = V.TextField(_new, "What needs doing?", Add, Tasks.LongestTitle).Grow().Named("New task"),
            V.Button("Add", onClick: () => Add(_new.Value), icon: Icons.Plus).Enabled(() => _new.Value.Trim().Length > 0)).Gap(10).FillWidth(),
        V.TextField(_search, "Search").FillWidth().Named("Search"),
        V.Scroll(
            V.Show(() => Shown().Count == 0, () => V.EmptyState(Icons.Inbox, "Nothing here", "Write a task above and press Enter.").Appear(new Vector2(0, 12)).FillWidth()),
            V.For(Shown, t => t.Id, Row).Gap(8).FillWidth()).Grow().FillWidth())
        .Gap(14).Padding(space).Grow().MinWidth(0);

    /// <summary>The bar glides to how much of this view is done.</summary>
    private UIElement Progress()
    {
        var fill = new UIElement().Height(6).FillWidth().Radius(3).Background(t => t.Accent);
        _bar = V.Row(fill).Height(6).FillWidth().Radius(3).Background(t => t.SurfaceHover).Clip();
        _bar.Effect(() =>
        {
            var of = Of(_view.Value);
            var part = of.Count == 0 ? 0f : of.Count(t => t.Done) / (float)of.Count;
            fill.AnimateTranslate(new Vector2((part - 1f) * _barWidth.Value, 0f), Motion.Spring(140f));
        });
        return _bar;
    }

    private UIElement Row(IReadable<TaskItem> task, IReadable<int> index)
    {
        var id = task.Peek().Id;
        UIElement row = null!;
        row = V.Row(
                V.Checkbox(() => task.Value.Done, done => _tasks.Change(id, t => t with { Done = done })),
                V.Text(() => task.Value.Title).Wrap().Foreground(t => task.Value.Done ? t.TextFaint : t.Text).Grow().MinWidth(0).HitTest(true).OnClick(() => Edit(task.Peek())),
                V.Caption("").Text(() => _view.Value == task.Value.List ? "" : task.Value.List).Foreground(t => t.TextFaint),
                V.IconButton(Icons.Star, "Star", () => _tasks.Change(id, t => t with { Starred = !t.Starred })).Foreground(t => task.Value.Starred ? t.Warning : t.TextFaint),
                V.IconButton(Icons.Trash2, "Remove", () => Remove(row, id)))
            .Gap(10).Padding(14, 8, 8, 8).FillWidth().Radius(12).Background(t => t.Surface).Border(t => t.Line).HoverBackground(t => t.SurfaceHover);
        return row.Appear(new Vector2(0, 10), delay: Math.Min(index.Peek(), 8) * 0.03f, seconds: 0.3f);
    }

    /// <summary>It slides away first, and is removed when it is gone.</summary>
    private void Remove(UIElement row, int id)
    {
        row.Interactive = false;
        row.AnimateOpacity(0f, Motion.Tween(0.16f)).AnimateTranslate(new Vector2(40, 0), Motion.Tween(0.16f)).After(0.16f, () =>
        {
            _tasks.Remove(id);
            Toasts.Show(_ui, "Removed. Ctrl+Z brings it back.");
        });
    }

    private void Add(string title)
    {
        _tasks.Add(title, _view.Value, starred: _view.Value == Starred);
        _new.Value = "";
        if (_view.Value == Done)
        {
            _view.Value = Everything; // a new task is not done: go where it is seen
        }
    }

    private void Edit(TaskItem task)
    {
        var title = Signal.Create(task.Title);
        Dialog dialog = null!;
        void Keep()
        {
            _tasks.Rename(task.Id, title.Value);
            dialog.Close();
        }

        dialog = Dialog.Open(_ui, "Change the task", V.TextField(title, "What needs doing?", _ => Keep(), Tasks.LongestTitle).FillWidth(), true,
            V.Button("Cancel", ButtonVariant.Quiet, () => dialog.Close()), V.Button("Keep", onClick: Keep));
    }

    private void ChooseLook()
    {
        Dialog dialog = null!;
        dialog = Dialog.Open(_ui, "Look", V.Column(
                V.Switch(_look.Light, "Light theme"),
                V.FormField("Colour", V.Dropdown(_look.Color, Look.Colors.Select(c => c.Name)))).Gap(16).FillWidth(), true,
            V.Button("Done", onClick: () => dialog.Close()));
    }

    private async void Open()
    {
        if (await FileDialog.OpenAsync("Add tasks from a file", Kind) is { } path)
        {
            Read(path);
        }
    }

    private async void Write()
    {
        if (await FileDialog.SaveAsync("Write the tasks to a file", "tasks.json", Kind) is not { } path)
        {
            return;
        }

        try
        {
            File.WriteAllText(path, _tasks.ToJson());
            Toasts.Show(_ui, $"Written to {Path.GetFileName(path)}.", ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toasts.Show(_ui, ex.Message, ToastKind.Error);
        }
    }

    private void Dropped(IReadOnlyList<string> paths)
    {
        foreach (var path in paths)
        {
            Read(path);
        }
    }

    private void Read(string path)
    {
        try
        {
            Toasts.Show(_ui, $"Added {_tasks.AddJson(File.ReadAllText(path))} tasks from {Path.GetFileName(path)}.", ToastKind.Success);
        }
        catch (JsonException)
        {
            Toasts.Show(_ui, $"{Path.GetFileName(path)} is no task list.", ToastKind.Error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toasts.Show(_ui, ex.Message, ToastKind.Error);
        }
    }

    private List<TaskItem> Of(string view) => [.. _tasks.All.Value.Where(t => view switch
    {
        Everything => true,
        Starred => t.Starred,
        Done => t.Done,
        _ => t.List == view,
    })];

    private int Count(string view) => view == Done ? Of(view).Count : Of(view).Count(t => !t.Done);

    /// <summary>Open tasks first.</summary>
    private List<TaskItem> Shown() => [.. Of(_view.Value).Where(t => t.Title.Contains(_search.Value.Trim(), StringComparison.CurrentCultureIgnoreCase)).OrderBy(t => t.Done)];

    private string Words() => Of(_view.Value) is { Count: > 0 } of ? $"{of.Count(t => t.Done)} of {of.Count} done" : "";
}
