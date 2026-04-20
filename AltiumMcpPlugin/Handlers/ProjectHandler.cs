using AltiumMcpPlugin.ApiServer;
using AltiumMcpPlugin.Utils;
using DXP;
using EDP;
using Newtonsoft.Json.Linq;
using SCH;
using System;
using System.Collections.Generic;
using System.IO;
using AltiumMcpPlugin.Mcp;

namespace AltiumMcpPlugin.Handlers
{
    internal static class ProjectHandler
    {
        internal static ApiResponse Handle(string action, JObject p)
        {
            switch (action)
            {
                case "create":                 return Create(p);
                case "open":                   return Open(p);
                case "save":                   return Save(p);
                case "close":                  return Close(p);
                case "get_documents":          return GetDocuments(p);
                case "add_document":           return AddDocument(p);
                case "remove_document":        return RemoveDocument(p);
                case "get_parameters":         return GetParameters(p);
                case "set_parameter":          return SetParameter(p);
                case "compile":                return Compile(p);
                case "get_focused":            return GetFocused();
                case "get_nets":               return GetNets(p);
                case "get_bom":                return GetBom(p);
                case "get_component_info":     return GetComponentInfo(p);
                case "export_pdf":             return ExportPdf(p);
                case "cross_probe":            return CrossProbe(p);
                case "get_design_stats":       return GetDesignStats(p);
                case "get_board_info":         return GetBoardInfo(p);
                case "annotate":               return Annotate(p);
                case "generate_output":        return GenerateOutput(p);
                case "export_step":            return ExportStep(p);
                case "export_dxf":             return ExportDxf(p);
                case "export_image":           return ExportImage(p);
                case "get_outjob_containers":  return GetOutjobContainers(p);
                case "run_outjob":             return RunOutjob(p);
                case "get_variants":           return GetVariants(p);
                case "get_active_variant":     return GetActiveVariant(p);
                case "set_active_variant":     return SetActiveVariant(p);
                case "create_variant":         return CreateVariant(p);
                case "get_open_projects":      return GetOpenProjects();
                case "save_all":               return SaveAll();
                case "get_messages":           return GetMessages(p);
                case "find_component":         return FindComponent(p);
                case "get_connectivity":       return GetConnectivity(p);
                case "import_document":        return ImportDocument(p);
                case "get_project_path":       return GetProjectPath();
                case "set_document_parameter": return SetDocumentParameter(p);
                case "compare_sch_pcb":        return CompareSchPcb();
                case "update_pcb":             return UpdatePcb();
                case "update_schematic":       return UpdateSchematic();
                case "get_design_differences": return GetDesignDifferences();
                case "lock_designator":        return LockDesignator(p);
                case "get_project_options":    return GetProjectOptions(p);
                case "load_project_sheets":    return LoadProjectSheets(p);
                default:
                    return ApiResponse.Fail("UNKNOWN_ACTION", $"Unknown project action: {action}");
            }
        }

        // Returns the project matching the given path, or the focused project if path is null/empty.
        private static IProject GetProject(IWorkspace ws, string path)
        {
            if (ws == null) return null;
            if (!string.IsNullOrEmpty(path))
            {
                for (int i = 0; i < ws.DM_ProjectCount(); i++)
                {
                    var proj = ws.DM_Projects(i);
                    if (proj?.DM_ProjectFullPath() == path) return proj;
                }
                return null;
            }
            return ws.DM_FocusedProject();
        }

        private static ISch_ServerInterface GetSchServer()
        {
            try { return DXP.GlobalVars.Client?.GetServerModuleByName("SCH") as ISch_ServerInterface; }
            catch { return null; }
        }

        // 1. create
        [McpTool("ProjectCreate", "Create a new Altium project.", "project.create")]
        [McpParam("project_path", "string", "Full path for the new project file.", required: true)]
        [McpParam("project_type", "string", "Project type: 'PCB' or 'FPGA'.")]
        private static ApiResponse Create(JObject p)
        {
            string projectPath = JsonUtils.Str(p, "project_path");
            if (string.IsNullOrEmpty(projectPath))
                return ApiResponse.Fail("MISSING_PARAMS", "project_path is required");

            DXP.Utils.RunCommand("WorkspaceManager:OpenObject", $"ObjectKind=Project|FileName={projectPath}");

            return ApiResponse.Ok(new JObject
            {
                ["success"] = true,
                ["project_path"] = projectPath
            });
        }

        // 2. open
        [McpTool("ProjectOpen", "Open an existing Altium project.", "project.open")]
        [McpParam("project_path", "string", "Full path to the project file.", required: true)]
        private static ApiResponse Open(JObject p)
        {
            string projectPath = JsonUtils.Str(p, "project_path");
            if (string.IsNullOrEmpty(projectPath))
                return ApiResponse.Fail("MISSING_PARAMS", "project_path is required");

            DXP.Utils.RunCommand("WorkspaceManager:OpenObject", $"ObjectKind=Project|FileName={projectPath}");

            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 3. save
        [McpTool("ProjectSave", "Save the current or specified project.", "project.save")]
        [McpParam("project_path", "string", "Optional project path. Uses focused project if omitted.")]
        private static ApiResponse Save(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");

            if (!string.IsNullOrEmpty(projectPath) && GetProject(workspace, projectPath) == null)
                return ApiResponse.Fail("NOT_FOUND", $"Project not found: {projectPath}");

            DXP.Utils.RunCommand("WorkspaceManager:SaveAll", "");
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 4. close
        [McpTool("ProjectClose", "Close the current or specified project.", "project.close")]
        [McpParam("project_path", "string", "Optional project path. Uses focused project if omitted.")]
        [McpParam("save", "boolean", "Whether to save before closing (default true).")]
        private static ApiResponse Close(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            bool save = JsonUtils.Bool(p, "save", true);

            var proj = GetProject(workspace, projectPath);
            if (proj == null && !string.IsNullOrEmpty(projectPath))
                return ApiResponse.Fail("NOT_FOUND", $"Project not found: {projectPath}");

            string path = proj?.DM_ProjectFullPath() ?? projectPath;
            if (save)
                DXP.Utils.RunCommand("WorkspaceManager:SaveAll", "");

            DXP.Utils.RunCommand("WorkspaceManager:CloseObject", $"ObjectKind=Project|FileName={path}");

            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 5. get_documents
        [McpTool("ProjectGetDocuments", "Get all documents in a project.", "project.get_documents")]
        [McpParam("project_path", "string", "Optional project path. Uses focused project if omitted.")]
        private static ApiResponse GetDocuments(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found. Open a project first.");

            var docs = new JArray();

            for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
            {
                var doc = proj.DM_LogicalDocuments(i);
                if (doc == null) continue;

                docs.Add(new JObject
                {
                    ["file_name"]     = Path.GetFileName(doc.DM_FileName()),
                    ["file_path"]     = doc.DM_FileName(),
                    ["document_kind"] = doc.DM_DocumentKind()
                });
            }

            return ApiResponse.Ok(docs);
        }

        // 6. add_document
        [McpTool("ProjectAddDocument", "Add a document to a project.", "project.add_document")]
        [McpParam("document_path", "string", "Full path of the document to add.", required: true)]
        [McpParam("project_path", "string", "Optional project path.")]
        [McpParam("document_kind", "string", "Document kind, e.g. 'Sch', 'PCB'.")]
        private static ApiResponse AddDocument(JObject p)
        {
            string docPath = JsonUtils.Str(p, "document_path");
            if (string.IsNullOrEmpty(docPath))
                return ApiResponse.Fail("MISSING_PARAMS", "document_path is required");

            DXP.Utils.RunCommand("WorkspaceManager:OpenObject", $"ObjectKind=Document|FileName={docPath}");

            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 7. remove_document
        [McpTool("ProjectRemoveDocument", "Remove a document from a project.", "project.remove_document")]
        [McpParam("document_path", "string", "Full path of the document to remove.", required: true)]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse RemoveDocument(JObject p)
        {
            string docPath = JsonUtils.Str(p, "document_path");
            if (string.IsNullOrEmpty(docPath))
                return ApiResponse.Fail("MISSING_PARAMS", "document_path is required");

            var client = DXP.GlobalVars.Client;
            var serverDoc = client.GetDocumentByPath(docPath);
            if (serverDoc == null)
                return ApiResponse.Fail("NOT_FOUND", $"Document not loaded: {docPath}");

            client.CloseDocument(serverDoc);
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 8. get_parameters
        [McpTool("ProjectGetParameters", "Get project parameters.", "project.get_parameters")]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse GetParameters(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            var parameters = new JArray();
            try
            {
                for (int i = 0; i < proj.DM_ManagedParameterCount(); i++)
                {
                    var param = proj.DM_ManagedParameters(i);
                    if (param != null)
                        parameters.Add(new JObject { ["name"] = param.DM_Name(), ["value"] = param.DM_Value() });
                }
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"Failed to read parameters: {ex.Message}");
            }

            return ApiResponse.Ok(parameters);
        }

        // 9. set_parameter
        [McpTool("ProjectSetParameter", "Set a project parameter value.", "project.set_parameter")]
        [McpParam("name", "string", "Parameter name.", required: true)]
        [McpParam("value", "string", "Parameter value.", required: true)]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse SetParameter(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            string name  = JsonUtils.Str(p, "name");
            string value = JsonUtils.Str(p, "value", "");

            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "name is required");

            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            projectPath = proj.DM_ProjectFullPath();

            try
            {
                bool found = false;
                for (int i = 0; i < proj.DM_ManagedParameterCount(); i++)
                {
                    var param = proj.DM_ManagedParameters(i);
                    if (param != null && param.DM_Name() == name)
                    {
                        param.DM_SetValue(value);
                        found = true;
                        break;
                    }
                }

                if (!found)
                    DXP.Utils.RunCommand("WorkspaceManager:DocumentAddParameter", $"ObjectKind=Project|Name={name}|Value={value}");

                DXP.Utils.RunCommand("WorkspaceManager:SaveObject", $"ObjectKind=Project|FileName={projectPath}");
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"Failed to set parameter: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject { ["success"] = true, ["name"] = name, ["value"] = value, ["project_path"] = projectPath });
        }

        // 10. compile
        [McpTool("ProjectCompile", "Compile the current or specified project.", "project.compile")]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse Compile(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            proj.DM_Compile();

            int violationCount = 0;
            try { violationCount = proj.DM_ViolationCount(); } catch { }

            return ApiResponse.Ok(new JObject { ["success"] = true, ["violation_count"] = violationCount });
        }

        // 11. get_focused
        [McpTool("ProjectGetFocused", "Get the currently focused project.", "project.get_focused")]
        private static ApiResponse GetFocused()
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available.");

            var proj = workspace.DM_FocusedProject();
            if (proj == null)
                return ApiResponse.Ok(new JObject());

            return ApiResponse.Ok(new JObject
            {
                ["project_name"]   = proj.DM_ProjectFileName(),
                ["project_path"]   = proj.DM_ProjectFullPath(),
                ["document_count"] = proj.DM_LogicalDocumentCount()
            });
        }

        // 12. get_nets
        [McpTool("ProjectGetNets", "Get net-to-pin connectivity from the compiled project.", "project.get_nets")]
        [McpParam("project_path", "string", "Optional project path.")]
        [McpParam("component", "string", "Filter by component designator.")]
        [McpParam("net_name", "string", "Filter by net name.")]
        [McpParam("start", "integer", "Zero-based index of the first pin to return (default 0).")]
        [McpParam("count", "integer", "Max pins to return per page (default inf).")]
        private static ApiResponse GetNets(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available.");

            string projectPath = JsonUtils.Str(p, "project_path");
            string filterComp  = JsonUtils.Str(p, "component");
            string filterNet   = JsonUtils.Str(p, "net_name");
            int start          = JsonUtils.Int(p, "start", 0);
            int pageSize       = JsonUtils.Int(p, "count", 0);

            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No project found.");

            proj.DM_Compile();

            var pins       = new JArray();
            int totalCount = 0;

            for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
            {
                var doc = proj.DM_LogicalDocuments(i);
                if (doc == null) continue;

                for (int j = 0; j < doc.DM_ComponentCount(); j++)
                {
                    var comp = doc.DM_Components(j);
                    if (comp == null) continue;

                    string designator = comp.DM_PhysicalDesignator() ?? "";
                    if (!string.IsNullOrEmpty(filterComp) && designator != filterComp) continue;

                    for (int k = 0; k < comp.DM_PinCount(); k++)
                    {
                        var pin = comp.DM_Pins(k);
                        if (pin == null) continue;

                        string netName = pin.DM_FlattenedNetName() ?? "";
                        if (!string.IsNullOrEmpty(filterNet) && netName != filterNet) continue;

                        int idx = totalCount++;
                        if (idx >= start && (pins.Count < pageSize || pageSize == 0))
                        {
                            pins.Add(new JObject
                            {
                                ["component"] = designator,
                                ["pin"]       = pin.DM_PinNumber() ?? "",
                                ["pin_name"]  = pin.DM_PinName() ?? "",
                                ["net"]       = netName
                            });
                        }
                    }
                }
            }

            return ApiResponse.Ok(new JObject
            {
                ["pins"]        = pins,
                ["start"]       = start,
                ["results"]     = pins.Count,
                ["total_count"] = totalCount
            });
        }

        // 13. get_bom
        [McpTool("ProjectGetBom", "Get a Bill of Materials (BOM) for the project.", "project.get_bom")]
        [McpParam("project_path", "string", "Optional project path.")]
        [McpParam("start", "integer", "Zero-based index of the first component to return (default 0).")]
        [McpParam("count", "integer", "Max components to return per page (default 1000).")]
        private static ApiResponse GetBom(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            int start    = JsonUtils.Int(p, "start", 0);
            int pageSize = JsonUtils.Int(p, "count", 1000);

            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            proj.DM_Compile();

            var components = new JArray();
            int totalCount = 0;

            try
            {
                for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
                {
                    var doc = proj.DM_LogicalDocuments(i);
                    if (doc == null) continue;

                    for (int j = 0; j < doc.DM_ComponentCount(); j++)
                    {
                        var comp = doc.DM_Components(j);
                        if (comp == null) continue;

                        int idx = totalCount++;
                        if (idx >= start && components.Count < pageSize)
                        {
                            string designator = comp.DM_PhysicalDesignator() ?? "";
                            string comment    = comp.DM_Comment() ?? "";
                            string footprint  = comp.DM_Footprint() ?? "";
                            string libRef     = comp.DM_LibraryReference() ?? "";

                            var pins = new JArray();
                            for (int k = 0; k < comp.DM_PinCount(); k++)
                            {
                                var pin = comp.DM_Pins(k);
                                if (pin == null) continue;
                                pins.Add(new JObject
                                {
                                    ["pin"]  = pin.DM_PinNumber() ?? "",
                                    ["name"] = pin.DM_PinName() ?? "",
                                    ["net"]  = pin.DM_FlattenedNetName() ?? ""
                                });
                            }

                            components.Add(new JObject
                            {
                                ["designator"] = designator,
                                ["comment"]    = comment,
                                ["footprint"]  = footprint,
                                ["lib_ref"]    = libRef,
                                ["pins"]       = pins
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"BOM generation failed: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject
            {
                ["components"]  = components,
                ["start"]       = start,
                ["count"]       = components.Count,
                ["total_count"] = totalCount
            });
        }

        // 14. get_component_info
        [McpTool("ProjectGetComponentInfo", "Get detailed info about a specific component by designator.", "project.get_component_info")]
        [McpParam("designator", "string", "Component designator.", required: true)]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse GetComponentInfo(JObject p)
        {
            var workspace  = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            string designator  = JsonUtils.Str(p, "designator");
            if (string.IsNullOrEmpty(designator))
                return ApiResponse.Fail("MISSING_PARAMS", "designator is required");

            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No project found.");

            proj.DM_Compile();

            for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
            {
                var doc = proj.DM_LogicalDocuments(i);
                if (doc == null) continue;

                for (int j = 0; j < doc.DM_ComponentCount(); j++)
                {
                    var comp = doc.DM_Components(j);
                    if (comp == null) continue;
                    if (comp.DM_PhysicalDesignator() != designator) continue;

                    var pins = new JArray();
                    for (int k = 0; k < comp.DM_PinCount(); k++)
                    {
                        var pin = comp.DM_Pins(k);
                        if (pin == null) continue;
                        pins.Add(new JObject
                        {
                            ["pin"]  = pin.DM_PinNumber(),
                            ["name"] = pin.DM_PinName(),
                            ["net"]  = pin.DM_FlattenedNetName()
                        });
                    }

                    var compParams = new JObject();
                    try
                    {
                        for (int k = 0; k < comp.DM_ParameterCount(); k++)
                        {
                            var param = comp.DM_Parameters(k);
                            if (param == null) continue;
                            compParams[param.DM_Name()] = param.DM_Value();
                        }
                    }
                    catch { }

                    return ApiResponse.Ok(new JObject
                    {
                        ["designator"] = designator,
                        ["comment"]    = comp.DM_Comment() ?? "",
                        ["footprint"]  = comp.DM_Footprint() ?? "",
                        ["lib_ref"]    = comp.DM_LibraryReference() ?? "",
                        ["sheet"]      = doc.DM_FileName(),
                        ["parameters"] = compParams,
                        ["pins"]       = pins
                    });
                }
            }

            return ApiResponse.Fail("NOT_FOUND", $"Component not found: {designator}");
        }

        // 15. export_pdf
        [McpTool("ProjectExportPdf", "Export the schematic to PDF.", "project.export_pdf")]
        [McpParam("output_path", "string", "Output PDF file path.", required: true)]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse ExportPdf(JObject p)
        {
            string outputPath = JsonUtils.Str(p, "output_path");
            if (string.IsNullOrEmpty(outputPath))
                return ApiResponse.Fail("MISSING_PARAMS", "output_path is required");

            try
            {
                DXP.Utils.RunCommand("Sch:PrintAll", $"FileName={outputPath}");
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"PDF export failed: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject { ["success"] = true, ["output_path"] = outputPath });
        }

        // 16. cross_probe
        [McpTool("ProjectCrossProbe", "Cross-probe to a component by designator, highlighting it in the schematic and PCB.", "project.cross_probe")]
        [McpParam("designator", "string", "Component designator to cross-probe.", required: true)]
        private static ApiResponse CrossProbe(JObject p)
        {
            string designator = JsonUtils.Str(p, "designator");
            if (string.IsNullOrEmpty(designator))
                return ApiResponse.Fail("MISSING_PARAMS", "designator is required");

            try
            {
                DXP.Utils.RunCommand("SchInspector:CrossProbe", $"Designator={designator}");
            }
            catch
            {
                try
                {
                    DXP.Utils.RunCommand("PCB:CrossProbe", $"Designator={designator}");
                }
                catch (Exception ex)
                {
                    return ApiResponse.Fail("ERROR", $"Cross probe failed: {ex.Message}");
                }
            }

            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 17. get_design_stats
        [McpTool("ProjectGetDesignStats", "Get project design statistics (sheets, components, pins).", "project.get_design_stats")]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse GetDesignStats(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            proj.DM_Compile();

            int docCount = 0, compCount = 0, pinCount = 0;
            for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
            {
                var doc = proj.DM_LogicalDocuments(i);
                if (doc == null) continue;
                docCount++;

                for (int j = 0; j < doc.DM_ComponentCount(); j++)
                {
                    var comp = doc.DM_Components(j);
                    if (comp == null) continue;
                    compCount++;
                    pinCount += comp.DM_PinCount();
                }
            }

            return ApiResponse.Ok(new JObject
            {
                ["sheets"]     = docCount,
                ["components"] = compCount,
                ["pins"]       = pinCount
            });
        }

        // 18. get_board_info
        [McpTool("ProjectGetBoardInfo", "Get PCB board info (name, path) for the focused project.", "project.get_board_info")]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse GetBoardInfo(JObject p)
        {
            PCB.IPCB_ServerInterface pcbServer = null;
            try { pcbServer = DXP.GlobalVars.Client?.GetServerModuleByName("PCB") as PCB.IPCB_ServerInterface; }
            catch { }

            if (pcbServer == null)
                return ApiResponse.Fail("NO_PCB", "No PCB document is active.");

            var board = PCB.IPCB_ServerInterfaceHelper.GetCurrentPCBBoard(pcbServer);
            if (board == null)
                return ApiResponse.Fail("NO_PCB", "No PCB document is active.");

            var outline = new JArray();
            try
            {
                var boardOutline = board.Internal_GetState_BoardOutline() as PCB.IPCB_BoardOutline;
                if (boardOutline != null)
                {
                    int ptCount = boardOutline.GetState_PointCount();
                    for (int i = 0; i < ptCount; i++)
                    {
                        try
                        {
                            var seg = boardOutline.Internal_GetState_Segments(i);
                            if (seg != null)
                                outline.Add(new JObject { ["x"] = seg.GetVx() / 10000, ["y"] = seg.GetVy() / 10000 });
                        }
                        catch { }
                    }
                }
            }
            catch { }

            var layers = new JArray();
            try
            {
                var layerStack = board.Internal_GetState_LayerStack_V7() as PCB.IPCB_LayerStack_V7;
                if (layerStack != null)
                {
                    var layerObj = PCB.IPCB_LayerStack_V7Helper.FirstLayer(layerStack);
                    while (layerObj != null)
                    {
                        try
                        {
                            var layerID = layerObj.Internal_V7_LayerID();
                            if (board.GetState_LayerIsUsed(layerID))
                            {
                                string layerName = layerObj.GetState_LayerName();
                                if (!string.IsNullOrEmpty(layerName))
                                    layers.Add(layerName);
                            }
                        }
                        catch { }
                        layerObj = PCB.IPCB_LayerStack_V7Helper.NextLayer(layerStack, layerObj);
                    }
                }
            }
            catch { }

            var data = new JObject();
            try { data["origin_x"] = board.GetState_XOrigin() / 10000; } catch { }
            try { data["origin_y"] = board.GetState_YOrigin() / 10000; } catch { }
            data["outline"] = outline;
            data["layers"]  = layers;

            return ApiResponse.Ok(data);
        }

        // 19. annotate
        [McpTool("ProjectAnnotate", "Annotate (auto-assign designators to) components in the project schematic(s).", "project.annotate")]
        [McpParam("project_path", "string", "Optional project path.")]
        [McpParam("order", "string", "Sort order: 'down_then_across' (default), 'across_then_down', 'none' (reset to prefix?).")]
        private static ApiResponse Annotate(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            string order = JsonUtils.Str(p, "order", "down_then_across");
            if (string.IsNullOrEmpty(order)) order = "down_then_across";

            var schServer = GetSchServer();
            if (schServer == null)
                return ApiResponse.Fail("NO_SCH_SERVER", "Schematic server is not available.");

            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            proj.DM_Compile();

            // Parallel collections: component, prefix, X, Y, docIndex
            var compList   = new List<ISch_Component>();
            var prefixes   = new List<string>();
            var xCoords    = new List<int>();
            var yCoords    = new List<int>();
            var docIndices = new List<int>();
            var touchedDocs = new List<ISch_Document>();

            int renameCount = 0, resetCount = 0, skipCount = 0;

            // Pass 1: collect components from every loaded SCH document
            for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
            {
                var doc = proj.DM_LogicalDocuments(i);
                if (doc == null || doc.DM_DocumentKind() != "SCH") continue;

                ISch_Document schDoc = null;
                try { schDoc = schServer.GetSchDocumentByPath(doc.DM_FileName()); }
                catch { }
                if (schDoc == null) continue;

                touchedDocs.Add(schDoc);

                var iter = schDoc.SchIterator_Create();
                iter.AddFilter_ObjectSet(new TObjectSet(TObjectId.eSchComponent));
                try
                {
                    var obj = iter.FirstSchObject() as ISch_Component;
                    while (obj != null)
                    {
                        try
                        {
                            if (obj.GetState_DesignatorLocked())
                            {
                                skipCount++;
                            }
                            else if (order == "none")
                            {
                                // Reset to prefix?
                                var des = obj.GetState_SchDesignator();
                                if (des != null)
                                {
                                    string prefix = ExtractDesignatorPrefix(des.GetState_Text() ?? "");
                                    des.SetState_Text(prefix + "?");
                                    resetCount++;
                                }
                            }
                            else
                            {
                                var des = obj.GetState_SchDesignator();
                                string prefix = ExtractDesignatorPrefix(des?.GetState_Text() ?? "");
                                var loc = (obj as ISch_GraphicalObject).GetState_Location();
                                compList.Add(obj);
                                prefixes.Add(prefix);
                                xCoords.Add(loc.X);
                                yCoords.Add(loc.Y);
                                docIndices.Add(i);
                            }
                        }
                        catch { }
                        obj = iter.NextSchObject() as ISch_Component;
                    }
                }
                finally { schDoc.SchIterator_Destroy(ref iter); }

                if (order == "none") schDoc.GraphicallyInvalidate();
            }

            if (order == "none")
                return ApiResponse.Ok(new JObject
                {
                    ["success"] = true, ["order"] = "none",
                    ["reset"] = resetCount, ["skipped_locked"] = skipCount,
                    ["documents_processed"] = touchedDocs.Count, ["programmatic"] = true
                });

            // Pass 2: sort parallel arrays by annotation order
            int total = compList.Count;
            for (int i = 0; i < total - 1; i++)
            {
                for (int j = 0; j < total - 1 - i; j++)
                {
                    if (CompareAnnotationOrder(order, xCoords[j], yCoords[j], docIndices[j],
                                                      xCoords[j+1], yCoords[j+1], docIndices[j+1]) > 0)
                    {
                        // Swap all parallel arrays
                        var tmpComp = compList[j]; compList[j] = compList[j+1]; compList[j+1] = tmpComp;
                        var tmpPfx  = prefixes[j]; prefixes[j] = prefixes[j+1]; prefixes[j+1] = tmpPfx;
                        var tmpX    = xCoords[j]; xCoords[j] = xCoords[j+1]; xCoords[j+1] = tmpX;
                        var tmpY    = yCoords[j]; yCoords[j] = yCoords[j+1]; yCoords[j+1] = tmpY;
                        var tmpD    = docIndices[j]; docIndices[j] = docIndices[j+1]; docIndices[j+1] = tmpD;
                    }
                }
            }

            // Pass 3: assign designators
            var prefixCounters = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < total; i++)
            {
                string pfx = prefixes[i];
                if (!prefixCounters.TryGetValue(pfx, out int counter)) counter = 0;
                counter++;
                prefixCounters[pfx] = counter;

                try
                {
                    var des = compList[i].GetState_SchDesignator();
                    if (des != null) { des.SetState_Text(pfx + counter); renameCount++; }
                }
                catch { }
            }

            // Invalidate all touched documents
            foreach (var schDoc in touchedDocs)
                try { schDoc.GraphicallyInvalidate(); } catch { }

            return ApiResponse.Ok(new JObject
            {
                ["success"]            = true,
                ["order"]              = order,
                ["renamed"]            = renameCount,
                ["skipped_locked"]     = skipCount,
                ["documents_processed"] = touchedDocs.Count,
                ["programmatic"]       = true
            });
        }

        private static string ExtractDesignatorPrefix(string text)
        {
            if (string.IsNullOrEmpty(text)) return "U";
            int i = 0;
            while (i < text.Length && !char.IsDigit(text[i]) && text[i] != '?') i++;
            string prefix = text.Substring(0, i);
            return string.IsNullOrEmpty(prefix) ? "U" : prefix;
        }

        private static int CompareAnnotationOrder(string order, int ax, int ay, int aDoc, int bx, int by, int bDoc)
        {
            // Sort by document index first — keep designators contiguous per sheet
            if (aDoc != bDoc) return aDoc.CompareTo(bDoc);
            switch (order)
            {
                case "down_then_across":
                    // Primary: Y descending (top first), secondary: X ascending (left first)
                    if (ay != by) return by.CompareTo(ay);
                    return ax.CompareTo(bx);
                case "up_then_across":
                    // Primary: Y ascending (bottom first), secondary: X ascending (left first)
                    if (ay != by) return ay.CompareTo(by);
                    return ax.CompareTo(bx);
                case "across_then_down":
                    // Primary: X ascending (left first), secondary: Y descending (top first)
                    if (ax != bx) return ax.CompareTo(bx);
                    return by.CompareTo(ay);
                case "across_then_up":
                    // Primary: X ascending (left first), secondary: Y ascending (bottom first)
                    if (ax != bx) return ax.CompareTo(bx);
                    return ay.CompareTo(by);
                default:
                    if (ay != by) return by.CompareTo(ay);
                    return ax.CompareTo(bx);
            }
        }

        // 20. generate_output
        [McpTool("ProjectGenerateOutput", "Generate output using an OutJob file.", "project.generate_output")]
        [McpParam("outjob_path", "string", "Path to the OutJob file.", required: true)]
        [McpParam("container_name", "string", "Optional output container name.")]
        private static ApiResponse GenerateOutput(JObject p)
        {
            string outjobPath     = JsonUtils.Str(p, "outjob_path");
            string containerName  = JsonUtils.Str(p, "container_name", "");
            if (string.IsNullOrEmpty(outjobPath))
                return ApiResponse.Fail("MISSING_PARAMS", "outjob_path is required");

            try
            {
                string runParams = $"ObjectKind=OutputJob|FileName={outjobPath}";
                if (!string.IsNullOrEmpty(containerName))
                    runParams += $"|ContainerName={containerName}";
                DXP.Utils.RunCommand("WorkspaceManager:GenerateOutput", runParams);
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"Generate output failed: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 21. export_step
        [McpTool("ProjectExportStep", "Export the PCB design as a STEP 3D file.", "project.export_step")]
        [McpParam("output_path", "string", "Optional output STEP file path.")]
        private static ApiResponse ExportStep(JObject p)
        {
            string outputPath = JsonUtils.Str(p, "output_path");

            try
            {
                string runParams = string.IsNullOrEmpty(outputPath) ? "" : $"FileName={outputPath}";
                DXP.Utils.RunCommand("PCB:ExportSTEP3D", runParams);
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"STEP export failed: {ex.Message}");
            }

            var result = new JObject { ["success"] = true };
            if (!string.IsNullOrEmpty(outputPath)) result["output_path"] = outputPath;
            return ApiResponse.Ok(result);
        }

        // 22. export_dxf
        [McpTool("ProjectExportDxf", "Export the PCB design as a DXF file.", "project.export_dxf")]
        [McpParam("output_path", "string", "Optional output DXF file path.")]
        private static ApiResponse ExportDxf(JObject p)
        {
            string outputPath = JsonUtils.Str(p, "output_path");

            try
            {
                string runParams = string.IsNullOrEmpty(outputPath) ? "" : $"FileName={outputPath}";
                DXP.Utils.RunCommand("PCB:ExportToAutoCAD", runParams);
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"DXF export failed: {ex.Message}");
            }

            var result = new JObject { ["success"] = true };
            if (!string.IsNullOrEmpty(outputPath)) result["output_path"] = outputPath;
            return ApiResponse.Ok(result);
        }

        // 23. export_image
        [McpTool("ProjectExportImage", "Export the active PCB document as an image (PNG, JPG, or BMP).", "project.export_image")]
        [McpParam("output_path", "string", "Absolute path for the output image file.", required: true)]
        [McpParam("format", "string", "Image format: 'PNG', 'JPG', or 'BMP'.")]
        private static ApiResponse ExportImage(JObject p)
        {
            string outputPath = JsonUtils.Str(p, "output_path");
            string format     = (JsonUtils.Str(p, "format", "PNG") ?? "PNG").ToUpperInvariant();
            if (string.IsNullOrEmpty(outputPath))
                return ApiResponse.Fail("MISSING_PARAMS", "output_path is required");

            try
            {
                string process;
                switch (format)
                {
                    case "BMP":            process = "PCB:ExportBMP";  break;
                    case "JPG":
                    case "JPEG":           process = "PCB:ExportJPEG"; break;
                    default:               process = "PCB:ExportPNG";  break;
                }

                DXP.Utils.RunCommand(process, $"FileName={outputPath}|Format={format}");
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"Image export failed: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject { ["success"] = true, ["output_path"] = outputPath });
        }

        // 24. get_outjob_containers — parse OutJob INI file directly
        [McpTool("ProjectGetOutjobContainers", "List output containers defined in an OutJob file.", "project.get_outjob_containers")]
        [McpParam("outjob_path", "string", "Path to the OutJob file. Auto-discovered from the focused project if omitted.")]
        private static ApiResponse GetOutjobContainers(JObject p)
        {
            string outjobPath = JsonUtils.Str(p, "outjob_path");

            // Auto-discover from focused project if not specified
            if (string.IsNullOrEmpty(outjobPath))
            {
                var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
                var proj = workspace?.DM_FocusedProject();
                if (proj != null)
                {
                    for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
                    {
                        var doc = proj.DM_LogicalDocuments(i);
                        if (doc != null && doc.DM_DocumentKind() == "OUTPUTJOB")
                        {
                            outjobPath = doc.DM_FileName();
                            break;
                        }
                    }
                }
            }

            if (string.IsNullOrEmpty(outjobPath))
                return ApiResponse.Fail("NO_OUTJOB", "No OutJob document found. Provide outjob_path or ensure one is in the project.");

            if (!File.Exists(outjobPath))
                return ApiResponse.Fail("FILE_NOT_FOUND", $"OutJob file not found: {outjobPath}");

            // OutJob files are INI format — parse OutputGroup sections
            var lines = File.ReadAllLines(outjobPath);
            var iniSections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            string currentSection = null;

            foreach (var line in lines)
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                {
                    currentSection = trimmed.Substring(1, trimmed.Length - 2);
                    iniSections[currentSection] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
                else if (currentSection != null)
                {
                    int eq = trimmed.IndexOf('=');
                    if (eq > 0)
                    {
                        string key = trimmed.Substring(0, eq).Trim();
                        string val = trimmed.Substring(eq + 1).Trim();
                        iniSections[currentSection][key] = val;
                    }
                }
            }

            var containers = new JArray();
            for (int g = 1; ; g++)
            {
                string section = $"OutputGroup{g}";
                if (!iniSections.TryGetValue(section, out var groupKeys)) break;

                string firstMedium = groupKeys.TryGetValue("OutputMedium1", out var fm) ? fm : "";
                if (string.IsNullOrEmpty(firstMedium)) break;

                for (int j = 1; ; j++)
                {
                    string medKey  = $"OutputMedium{j}";
                    string typeKey = $"OutputMedium{j}_Type";

                    string containerName = groupKeys.TryGetValue(medKey, out var cn) ? cn : "";
                    if (string.IsNullOrEmpty(containerName)) break;

                    string containerType = groupKeys.TryGetValue(typeKey, out var ct) ? ct : "";

                    containers.Add(new JObject
                    {
                        ["name"]  = containerName,
                        ["type"]  = containerType,
                        ["group"] = g
                    });
                }
            }

            return ApiResponse.Ok(new JObject { ["outjob_path"] = outjobPath, ["containers"] = containers });
        }

        // 25. run_outjob
        [McpTool("ProjectRunOutjob", "Run an OutJob output container to generate outputs.", "project.run_outjob")]
        [McpParam("outjob_path", "string", "Absolute path to the OutJob file.", required: true)]
        [McpParam("container_name", "string", "Output container name to run (runs all if omitted).")]
        private static ApiResponse RunOutjob(JObject p)
        {
            string outjobPath    = JsonUtils.Str(p, "outjob_path");
            string containerName = JsonUtils.Str(p, "container_name", "");
            if (string.IsNullOrEmpty(outjobPath))
                return ApiResponse.Fail("MISSING_PARAMS", "outjob_path is required");

            try
            {
                string runParams2 = $"ObjectKind=OutputJob|FileName={outjobPath}";
                if (!string.IsNullOrEmpty(containerName))
                    runParams2 += $"|ContainerName={containerName}";
                DXP.Utils.RunCommand("WorkspaceManager:GenerateOutput", runParams2);
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"RunOutjob failed: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 26. get_variants
        [McpTool("ProjectGetVariants", "Get all design variants defined in the project.", "project.get_variants")]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse GetVariants(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            proj.DM_Compile();

            var variants = new JArray();
            try
            {
                for (int i = 0; i < proj.DM_ProjectVariantCount(); i++)
                {
                    var variant = proj.DM_ProjectVariants(i);
                    if (variant == null) continue;

                    var variations = new JArray();
                    try
                    {
                        for (int j = 0; j < variant.DM_VariationCount(); j++)
                        {
                            var compVar = IProjectVariantHelper.DM_Variations(variant, j);
                            if (compVar == null) continue;

                            int kindInt = compVar.Internal_DM_VariationKind();
                            string kindStr = kindInt == 0 ? "Fitted"
                                          : kindInt == 1 ? "Not Fitted"
                                          : kindInt == 2 ? "Alternate"
                                          : $"Unknown({kindInt})";

                            var parameters = new JArray();
                            try
                            {
                                for (int k = 0; k < compVar.DM_VariationCount(); k++)
                                {
                                    var paramVar = IComponentVariationHelper.DM_Variations(compVar, k);
                                    if (paramVar == null) continue;
                                    parameters.Add(new JObject
                                    {
                                        ["name"]  = paramVar.DM_ParameterName() ?? "",
                                        ["value"] = paramVar.DM_VariedValue() ?? ""
                                    });
                                }
                            }
                            catch { }

                            variations.Add(new JObject
                            {
                                ["designator"]     = compVar.DM_PhysicalDesignator() ?? "",
                                ["kind"]           = kindStr,
                                ["alternate_part"] = compVar.DM_AlternatePart() ?? "",
                                ["parameters"]     = parameters
                            });
                        }
                    }
                    catch { }

                    variants.Add(new JObject
                    {
                        ["name"]        = variant.DM_Name() ?? "",
                        ["description"] = variant.DM_Description() ?? "",
                        ["variations"]  = variations
                    });
                }
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"Failed to get variants: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject { ["variants"] = variants, ["count"] = variants.Count });
        }

        // 27. get_active_variant
        [McpTool("ProjectGetActiveVariant", "Get the currently active design variant.", "project.get_active_variant")]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse GetActiveVariant(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            try
            {
                var variant = proj.DM_CurrentProjectVariant();
                if (variant != null)
                    return ApiResponse.Ok(new JObject { ["name"] = variant.DM_Name(), ["description"] = variant.DM_Description() });
            }
            catch { }

            return ApiResponse.Ok(new JObject { ["name"] = "[No Variations]", ["description"] = "Base design, no variant active" });
        }

        // 28. set_active_variant
        [McpTool("ProjectSetActiveVariant", "Set the active design variant by name.", "project.set_active_variant")]
        [McpParam("variant_name", "string", "Variant name to activate.", required: true)]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse SetActiveVariant(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            string variantName = JsonUtils.Str(p, "variant_name");
            if (string.IsNullOrEmpty(variantName))
                return ApiResponse.Fail("MISSING_PARAMS", "variant_name is required");

            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            try
            {
                for (int i = 0; i < proj.DM_ProjectVariantCount(); i++)
                {
                    var variant = proj.DM_ProjectVariants(i);
                    if (variant != null && string.Equals(variant.DM_Description(), variantName, StringComparison.OrdinalIgnoreCase))
                    {
                        DXP.Utils.RunCommand("WorkspaceManager:SetActiveVariant", $"VariantName={variantName}");
                        return ApiResponse.Ok(new JObject { ["success"] = true });
                    }
                }
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"Failed to set active variant: {ex.Message}");
            }

            return ApiResponse.Fail("NOT_FOUND", $"Variant '{variantName}' not found.");
        }

        // 29. create_variant
        [McpTool("ProjectCreateVariant", "Create a new design variant in the project.", "project.create_variant")]
        [McpParam("name", "string", "Variant name.", required: true)]
        [McpParam("description", "string", "Variant description.")]
        private static ApiResponse CreateVariant(JObject p)
        {
            string name        = JsonUtils.Str(p, "name");
            string description = JsonUtils.Str(p, "description", "");
            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "name is required");

            try
            {
                DXP.Utils.RunCommand("WorkspaceManager:CreateVariant", $"VariantName={name}|Description={description}");
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"Create variant failed: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 30. get_open_projects
        [McpTool("ProjectGetOpenProjects", "Get all projects currently open in the workspace.", "project.get_open_projects")]
        private static ApiResponse GetOpenProjects()
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available.");

            var projects = new JArray();

            for (int i = 0; i < workspace.DM_ProjectCount(); i++)
            {
                var proj = workspace.DM_Projects(i);
                if (proj == null) continue;
                projects.Add(new JObject
                {
                    ["project_name"]   = proj.DM_ProjectFileName(),
                    ["project_path"]   = proj.DM_ProjectFullPath(),
                    ["document_count"] = proj.DM_LogicalDocumentCount()
                });
            }

            return ApiResponse.Ok(new JObject { ["projects"] = projects, ["count"] = workspace.DM_ProjectCount() });
        }

        // 31. save_all
        [McpTool("ProjectSaveAll", "Save all open documents and projects.", "project.save_all")]
        private static ApiResponse SaveAll()
        {
            DXP.Utils.RunCommand("WorkspaceManager:SaveAll", "");
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 32. get_messages — Messages panel + DM violations
        [McpTool("ProjectGetMessages", "Get messages from the Altium Messages panel and project violations.", "project.get_messages")]
        [McpParam("project_path", "string", "Optional project path. Defaults to focused project.")]
        [McpParam("include_suppressed", "boolean", "Include suppressed violations. Defaults to false.")]
        [McpParam("verbose", "boolean", "Include all violation fields. Defaults to false (only detail, severity, source).")]
        private static ApiResponse GetMessages(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available.");

            string projectPath     = JsonUtils.Str(p, "project_path");
            bool includeSuppressed = p?["include_suppressed"]?.Value<bool>() ?? false;
            bool verbose           = p?["verbose"]?.Value<bool>() ?? false;
            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No project found.");

            // --- Panel messages via IDXPMessagesManager ---
            var panelMessages = new JArray();
            try
            {
                proj.DM_Compile();

                var mgr = workspace.DM_MessagesManager();
                if (mgr != null)
                {
                    int count = mgr.MessagesCount();
                    for (int i = 0; i < count; i++)
                    {
                        var item = mgr.Messages(i);
                        if (item == null) continue;

                        string cls = "", text = "", src = "", doc = "";
                        int imgIdx = 0;
                        try { cls    = item.GetMsgClass()   ?? ""; } catch { }
                        try { text   = item.GetText()        ?? ""; } catch { }
                        try { src    = item.GetSource()      ?? ""; } catch { }
                        try { doc    = item.GetDocument()    ?? ""; } catch { }
                        try { imgIdx = item.GetImageIndex();        } catch { }

                        panelMessages.Add(new JObject
                        {
                            ["class"]       = cls,
                            ["text"]        = text,
                            ["source"]      = src,
                            ["document"]    = doc,
                            ["image_index"] = imgIdx
                        });
                    }
                }
            }
            catch { }

            // --- DM violations (compile first to populate) ---
            var violations = new JArray();
            try
            {
                proj.DM_Compile();

                for (int i = 0; i < proj.DM_ViolationCount(); i++)
                {
                    var v = proj.DM_Violations(i);
                    if (v == null) continue;

                    bool isSuppressed = false;
                    try { isSuppressed = v.DM_IsSuppressed(); } catch { }
                    if (isSuppressed && !includeSuppressed) continue;

                    string detail = "", source = "", severity = "";
                    try { detail    = v.DM_DetailString()      ?? ""; } catch { }
                    try { source    = v.DM_OwnerDocumentName() ?? ""; } catch { }
                    try { severity  = v.DM_ErrorLevel().ToString().Replace("eErrorLevel", ""); } catch { }

                    var entry = new JObject
                    {
                        ["detail"]    = detail,
                        ["severity"]  = severity,
                        ["source"]    = source
                    };

                    if (verbose)
                    {
                        string message = "", description = "", kind = "", location = "", documentPath = "";
                        int imageIndex = 0;
                        try { message      = v.DM_ShortDescriptorString() ?? ""; } catch { }
                        try { description  = v.DM_LongDescriptorString()  ?? ""; } catch { }
                        try { kind         = v.DM_ErrorKind().ToString().Replace("eError_", ""); } catch { }
                        try { location     = v.DM_LocationString()        ?? ""; } catch { }
                        try { documentPath = v.DM_OwnerDocumentFullPath() ?? ""; } catch { }
                        try { imageIndex   = v.DM_ImageIndex();                  } catch { }

                        entry["message"]       = message;
                        entry["description"]   = description;
                        entry["kind"]          = kind;
                        entry["location"]      = location;
                        entry["document_path"] = documentPath;
                        entry["image_index"]   = imageIndex;
                        entry["suppressed"]    = isSuppressed;
                    }

                    violations.Add(entry);
                }
            }
            catch { }

            return ApiResponse.Ok(new JObject
            {
                ["messages"]          = panelMessages,
                ["message_count"]     = panelMessages.Count,
                ["violations"]        = violations,
                ["violation_count"]   = violations.Count
            });
        }

        // 33. find_component
        [McpTool("ProjectFindComponent", "Search for components by designator or comment across all schematic documents.", "project.find_component")]
        [McpParam("search_text", "string", "Search query string.", required: true)]
        [McpParam("search_by", "string", "Field to match: designator (default), comment, value.")]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse FindComponent(JObject p)
        {
            var workspace  = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            string searchText  = JsonUtils.Str(p, "search_text");
            string searchBy    = JsonUtils.Str(p, "search_by", "designator");

            if (string.IsNullOrEmpty(searchText))
                return ApiResponse.Fail("MISSING_PARAMS", "search_text is required");

            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No project found.");

            proj.DM_Compile();

            var results    = new JArray();
            string upper   = searchText.ToUpperInvariant();

            for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
            {
                var doc = proj.DM_LogicalDocuments(i);
                if (doc == null) continue;

                for (int j = 0; j < doc.DM_ComponentCount(); j++)
                {
                    var comp = doc.DM_Components(j);
                    if (comp == null) continue;

                    string matchValue = (searchBy == "value" || searchBy == "comment")
                        ? comp.DM_Comment() ?? ""
                        : comp.DM_PhysicalDesignator() ?? "";

                    if (!matchValue.ToUpperInvariant().Contains(upper)) continue;

                    int locX = 0, locY = 0;
                    try { locX = comp.DM_LocationX(); locY = comp.DM_LocationY(); } catch { }

                    results.Add(new JObject
                    {
                        ["designator"] = comp.DM_PhysicalDesignator() ?? "",
                        ["comment"]    = comp.DM_Comment() ?? "",
                        ["footprint"]  = comp.DM_Footprint() ?? "",
                        ["lib_ref"]    = comp.DM_LibraryReference() ?? "",
                        ["sheet"]      = doc.DM_FileName(),
                        ["location_x"] = locX,
                        ["location_y"] = locY
                    });
                }
            }

            return ApiResponse.Ok(new JObject
            {
                ["results"]     = results,
                ["count"]       = results.Count,
                ["search_text"] = searchText,
                ["search_by"]   = searchBy
            });
        }

        // 34. get_connectivity
        [McpTool("ProjectGetConnectivity", "Get pin-to-net connectivity for a specific component by designator.", "project.get_connectivity")]
        [McpParam("designator", "string", "Component designator.", required: true)]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse GetConnectivity(JObject p)
        {
            var workspace  = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            string designator  = JsonUtils.Str(p, "designator");

            if (string.IsNullOrEmpty(designator))
                return ApiResponse.Fail("MISSING_PARAMS", "designator is required");

            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No project found.");

            proj.DM_Compile();

            for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
            {
                var doc = proj.DM_LogicalDocuments(i);
                if (doc == null) continue;

                for (int j = 0; j < doc.DM_ComponentCount(); j++)
                {
                    var comp = doc.DM_Components(j);
                    if (comp == null) continue;
                    if (comp.DM_PhysicalDesignator() != designator) continue;

                    var pins = new JArray();
                    for (int k = 0; k < comp.DM_PinCount(); k++)
                    {
                        var pin = comp.DM_Pins(k);
                        if (pin == null) continue;
                        pins.Add(new JObject
                        {
                            ["pin_number"] = pin.DM_PinNumber(),
                            ["pin_name"]   = pin.DM_PinName(),
                            ["net"]        = pin.DM_FlattenedNetName()
                        });
                    }

                    return ApiResponse.Ok(new JObject
                    {
                        ["designator"] = designator,
                        ["comment"]    = comp.DM_Comment() ?? "",
                        ["sheet"]      = doc.DM_FileName(),
                        ["pin_count"]  = comp.DM_PinCount(),
                        ["pins"]       = pins
                    });
                }
            }

            return ApiResponse.Fail("NOT_FOUND", $"Component not found: {designator}");
        }

        // 35. import_document
        [McpTool("ProjectImportDocument", "Open/import a document file into Altium Designer.", "project.import_document")]
        [McpParam("document_path", "string", "Absolute path to the document to open.", required: true)]
        [McpParam("document_kind", "string", "Document type hint (e.g. 'Sch', 'PCB').")]
        private static ApiResponse ImportDocument(JObject p)
        {
            string docPath = JsonUtils.Str(p, "document_path");
            string docKind = JsonUtils.Str(p, "document_kind", "Sch");
            if (string.IsNullOrEmpty(docPath))
                return ApiResponse.Fail("MISSING_PARAMS", "document_path is required");

            try
            {
                DXP.GlobalVars.Client.OpenDocument(docKind, docPath);
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"Import failed: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 36. get_project_path
        [McpTool("ProjectGetProjectPath", "Get the full path of the currently focused project.", "project.get_project_path")]
        private static ApiResponse GetProjectPath()
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            var proj = workspace?.DM_FocusedProject();
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No focused project.");
            string fullPath = proj.DM_ProjectFullPath();
            return ApiResponse.Ok(new JObject
            {
                ["project_path"] = fullPath,
                ["project_dir"]  = System.IO.Path.GetDirectoryName(fullPath),
                ["project_name"] = proj.DM_ProjectFileName()
            });
        }

        // 37. set_document_parameter
        [McpTool("ProjectSetDocumentParameter", "Set a parameter on an open schematic document.", "project.set_document_parameter")]
        [McpParam("document_path", "string", "Absolute path to the open document.", required: true)]
        [McpParam("name", "string", "Parameter name.", required: true)]
        [McpParam("value", "string", "Parameter value.")]
        private static ApiResponse SetDocumentParameter(JObject p)
        {
            string docPath = JsonUtils.Str(p, "document_path");
            string name    = JsonUtils.Str(p, "name");
            string value   = JsonUtils.Str(p, "value", "");

            if (string.IsNullOrEmpty(docPath))
                return ApiResponse.Fail("MISSING_PARAMS", "document_path is required");
            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "name is required");

            var client = DXP.GlobalVars.Client;
            try
            {
                if (client.GetDocumentByPath(docPath) == null)
                    return ApiResponse.Fail("NOT_FOUND", $"Document not loaded: {docPath}");

                DXP.Utils.RunCommand("WorkspaceManager:SetDocumentParameter", $"DocumentPath={docPath}|ParameterName={name}|ParameterValue={value}");
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"Failed to set document parameter: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        // 38. compare_sch_pcb
        [McpTool("ProjectCompareSchPcb", "Run a schematic vs. PCB comparison to find differences.", "project.compare_sch_pcb")]
        private static ApiResponse CompareSchPcb()
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available.");
            var proj = workspace.DM_FocusedProject();
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No focused project.");

            proj.DM_Compile();

            int schCompCount = 0;
            for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
            {
                var doc = proj.DM_LogicalDocuments(i);
                if (doc?.DM_DocumentKind() != "SCH") continue;
                try { schCompCount += doc.DM_ComponentCount(); } catch { }
            }

            int pcbCompCount = 0;
            IDocument pcbDoc = null;
            try { pcbDoc = proj.DM_PrimaryImplementationDocument(); } catch { }
            if (pcbDoc != null)
                try { pcbCompCount = pcbDoc.DM_ComponentCount(); } catch { }

            string pcbPath = "";
            try { pcbPath = pcbDoc?.DM_FullPath() ?? ""; } catch { }

            return ApiResponse.Ok(new JObject
            {
                ["sch_components"]    = schCompCount,
                ["pcb_components"]    = pcbCompCount,
                ["components_match"]  = schCompCount == pcbCompCount,
                ["pcb_path"]          = pcbPath
            });
        }

        // 39. update_pcb
        [McpTool("ProjectUpdatePcb", "Update the PCB from schematic changes (ECO).", "project.update_pcb")]
        private static ApiResponse UpdatePcb()
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available.");
            var proj = workspace.DM_FocusedProject();
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No focused project.");

            // Snapshot before
            int matchedBefore = 0, extraSchBefore = 0, extraPcbBefore = 0;
            string pcbPath = "";
            IDocument pcbDoc = null;
            try { pcbDoc = proj.DM_PrimaryImplementationDocument(); } catch { }
            if (pcbDoc == null)
                return ApiResponse.Fail("NO_PCB", "No primary PCB document in this project.");
            try { pcbPath = pcbDoc.DM_FullPath(); } catch { }
            IComponentMappings mapBefore = null;
            try { mapBefore = proj.DM_ComponentMappings(pcbPath); } catch { }
            if (mapBefore != null)
            {
                try { matchedBefore  = mapBefore.DM_MatchedComponentCount(); } catch { }
                try { extraSchBefore = mapBefore.DM_UnmatchedSourceComponentCount(); } catch { }
                try { extraPcbBefore = mapBefore.DM_UnmatchedTargetComponentCount(); } catch { }
            }

            try { DXP.Utils.RunCommand("PCB:ImportChangesFromSCH", ""); }
            catch { try { DXP.Utils.RunCommand("WorkspaceManager:UpdatePCBFromSCH", ""); } catch { } }

            // Snapshot after
            int matchedAfter = 0, extraSchAfter = 0, extraPcbAfter = 0;
            try { proj.DM_Compile(); } catch { }
            IComponentMappings mapAfter = null;
            try { mapAfter = proj.DM_ComponentMappings(pcbPath); } catch { }
            if (mapAfter != null)
            {
                try { matchedAfter  = mapAfter.DM_MatchedComponentCount(); } catch { }
                try { extraSchAfter = mapAfter.DM_UnmatchedSourceComponentCount(); } catch { }
                try { extraPcbAfter = mapAfter.DM_UnmatchedTargetComponentCount(); } catch { }
            }

            return ApiResponse.Ok(new JObject
            {
                ["success"]  = true,
                ["pcb_path"] = pcbPath,
                ["before"] = new JObject { ["matched"] = matchedBefore, ["extra_sch"] = extraSchBefore, ["extra_pcb"] = extraPcbBefore },
                ["after"]  = new JObject { ["matched"] = matchedAfter,  ["extra_sch"] = extraSchAfter,  ["extra_pcb"] = extraPcbAfter },
                ["in_sync"] = extraSchAfter == 0 && extraPcbAfter == 0
            });
        }

        // 40. update_schematic
        [McpTool("ProjectUpdateSchematic", "Update the schematic from PCB changes (back-annotation).", "project.update_schematic")]
        private static ApiResponse UpdateSchematic()
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available.");
            var proj = workspace.DM_FocusedProject();
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No focused project.");

            IDocument pcbDoc = null;
            try { pcbDoc = proj.DM_PrimaryImplementationDocument(); } catch { }
            if (pcbDoc == null)
                return ApiResponse.Fail("NO_PCB", "No primary PCB document in this project.");
            string pcbPath = "";
            try { pcbPath = pcbDoc.DM_FullPath(); } catch { }

            int matchedBefore = 0, extraSchBefore = 0, extraPcbBefore = 0;
            IComponentMappings mapBefore = null;
            try { mapBefore = proj.DM_ComponentMappings(pcbPath); } catch { }
            if (mapBefore != null)
            {
                try { matchedBefore  = mapBefore.DM_MatchedComponentCount(); } catch { }
                try { extraSchBefore = mapBefore.DM_UnmatchedSourceComponentCount(); } catch { }
                try { extraPcbBefore = mapBefore.DM_UnmatchedTargetComponentCount(); } catch { }
            }

            try { DXP.Utils.RunCommand("WorkspaceManager:UpdateSchematicFromPCB", ""); } catch { }

            int matchedAfter = 0, extraSchAfter = 0, extraPcbAfter = 0;
            try { proj.DM_Compile(); } catch { }
            IComponentMappings mapAfter = null;
            try { mapAfter = proj.DM_ComponentMappings(pcbPath); } catch { }
            if (mapAfter != null)
            {
                try { matchedAfter  = mapAfter.DM_MatchedComponentCount(); } catch { }
                try { extraSchAfter = mapAfter.DM_UnmatchedSourceComponentCount(); } catch { }
                try { extraPcbAfter = mapAfter.DM_UnmatchedTargetComponentCount(); } catch { }
            }

            return ApiResponse.Ok(new JObject
            {
                ["success"]  = true,
                ["pcb_path"] = pcbPath,
                ["before"] = new JObject { ["matched"] = matchedBefore, ["extra_sch"] = extraSchBefore, ["extra_pcb"] = extraPcbBefore },
                ["after"]  = new JObject { ["matched"] = matchedAfter,  ["extra_sch"] = extraSchAfter,  ["extra_pcb"] = extraPcbAfter },
                ["in_sync"] = extraSchAfter == 0 && extraPcbAfter == 0
            });
        }

        // 41. get_design_differences — requires compare_sch_pcb to have been run first
        [McpTool("ProjectGetDesignDifferences", "Get design differences between schematic and PCB (run compare_sch_pcb first).", "project.get_design_differences")]
        private static ApiResponse GetDesignDifferences()
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available.");
            var proj = workspace.DM_FocusedProject();
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No focused project.");

            proj.DM_Compile();

            IDocument pcbDoc = null;
            try { pcbDoc = proj.DM_PrimaryImplementationDocument(); } catch { }
            if (pcbDoc == null)
                return ApiResponse.Fail("NO_PCB", "No primary PCB document in this project.");

            IComponentMappings mappings = null;
            try { mappings = proj.DM_ComponentMappings(pcbDoc.DM_FullPath()); } catch { }
            if (mappings == null)
                return ApiResponse.Fail("MAPPING_FAILED", "Could not get component mappings.");

            int matched = 0, unmatchedSrc = 0, unmatchedTgt = 0;
            try { matched      = mappings.DM_MatchedComponentCount(); } catch { }
            try { unmatchedSrc = mappings.DM_UnmatchedSourceComponentCount(); } catch { }
            try { unmatchedTgt = mappings.DM_UnmatchedTargetComponentCount(); } catch { }

            var srcList = new JArray();
            var tgtList = new JArray();
            try
            {
                for (int i = 0; i < unmatchedSrc; i++)
                {
                    var c = mappings.DM_UnmatchedSourceComponent(i);
                    if (c != null) srcList.Add(c.DM_PhysicalDesignator() ?? "");
                }
            }
            catch { }
            try
            {
                for (int i = 0; i < unmatchedTgt; i++)
                {
                    var c = mappings.DM_UnmatchedTargetComponent(i);
                    if (c != null) tgtList.Add(c.DM_PhysicalDesignator() ?? "");
                }
            }
            catch { }

            return ApiResponse.Ok(new JObject
            {
                ["matched_components"]      = matched,
                ["extra_in_schematic_count"] = unmatchedSrc,
                ["extra_in_pcb_count"]      = unmatchedTgt,
                ["in_sync"]                 = unmatchedSrc == 0 && unmatchedTgt == 0,
                ["extra_in_schematic"]      = srcList,
                ["extra_in_pcb"]            = tgtList
            });
        }

        // 42. lock_designator
        [McpTool("ProjectLockDesignator", "Lock a component's designator so annotation does not change it.", "project.lock_designator")]
        [McpParam("designator", "string", "Component designator to lock.", required: true)]
        [McpParam("document_path", "string", "Optional schematic document path; searches all sheets if omitted.")]
        private static ApiResponse LockDesignator(JObject p)
        {
            string designator = JsonUtils.Str(p, "designator");
            string docPath    = JsonUtils.Str(p, "document_path");
            if (string.IsNullOrEmpty(designator))
                return ApiResponse.Fail("MISSING_PARAMS", "designator is required");

            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            var client    = DXP.GlobalVars.Client;
            var schServer = GetSchServer();
            if (schServer == null)
                return ApiResponse.Fail("NO_SCH_SERVER", "SCH server not available.");

            var docPaths = new List<string>();
            if (!string.IsNullOrEmpty(docPath))
            {
                docPaths.Add(docPath);
            }
            else
            {
                var proj = workspace?.DM_FocusedProject();
                if (proj != null)
                {
                    for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
                    {
                        var doc = proj.DM_LogicalDocuments(i);
                        if (doc?.DM_DocumentKind() == "SCH")
                        {
                            try { docPaths.Add(doc.DM_FullPath()); } catch { }
                        }
                    }
                }
            }

            try
            {
                foreach (string dp in docPaths)
                {
                    if (client.GetDocumentByPath(dp) == null) continue;

                    ISch_Document schDoc = null;
                    try { schDoc = schServer.GetSchDocumentByPath(dp); }
                    catch { continue; }
                    if (schDoc == null) continue;

                    var iter = schDoc.SchIterator_Create();
                    iter.AddFilter_ObjectSet(new TObjectSet(SCH.TObjectId.eSchComponent));
                    var comp = iter.FirstSchObject() as ISch_Component;
                    while (comp != null)
                    {
                        if (string.Equals(comp.GetState_SchDesignator()?.GetState_Text(), designator, StringComparison.OrdinalIgnoreCase))
                        {
                            schDoc.SchIterator_Destroy(ref iter);
                            try
                            {
                                if (comp.GetState_SchDesignator() != null)
                                    comp.SetState_DesignatorLocked(true); // IsLocked assignment unresolvable via direct API;
                            }
                            catch { }
                            return ApiResponse.Ok(new JObject { ["success"] = true });
                        }
                        comp = iter.NextSchObject() as ISch_Component;
                    }
                    schDoc.SchIterator_Destroy(ref iter);
                }
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ERROR", $"Lock designator failed: {ex.Message}");
            }

            return ApiResponse.Fail("NOT_FOUND", $"Component '{designator}' not found.");
        }

        // 43. get_project_options
        [McpTool("ProjectGetProjectOptions", "Get project options including path, document count, variant count, and parameters.", "project.get_project_options")]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse GetProjectOptions(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            var result = new JObject
            {
                ["project_name"] = proj.DM_ProjectFileName(),
                ["project_path"] = proj.DM_ProjectFullPath()
            };

            try { result["output_path"] = proj.DM_GetOutputPath(); } catch { result["output_path"] = ""; }

            try
            {
                int hierMode = proj.Internal_DM_HierarchyMode();
                result["hierarchy_mode"] = hierMode == 0 ? "Flat" : hierMode == 1 ? "GlobalScope" : hierMode.ToString();
            }
            catch { result["hierarchy_mode"] = "unknown"; }

            result["logical_document_count"]  = proj.DM_LogicalDocumentCount();
            result["physical_document_count"] = proj.DM_PhysicalDocumentCount();

            try { result["variant_count"] = proj.DM_ProjectVariantCount(); } catch { result["variant_count"] = 0; }

            try { result["channel_designator_format"] = proj.DM_ChannelDesignatorFormat(); } catch { }
            try { result["channel_room_separator"]     = proj.DM_ChannelRoomLevelSeperator(); } catch { }

            try { result["allow_port_net_names"]               = proj.DM_GetAllowPortNetNames(); } catch { }
            try { result["allow_sheet_entry_net_names"]        = proj.DM_GetAllowSheetEntryNetNames(); } catch { }
            try { result["append_sheet_number_to_local_nets"]  = proj.DM_GetAppendSheetNumberToLocalNets(); } catch { }

            return ApiResponse.Ok(result);
        }

        // 44. load_project_sheets
        [McpTool("ProjectLoadProjectSheets", "Open all schematic sheets in a project so they are available for editing.", "project.load_project_sheets")]
        [McpParam("project_path", "string", "Optional project path.")]
        private static ApiResponse LoadProjectSheets(JObject p)
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as IWorkspace;
            string projectPath = JsonUtils.Str(p, "project_path");
            var proj = GetProject(workspace, projectPath);
            if (proj == null)
                return ApiResponse.Fail("NOT_FOUND", "No project found.");

            var client = DXP.GlobalVars.Client;
            int totalSheets = 0, loaded = 0, alreadyLoaded = 0, failed = 0;

            for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
            {
                var doc = proj.DM_LogicalDocuments(i);
                if (doc == null || doc.DM_DocumentKind() != "SCH") continue;
                totalSheets++;

                string fullPath;
                try { fullPath = doc.DM_FullPath(); }
                catch { failed++; continue; }

                bool wasLoaded = false;
                try { wasLoaded = client?.GetDocumentByPath(fullPath) != null; } catch { }

                if (wasLoaded) { alreadyLoaded++; continue; }

                try
                {
                    var serverDoc = client?.OpenDocument("SCH", fullPath);
                    if (serverDoc != null) loaded++;
                    else failed++;
                }
                catch { failed++; }
            }

            return ApiResponse.Ok(new JObject
            {
                ["total_sheets"]   = totalSheets,
                ["loaded"]         = loaded,
                ["already_loaded"] = alreadyLoaded,
                ["failed"]         = failed
            });
        }
    }
}


