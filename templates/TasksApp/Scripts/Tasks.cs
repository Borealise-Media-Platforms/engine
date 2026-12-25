using System.Text.Json;
using Borealise.Engine;
using Borealise.Engine.Reactivity;

namespace {{Identifier}};

/// <summary>One thing to do. It never changes: a changed copy takes its place (<c>task with { Done = true }</c>).</summary>
public sealed record TaskItem
{
    public int Id { get; init; }

    public string Title { get; init; } = "";

    public string List { get; init; } = "";

    public bool Done { get; init; }

    public bool Starred { get; init; }
}

/// <summary>All tasks and what can be done with them. No interface here: it follows <see cref="All"/>, and each change is saved.</summary>
public sealed class Tasks
{
    public const int LongestTitle = 200;

    public static readonly string[] Lists = ["Home", "Work", "Ideas"];

    private readonly Stack<TaskItem> _removed = [];

    public Signal<IReadOnlyList<TaskItem>> All { get; } = Signal.Create<IReadOnlyList<TaskItem>>(Save.Get("tasks", First()));

    public void Add(string title, string list, bool starred = false)
    {
        title = Clean(title);
        if (title.Length > 0)
        {
            Set([new TaskItem { Id = NextId(All.Peek()), Title = title, List = Lists.Contains(list) ? list : Lists[0], Starred = starred }, .. All.Peek()]);
        }
    }

    public void Change(int id, Func<TaskItem, TaskItem> change) => Set([.. All.Peek().Select(t => t.Id == id ? change(t) : t)]);

    public void Rename(int id, string title)
    {
        if (Clean(title) is { Length: > 0 } clean)
        {
            Change(id, t => t with { Title = clean });
        }
    }

    public void Remove(int id)
    {
        if (All.Peek().FirstOrDefault(t => t.Id == id) is { } task)
        {
            _removed.Push(task);
            Set([.. All.Peek().Where(t => t.Id != id)]);
        }
    }

    /// <summary>Brings back what was removed last; false when nothing was.</summary>
    public bool Restore()
    {
        if (!_removed.TryPop(out var task))
        {
            return false;
        }

        Set([task with { Id = NextId(All.Peek()) }, .. All.Peek()]);
        return true;
    }

    public string ToJson() => JsonSerializer.Serialize(All.Peek(), new JsonSerializerOptions { WriteIndented = true });

    /// <summary>Adds the tasks of a file to these; returns how many. It is somebody's file, so nothing in it is taken for granted.</summary>
    /// <exception cref="JsonException">No list of tasks.</exception>
    public int AddJson(string json)
    {
        var next = NextId(All.Peek());
        var read = (JsonSerializer.Deserialize<List<TaskItem?>>(json) ?? []).OfType<TaskItem>()
            .Select(t => t with { Title = Clean(t.Title), List = Lists.Contains(t.List) ? t.List : Lists[0] })
            .Where(t => t.Title.Length > 0).Select(t => t with { Id = next++ }).ToList();
        Set([.. read, .. All.Peek()]);
        return read.Count;
    }

    private void Set(IReadOnlyList<TaskItem> tasks)
    {
        All.Value = tasks;
        Save.Set("tasks", tasks.ToList());
    }

    private static string Clean(string? title)
    {
        var line = (title ?? "").ReplaceLineEndings(" ").Trim();
        return line.Length > LongestTitle ? line[..LongestTitle] : line;
    }

    private static int NextId(IReadOnlyList<TaskItem> tasks) => tasks.Count == 0 ? 1 : tasks.Max(t => t.Id) + 1;

    private static List<TaskItem> First() =>
    [
        new() { Id = 1, Title = "Write the first task of your own", List = "Home", Starred = true },
        new() { Id = 2, Title = "Try the light theme", List = "Home" },
        new() { Id = 3, Title = "Change this app: its code is in Scripts", List = "Ideas" },
        new() { Id = 4, Title = "Open {{Name}}", List = "Home", Done = true },
    ];
}
