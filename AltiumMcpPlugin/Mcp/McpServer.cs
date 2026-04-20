using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace AltiumMcpPlugin.Mcp
{
    /// <summary>
    /// Embedded MCP server implementing the Streamable HTTP transport.
    ///
    /// Endpoints:
    ///   POST /mcp   — JSON-RPC 2.0 request → JSON or SSE-wrapped response
    ///   GET  /mcp   — health / readiness check (returns 200 OK)
    ///
    /// Replaces both LocalApiServer (removed) and the external AltiumMcpServer.exe process.
    /// </summary>
    public sealed class McpServer
    {
        private HttpListener _listener;
        private Thread _thread;
        private volatile bool _running;

        public const int DefaultPort = 3010;
        public int Port { get; private set; }

        public McpServer(int port = DefaultPort)
        {
            Port = port;
        }

        public void Start()
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://localhost:{Port}/");
            _listener.Start();
            _running = true;

            _thread = new Thread(Listen)
            {
                IsBackground = true,
                Name = "AltiumMcpServer"
            };
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            try { _listener?.Stop(); } catch { }
        }

        // ─── Listener loop ────────────────────────────────────────────────────

        private void Listen()
        {
            while (_running)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = _listener.GetContext();
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                ThreadPool.QueueUserWorkItem(_ => HandleRequest(ctx));
            }
        }

        // ─── Request handling ─────────────────────────────────────────────────

        private void HandleRequest(HttpListenerContext ctx)
        {
            var req = ctx.Request;
            var res = ctx.Response;

            try
            {
                res.Headers.Add("Access-Control-Allow-Origin", "*");
                res.Headers.Add("Access-Control-Allow-Headers", "Content-Type, Accept, Mcp-Session-Id");
                res.Headers.Add("Access-Control-Allow-Methods", "GET, POST, DELETE, OPTIONS");

                if (req.HttpMethod == "OPTIONS")
                {
                    res.StatusCode = 204;
                    res.Close();
                    return;
                }

                string path = req.Url.AbsolutePath.TrimEnd('/');

                if (path != "/mcp")
                {
                    WriteJson(res, 404, JsonRpcResponse.Err(null, RpcError.InvalidRequest, "Use POST /mcp"));
                    return;
                }

                switch (req.HttpMethod)
                {
                    case "GET":
                        res.StatusCode = 200;
                        res.ContentType = "text/plain";
                        WriteBody(res, "AltiumMcpPlugin MCP server running.");
                        break;

                    case "DELETE":
                        res.StatusCode = 200;
                        res.Close();
                        break;

                    case "POST":
                        HandlePost(req, res);
                        break;

                    default:
                        res.StatusCode = 405;
                        res.Close();
                        break;
                }
            }
            catch (Exception ex)
            {
                try
                {
                    WriteJson(res, 500,
                        JsonRpcResponse.Err(null, RpcError.InternalError, ex.Message));
                }
                catch { /* client disconnected */ }
            }
        }

        private void HandlePost(HttpListenerRequest req, HttpListenerResponse res)
        {
            string body;
            using (var reader = new StreamReader(req.InputStream, Encoding.UTF8))
                body = reader.ReadToEnd();

            JsonRpcRequest rpcReq;
            try
            {
                rpcReq = JsonConvert.DeserializeObject<JsonRpcRequest>(body);
            }
            catch (Exception ex)
            {
                WriteJson(res, 400, JsonRpcResponse.Err(null, RpcError.ParseError, ex.Message));
                return;
            }

            if (rpcReq == null || string.IsNullOrWhiteSpace(rpcReq.Method))
            {
                WriteJson(res, 400,
                    JsonRpcResponse.Err(rpcReq?.Id, RpcError.InvalidRequest, "Invalid JSON-RPC request."));
                return;
            }

            bool wantSse = (req.AcceptTypes != null &&
                System.Array.IndexOf(req.AcceptTypes, "text/event-stream") >= 0);

            // Notifications have no id and expect no response body
            bool isNotification = rpcReq.Id == null || rpcReq.Id.Type == JTokenType.Null;

            JToken result = null;
            JsonRpcResponse rpcResp;
            try
            {
                result = McpDispatcher.Handle(rpcReq.Method, rpcReq.Params);
                if (isNotification || result == null)
                {
                    res.StatusCode = 202;
                    res.Close();
                    return;
                }
                rpcResp = JsonRpcResponse.Ok(rpcReq.Id, result);
            }
            catch (McpMethodNotFoundException ex)
            {
                rpcResp = JsonRpcResponse.Err(rpcReq.Id, RpcError.MethodNotFound, ex.Message);
            }
            catch (McpInvalidParamsException ex)
            {
                rpcResp = JsonRpcResponse.Err(rpcReq.Id, RpcError.InvalidParams, ex.Message);
            }
            catch (Exception ex)
            {
                rpcResp = JsonRpcResponse.Err(rpcReq.Id, RpcError.InternalError, ex.Message);
            }

            if (wantSse)
                WriteSse(res, rpcResp);
            else
                WriteJson(res, 200, rpcResp);
        }

        // ─── Response writers ─────────────────────────────────────────────────

        private static void WriteJson(HttpListenerResponse res, int status, object payload)
        {
            res.StatusCode = status;
            res.ContentType = "application/json; charset=utf-8";
            WriteBody(res, JsonConvert.SerializeObject(payload));
        }

        private static void WriteSse(HttpListenerResponse res, object payload)
        {
            res.StatusCode = 200;
            res.ContentType = "text/event-stream; charset=utf-8";
            res.Headers.Add("Cache-Control", "no-cache");
            string json = JsonConvert.SerializeObject(payload);
            // Single message event, then close
            WriteBody(res, $"event: message\ndata: {json}\n\n");
        }

        private static void WriteBody(HttpListenerResponse res, string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            res.ContentLength64 = bytes.Length;
            try
            {
                res.OutputStream.Write(bytes, 0, bytes.Length);
                res.OutputStream.Close();
            }
            catch { /* client disconnected */ }
        }
    }
}
