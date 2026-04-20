using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;

namespace AltiumMcpCli;

/// <summary>
/// Minimal MCP client using the Streamable HTTP transport (POST /mcp).
/// </summary>
public sealed class McpClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _endpoint;
    private int _nextId = 1;

    public McpClient(string host = "localhost", int port = 3010)
    {
        _endpoint = $"http://{host}:{port}/mcp";
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(300) };
    }

    // ─── Public API ───────────────────────────────────────────────────────────

    public async Task<string> InitializeAsync(CancellationToken ct = default)
    {
        var result = await CallAsync("initialize", new JObject
        {
            ["protocolVersion"] = "2025-03-26",
            ["capabilities"] = new JObject(),
            ["clientInfo"] = new JObject { ["name"] = "altium-mcp-cli", ["version"] = "1.0.0" }
        }, ct);

        // Send initialized notification (fire-and-forget, no response expected)
        _ = NotifyAsync("notifications/initialized", null, ct);

        return result?["serverInfo"]?["name"]?.ToString() ?? "AltiumMcpPlugin";
    }

    public async Task<List<ToolInfo>> ListToolsAsync(CancellationToken ct = default)
    {
        var result = await CallAsync("tools/list", null, ct);
        var tools = new List<ToolInfo>();

        var toolsArray = result?["tools"] as JArray;
        if (toolsArray == null) return tools;

        foreach (var t in toolsArray)
        {
            var schema = t["inputSchema"] as JObject;
            var tool = new ToolInfo
            {
                Name = t["name"]?.ToString() ?? "",
                Description = t["description"]?.ToString() ?? ""
            };

            var props = schema?["properties"] as JObject;
            var required = (schema?["required"] as JArray)
                ?.Select(r => r.ToString())
                .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();

            if (props != null)
            {
                foreach (var prop in props.Properties())
                {
                    tool.Params.Add(new ToolParam
                    {
                        Name = prop.Name,
                        Type = prop.Value["type"]?.ToString() ?? "string",
                        Description = prop.Value["description"]?.ToString() ?? "",
                        Required = required.Contains(prop.Name)
                    });
                }
            }

            tools.Add(tool);
        }

        return tools;
    }

    public async Task<(bool success, string text)> CallToolAsync(
        string toolName, Dictionary<string, string> rawArgs, CancellationToken ct = default)
    {
        var arguments = BuildArguments(toolName, rawArgs);
        var result = await CallAsync("tools/call", new JObject
        {
            ["name"] = toolName,
            ["arguments"] = arguments
        }, ct);

        bool isError = result?["isError"]?.Value<bool>() ?? false;
        var content = result?["content"] as JArray;
        string text = content?.FirstOrDefault()?["text"]?.ToString() ?? "";
        return (!isError, text);
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private static JObject BuildArguments(string toolName, Dictionary<string, string> rawArgs)
    {
        var obj = new JObject();
        var toolDef = McpToolRegistry.AllTools.FirstOrDefault(t => t.Name == toolName);

        foreach (var (key, value) in rawArgs)
        {
            if (toolDef == null)
            {
                obj[key] = value;
                continue;
            }
            var param = toolDef.Params.FirstOrDefault(p =>
                string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase));

            if (param == null)
            {
                obj[key] = value;
                continue;
            }

            obj[key] = param.Type switch
            {
                "integer" => int.TryParse(value, out int iv) ? (JToken)iv : value,
                "number"  => double.TryParse(value, System.Globalization.NumberStyles.Any,
                                System.Globalization.CultureInfo.InvariantCulture, out double dv)
                             ? (JToken)dv : value,
                "boolean" => (JToken)(value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                                      value == "1"),
                _         => value
            };
        }
        return obj;
    }

    private async Task<JObject?> CallAsync(string method, JToken? @params, CancellationToken ct)
    {
        var payload = new JObject
        {
            ["jsonrpc"] = "2.0",
            ["id"]      = _nextId++,
            ["method"]  = method
        };
        if (@params != null) payload["params"] = @params;

        var content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
        var response = await _http.PostAsync(_endpoint, content, ct);
        response.EnsureSuccessStatusCode();

        var responseText = await response.Content.ReadAsStringAsync(ct);
        var rpc = JObject.Parse(responseText);

        if (rpc["error"] is JObject err)
            throw new McpException(err["message"]?.ToString() ?? "MCP error", err["code"]?.Value<int>() ?? -1);

        return rpc["result"] as JObject;
    }

    private async Task NotifyAsync(string method, JToken? @params, CancellationToken ct)
    {
        try
        {
            var payload = new JObject { ["jsonrpc"] = "2.0", ["method"] = method };
            if (@params != null) payload["params"] = @params;
            var content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
            await _http.PostAsync(_endpoint, content, ct);
        }
        catch { /* notifications are fire-and-forget */ }
    }

    public void Dispose() => _http.Dispose();
}

public sealed class McpException : Exception
{
    public int Code { get; }
    public McpException(string message, int code) : base(message) { Code = code; }
}

/// <summary>
/// Local mirror of the tool registry — populated from tools/list so the CLI
/// can do typed argument coercion without hard-coding anything.
/// </summary>
public static class McpToolRegistry
{
    public static List<ToolInfo> AllTools { get; private set; } = new();

    public static void Load(List<ToolInfo> tools) => AllTools = tools;
}
