using AltiumMcpPlugin.Handlers;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AltiumMcpPlugin.Mcp
{
    /// <summary>
    /// Discovers all MCP tools from handler methods decorated with [McpTool] / [McpParam].
    /// Tools are collected in handler-declaration order: Application, Generic, PCB, Library, Project.
    /// </summary>
    public static class McpToolRegistry
    {
        public static readonly IReadOnlyList<McpToolDef> AllTools;

        private static readonly Type[] HandlerTypes =
        {
            typeof(ApplicationHandler),
            typeof(GenericHandler),
            typeof(PCBHandler),
            typeof(LibraryHandler),
            typeof(ProjectHandler),
        };

        static McpToolRegistry()
        {
            var list = new List<McpToolDef>();

            foreach (var type in HandlerTypes)
            {
                var methods = type.GetMethods(
                    BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly);

                foreach (var method in methods)
                {
                    var toolAttr = method.GetCustomAttributes(typeof(McpToolAttribute), false)
                                         .Cast<McpToolAttribute>()
                                         .FirstOrDefault();
                    if (toolAttr == null) continue;

                    var paramAttrs = method.GetCustomAttributes(typeof(McpParamAttribute), false)
                                           .Cast<McpParamAttribute>()
                                           .ToArray();

                    var schema = BuildSchema(paramAttrs);

                    list.Add(new McpToolDef
                    {
                        Name        = toolAttr.Name,
                        Description = toolAttr.Description,
                        Command     = toolAttr.Command,
                        InputSchema = schema,
                    });
                }
            }

            AllTools = list.AsReadOnly();
        }

        public static McpToolDef Find(string name)
        {
            foreach (var t in AllTools)
                if (t.Name == name) return t;
            return null;
        }

        private static JObject BuildSchema(McpParamAttribute[] paramAttrs)
        {
            var schema = new JObject { ["type"] = "object" };
            if (paramAttrs.Length == 0) return schema;

            var properties = new JObject();
            foreach (var p in paramAttrs)
                properties[p.Name] = new JObject { ["type"] = p.Type, ["description"] = p.Description };

            schema["properties"] = properties;

            var required = paramAttrs.Where(p => p.Required).Select(p => p.Name).ToArray();
            if (required.Length > 0)
                schema["required"] = new JArray(required);

            return schema;
        }
    }
}
