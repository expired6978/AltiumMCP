namespace AltiumMcpCli;

public sealed class ToolInfo
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<ToolParam> Params { get; set; } = new();

    public IEnumerable<ToolParam> Required => Params.Where(p => p.Required);
    public IEnumerable<ToolParam> Optional => Params.Where(p => !p.Required);
}

public sealed class ToolParam
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "string";
    public string Description { get; set; } = "";
    public bool Required { get; set; }
}
