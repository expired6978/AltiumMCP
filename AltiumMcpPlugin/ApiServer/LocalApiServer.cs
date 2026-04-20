using AltiumMcpPlugin.Handlers;
using Newtonsoft.Json;
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace AltiumMcpPlugin.ApiServer
{
    public class LocalApiServer
    {
        private HttpListener _listener;
        private Thread _thread;
        private volatile bool _running;

        public int Port { get; private set; }

        public void Start()
        {
            Port = FindFreePort();
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://localhost:{Port}/");
            _listener.Start();
            _running = true;

            _thread = new Thread(Listen) { IsBackground = true, Name = "AltiumMcpApiServer" };
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            try { _listener?.Stop(); } catch { }
        }

        private void Listen()
        {
            while (_running)
            {
                HttpListenerContext ctx = null;
                try
                {
                    ctx = _listener.GetContext();
                }
                catch (HttpListenerException)
                {
                    break; // listener stopped
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                ThreadPool.QueueUserWorkItem(_ => HandleRequest(ctx));
            }
        }

        private void HandleRequest(HttpListenerContext ctx)
        {
            var response = ctx.Response;
            response.ContentType = "application/json; charset=utf-8";
            response.Headers.Add("Access-Control-Allow-Origin", "*");

            try
            {
                if (ctx.Request.HttpMethod == "OPTIONS")
                {
                    response.StatusCode = 204;
                    response.Close();
                    return;
                }

                if (ctx.Request.HttpMethod != "POST" || ctx.Request.Url.AbsolutePath != "/api/execute")
                {
                    WriteResponse(response, 404, ApiResponse.Fail("NOT_FOUND", "Use POST /api/execute"));
                    return;
                }

                string body;
                using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                    body = reader.ReadToEnd();

                ApiRequest req;
                try { req = JsonConvert.DeserializeObject<ApiRequest>(body); }
                catch (Exception ex)
                {
                    WriteResponse(response, 400, ApiResponse.Fail("INVALID_JSON", ex.Message));
                    return;
                }

                if (string.IsNullOrWhiteSpace(req?.Command))
                {
                    WriteResponse(response, 400, ApiResponse.Fail("MISSING_COMMAND", "command is required"));
                    return;
                }

                var result = Dispatcher.Dispatch(req);
                WriteResponse(response, 200, result);
            }
            catch (Exception ex)
            {
                WriteResponse(response, 500, ApiResponse.Fail("INTERNAL_ERROR", ex.Message));
            }
        }

        private static void WriteResponse(HttpListenerResponse response, int statusCode, ApiResponse result)
        {
            response.StatusCode = statusCode;
            byte[] bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(result));
            response.ContentLength64 = bytes.Length;
            try
            {
                response.OutputStream.Write(bytes, 0, bytes.Length);
                response.OutputStream.Close();
            }
            catch { /* client disconnected */ }
        }

        private static int FindFreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}
