using AltiumMcpPlugin.ApiServer;
using DXP;
using Newtonsoft.Json.Linq;
using PCB;
using SCH;
using System;
using System.Windows.Forms;
using AltiumMcpPlugin.Mcp;

namespace AltiumMcpPlugin.Handlers
{
    /// <summary>
    /// Handles application-level commands: ping, version, documents, preferences, menu execution.
    /// </summary>
    internal static class ApplicationHandler
    {
        internal static ApiResponse Handle(string action, JObject p)
        {
            switch (action)
            {
                case "ping":                return Ping();
                case "get_version":         return GetVersion();
                case "get_open_documents":  return GetOpenDocuments();
                case "get_active_document": return GetActiveDocument();
                case "set_active_document": return SetActiveDocument(p);
                case "run_process":         return RunProcess(p);
                case "get_preferences":     return GetPreferences();
                case "execute_menu":        return ExecuteMenu(p);
                case "get_clipboard_text":  return GetClipboardText();
                case "stop_server":         return StopServer(p);
                default:
                    return ApiResponse.Fail("UNKNOWN_ACTION", $"Unknown application action: {action}");
            }
        }

        [McpTool("Ping", "Check if the Altium MCP plugin is alive and responding.", "application.ping")]
        private static ApiResponse Ping()
            => ApiResponse.Ok(new JObject { ["pong"] = true, ["script_version"] = "1.0.0" });

        [McpTool("GetVersion", "Get the Altium Designer version.", "application.get_version")]
        private static ApiResponse GetVersion()
        {
            try
            {
                var ver = DXP.GlobalVars.Client?.GetProductVersion() ?? "";
                return ApiResponse.Ok(new JObject
                {
                    ["version"] = ver,
                    ["product_name"] = "Altium Designer"
                });
            }
            catch
            {
                return ApiResponse.Ok(new JObject
                {
                    ["product_name"] = "Altium Designer",
                    ["note"] = "Version API not available in DelphiScript"
                });
            }
        }

        [McpTool("GetOpenDocuments", "Get all open documents across all projects in the current workspace.", "application.get_open_documents")]
        private static ApiResponse GetOpenDocuments()
        {
            var workspace = DXP.GlobalVars.Client?.GetDXPWorkspace();
            var docs = new JArray();
            if (workspace != null)
            {
                for (int i = 0; i < workspace.DM_ProjectCount(); i++)
                {
                    var proj = workspace.DM_Projects(i);
                    if (proj == null) continue;
                    for (int j = 0; j < proj.DM_LogicalDocumentCount(); j++)
                    {
                        var doc = proj.DM_LogicalDocuments(j);
                        if (doc == null) continue;

                        string fullPath;
                        try { fullPath = doc.DM_FullPath(); }
                        catch { fullPath = doc.DM_FileName(); }

                        bool isLoaded = false;
                        try { isLoaded = DXP.GlobalVars.Client?.GetDocumentByPath(fullPath) != null; }
                        catch { isLoaded = false; }

                        docs.Add(new JObject
                        {
                            ["file_name"] = System.IO.Path.GetFileName(doc.DM_FileName()),
                            ["file_path"] = fullPath,
                            ["document_kind"] = doc.DM_DocumentKind(),
                            ["loaded"] = isLoaded
                        });
                    }
                }
            }
            return ApiResponse.Ok(docs);
        }

        [McpTool("GetActiveDocument", "Get information about the currently active document.", "application.get_active_document")]
        private static ApiResponse GetActiveDocument()
        {
            var workspace = DXP.GlobalVars.Client?.GetDXPWorkspace();
            if (workspace == null) return ApiResponse.Ok(new JObject());

            var doc = workspace.DM_FocusedDocument();
            if (doc == null) return ApiResponse.Ok(new JObject());

            return ApiResponse.Ok(new JObject
            {
                ["file_name"] = System.IO.Path.GetFileName(doc.DM_FileName()),
                ["file_path"] = doc.DM_FileName(),
                ["document_kind"] = doc.DM_DocumentKind()
            });
        }

        [McpTool("SetActiveDocument", "Set the active document by file path. The document must already be open in Altium.", "application.set_active_document")]
        [McpParam("file_path", "string", "Full path to the document to activate.", required: true)]
        private static ApiResponse SetActiveDocument(JObject p)
        {
            string filePath = p?["file_path"]?.ToString()?.Replace("\\\\", "\\");
            if (string.IsNullOrEmpty(filePath))
                return ApiResponse.Fail("MISSING_PARAMS", "file_path is required");

            var serverDoc = DXP.GlobalVars.Client?.GetDocumentByPath(filePath);
            if (serverDoc == null)
                return ApiResponse.Fail("NOT_LOADED",
                    $"Document not loaded: {filePath}. Open it in Altium first.");

            DXP.GlobalVars.Client.ShowDocument(serverDoc);
            return ApiResponse.Ok(new JObject { ["success"] = true, ["file_path"] = filePath });
        }

        [McpTool("AppRunProcess", "Run an Altium process by name with optional pipe-separated key=value parameters.", "application.run_process")]
        [McpParam("process_name", "string", "The Altium process name, e.g. 'WorkspaceManager:SaveAll'.", required: true)]
        [McpParam("parameters", "string", "Optional pipe-separated parameters, e.g. 'Key1=Value1|Key2=Value2'.")]
        private static ApiResponse RunProcess(JObject p)
        {
            string processName = p?["process_name"]?.ToString();
            string processParams = p?["parameters"]?.ToString();

            if (string.IsNullOrEmpty(processName))
                return ApiResponse.Fail("MISSING_PARAMS", "process_name is required");

            // Parse pipe-separated key=value parameters (mirrors Pascal's ResetParameters +
            // AddStringParameter per pair + RunProcess, which has no typed C# equivalent).
            string built = "";
            if (!string.IsNullOrEmpty(processParams))
            {
                foreach (string part in processParams.Split('|'))
                {
                    int eq = part.IndexOf('=');
                    if (eq > 0)
                    {
                        if (built.Length > 0) built += "|";
                        built += part;
                    }
                }
            }
            DXP.Utils.RunCommand(processName, built);
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        [McpTool("GetPreferences", "Get key Altium preferences including PCB snap grid and schematic grid.", "application.get_preferences")]
        private static ApiResponse GetPreferences()
        {
            var result = new JObject();

            try
            {
                var pcbServer = DXP.GlobalVars.Client?.GetServerModuleByName("PCB") as IPCB_ServerInterface;
                var board = pcbServer?.GetCurrentPCBBoard();
                if (board != null)
                {
                    result["pcb"] = new JObject
                    {
                        ["snap_x_mils"] = (int)(board.GetState_SnapGridSizeX() / 10000),
                        ["snap_y_mils"] = (int)(board.GetState_SnapGridSizeY() / 10000),
                        ["display_unit"] = board.GetState_DisplayUnit().ToString()
                    };
                }
                else result["pcb"] = JValue.CreateNull();
            }
            catch { result["pcb"] = JValue.CreateNull(); }

            try
            {
                var schServer = DXP.GlobalVars.Client?.GetServerModuleByName("SCH") as ISch_ServerInterface;
                var schDoc = schServer?.GetCurrentSchDocument();
                if (schDoc != null)
                {
                    result["schematic"] = new JObject
                    {
                        ["visible_grid_size"] = schDoc.GetState_VisibleGridSize(),
                        ["snap_grid_size"] = schDoc.GetState_SnapGridSize()
                    };
                }
                else result["schematic"] = JValue.CreateNull();
            }
            catch { result["schematic"] = JValue.CreateNull(); }

            return ApiResponse.Ok(result);
        }

        [McpTool("ExecuteMenu", "Execute an Altium menu command by path (e.g. 'File|Save All').", "application.execute_menu")]
        [McpParam("menu_path", "string", "Menu path with | as separator, e.g. 'File|Save All'.", required: true)]
        private static ApiResponse ExecuteMenu(JObject p)
        {
            string menuPath = p?["menu_path"]?.ToString();
            if (string.IsNullOrEmpty(menuPath))
                return ApiResponse.Fail("MISSING_PARAMS", "menu_path is required");

            string processName = MapMenuToProcess(menuPath);
            if (processName != null)
            {
                DXP.Utils.RunCommand(processName, "");
                return ApiResponse.Ok(new JObject
                {
                    ["success"] = true,
                    ["menu_path"] = menuPath,
                    ["process"] = processName
                });
            }

            try
            {
                var launcher = DXP.GlobalVars.Client as IProcessLauncher;
                if (launcher != null)
                {
                    string menuParam = "MenuID=" + menuPath;
                    launcher.SendMessage("Client:RunMenu", ref menuParam, null);
                }
                return ApiResponse.Ok(new JObject
                {
                    ["success"] = true,
                    ["menu_path"] = menuPath,
                    ["method"] = "SendMessage"
                });
            }
            catch
            {
                return ApiResponse.Fail("MENU_FAILED",
                    $"Could not execute menu: {menuPath}. Use run_process instead.");
            }
        }

        private static string MapMenuToProcess(string menuPath)
        {
            switch (menuPath)
            {
                case "File|Save All":                return "WorkspaceManager:SaveAll";
                case "Tools|Design Rule Check":      return "PCB:RunDRC";
                case "Tools|Electrical Rules Check": return "Sch:ERC";
                case "Project|Compile":              return "WorkspaceManager:Compile";
                case "Edit|Select All":              return "Sch:SelectAll";
                case "Edit|Deselect All":            return "Sch:DeSelectAll";
                case "View|Zoom Fit":                return "Sch:ZoomFit";
                case "Tools|Preferences":            return "Client:RunConfigurationDialog";
                case "Tools|Extensions and Updates": return "Client:ManagePluginsAndUpdates";
                default: return null;
            }
        }

        [McpTool("GetClipboardText", "Get the text content of the Windows clipboard.", "application.get_clipboard_text")]
        private static ApiResponse GetClipboardText()
        {
            try
            {
                string text = Clipboard.GetText();
                return ApiResponse.Ok(new JObject { ["text"] = text ?? "" });
            }
            catch
            {
                return ApiResponse.Ok(new JObject { ["text"] = "", ["note"] = "Clipboard empty or non-text" });
            }
        }

        [McpTool("StopServer", "Stop an Altium server module by name.", "application.stop_server")]
        [McpParam("server_name", "string", "The name of the server module to stop.", required: true)]
        private static ApiResponse StopServer(JObject p)
        {
            string serverName = p?["server_name"]?.ToString();
            if (string.IsNullOrEmpty(serverName))
                return ApiResponse.Fail("MISSING_PARAMS", "server_name is required");

            DXP.GlobalVars.Client?.StopServer(serverName, false);
            return ApiResponse.Ok(new JObject { ["success"] = true, ["server_name"] = serverName });
        }
    }
}
