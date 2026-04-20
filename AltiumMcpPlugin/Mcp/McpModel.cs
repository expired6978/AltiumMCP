using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;

namespace AltiumMcpPlugin.Mcp
{
    // JSON-RPC 2.0 envelope types

    public class JsonRpcRequest
    {
        [JsonProperty("jsonrpc")] public string JsonRpc { get; set; }
        [JsonProperty("id")] public JToken Id { get; set; }
        [JsonProperty("method")] public string Method { get; set; }
        [JsonProperty("params")] public JToken Params { get; set; }
    }

    public class JsonRpcResponse
    {
        [JsonProperty("jsonrpc")] public string JsonRpc { get; } = "2.0";
        [JsonProperty("id")] public JToken Id { get; set; }
        [JsonProperty("result", NullValueHandling = NullValueHandling.Ignore)] public JToken Result { get; set; }
        [JsonProperty("error", NullValueHandling = NullValueHandling.Ignore)] public JsonRpcError Error { get; set; }

        public static JsonRpcResponse Ok(JToken id, JToken result) =>
            new JsonRpcResponse { Id = id, Result = result };

        public static JsonRpcResponse Err(JToken id, int code, string message) =>
            new JsonRpcResponse { Id = id, Error = new JsonRpcError { Code = code, Message = message } };
    }

    public class JsonRpcError
    {
        [JsonProperty("code")] public int Code { get; set; }
        [JsonProperty("message")] public string Message { get; set; }
    }

    // Standard JSON-RPC error codes
    public static class RpcError
    {
        public const int ParseError      = -32700;
        public const int InvalidRequest  = -32600;
        public const int MethodNotFound  = -32601;
        public const int InvalidParams   = -32602;
        public const int InternalError   = -32603;
    }

    // MCP data types

    public class McpToolDef
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public string Command { get; set; }
        public JObject InputSchema { get; set; }
    }

    // Exceptions for structured error handling inside McpDispatcher

    public class McpMethodNotFoundException : Exception
    {
        public McpMethodNotFoundException(string msg) : base(msg) { }
    }

    public class McpInvalidParamsException : Exception
    {
        public McpInvalidParamsException(string msg) : base(msg) { }
    }
}
