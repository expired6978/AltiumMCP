using AltiumMcpCli;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Spectre.Console;
using System.Diagnostics;

// ─── Args ─────────────────────────────────────────────────────────────────────

string host = "localhost";
int port = 3010;

for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--host" && i + 1 < args.Length) host = args[++i];
    if (args[i] == "--port" && i + 1 < args.Length && int.TryParse(args[i + 1], out int p)) { port = p; i++; }
    if (args[i] == "--help" || args[i] == "-h") { PrintUsage(); return 0; }
}

// ─── Connect ──────────────────────────────────────────────────────────────────

using var client = new McpClient(host, port);
List<ToolInfo> tools;

AnsiConsole.MarkupLine($"[grey]Connecting to[/] [cyan]http://{host}:{port}/mcp[/][grey]...[/]");
try
{
    await client.InitializeAsync();
    tools = await client.ListToolsAsync();
    McpToolRegistry.Load(tools);
}
catch (HttpRequestException ex)
{
    AnsiConsole.MarkupLine($"[red]Connection failed:[/] {ex.Message}");
    AnsiConsole.MarkupLine("[grey]Make sure Altium Designer is running and AltiumMcpRun has been executed.[/]");
    return 1;
}
catch (McpException ex)
{
    AnsiConsole.MarkupLine($"[red]MCP error ({ex.Code}):[/] {ex.Message}");
    return 1;
}

AnsiConsole.MarkupLine($"[green]Connected.[/] [grey]{tools.Count} tools available.[/]");
AnsiConsole.MarkupLine("[grey]Type [/][white]help[/][grey] to list tools · [/][white]<tool>[/][grey] [/][yellow]--arg value[/][grey] to run · [/][white]<tool> &[/][grey] to run async · [/][white]tasks[/][grey] to monitor · suggestions appear as you type · [/][white]Tab[/][grey] to accept · [/][white]quit[/][grey] to exit[/]");
Console.WriteLine();

// ─── REPL ─────────────────────────────────────────────────────────────────────

var completer = new CliCompleter(tools);
var taskManager = new TaskManager();

while (true)
{
    // Print completion notices for any background tasks that finished since last prompt
    NotifyCompletedTasks(taskManager);

    string? line = completer.ReadLine("[cyan]altium>[/] ".Replace("[cyan]", "\x1b[36m").Replace("[/]", "\x1b[0m"));
    if (line == null) break;

    line = line.Trim();
    if (string.IsNullOrEmpty(line)) continue;

    // Detect trailing & → run the command as a background task
    bool runAsync = line.EndsWith("&");
    if (runAsync) line = line.TrimEnd('&').TrimEnd();
    if (string.IsNullOrEmpty(line)) continue;

    // Parse the line into command + args
    var (command, rawArgs) = ParseLine(line);

    if (command == "quit" || command == "exit" || command == "q")
        break;

    if (command == "help" || command == "?")
    {
        HandleHelp(tools, rawArgs.TryGetValue("filter", out var f) ? f : (rawArgs.Count > 0 ? rawArgs.First().Value : null));
        continue;
    }

    if (command == "list")
    {
        string? filter = rawArgs.TryGetValue("filter", out var lf) ? lf :
                         (rawArgs.Count > 0 ? rawArgs.First().Value : null);
        HandleList(tools, filter);
        continue;
    }

    if (command == "tasks")
    {
        HandleTasks(taskManager);
        continue;
    }

    if (command == "task")
    {
        var parts = SplitArgs(line); // ["task", sub-command-or-id, ...]
        if (parts.Count >= 3 && parts[1].Equals("cancel", StringComparison.OrdinalIgnoreCase))
            HandleTaskCancel(taskManager, parts[2]);
        else if (parts.Count >= 2)
            HandleTaskView(taskManager, parts[1]);
        else
            AnsiConsole.MarkupLine("[grey]Usage: [white]task <id>[/]  |  [white]task cancel <id>[/][/]");
        continue;
    }

    // Look up tool
    var tool = tools.FirstOrDefault(t => string.Equals(t.Name, command, StringComparison.OrdinalIgnoreCase));
    if (tool == null)
    {
        AnsiConsole.MarkupLine($"[red]Unknown command:[/] {command}  (type [white]help[/] or use Tab)");
        continue;
    }

    // --help for a specific tool
    if (rawArgs.ContainsKey("help") || rawArgs.ContainsKey("h"))
    {
        PrintToolHelp(tool);
        continue;
    }

    // Validate required args
    var missing = tool.Required
        .Where(p => !rawArgs.ContainsKey(p.Name))
        .Select(p => $"--{p.Name}")
        .ToList();
    if (missing.Any())
    {
        AnsiConsole.MarkupLine($"[red]Missing required arguments:[/] {string.Join(", ", missing)}");
        PrintToolHelp(tool);
        continue;
    }

    // Execute — synchronous or background
    if (runAsync)
    {
        var bg = taskManager.Start(client, tool, rawArgs);
        AnsiConsole.MarkupLine($"[grey][[{bg.Id}]] started:[/] [cyan]{Markup.Escape(tool.Name)}[/]  [grey](type [white]tasks[/] to monitor)[/]");
    }
    else
    {
        await ExecuteToolAsync(client, tool, rawArgs);
    }
}

AnsiConsole.MarkupLine("[grey]Goodbye.[/]");
return 0;

// ─── Handlers ─────────────────────────────────────────────────────────────────

static void HandleHelp(List<ToolInfo> tools, string? filter)
{
    if (!string.IsNullOrEmpty(filter))
    {
        var matched = tools.FirstOrDefault(t =>
            string.Equals(t.Name, filter, StringComparison.OrdinalIgnoreCase));
        if (matched != null)
        {
            PrintToolHelp(matched);
            return;
        }
    }
    HandleList(tools, filter);
}

static void HandleList(List<ToolInfo> tools, string? filter)
{
    var filtered = string.IsNullOrEmpty(filter)
        ? tools
        : tools.Where(t => t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                            t.Description.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

    if (!filtered.Any())
    {
        AnsiConsole.MarkupLine($"[yellow]No tools matching:[/] {filter}");
        return;
    }

    var table = new Table().BorderColor(Color.Grey);
    table.AddColumn(new TableColumn("[cyan]Tool[/]").Width(32));
    table.AddColumn(new TableColumn("[grey]Description[/]"));

    foreach (var t in filtered)
        table.AddRow($"[white]{t.Name}[/]", $"[grey]{Markup.Escape(t.Description)}[/]");

    AnsiConsole.Write(table);
    AnsiConsole.MarkupLine($"[grey]{filtered.Count} tool(s){(filter != null ? $" matching '{filter}'" : "")}.[/]");
}

static void PrintToolHelp(ToolInfo tool)
{
    AnsiConsole.MarkupLine($"[cyan]{tool.Name}[/]  [grey]{Markup.Escape(tool.Description)}[/]");
    if (!tool.Params.Any())
    {
        AnsiConsole.MarkupLine("[grey]  (no arguments)[/]");
        return;
    }

    var table = new Table().BorderColor(Color.Grey);
    table.AddColumn(new TableColumn("[yellow]Argument[/]").Width(28));
    table.AddColumn(new TableColumn("[grey]Type[/]").Width(10));
    table.AddColumn(new TableColumn("[grey]Required[/]").Width(9));
    table.AddColumn(new TableColumn("[grey]Description[/]"));

    foreach (var p in tool.Params)
    {
        string req = p.Required ? "[yellow]*[/]" : " ";
        table.AddRow(
            $"{req}[white]--{p.Name}[/]",
            $"[grey]{p.Type}[/]",
            p.Required ? "[yellow]yes[/]" : "[grey]no[/]",
            $"[grey]{Markup.Escape(p.Description)}[/]");
    }

    AnsiConsole.Write(table);
}

static void NotifyCompletedTasks(TaskManager taskManager)
{
    foreach (var t in taskManager.Tasks)
    {
        if (t.Notified || t.Status == BgTaskStatus.Running) continue;
        t.Notified = true;
        var icon   = t.Status == BgTaskStatus.Done ? "[green]✔[/]" : "[red]✘[/]";
        var status = t.Status == BgTaskStatus.Done ? "[green]Done[/]" : "[red]Error[/]";
        AnsiConsole.MarkupLine($"{icon} [[{t.Id}]] [cyan]{Markup.Escape(t.ToolName)}[/] {status} in {Markup.Escape(FormatElapsed(t.Elapsed))}  — type [white]task {t.Id}[/] to view result");
    }
}

static void HandleTasks(TaskManager taskManager)
{
    if (!taskManager.Tasks.Any())
    {
        AnsiConsole.MarkupLine("[grey]No background tasks.[/]");
        return;
    }

    var table = new Table().BorderColor(Color.Grey);
    table.AddColumn(new TableColumn("[grey]#[/]").Width(4));
    table.AddColumn(new TableColumn("[cyan]Tool[/]").Width(30));
    table.AddColumn(new TableColumn("[grey]Status[/]").Width(10));
    table.AddColumn(new TableColumn("[grey]Elapsed[/]").Width(10));
    table.AddColumn(new TableColumn("[grey]Args[/]"));

    foreach (var t in taskManager.Tasks)
    {
        var statusStr = t.Status switch
        {
            BgTaskStatus.Running => "[yellow]Running[/]",
            BgTaskStatus.Done    => "[green]Done[/]",
            BgTaskStatus.Error   => "[red]Error[/]",
            _                    => "[grey]?[/]"
        };
        var argsTrimmed = t.ArgsSummary.Length > 50
            ? t.ArgsSummary[..50] + "…"
            : t.ArgsSummary;
        table.AddRow(
            $"[white]{t.Id}[/]",
            $"[cyan]{Markup.Escape(t.ToolName)}[/]",
            statusStr,
            $"[grey]{Markup.Escape(FormatElapsed(t.Elapsed))}[/]",
            $"[grey]{Markup.Escape(argsTrimmed)}[/]");
    }

    AnsiConsole.Write(table);
}

static void HandleTaskView(TaskManager taskManager, string idStr)
{
    if (!int.TryParse(idStr, out int id))
    {
        AnsiConsole.MarkupLine($"[red]Invalid task ID:[/] {Markup.Escape(idStr)}");
        return;
    }
    var t = taskManager.Get(id);
    if (t == null) { AnsiConsole.MarkupLine($"[red]No task with ID {id}.[/]"); return; }

    if (t.Status == BgTaskStatus.Running)
    {
        AnsiConsole.MarkupLine($"[yellow][[{t.Id}]] {Markup.Escape(t.ToolName)}[/] is still running ({Markup.Escape(FormatElapsed(t.Elapsed))} elapsed).");
        return;
    }

    t.Notified = true;
    var icon = t.Status == BgTaskStatus.Done ? "[green]✔[/]" : "[red]✘[/]";
    AnsiConsole.MarkupLine($"{icon} [[{t.Id}]] [cyan]{Markup.Escape(t.ToolName)}[/] — elapsed {Markup.Escape(FormatElapsed(t.Elapsed))}");

    try
    {
        var token = JToken.Parse(t.ResultText);
        AnsiConsole.MarkupLine($"[grey]{Markup.Escape(token.ToString(Formatting.Indented))}[/]");
    }
    catch
    {
        Console.WriteLine(t.ResultText);
    }
}

static void HandleTaskCancel(TaskManager taskManager, string idStr)
{
    if (!int.TryParse(idStr, out int id))
    {
        AnsiConsole.MarkupLine($"[red]Invalid task ID:[/] {Markup.Escape(idStr)}");
        return;
    }
    var t = taskManager.Get(id);
    if (t == null) { AnsiConsole.MarkupLine($"[red]No task with ID {id}.[/]"); return; }
    if (t.Status != BgTaskStatus.Running)
    {
        AnsiConsole.MarkupLine($"[grey][[{t.Id}]] is not running (status: {t.Status}).[/]");
        return;
    }
    t.Cts.Cancel();
    AnsiConsole.MarkupLine($"[yellow][[{t.Id}]] cancel requested.[/]");
}

static string FormatElapsed(TimeSpan ts) =>
    ts.TotalHours >= 1
        ? $"{(int)ts.TotalHours}h {ts.Minutes:D2}m {ts.Seconds:D2}s"
        : ts.TotalMinutes >= 1
            ? $"{ts.Minutes}m {ts.Seconds:D2}s"
            : $"{ts.Seconds}.{ts.Milliseconds / 100}s";

static async Task ExecuteToolAsync(McpClient client, ToolInfo tool, Dictionary<string, string> rawArgs)
{
    bool success = false;
    string resultText = "";
    var sw = Stopwatch.StartNew();

    await AnsiConsole.Status()
        .Spinner(Spinner.Known.Dots)
        .StartAsync($"Executing [cyan]{tool.Name}[/]... [grey](0s)[/]", async ctx =>
        {
            using var timerCts = new CancellationTokenSource();

            // Tick the elapsed time in the spinner label every second
            var ticker = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        await Task.Delay(1000, timerCts.Token);
                        ctx.Status($"Executing [cyan]{tool.Name}[/]... [grey]({(int)sw.Elapsed.TotalSeconds}s)[/]");
                    }
                }
                catch (OperationCanceledException) { }
            });

            try
            {
                (success, resultText) = await client.CallToolAsync(tool.Name, rawArgs);
            }
            catch (McpException ex)
            {
                resultText = $"MCP error ({ex.Code}): {ex.Message}";
            }
            catch (TaskCanceledException)
            {
                resultText = "Request timed out.";
            }
            catch (HttpRequestException ex)
            {
                resultText = $"Network error: {ex.Message}";
            }
            catch (Exception ex)
            {
                resultText = $"Unexpected error: {ex.GetType().Name}: {ex.Message}";
            }
            finally
            {
                timerCts.Cancel();
                await ticker;
            }
        });

    if (success)
        AnsiConsole.MarkupLine("[green]✔[/] Success");
    else
        AnsiConsole.MarkupLine("[red]✘[/] Error");

    // Pretty-print JSON if possible
    try
    {
        var token = JToken.Parse(resultText);
        var formatted = token.ToString(Formatting.Indented);
        AnsiConsole.MarkupLine($"[grey]{Markup.Escape(formatted)}[/]");
    }
    catch
    {
        Console.WriteLine(resultText);
    }
}

// ─── Line parser ──────────────────────────────────────────────────────────────

static (string command, Dictionary<string, string> args) ParseLine(string line)
{
    var parts = SplitArgs(line);
    if (parts.Count == 0) return ("", new Dictionary<string, string>());

    string command = parts[0];
    var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    for (int i = 1; i < parts.Count; i++)
    {
        if (parts[i].StartsWith("--"))
        {
            string key = parts[i].TrimStart('-');
            if (i + 1 < parts.Count && !parts[i + 1].StartsWith("--"))
                args[key] = parts[++i];
            else
                args[key] = "true"; // flag-style boolean
        }
        else if (parts[i].StartsWith("-") && parts[i].Length == 2)
        {
            string key = parts[i].TrimStart('-');
            if (i + 1 < parts.Count && !parts[i + 1].StartsWith("-"))
                args[key] = parts[++i];
            else
                args[key] = "true";
        }
        else
        {
            // Positional argument — use "filter" as synthetic key for help/list
            args.TryAdd("filter", parts[i]);
        }
    }

    return (command, args);
}

static List<string> SplitArgs(string line)
{
    var parts = new List<string>();
    var sb = new System.Text.StringBuilder();
    bool inQuotes = false;

    foreach (char c in line)
    {
        if (c == '"') { inQuotes = !inQuotes; continue; }
        if (c == ' ' && !inQuotes)
        {
            if (sb.Length > 0) { parts.Add(sb.ToString()); sb.Clear(); }
            continue;
        }
        sb.Append(c);
    }
    if (sb.Length > 0) parts.Add(sb.ToString());
    return parts;
}

static void PrintUsage()
{
    AnsiConsole.MarkupLine("[bold]altium-mcp[/] — Altium MCP CLI");
    AnsiConsole.MarkupLine("");
    AnsiConsole.MarkupLine("[yellow]Usage:[/]  altium-mcp [--host localhost] [--port 3010]");
    AnsiConsole.MarkupLine("");
    AnsiConsole.MarkupLine("[yellow]REPL commands:[/]");
    AnsiConsole.MarkupLine("  [white]help[/] [filter]              List tools (optionally filtered by name/description)");
    AnsiConsole.MarkupLine("  [white]list[/] [filter]              Same as help");
    AnsiConsole.MarkupLine("  [white]<ToolName>[/] --help          Show arguments for a specific tool");
    AnsiConsole.MarkupLine("  [white]<ToolName>[/] [args]          Execute a tool (waits for result)");
    AnsiConsole.MarkupLine("  [white]<ToolName>[/] [args] [cyan]&[/]        Run tool in background (returns immediately)");
    AnsiConsole.MarkupLine("  [white]tasks[/]                      List all background tasks and their status");
    AnsiConsole.MarkupLine("  [white]task[/] [yellow]<id>[/]                View result of a background task");
    AnsiConsole.MarkupLine("  [white]task cancel[/] [yellow]<id>[/]         Cancel a running background task");
    AnsiConsole.MarkupLine("  [white]quit[/]                       Exit");
    AnsiConsole.MarkupLine("");
    AnsiConsole.MarkupLine("[yellow]Live suggestions / Tab completion:[/]");
    AnsiConsole.MarkupLine("  Typing                   → matching tools/args appear below the prompt");
    AnsiConsole.MarkupLine("  Tab                      → accept the top suggestion");
    AnsiConsole.MarkupLine("  Escape                   → clear input");
}
