using System;

namespace AltiumMcpPlugin.Mcp
{
    /// <summary>
    /// Marks a handler method as an MCP tool, supplying its public name,
    /// human-readable description, and internal dispatch command (e.g. "pcb.get_nets").
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class McpToolAttribute : Attribute
    {
        public string Name        { get; }
        public string Description { get; }
        public string Command     { get; }

        public McpToolAttribute(string name, string description, string command)
        {
            Name        = name;
            Description = description;
            Command     = command;
        }
    }

    /// <summary>
    /// Declares one input parameter for an MCP tool.
    /// Multiple attributes may be applied to the same method.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
    public sealed class McpParamAttribute : Attribute
    {
        public string Name        { get; }
        public string Type        { get; }
        public string Description { get; }
        public bool   Required    { get; }

        /// <param name="name">JSON parameter name.</param>
        /// <param name="type">JSON Schema type: "string", "number", "integer", or "boolean".</param>
        /// <param name="description">Human-readable description shown in tool listings.</param>
        /// <param name="required">Whether the parameter must be supplied by the caller.</param>
        public McpParamAttribute(string name, string type, string description, bool required = false)
        {
            Name        = name;
            Type        = type;
            Description = description;
            Required    = required;
        }
    }
}
