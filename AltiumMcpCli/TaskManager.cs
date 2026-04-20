namespace AltiumMcpCli;

/// <summary>
/// Manages the list of background tool-call tasks for the REPL session.
/// </summary>
public sealed class TaskManager
{
    private readonly List<BackgroundTask> _tasks = [];
    private int _nextId = 1;

    public IReadOnlyList<BackgroundTask> Tasks => _tasks;

    /// <summary>Fires off a tool call in the background and registers it.</summary>
    public BackgroundTask Start(McpClient client, ToolInfo tool, Dictionary<string, string> rawArgs)
    {
        var id = _nextId++;
        var argsSummary = string.Join(" ", rawArgs.Select(kv => $"--{kv.Key} {kv.Value}"));
        var cts = new CancellationTokenSource();
        var task = client.CallToolAsync(tool.Name, rawArgs, cts.Token);
        var bg = new BackgroundTask(id, tool.Name, argsSummary, task, cts);
        _tasks.Add(bg);
        return bg;
    }

    public BackgroundTask? Get(int id) => _tasks.FirstOrDefault(t => t.Id == id);
}
