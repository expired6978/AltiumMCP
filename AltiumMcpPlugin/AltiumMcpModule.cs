using DXP;
using AltiumMcpPlugin.Mcp;
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AltiumMcpPlugin
{
    [ClassInterface(ClassInterfaceType.AutoDispatch)]
    public class AltiumMcpModule : ServerModule, IDisposable
    {
        private McpServer _mcpServer;
        private readonly bool _noGuiMode;

        public AltiumMcpModule(IClient client) : base(client, "AltiumMcpPlugin")
        {
            _noGuiMode = client.ProductInfo().SupportsUIFeature("NoGUI", false);
        }

        protected override IServerDocument NewDocumentInstance(string argKind, string argFileName) => null;

        protected override void InitializeCommands()
        {
            RegisterCommand("AltiumMcpRun", Run);
        }

        private void RegisterCommand(string commandId, CommandProc proc)
        {
            ((DXP.CommandLauncher)CommandLauncher).RegisterCommand(commandId,
                (IServerDocumentView view, ref string parameters) =>
                {
                    try { proc(view, ref parameters); }
                    catch (Exception ex)
                    {
                        if (!_noGuiMode)
                            MessageBox.Show(ex.Message, "Altium MCP Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                });
        }

        private void Run(IServerDocumentView view, ref string parameters)
        {
            if (_mcpServer != null)
            {
                if (!_noGuiMode)
                    MessageBox.Show(
                        $"Altium MCP is already running.\n\nMCP endpoint: http://localhost:{_mcpServer.Port}/mcp",
                        "Altium MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                _mcpServer = new McpServer(McpServer.DefaultPort);
                _mcpServer.Start();

                if (!_noGuiMode)
                    MessageBox.Show(
                        $"Altium MCP started.\nMCP endpoint: http://localhost:{_mcpServer.Port}/mcp",
                        "Altium MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                _mcpServer?.Stop();
                _mcpServer = null;
                throw new Exception("Failed to start Altium MCP: " + ex.Message, ex);
            }
        }

        public void Dispose()
        {
            StopAll();
        }

        internal void StopAll()
        {
            try { _mcpServer?.Stop(); }
            catch { /* best effort */ }
            finally { _mcpServer = null; }
        }
    }
}
