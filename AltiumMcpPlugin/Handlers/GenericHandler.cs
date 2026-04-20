using AltiumMcpPlugin.ApiServer;
using AltiumMcpPlugin.Utils;
using DXP;
using Newtonsoft.Json.Linq;
using SCH;
using System;
using System.Collections.Generic;
using AltiumMcpPlugin.Mcp;
using EDP;

namespace AltiumMcpPlugin.Handlers
{
    internal static class GenericHandler
    {
        #region Dispatch

        internal static ApiResponse Handle(string action, JObject p)
        {
            switch (action)
            {
                case "run_process":          return RunProcess(p);
                case "query_objects":        return QueryObjects(p);
                case "modify_objects":       return ModifyObjects(p);
                case "create_object":        return CreateObject(p);
                case "delete_objects":       return DeleteObjects(p);
                case "select_objects":       return SelectObjects(p);
                case "deselect_all":         return DeselectAll();
                case "zoom":                 return Zoom(p);
                case "batch_modify":         return BatchModify(p);
                case "run_erc":              return RunErc();
                case "highlight_net":        return HighlightNet(p);
                case "clear_highlights":     return ClearHighlights();
                case "add_sheet":            return AddSheet(p);
                case "delete_sheet":         return DeleteSheet(p);
                case "zoom_to_xy":           return ZoomToXY(p);
                case "switch_view":          return SwitchView(p);
                case "measure_distance":     return MeasureDistance(p);
                case "get_erc_violations":   return GetErcViolations(p);
                case "refresh_document":     return RefreshDocument();
                case "get_unconnected_pins": return GetUnconnectedPins();
                case "place_wire":           return PlaceWire(p);
                case "place_net_label":      return PlaceNetLabel(p);
                case "place_port":           return PlacePort(p);
                case "place_power_port":     return PlacePowerPort(p);
                case "get_sheet_parameters": return GetSheetParameters(p);
                case "copy_objects":         return CopyObjects();
                case "get_object_count":     return GetObjectCount();
                case "place_no_erc":         return PlaceNoErc(p);
                case "place_junction":       return PlaceJunction(p);
                case "get_document_info":    return GetDocumentInfo();
                case "set_grid":             return SetGrid(p);
                case "place_image":          return PlaceImage(p);
                case "replace_component":    return ReplaceComponent(p);
                case "get_font_spec":        return GetFontSpec(p);
                case "get_font_id":          return GetFontId(p);
                default:
                    return ApiResponse.Fail("UNKNOWN_ACTION", $"Unknown generic action: {action}");
            }
        }

        #endregion

        #region Helpers

        private static IClient GetClient() => DXP.GlobalVars.Client;

        private static IWorkspace GetWorkspace()
            => DXP.GlobalVars.DXPWorkSpace as IWorkspace;

        private static PCB.IPCB_Board GetPcbBoard()
        {
            var s = DXP.GlobalVars.Client?.GetServerModuleByName("PCB") as PCB.IPCB_ServerInterface;
            return s?.Internal_GetCurrentPCBBoard() as PCB.IPCB_Board;
        }

        private static ISch_ServerInterface GetSchServer()
            => DXP.GlobalVars.Client?.GetServerModuleByName("SCH") as ISch_ServerInterface;

        private static ISch_Document GetSchDoc()
            => GetSchServer()?.GetCurrentSchDocument();

        private static TObjectId ObjectTypeFromString(string s)
        {
            switch (s?.Trim())
            {
                case "eSchComponent":
                case "Component":         return TObjectId.eSchComponent;
                case "eWire":
                case "Wire":              return TObjectId.eWire;
                case "eBus":
                case "Bus":               return TObjectId.eBus;
                case "eBusEntry":
                case "BusEntry":          return TObjectId.eBusEntry;
                case "eNetLabel":
                case "NetLabel":          return TObjectId.eNetLabel;
                case "ePort":
                case "Port":              return TObjectId.ePort;
                case "ePowerPort":
                case "PowerPort":         return TObjectId.ePowerObject;
                case "eJunction":
                case "Junction":          return TObjectId.eJunction;
                case "eNoERC":
                case "NoERC":             return TObjectId.eNoERC;
                case "ePinObject":
                case "ePin":
                case "Pin":               return TObjectId.ePin;
                case "eLabel":
                case "Label":             return TObjectId.eLabel;
                case "eImage":
                case "Image":             return TObjectId.eImage;
                case "eParameter":
                case "Parameter":         return TObjectId.eParameter;
                case "eSheetSymbol":
                case "SheetSymbol":       return TObjectId.eSheetSymbol;
                case "eSheetEntry":
                case "SheetEntry":        return TObjectId.eSheetEntry;
                case "eArc":              return TObjectId.eArc;
                case "eLine":             return TObjectId.eLine;
                case "eRectangle":        return TObjectId.eRectangle;
                case "eEllipse":          return TObjectId.eEllipse;
                default:                  return TObjectId.eSchComponent;
            }
        }

        private static JToken ExtractProperty(ISch_BasicContainer obj, string propName)
        {
            try
            {
                switch (propName)
                {
                    case "ObjectId":
                        return obj.GetState_ObjectId().ToString();

                    case "Location.X":
                    {
                        var go = obj as ISch_GraphicalObject;
                        return go != null ? (JToken)AltiumUtils.CoordToMils(go.GetState_Location().X) : JValue.CreateNull();
                    }

                    case "Location.Y":
                    {
                        var go = obj as ISch_GraphicalObject;
                        return go != null ? (JToken)AltiumUtils.CoordToMils(go.GetState_Location().Y) : JValue.CreateNull();
                    }

                    // GetState_UniqueId() is on ISch_BasicContainer directly
                    case "UniqueId":
                        return obj.GetState_UniqueId() ?? "";

                    case "Designator":
                    {
                        var comp = obj as ISch_Component;
                        if (comp != null) return comp.GetState_SchDesignator()?.GetState_Text() ?? "";
                        var pin = obj as ISch_Pin;
                        if (pin != null) return pin.GetState_Designator() ?? "";
                        return "";
                    }

                    case "Comment":
                    {
                        var comp = obj as ISch_Component;
                        return comp?.GetState_SchComment()?.GetState_Text() ?? "";
                    }

                    case "LibReference":
                    {
                        var comp = obj as ISch_Component;
                        return comp?.GetState_LibReference() ?? "";
                    }

                    case "SourceLibraryName":
                    {
                        var comp = obj as ISch_Component;
                        return comp?.GetState_SourceLibraryName() ?? "";
                    }

                    case "ComponentDescription":
                    {
                        var comp = obj as ISch_Component;
                        return comp?.GetState_ComponentDescription() ?? "";
                    }

                    case "Orientation":
                    {
                        var comp = obj as ISch_Component;
                        if (comp != null) return (int)comp.GetState_Orientation();
                        // ISch_NetLabel and ISch_PowerObject both inherit ISch_Label which has orientation
                        var lbl = obj as ISch_Label;
                        if (lbl != null) return (int)lbl.GetState_Orientation();
                        // MISSING: ISch_Port has no orientation property
                        return 0;
                    }

                    case "IsMirrored":
                    {
                        var comp = obj as ISch_Component;
                        return comp?.GetState_IsMirrored() ?? false;
                    }

                    // GetState_Text() is on ISch_BasicContainer directly — works for all text-bearing types
                    case "Text":
                        return obj.GetState_Text() ?? "";

                    case "Name":
                    {
                        var port = obj as ISch_Port;
                        if (port != null) return port.GetState_Name() ?? "";
                        var param = obj as ISch_Parameter;
                        if (param != null) return param.GetState_Name() ?? "";
                        var pin = obj as ISch_Pin;
                        if (pin != null) return pin.GetState_Name() ?? "";
                        return "";
                    }

                    // ISch_Image : ISch_Rectangle which has GetState_Corner()
                    case "Corner.X":
                    {
                        var rect = obj as ISch_Rectangle;
                        return rect != null ? (JToken)AltiumUtils.CoordToMils(rect.GetState_Corner().X) : 0.0;
                    }

                    case "Corner.Y":
                    {
                        var rect = obj as ISch_Rectangle;
                        return rect != null ? (JToken)AltiumUtils.CoordToMils(rect.GetState_Corner().Y) : 0.0;
                    }

                    // ISch_Wire : ISch_BasicPolyline : ISch_Polygon — has GetState_LineWidth() returning TSize
                    case "Width":
                    {
                        var poly = obj as ISch_Polygon;
                        return poly != null ? (JToken)AltiumUtils.CoordToMils((int)poly.GetState_LineWidth()) : 0;
                    }

                    case "Color":
                    {
                        var go = obj as ISch_GraphicalObject;
                        return go != null ? (JToken)go.GetState_Color() : 0;
                    }

                    case "AreaColor":
                    {
                        var go = obj as ISch_GraphicalObject;
                        return go != null ? (JToken)go.GetState_AreaColor() : 0;
                    }

                    case "TextColor":
                    {
                        var go = obj as ISch_GraphicalObject;
                        return go != null ? (JToken)go.GetState_Color() : 0;
                    }

                    // MISSING: ISch_Parameter has no IsHidden property.
                    // Closest available: GetState_ShowName() controls label visibility, not value visibility.
                    case "IsHidden":
                        return false;

                    // MISSING: ISch_Junction does not inherit ISch_Polygon, so no GetState_IsSolid() available.
                    case "IsSolid":
                        return false;

                    default:
                        return JValue.CreateNull();
                }
            }
            catch
            {
                return JValue.CreateNull();
            }
        }

        private static bool MatchesFilter(ISch_BasicContainer obj, JObject filters)
        {
            if (filters == null || filters.Count == 0) return true;
            foreach (var kv in filters)
            {
                var extracted = ExtractProperty(obj, kv.Key);
                if (extracted == null || extracted.Type == JTokenType.Null) return false;
                if (!string.Equals(extracted.ToString(), kv.Value?.ToString() ?? "", StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        private static void ApplyProperty(ISch_BasicContainer obj, string propName, JToken value)
        {
            switch (propName)
            {
                case "Location.X":
                {
                    var go = obj as ISch_GraphicalObject;
                    if (go == null) break;
                    var loc = go.GetState_Location();
                    loc.X = AltiumUtils.MilsToCoord(value.Value<double>());
                    go.SetState_Location(loc);
                    break;
                }
                case "Location.Y":
                {
                    var go = obj as ISch_GraphicalObject;
                    if (go == null) break;
                    var loc = go.GetState_Location();
                    loc.Y = AltiumUtils.MilsToCoord(value.Value<double>());
                    go.SetState_Location(loc);
                    break;
                }
                case "Designator":
                {
                    var comp = obj as ISch_Component;
                    comp?.GetState_SchDesignator()?.SetState_Text(value.ToString());
                    break;
                }
                case "Comment":
                {
                    var comp = obj as ISch_Component;
                    comp?.GetState_SchComment()?.SetState_Text(value.ToString());
                    break;
                }
                case "LibReference":
                {
                    var comp = obj as ISch_Component;
                    comp?.SetState_LibReference(value.ToString());
                    break;
                }
                case "SourceLibrary":
                {
                    var comp = obj as ISch_Component;
                    comp?.SetState_SourceLibraryName(value.ToString());
                    break;
                }
                case "ComponentDescription":
                {
                    var comp = obj as ISch_Component;
                    comp?.SetState_ComponentDescription(value.ToString());
                    break;
                }
                case "Orientation":
                {
                    var comp = obj as ISch_Component;
                    if (comp != null) { comp.SetState_Orientation((TRotationBy90)value.Value<int>()); break; }
                    // ISch_NetLabel and ISch_PowerObject both inherit ISch_Label which has orientation
                    var lbl = obj as ISch_Label;
                    if (lbl != null) { lbl.SetState_Orientation((TRotationBy90)value.Value<int>()); break; }
                    // NOTE: ISch_Port has no orientation property — skip silently
                    break;
                }
                case "IsMirrored":
                {
                    var comp = obj as ISch_Component;
                    comp?.SetState_IsMirrored(value.Value<bool>());
                    break;
                }
                // GetState_Text/SetState_Text is on ISch_BasicContainer directly
                case "Text":
                    obj.SetState_Text(value.ToString());
                    break;
                case "Name":
                {
                    var port = obj as ISch_Port;
                    if (port != null) { port.SetState_Name(value.ToString()); break; }
                    var param = obj as ISch_Parameter;
                    if (param != null) { param.SetState_Name(value.ToString()); break; }
                    break;
                }
                case "Selection":
                {
                    var go = obj as ISch_GraphicalObject;
                    go?.SetState_Selection(value.Value<bool>());
                    break;
                }
            }
        }

        private static void ApplyModification(ISch_BasicContainer obj, JObject modifications)
        {
            if (modifications == null) return;
            foreach (var kv in modifications)
            {
                try { ApplyProperty(obj, kv.Key, kv.Value); }
                catch { /* skip unsupported properties */ }
            }
        }

        /// <summary>Iterates all objects (or objects of a specific type) in the schematic.</summary>
        private static List<ISch_BasicContainer> CollectObjects(ISch_Document schDoc, TObjectId? filterType = null)
        {
            var result = new List<ISch_BasicContainer>();
            if (schDoc == null) return result;

            var iter = schDoc.SchIterator_Create();
            try
            {
                if (filterType.HasValue)
                    iter.AddFilter_ObjectSet(new TObjectSet(filterType.Value));
                ISch_BasicContainer obj = iter.FirstSchObject();
                while (obj != null)
                {
                    result.Add(obj);
                    obj = iter.NextSchObject();
                }
            }
            finally
            {
                schDoc.SchIterator_Destroy(ref iter);
            }
            return result;
        }

        #endregion

        #region Commands — Process & Query

        [McpTool("GenRunProcess", "Run an Altium process by name with optional parameters on the active schematic.", "generic.run_process")]
        [McpParam("process_name", "string", "The Altium process name, e.g. 'Sch:ZoomFit'.", required: true)]
        [McpParam("parameters", "string", "Optional pipe-separated key=value parameters.")]
        private static ApiResponse RunProcess(JObject p)
        {
            string processName = JsonUtils.Str(p, "process_name");
            if (string.IsNullOrEmpty(processName))
                return ApiResponse.Fail("MISSING_PARAMS", "process_name is required");

            string parameters = JsonUtils.Str(p, "parameters", "");
            DXP.Utils.RunCommand(processName, parameters ?? "");
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        [McpTool("QueryObjects", "Query schematic objects by type and return specified properties.", "generic.query_objects")]
        [McpParam("object_type", "string", "Schematic object type, e.g. 'eSchComponent', 'eWire', 'eNetLabel'.", required: true)]
        [McpParam("properties", "string", "Comma-separated list of property names to return.")]
        private static ApiResponse QueryObjects(JObject p)
        {
            var schServer = GetSchServer();
            var schDoc = schServer?.GetCurrentSchDocument();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            string objTypeStr = JsonUtils.Str(p, "object_type", "eSchComponent");
            var filterType = ObjectTypeFromString(objTypeStr);

            var requestedProps = JsonUtils.Array(p, "properties");
            var props = new List<string>();
            foreach (var t in requestedProps) props.Add(t.ToString());

            if (props.Count == 0)
            {
                props.AddRange(new[] { "ObjectId", "Location.X", "Location.Y" });
                if (filterType == TObjectId.eSchComponent)
                    props.AddRange(new[] { "Designator", "Comment", "LibReference", "SourceLibraryName", "UniqueId" });
                else if (filterType == TObjectId.eNetLabel || filterType == TObjectId.ePowerObject)
                    props.Add("Text");
                else if (filterType == TObjectId.ePort)
                    props.Add("Name");
                else if (filterType == TObjectId.ePin)
                    props.AddRange(new[] { "Designator", "Name" });
            }

            var results = new JArray();
            var iter = schDoc.SchIterator_Create();
            try
            {
                iter.AddFilter_ObjectSet(new TObjectSet(filterType));
                ISch_BasicContainer obj = iter.FirstSchObject();
                while (obj != null)
                {
                    var objData = new JObject();
                    foreach (var prop in props)
                        objData[prop] = ExtractProperty(obj, prop);
                    results.Add(objData);
                    obj = iter.NextSchObject();
                }
            }
            finally
            {
                schDoc.SchIterator_Destroy(ref iter);
            }

            return ApiResponse.Ok(results);
        }

        #endregion

        #region Commands — Modify, Create, Delete, Select

        [McpTool("ModifyObjects", "Modify schematic objects matching a filter by setting specified properties.", "generic.modify_objects")]
        [McpParam("filters", "string", "JSON object with property filters to match objects.", required: true)]
        [McpParam("modifications", "string", "JSON object with properties to set on matching objects.", required: true)]
        private static ApiResponse ModifyObjects(JObject p)
        {
            var schDoc = GetSchDoc();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            var filters = p?["filters"] as JObject ?? new JObject();
            var modifications = p?["modifications"] as JObject ?? new JObject();

            TObjectId? typeFilter = null;
            string objTypeStr = JsonUtils.Str(p, "object_type", null);
            if (objTypeStr != null) typeFilter = ObjectTypeFromString(objTypeStr);

            var toModify = new List<ISch_BasicContainer>();
            var iter = schDoc.SchIterator_Create();
            try
            {
                if (typeFilter.HasValue)
                    iter.AddFilter_ObjectSet(new TObjectSet(typeFilter.Value));
                ISch_BasicContainer obj = iter.FirstSchObject();
                while (obj != null)
                {
                    if (MatchesFilter(obj, filters)) toModify.Add(obj);
                    obj = iter.NextSchObject();
                }
            }
            finally
            {
                schDoc.SchIterator_Destroy(ref iter);
            }

            foreach (var obj in toModify)
                ApplyModification(obj, modifications);
            schDoc.GraphicallyInvalidate();

            return ApiResponse.Ok(new JObject { ["success"] = true, ["modified"] = toModify.Count });
        }

        [McpTool("CreateObject", "Create a new schematic object of the given type with specified properties.", "generic.create_object")]
        [McpParam("object_type", "string", "Schematic object type, e.g. 'eSchComponent', 'eWire'.", required: true)]
        [McpParam("properties", "string", "JSON object with properties to set on the new object.")]
        private static ApiResponse CreateObject(JObject p)
        {
            var schServer = GetSchServer();
            var schDoc = schServer?.GetCurrentSchDocument();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            string objTypeStr = JsonUtils.Str(p, "object_type", "eSchComponent");
            var properties = p?["properties"] as JObject ?? new JObject();
            var objType = ObjectTypeFromString(objTypeStr);

            var newObj = schServer.SchObjectFactory(objType, TObjectCreationMode.eCreate_Default);
            if (newObj == null)
                return ApiResponse.Fail("CREATE_FAILED", $"Failed to create object of type {objTypeStr}");

            ApplyModification(newObj, properties);
            schDoc.AddSchObject(newObj);
            schDoc.GraphicallyInvalidate();

            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        [McpTool("DeleteObjects", "Delete schematic objects matching the specified filter.", "generic.delete_objects")]
        [McpParam("filters", "string", "JSON object with property filters to match objects to delete.", required: true)]
        private static ApiResponse DeleteObjects(JObject p)
        {
            var schDoc = GetSchDoc();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            var filters = p?["filters"] as JObject ?? new JObject();
            TObjectId? typeFilter = null;
            string objTypeStr = JsonUtils.Str(p, "object_type", null);
            if (objTypeStr != null) typeFilter = ObjectTypeFromString(objTypeStr);

            var toDelete = new List<ISch_BasicContainer>();
            var iter = schDoc.SchIterator_Create();
            try
            {
                if (typeFilter.HasValue)
                    iter.AddFilter_ObjectSet(new TObjectSet(typeFilter.Value));
                ISch_BasicContainer obj = iter.FirstSchObject();
                while (obj != null)
                {
                    if (MatchesFilter(obj, filters)) toDelete.Add(obj);
                    obj = iter.NextSchObject();
                }
            }
            finally
            {
                schDoc.SchIterator_Destroy(ref iter);
            }

            foreach (var obj in toDelete)
                schDoc.RemoveSchObject(obj);
            schDoc.GraphicallyInvalidate();

            return ApiResponse.Ok(new JObject { ["success"] = true, ["deleted"] = toDelete.Count });
        }

        [McpTool("SelectObjects", "Select schematic objects matching the specified filter. Empty filter selects all.", "generic.select_objects")]
        [McpParam("filters", "string", "JSON object with property filters to match objects to select.")]
        private static ApiResponse SelectObjects(JObject p)
        {
            var schDoc = GetSchDoc();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            var filters = p?["filters"] as JObject ?? new JObject();
            TObjectId? typeFilter = null;
            string objTypeStr = JsonUtils.Str(p, "object_type", null);
            if (objTypeStr != null) typeFilter = ObjectTypeFromString(objTypeStr);

            int selected = 0;
            var iter = schDoc.SchIterator_Create();
            try
            {
                if (typeFilter.HasValue)
                    iter.AddFilter_ObjectSet(new TObjectSet(typeFilter.Value));
                ISch_BasicContainer obj = iter.FirstSchObject();
                while (obj != null)
                {
                    if (MatchesFilter(obj, filters))
                    {
                        (obj as ISch_GraphicalObject)?.SetState_Selection(true);
                        selected++;
                    }
                    obj = iter.NextSchObject();
                }
            }
            finally
            {
                schDoc.SchIterator_Destroy(ref iter);
            }
            schDoc.GraphicallyInvalidate();

            return ApiResponse.Ok(new JObject { ["success"] = true, ["selected"] = selected });
        }

        [McpTool("DeselectAll", "Deselect all objects in the active schematic or PCB document.", "generic.deselect_all")]
        private static ApiResponse DeselectAll()
        {
            var schDoc = GetSchDoc();
            if (schDoc != null)
            {
                DXP.Utils.RunCommand("Sch:DeSelectAll", "");
                schDoc.GraphicallyInvalidate();
            }
            else
            {
                DXP.Utils.RunCommand("PCB:DeSelect", "Scope=All");
            }
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        #endregion

        #region Commands — View & Navigation

        [McpTool("Zoom", "Zoom the active document view.", "generic.zoom")]
        [McpParam("action", "string", "Zoom action: 'fit' (default) or 'selection'.")]
        private static ApiResponse Zoom(JObject p)
        {
            string action = JsonUtils.Str(p, "action", "fit").ToLower();

            var schDoc = GetSchDoc();
            if (schDoc != null)
            {
                if (action == "selection")
                    DXP.Utils.RunCommand("Sch:ZoomToSelected", "");
                else
                    DXP.Utils.RunCommand("Sch:ZoomToFit", "");
            }
            else
            {
                if (action == "selection")
                    DXP.Utils.RunCommand("PCB:Zoom", "Action=ZoomToSelection");
                else
                    DXP.Utils.RunCommand("PCB:Zoom", "Action=ZoomToFit");
            }
            return ApiResponse.Ok(new JObject { ["action"] = action });
        }

        [McpTool("ZoomToXY", "Pan and optionally zoom the schematic view to a specific coordinate.", "generic.zoom_to_xy")]
        [McpParam("x", "number", "X coordinate in mils.", required: true)]
        [McpParam("y", "number", "Y coordinate in mils.", required: true)]
        [McpParam("zoom_level", "integer", "Zoom level (0 = keep current zoom).")]
        private static ApiResponse ZoomToXY(JObject p)
        {
            double x = JsonUtils.Dbl(p, "x", 0);
            double y = JsonUtils.Dbl(p, "y", 0);
            int zoomLevel = JsonUtils.Int(p, "zoom_level", 0);

            string zoomParams = $"X={x}|Y={y}";
            if (zoomLevel > 0)
                zoomParams += $"|ZoomLevel={zoomLevel}";
            DXP.Utils.RunCommand("Sch:ZoomToXY", zoomParams);
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        [McpTool("SwitchView", "Switch the Altium view mode. view_type: 'schematic', 'library', '3d', 'pcb', 'pcb3d'.", "generic.switch_view")]
        [McpParam("view_type", "string", "View type: 'schematic', 'library', '3d', 'pcb', or 'pcb3d'.")]
        private static ApiResponse SwitchView(JObject p)
        {
            string viewType = JsonUtils.Str(p, "view_type", "schematic").ToLower();
            string processName;
            switch (viewType)
            {
                case "schematic": processName = "SCH:ShowSchematic"; break;
                case "library":   processName = "SCH:ShowLibrary";   break;
                case "3d":        processName = "PCB:View3D";         break;
                default:          processName = "SCH:ShowSchematic"; break;
            }
            DXP.Utils.RunCommand(processName, "");
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        #endregion

        #region Commands — Batch & ERC

        [McpTool("BatchModify", "Run multiple modify_objects operations in a single call.", "generic.batch_modify")]
        [McpParam("operations", "array", "Array of modify operations, each with 'filters' and 'modifications' objects.", required: true)]
        private static ApiResponse BatchModify(JObject p)
        {
            var operations = JsonUtils.Array(p, "operations");
            int totalModified = 0;

            foreach (var op in operations)
            {
                if (!(op is JObject opObj)) continue;
                var result = ModifyObjects(opObj);
                if (result.Success && result.Data is JObject data)
                {
                    var mod = data["modified"];
                    if (mod != null) totalModified += mod.Value<int>();
                }
            }

            return ApiResponse.Ok(new JObject { ["success"] = true, ["total_modified"] = totalModified });
        }

        [McpTool("RunErc", "Run the Electrical Rules Check (ERC) on the active project.", "generic.run_erc")]
        private static ApiResponse RunErc()
        {
            var workspace = GetWorkspace();
            var project = workspace?.DM_FocusedProject();
            project?.DM_Compile();
            DXP.Utils.RunCommand("Sch:ERC", "");
            return ApiResponse.Ok(new JObject { ["success"] = true, ["message"] = "ERC completed on project" });
        }

        [McpTool("GetErcViolations", "Get ERC violations from the focused project after compilation.", "generic.get_erc_violations")]
        [McpParam("limit", "integer", "Maximum number of violations to return (default 100, 0 = unlimited).")]
        private static ApiResponse GetErcViolations(JObject p)
        {
            int maxItems = JsonUtils.Int(p, "limit", 100);

            var workspace = GetWorkspace();
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available");

            var project = workspace.DM_FocusedProject();
            if (project == null)
                return ApiResponse.Fail("NO_PROJECT", "No focused project");

            int vCount = project.DM_ViolationCount();
            var violations = new JArray();

            for (int i = 0; i < vCount; i++)
            {
                if (maxItems > 0 && i >= maxItems) break;
                var v = project.DM_Violations(i);
                if (v == null) continue;
                string desc = "";
                try { desc = v.DM_LongDescriptorString() ?? ""; } catch { desc = "(description unavailable)"; }
                violations.Add(new JObject { ["index"] = i, ["description"] = desc });
            }

            return ApiResponse.Ok(new JObject { ["violation_count"] = vCount, ["violations"] = violations });
        }

        #endregion

        #region Commands — Highlight & Net

        [McpTool("HighlightNet", "Highlight all objects belonging to a named net.", "generic.highlight_net")]
        [McpParam("net_name", "string", "Net name to highlight.", required: true)]
        [McpParam("clear_existing", "boolean", "Clear existing highlights first (default true).")]
        private static ApiResponse HighlightNet(JObject p)
        {
            string netName = JsonUtils.Str(p, "net_name", "");
            if (string.IsNullOrEmpty(netName))
                return ApiResponse.Fail("MISSING_PARAMS", "net_name is required");

            bool clearExisting = p["clear_existing"] == null || JsonUtils.Bool(p, "clear_existing", true);

            var board = GetPcbBoard();
            var schDoc = GetSchDoc();

            if (board != null)
            {
                if (clearExisting) DXP.Utils.RunCommand("PCB:DeSelect", "");
                DXP.Utils.RunCommand("PCB:NetColorHighlight", $"Net={netName}");
                return ApiResponse.Ok(new JObject { ["success"] = true, ["net"] = netName, ["context"] = "pcb" });
            }
            else if (schDoc != null)
            {
                if (clearExisting) DXP.Utils.RunCommand("Sch:ClearHighlight", "");
                DXP.Utils.RunCommand("Sch:NetHighlight", $"Net={netName}");
                return ApiResponse.Ok(new JObject { ["success"] = true, ["net"] = netName, ["context"] = "schematic" });
            }
            else
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic or PCB document");
        }

        [McpTool("ClearHighlights", "Clear all highlights in the active schematic or PCB document.", "generic.clear_highlights")]
        private static ApiResponse ClearHighlights()
        {
            var board = GetPcbBoard();
            var schDoc = GetSchDoc();

            if (board != null)
            {
                DXP.Utils.RunCommand("PCB:ClearAllHighlights", "");
                return ApiResponse.Ok(new JObject { ["success"] = true, ["context"] = "pcb" });
            }
            else if (schDoc != null)
            {
                DXP.Utils.RunCommand("Sch:ClearHighlight", "");
                return ApiResponse.Ok(new JObject { ["success"] = true, ["context"] = "schematic" });
            }
            else
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic or PCB document");
        }

        #endregion

        #region Commands — Sheet Management

        [McpTool("AddSheet", "Add a new schematic sheet to the project.", "generic.add_sheet")]
        [McpParam("file_path", "string", "File path for the new sheet.", required: true)]
        [McpParam("project_path", "string", "Optional project path. Uses focused project if omitted.")]
        private static ApiResponse AddSheet(JObject p)
        {
            string filePath = JsonUtils.Str(p, "file_path", "");
            if (string.IsNullOrEmpty(filePath))
                return ApiResponse.Fail("MISSING_PARAMS", "file_path is required");

            string projectPath = JsonUtils.Str(p, "project_path", "");
            string addSheetParams = $"ObjectKind=Document|FileName={filePath}";
            if (!string.IsNullOrEmpty(projectPath))
                addSheetParams += $"|ProjectFileName={projectPath}";
            DXP.Utils.RunCommand("WorkspaceManager:OpenObject", addSheetParams);
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        [McpTool("DeleteSheet", "Delete a schematic sheet from the project.", "generic.delete_sheet")]
        [McpParam("file_path", "string", "File path of the sheet to delete.", required: true)]
        private static ApiResponse DeleteSheet(JObject p)
        {
            string filePath = JsonUtils.Str(p, "file_path", "").Replace("\\\\", "\\");
            if (string.IsNullOrEmpty(filePath))
                return ApiResponse.Fail("MISSING_PARAMS", "file_path is required");

            var workspace = GetWorkspace();
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available");

            var project = workspace.DM_FocusedProject();
            if (project == null)
                return ApiResponse.Fail("NO_PROJECT", "No focused project");

            int schCount = 0;
            bool found = false;
            int docCount = project.DM_LogicalDocumentCount();
            for (int i = 0; i < docCount; i++)
            {
                var doc = project.DM_LogicalDocuments(i);
                if (doc == null) continue;
                if (string.Equals(doc.DM_DocumentKind(), "SCH", StringComparison.OrdinalIgnoreCase))
                {
                    schCount++;
                    if (string.Equals(doc.DM_FullPath(), filePath, StringComparison.OrdinalIgnoreCase))
                        found = true;
                }
            }

            if (!found)
                return ApiResponse.Fail("NOT_FOUND", $"Sheet not found in project: {filePath}");

            if (schCount <= 1)
                return ApiResponse.Fail("SAFETY_CHECK", "Cannot remove the last schematic sheet from the project");

            DXP.Utils.RunCommand("WorkspaceManager:CloseObject", $"ObjectKind=Document|FileName={filePath}");
            DXP.Utils.RunCommand("WorkspaceManager:RemoveObjectFromProject", $"ObjectKind=Document|FileName={filePath}");

            return ApiResponse.Ok(new JObject { ["success"] = true, ["removed"] = filePath });
        }

        #endregion

        #region Commands — Measurement & Info

        [McpTool("MeasureDistance", "Measure the distance between two points on the schematic.", "generic.measure_distance")]
        [McpParam("x1", "number", "X coordinate of start point in mils.", required: true)]
        [McpParam("y1", "number", "Y coordinate of start point in mils.", required: true)]
        [McpParam("x2", "number", "X coordinate of end point in mils.", required: true)]
        [McpParam("y2", "number", "Y coordinate of end point in mils.", required: true)]
        private static ApiResponse MeasureDistance(JObject p)
        {
            double x1 = JsonUtils.Dbl(p, "x1", 0);
            double y1 = JsonUtils.Dbl(p, "y1", 0);
            double x2 = JsonUtils.Dbl(p, "x2", 0);
            double y2 = JsonUtils.Dbl(p, "y2", 0);

            double dx = x2 - x1;
            double dy = y2 - y1;
            double distanceMils = Math.Sqrt(dx * dx + dy * dy);
            double distanceMm = distanceMils * 25.4 / 1000.0;

            return ApiResponse.Ok(new JObject
            {
                ["distance_mils"] = Math.Round(distanceMils, 4),
                ["distance_mm"]   = Math.Round(distanceMm, 4)
            });
        }

        [McpTool("RefreshDocument", "Refresh/redraw the active document.", "generic.refresh_document")]
        private static ApiResponse RefreshDocument()
        {
            var schDoc = GetSchDoc();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            schDoc.GraphicallyInvalidate();
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        [McpTool("GetDocumentInfo", "Get information about the active document.", "generic.get_document_info")]
        private static ApiResponse GetDocumentInfo()
        {
            var schDoc = GetSchDoc();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            var dxpDoc = DXP.GlobalVars.Client?.GetDXPWorkspace()?.DM_FocusedDocument();

            var result = new JObject();
            try { result["file_name"]          = System.IO.Path.GetFileName(schDoc.GetState_DocumentName()); } catch { result["file_name"] = ""; }
            try { result["file_path"]          = dxpDoc.DM_FullPath(); }                             catch { result["file_path"] = ""; }
            try { result["document_kind"]      = dxpDoc.DM_DocumentKind(); }                             catch { result["document_kind"] = "SCH"; }
            try { result["sheet_width_mils"]   = AltiumUtils.CoordToMils(schDoc.GetState_SheetSizeX()); }   catch { }
            try { result["sheet_height_mils"]  = AltiumUtils.CoordToMils(schDoc.GetState_SheetSizeY()); }   catch { }
            try { result["snap_grid_mils"]     = AltiumUtils.CoordToMils(schDoc.GetState_SnapGridSize()); } catch { }
            try { result["visible_grid_mils"]  = AltiumUtils.CoordToMils(schDoc.GetState_VisibleGridSize()); } catch { }
            return ApiResponse.Ok(result);
        }

        [McpTool("GetUnconnectedPins", "Get unconnected pins in the active schematic.", "generic.get_unconnected_pins")]
        private static ApiResponse GetUnconnectedPins()
        {
            var workspace = DXP.GlobalVars.DXPWorkSpace as EDP.IWorkspace;
            if (workspace == null)
                return ApiResponse.Fail("NO_WORKSPACE", "No workspace available");

            var proj = workspace.DM_FocusedProject();
            if (proj == null)
                return ApiResponse.Fail("NO_PROJECT", "No focused project");

            proj.DM_Compile();

            var pins = new JArray();

            for (int i = 0; i < proj.DM_LogicalDocumentCount(); i++)
            {
                var doc = proj.DM_LogicalDocuments(i);
                if (doc == null || doc.DM_DocumentKind() != "SCH") continue;

                string sheetPath = doc.DM_FullPath();

                for (int c = 0; c < doc.DM_ComponentCount(); c++)
                {
                    var comp = doc.DM_Components(c);
                    if (comp == null) continue;

                    string designator = comp.DM_PhysicalDesignator();

                    for (int k = 0; k < comp.DM_PinCount(); k++)
                    {
                        var pin = comp.DM_Pins(k);
                        if (pin == null) continue;

                        string netName = pin.DM_FlattenedNetName();
                        if (string.IsNullOrEmpty(netName) || netName == "?")
                        {
                            pins.Add(new JObject
                            {
                                ["designator"] = designator,
                                ["pin_number"] = pin.DM_PinNumber(),
                                ["pin_name"]   = pin.DM_PinName(),
                                ["sheet"]      = sheetPath
                            });
                        }
                    }
                }
            }

            return ApiResponse.Ok(new JObject
            {
                ["count"]            = pins.Count,
                ["unconnected_pins"] = pins
            });
        }

        [McpTool("GetObjectCount", "Count all objects in the active schematic by type.", "generic.get_object_count")]
        private static ApiResponse GetObjectCount()
        {
            var schDoc = GetSchDoc();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            var byType = new Dictionary<string, int>();
            int total = 0;

            var iter = schDoc.SchIterator_Create();
            try
            {
                ISch_BasicContainer obj = iter.FirstSchObject();
                while (obj != null)
                {
                    string typeName = obj.GetState_ObjectId().ToString();
                    if (!byType.ContainsKey(typeName)) byType[typeName] = 0;
                    byType[typeName]++;
                    total++;
                    obj = iter.NextSchObject();
                }
            }
            finally
            {
                schDoc.SchIterator_Destroy(ref iter);
            }

            var byTypeObj = new JObject();
            foreach (var kv in byType) byTypeObj[kv.Key] = kv.Value;

            return ApiResponse.Ok(new JObject { ["total"] = total, ["by_type"] = byTypeObj });
        }

        [McpTool("GetSheetParameters", "Get schematic sheet parameters from the active or specified sheet.", "generic.get_sheet_parameters")]
        [McpParam("file_path", "string", "File path of the sheet (optional, defaults to active document).")]
        private static ApiResponse GetSheetParameters(JObject p)
        {
            string filePath = JsonUtils.Str(p, "file_path", "");

            ISch_Document schDoc = null;
            var schServer = GetSchServer();
            if (schServer == null)
                return ApiResponse.Fail("NO_SCH_SERVER", "Schematic server not available");

            if (!string.IsNullOrEmpty(filePath))
                schDoc = schServer.GetSchDocumentByPath(filePath);
            else
                schDoc = schServer.GetCurrentSchDocument();

            if (schDoc == null)
                return ApiResponse.Fail("NO_SCHEMATIC", "No schematic document available");

            var parameters = new JArray();
            int paramCount = 0;
            var iter = schDoc.SchIterator_Create();
            try
            {
                iter.SetState_IterationDepth(TIterationDepth.eIterateFirstLevel);
                iter.AddFilter_ObjectSet(new TObjectSet(TObjectId.eParameter));
                ISch_BasicContainer obj = iter.FirstSchObject();
                while (obj != null)
                {
                    var param = obj as ISch_Parameter;
                    if (param != null)
                    {
                        string name = "", text = "";
                        try { name = param.GetState_Name() ?? ""; } catch { }
                        try { text = param.GetState_Text() ?? ""; } catch { }
                        parameters.Add(new JObject { ["name"] = name, ["value"] = text });
                        paramCount++;
                    }
                    obj = iter.NextSchObject();
                }
            }
            finally
            {
                schDoc.SchIterator_Destroy(ref iter);
            }

            return ApiResponse.Ok(new JObject { ["count"] = paramCount, ["parameters"] = parameters });
        }

        #endregion

        #region Commands — Placement

        [McpTool("PlaceWire", "Place a wire segment in the active schematic.", "generic.place_wire")]
        [McpParam("x1", "number", "X coordinate of wire start in mils.", required: true)]
        [McpParam("y1", "number", "Y coordinate of wire start in mils.", required: true)]
        [McpParam("x2", "number", "X coordinate of wire end in mils.", required: true)]
        [McpParam("y2", "number", "Y coordinate of wire end in mils.", required: true)]
        private static ApiResponse PlaceWire(JObject p)
        {
            var schServer = GetSchServer();
            var schDoc = schServer?.GetCurrentSchDocument();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            double x1 = JsonUtils.Dbl(p, "x1", 0);
            double y1 = JsonUtils.Dbl(p, "y1", 0);
            double x2 = JsonUtils.Dbl(p, "x2", 0);
            double y2 = JsonUtils.Dbl(p, "y2", 0);

            var wire = schServer.SchObjectFactory(TObjectId.eWire, TObjectCreationMode.eCreate_Default) as ISch_Wire;
            if (wire == null)
                return ApiResponse.Fail("CREATE_FAILED", "Failed to create wire object");

            wire.SetState_VerticesCount(2);
            wire.SetState_Vertex(0, new DXP.Point { X = AltiumUtils.MilsToCoord(x1), Y = AltiumUtils.MilsToCoord(y1) });
            wire.SetState_Vertex(1, new DXP.Point { X = AltiumUtils.MilsToCoord(x2), Y = AltiumUtils.MilsToCoord(y2) });
            wire.SetState_Color(0);
            wire.SetState_LineWidth(TSize.eSmall);

            var processControl = (schServer as DXP.IServerModule)?.GetProcessControl();
            processControl?.PreProcess(schDoc, "");
            schDoc.RegisterSchObjectInContainer(wire);
            processControl?.PostProcess(schDoc, "");
            schDoc.GraphicallyInvalidate();
            return ApiResponse.Ok(new JObject { ["success"] = true, ["x1"] = x1, ["y1"] = y1, ["x2"] = x2, ["y2"] = y2 });
        }

        [McpTool("PlaceNetLabel", "Place a net label in the active schematic.", "generic.place_net_label")]
        [McpParam("x", "number", "X position in mils.", required: true)]
        [McpParam("y", "number", "Y position in mils.", required: true)]
        [McpParam("text", "string", "Net name text.", required: true)]
        [McpParam("orientation", "integer", "Text orientation (0-3, default 0).")]
        private static ApiResponse PlaceNetLabel(JObject p)
        {
            var schServer = GetSchServer();
            var schDoc = schServer?.GetCurrentSchDocument();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            double x       = JsonUtils.Dbl(p, "x", 0);
            double y       = JsonUtils.Dbl(p, "y", 0);
            string text    = JsonUtils.Str(p, "text", "");
            int orientation = JsonUtils.Int(p, "orientation", 0);

            if (string.IsNullOrEmpty(text))
                return ApiResponse.Fail("MISSING_PARAMS", "text parameter is required");

            var label = schServer.SchObjectFactory(TObjectId.eNetLabel, TObjectCreationMode.eCreate_Default) as ISch_NetLabel;
            if (label == null)
                return ApiResponse.Fail("CREATE_FAILED", "Failed to create net label object");

            var loc = label.GetState_Location();
            loc.X = AltiumUtils.MilsToCoord(x);
            loc.Y = AltiumUtils.MilsToCoord(y);
            label.SetState_Location(loc);
            label.SetState_Text(text);
            label.SetState_Orientation(orientation);
            label.SetState_Color(0);

            var processControl = (schServer as DXP.IServerModule)?.GetProcessControl();
            processControl?.PreProcess(schDoc, "");
            schDoc.RegisterSchObjectInContainer(label);
            processControl?.PostProcess(schDoc, "");
            schDoc.GraphicallyInvalidate();
            return ApiResponse.Ok(new JObject { ["success"] = true, ["text"] = text, ["x"] = x, ["y"] = y });
        }

        [McpTool("PlacePort", "Place a port in the active schematic.", "generic.place_port")]
        [McpParam("x", "number", "X position in mils.", required: true)]
        [McpParam("y", "number", "Y position in mils.", required: true)]
        [McpParam("name", "string", "Port name.", required: true)]
        [McpParam("style", "string", "Port arrow style: 'none', 'left', 'right', 'left_right' (default 'none').")]
        [McpParam("io_type", "string", "IO type: 'input', 'output', 'bidirectional' (default 'unspecified').")]
        private static ApiResponse PlacePort(JObject p)
        {
            var schServer = GetSchServer();
            var schDoc = schServer?.GetCurrentSchDocument();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            double x     = JsonUtils.Dbl(p, "x", 0);
            double y     = JsonUtils.Dbl(p, "y", 0);
            string name  = JsonUtils.Str(p, "name", "");
            string style = JsonUtils.Str(p, "style", "none").ToLower();
            string ioStr = JsonUtils.Str(p, "io_type", "unspecified").ToLower();

            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "name parameter is required");

            var port = schServer.SchObjectFactory(TObjectId.ePort, TObjectCreationMode.eCreate_Default) as ISch_Port;
            if (port == null)
                return ApiResponse.Fail("CREATE_FAILED", "Failed to create port object");

            var portLoc = port.GetState_Location();
            portLoc.X = AltiumUtils.MilsToCoord(x);
            portLoc.Y = AltiumUtils.MilsToCoord(y);
            port.SetState_Location(portLoc);
            port.SetState_Name(name);

            switch (style)
            {
                case "left":       port.SetState_Style(TPortArrowStyle.ePortLeft);      break;
                case "right":      port.SetState_Style(TPortArrowStyle.ePortRight);     break;
                case "left_right": port.SetState_Style(TPortArrowStyle.ePortLeftRight); break;
                default:           port.SetState_Style(TPortArrowStyle.ePortNone);      break;
            }

            switch (ioStr)
            {
                case "input":         port.SetState_IOType(TPortIO.ePortInput);         break;
                case "output":        port.SetState_IOType(TPortIO.ePortOutput);        break;
                case "bidirectional":
                case "bidir":         port.SetState_IOType(TPortIO.ePortBidirectional); break;
                default:              port.SetState_IOType(TPortIO.ePortUnspecified);   break;
            }

            var processControl = (schServer as DXP.IServerModule)?.GetProcessControl();
            processControl?.PreProcess(schDoc, "");
            schDoc.RegisterSchObjectInContainer(port);
            processControl?.PostProcess(schDoc, "");
            schDoc.GraphicallyInvalidate();
            return ApiResponse.Ok(new JObject { ["success"] = true, ["name"] = name, ["x"] = x, ["y"] = y });
        }

        [McpTool("PlacePowerPort", "Place a power port symbol in the active schematic.", "generic.place_power_port")]
        [McpParam("x", "number", "X position in mils.", required: true)]
        [McpParam("y", "number", "Y position in mils.", required: true)]
        [McpParam("text", "string", "Power net name, e.g. 'GND', 'VCC'.", required: true)]
        [McpParam("style", "string", "Power port style: 'circle', 'arrow', 'bar', 'wave', 'gnd_power', 'gnd_signal', 'gnd_earth' (default 'circle').")]
        private static ApiResponse PlacePowerPort(JObject p)
        {
            var schServer = GetSchServer();
            var schDoc = schServer?.GetCurrentSchDocument();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            double x       = JsonUtils.Dbl(p, "x", 0);
            double y       = JsonUtils.Dbl(p, "y", 0);
            string text    = JsonUtils.Str(p, "text", "");
            string styleStr = JsonUtils.Str(p, "style", "circle").ToLower();

            if (string.IsNullOrEmpty(text))
                return ApiResponse.Fail("MISSING_PARAMS", "text parameter is required");

            var power = schServer.SchObjectFactory(TObjectId.ePowerObject, TObjectCreationMode.eCreate_Default) as ISch_PowerObject;
            if (power == null)
                return ApiResponse.Fail("CREATE_FAILED", "Failed to create power port object");

            var loc = power.GetState_Location();
            loc.X = AltiumUtils.MilsToCoord(x);
            loc.Y = AltiumUtils.MilsToCoord(y);
            power.SetState_Location(loc);
            power.SetState_Text(text);

            switch (styleStr)
            {
                case "arrow":      power.SetState_Style(TPowerObjectStyle.ePowerArrow);     break;
                case "bar":        power.SetState_Style(TPowerObjectStyle.ePowerBar);       break;
                case "wave":       power.SetState_Style(TPowerObjectStyle.ePowerWave);      break;
                case "gnd_power":  power.SetState_Style(TPowerObjectStyle.ePowerGndPower);  break;
                case "gnd_signal": power.SetState_Style(TPowerObjectStyle.ePowerGndSignal); break;
                case "gnd_earth":  power.SetState_Style(TPowerObjectStyle.ePowerGndEarth);  break;
                default:           power.SetState_Style(TPowerObjectStyle.ePowerCircle);    break;
            }

            var processControl = (schServer as DXP.IServerModule)?.GetProcessControl();
            processControl?.PreProcess(schDoc, "");
            schDoc.RegisterSchObjectInContainer(power);
            processControl?.PostProcess(schDoc, "");
            schDoc.GraphicallyInvalidate();
            return ApiResponse.Ok(new JObject { ["success"] = true, ["text"] = text, ["x"] = x, ["y"] = y });
        }

        [McpTool("PlaceNoErc", "Place a No-ERC marker at the specified position.", "generic.place_no_erc")]
        [McpParam("x", "number", "X position in mils.", required: true)]
        [McpParam("y", "number", "Y position in mils.", required: true)]
        private static ApiResponse PlaceNoErc(JObject p)
        {
            var schServer = GetSchServer();
            var schDoc = schServer?.GetCurrentSchDocument();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            double x = JsonUtils.Dbl(p, "x", 0);
            double y = JsonUtils.Dbl(p, "y", 0);

            var noErc = schServer.SchObjectFactory(TObjectId.eNoERC, TObjectCreationMode.eCreate_Default) as ISch_NoERC;
            if (noErc == null)
                return ApiResponse.Fail("CREATE_FAILED", "Failed to create No-ERC marker");

            var noErcLoc = noErc.GetState_Location();
            noErcLoc.X = AltiumUtils.MilsToCoord(x);
            noErcLoc.Y = AltiumUtils.MilsToCoord(y);
            noErc.SetState_Location(noErcLoc);

            schDoc.AddSchObject(noErc);
            schDoc.GraphicallyInvalidate();
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        [McpTool("PlaceJunction", "Place a junction at the specified position.", "generic.place_junction")]
        [McpParam("x", "number", "X position in mils.", required: true)]
        [McpParam("y", "number", "Y position in mils.", required: true)]
        private static ApiResponse PlaceJunction(JObject p)
        {
            var schServer = GetSchServer();
            var schDoc = schServer?.GetCurrentSchDocument();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            double x = JsonUtils.Dbl(p, "x", 0);
            double y = JsonUtils.Dbl(p, "y", 0);

            var junc = schServer.SchObjectFactory(TObjectId.eJunction, TObjectCreationMode.eCreate_Default) as ISch_Junction;
            if (junc == null)
                return ApiResponse.Fail("CREATE_FAILED", "Failed to create junction");

            var juncLoc = junc.GetState_Location();
            juncLoc.X = AltiumUtils.MilsToCoord(x);
            juncLoc.Y = AltiumUtils.MilsToCoord(y);
            junc.SetState_Location(juncLoc);

            schDoc.AddSchObject(junc);
            schDoc.GraphicallyInvalidate();
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        [McpTool("PlaceImage", "Place an image on the active schematic.", "generic.place_image")]
        [McpParam("x", "number", "X position in mils.", required: true)]
        [McpParam("y", "number", "Y position in mils.", required: true)]
        [McpParam("file_path", "string", "Absolute path to the image file.", required: true)]
        [McpParam("width", "number", "Image width in mils.")]
        [McpParam("height", "number", "Image height in mils.")]
        private static ApiResponse PlaceImage(JObject p)
        {
            var schServer = GetSchServer();
            var schDoc = schServer?.GetCurrentSchDocument();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            double x        = JsonUtils.Dbl(p, "x", 0);
            double y        = JsonUtils.Dbl(p, "y", 0);
            string filePath = JsonUtils.Str(p, "file_path", "");
            double width    = JsonUtils.Dbl(p, "width", 100);
            double height   = JsonUtils.Dbl(p, "height", 100);

            var image = schServer.SchObjectFactory(TObjectId.eImage, TObjectCreationMode.eCreate_Default) as ISch_Image;
            if (image == null)
                return ApiResponse.Fail("CREATE_FAILED", "Failed to create image object");

            var imageLoc = image.GetState_Location();
            imageLoc.X = AltiumUtils.MilsToCoord(x);
            imageLoc.Y = AltiumUtils.MilsToCoord(y);
            image.SetState_Location(imageLoc);

            var imageCorner = image.GetState_Corner();
            imageCorner.X = AltiumUtils.MilsToCoord(x + width);
            imageCorner.Y = AltiumUtils.MilsToCoord(y + height);
            image.SetState_Corner(imageCorner);

            image.SetState_FileName(filePath);

            schDoc.AddSchObject(image);
            schDoc.GraphicallyInvalidate();
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        #endregion

        #region Commands — Clipboard & Grid

        [McpTool("CopyObjects", "Copy the currently selected schematic objects to the clipboard.", "generic.copy_objects")]
        private static ApiResponse CopyObjects()
        {
            DXP.Utils.RunCommand("Sch:Copy", "");
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        [McpTool("SetGrid", "Set grid sizes for the active schematic.", "generic.set_grid")]
        [McpParam("snap_grid", "integer", "Snap grid size in mils.", required: true)]
        [McpParam("visible_grid", "integer", "Visible grid size in mils.")]
        private static ApiResponse SetGrid(JObject p)
        {
            var schDoc = GetSchDoc();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            int snapGrid    = JsonUtils.Int(p, "snap_grid", 0);
            int visibleGrid = JsonUtils.Int(p, "visible_grid", 0);

            if (snapGrid > 0)    schDoc.SetState_SnapGridSize(AltiumUtils.MilsToCoord(snapGrid));
            if (visibleGrid > 0) schDoc.SetState_VisibleGridSize(AltiumUtils.MilsToCoord(visibleGrid));
            schDoc.GraphicallyInvalidate();
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        #endregion

        #region Commands — Component Modification

        [McpTool("ReplaceComponent", "Replace a component's library reference.", "generic.replace_component")]
        [McpParam("designator", "string", "Component designator to update.", required: true)]
        [McpParam("new_lib_ref", "string", "New library reference.", required: true)]
        [McpParam("new_lib_path", "string", "New library path.")]
        private static ApiResponse ReplaceComponent(JObject p)
        {
            var schDoc = GetSchDoc();
            if (schDoc == null)
                return ApiResponse.Fail("NO_DOCUMENT", "No active schematic document");

            string designator = JsonUtils.Str(p, "designator", "");
            string newLibRef  = JsonUtils.Str(p, "new_lib_ref", "");
            string newLibPath = JsonUtils.Str(p, "new_lib_path", "");

            if (string.IsNullOrEmpty(designator))
                return ApiResponse.Fail("MISSING_PARAMS", "designator is required");

            ISch_Component found = null;
            var iter = schDoc.SchIterator_Create();
            try
            {
                iter.AddFilter_ObjectSet(new TObjectSet(TObjectId.eSchComponent));
                ISch_BasicContainer obj = iter.FirstSchObject();
                while (obj != null)
                {
                    var comp = obj as ISch_Component;
                    if (comp != null)
                    {
                        string compDesig = comp.GetState_SchDesignator()?.GetState_Text() ?? "";
                        if (string.Equals(compDesig, designator, StringComparison.OrdinalIgnoreCase))
                        {
                            found = comp;
                            break;
                        }
                    }
                    obj = iter.NextSchObject();
                }
            }
            finally
            {
                schDoc.SchIterator_Destroy(ref iter);
            }

            if (found == null)
                return ApiResponse.Fail("NOT_FOUND", $"Component '{designator}' not found");

            if (!string.IsNullOrEmpty(newLibRef))  found.SetState_LibReference(newLibRef);
            if (!string.IsNullOrEmpty(newLibPath)) found.SetState_SourceLibraryName(newLibPath);
            schDoc.GraphicallyInvalidate();
            return ApiResponse.Ok(new JObject { ["success"] = true });
        }

        #endregion

        #region Commands — Font

        [McpTool("GetFontSpec", "Get font properties (name, size, bold, italic) for a font ID from the active schematic.", "generic.get_font_spec")]
        [McpParam("font_id", "integer", "Font ID (1-based index).")]
        private static ApiResponse GetFontSpec(JObject p)
        {
            int fontId = JsonUtils.Int(p, "font_id", 1);
            var result = new JObject { ["font_id"] = fontId };

            var fontMgr = GetSchServer()?.GetState_FontManager();
            if (fontMgr == null)
            {
                result["note"] = "Font manager not available";
                return ApiResponse.Ok(result);
            }

            try
            {
                int size = 0, rotation = 0;
                bool underline = false, italic = false, bold = false, strikeOut = false;
                string fontName = "";
                fontMgr.GetFontSpec(fontId, ref size, ref rotation, ref underline, ref italic, ref bold, ref strikeOut, ref fontName);
                result["font_name"]  = fontName ?? "";
                result["size"]       = size;
                result["bold"]       = bold;
                result["italic"]     = italic;
                result["underline"]  = underline;
                result["strikeout"]  = strikeOut;
                result["rotation"]   = rotation;
            }
            catch
            {
                result["note"] = "Font information not available for this font ID";
            }
            return ApiResponse.Ok(result);
        }

        [McpTool("GetFontId", "Look up the font ID for a font by name and optional size in the active schematic.", "generic.get_font_id")]
        [McpParam("font_name", "string", "Font name to look up.", required: true)]
        [McpParam("size", "integer", "Font size in mils (0 = any size).")]
        [McpParam("rotation", "integer", "Font rotation (default 0).")]
        [McpParam("underline", "boolean", "Underline (default false).")]
        [McpParam("italic", "boolean", "Italic (default false).")]
        [McpParam("bold", "boolean", "Bold (default false).")]
        [McpParam("strikeout", "boolean", "Strike-out (default false).")]
        private static ApiResponse GetFontId(JObject p)
        {
            string fontName  = JsonUtils.Str(p, "font_name", "");
            if (string.IsNullOrEmpty(fontName)) fontName = "Arial";
            int    size      = JsonUtils.Int(p, "size", 0);
            int    rotation  = JsonUtils.Int(p, "rotation", 0);
            bool   underline = JsonUtils.Bool(p, "underline", false);
            bool   italic    = JsonUtils.Bool(p, "italic", false);
            bool   bold      = JsonUtils.Bool(p, "bold", false);
            bool   strikeOut = JsonUtils.Bool(p, "strikeout", false);

            var fontMgr = GetSchServer()?.GetState_FontManager();
            if (fontMgr == null)
                return ApiResponse.Ok(new JObject { ["font_id"] = -1, ["note"] = "Font manager not available" });

            int foundId = -1;
            try
            {
                foundId = fontMgr.GetFontID(size, rotation, underline, italic, bold, strikeOut, fontName);
            }
            catch
            {
                return ApiResponse.Ok(new JObject { ["font_id"] = -1, ["note"] = "Font lookup not available" });
            }

            return ApiResponse.Ok(new JObject { ["font_id"] = foundId });
        }

        #endregion
    }
}
