using AltiumMcpPlugin.ApiServer;
using AltiumMcpPlugin.Handlers;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;

namespace AltiumMcpPlugin.Mcp
{
    /// <summary>
    /// Routes incoming MCP JSON-RPC method calls to their implementations.
    /// Tool calls are dispatched directly to Dispatcher (no HTTP hop).
    /// </summary>
    internal static class McpDispatcher
    {
        private const string ProtocolVersion = "2025-03-26";

        /// <summary>
        /// Handle a JSON-RPC request. Returns null for notifications (no response needed).
        /// Throws McpMethodNotFoundException or McpInvalidParamsException on logical errors.
        /// </summary>
        internal static JToken Handle(string method, JToken @params)
        {
            switch (method)
            {
                case "initialize":
                    return HandleInitialize();

                case "notifications/initialized":
                    return null; // notification — caller must not send a response

                case "ping":
                    return new JObject();

                case "tools/list":
                    return HandleToolsList();

                case "tools/call":
                    return HandleToolsCall(@params as JObject);

                default:
                    throw new McpMethodNotFoundException($"Method not found: {method}");
            }
        }

        private static JToken HandleInitialize()
        {
            return new JObject
            {
                ["protocolVersion"] = ProtocolVersion,
                ["capabilities"] = new JObject
                {
                    ["tools"] = new JObject()
                },
                ["serverInfo"] = new JObject
                {
                    ["name"]    = "AltiumMcpPlugin",
                    ["version"] = "1.0.0"
                }
            };
        }

        private static JToken HandleToolsList()
        {
            var tools = new JArray();
            foreach (var tool in McpToolRegistry.AllTools)
            {
                tools.Add(new JObject
                {
                    ["name"]        = tool.Name,
                    ["description"] = tool.Description,
                    ["inputSchema"] = tool.InputSchema
                });
            }
            return new JObject { ["tools"] = tools };
        }

        private static JToken HandleToolsCall(JObject @params)
        {
            if (@params == null)
                throw new McpInvalidParamsException("tools/call requires params.");

            string toolName = @params["name"]?.ToString();
            if (string.IsNullOrWhiteSpace(toolName))
                throw new McpInvalidParamsException("tools/call requires params.name.");

            var tool = McpToolRegistry.Find(toolName);
            if (tool == null)
                throw new McpInvalidParamsException($"Unknown tool: {toolName}");

            var arguments = (@params["arguments"] as JObject) ?? new JObject();
            var apiReq = new ApiRequest { Command = tool.Command, Params = arguments };

            ApiResponse apiResp;
            try
            {
                apiResp = Dispatcher.Dispatch(apiReq);
            }
            catch (Exception ex)
            {
                apiResp = ApiResponse.Fail("INTERNAL_ERROR", ex.Message);
            }

            string text = apiResp.Success
                ? JsonConvert.SerializeObject(apiResp.Data ?? new JObject())
                : JsonConvert.SerializeObject(apiResp.Error);

            return new JObject
            {
                ["content"] = new JArray(new JObject
                {
                    ["type"] = "text",
                    ["text"] = text
                }),
                ["isError"] = !apiResp.Success
            };
        }
    }
}
