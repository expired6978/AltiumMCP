using AltiumMcpPlugin.ApiServer;
using AltiumMcpPlugin.Utils;
using DXP;
using EDP;
using Newtonsoft.Json.Linq;
using PCB;
using SCH;
using System;
using System.Collections.Generic;
using AltiumMcpPlugin.Mcp;

namespace AltiumMcpPlugin.Handlers
{
    internal static class LibraryHandler
    {
        #region Dispatch

        internal static ApiResponse Handle(string action, JObject p)
        {
            switch (action)
            {
                case "create_symbol":           return CreateSymbol(p);
                case "add_pin":                 return AddPin(p);
                case "add_symbol_rectangle":    return AddSymbolRectangle(p);
                case "add_symbol_line":         return AddSymbolLine(p);
                case "add_symbol_arc":          return AddSymbolArc(p);
                case "add_symbol_polygon":      return AddSymbolPolygon(p);
                case "create_footprint":        return CreateFootprint(p);
                case "add_footprint_pad":       return AddFootprintPad(p);
                case "add_footprint_track":     return AddFootprintTrack(p);
                case "add_footprint_arc":       return AddFootprintArc(p);
                case "link_footprint":          return LinkFootprint(p);
                case "link_3d_model":           return Link3dModel(p);
                case "get_components":          return GetComponents(p);
                case "search":                  return Search(p);
                case "get_component_details":   return GetComponentDetails(p);
                case "batch_set_params":        return BatchSetParams(p);
                case "batch_rename":            return BatchRename(p);
                case "diff_libraries":          return DiffLibraries(p);
                case "set_component_description": return SetComponentDescription(p);
                case "get_pin_list":            return GetPinList(p);
                case "copy_component":          return CopyComponent(p);
                default:
                    return ApiResponse.Fail("UNKNOWN_ACTION", $"Unknown library action: {action}");
            }
        }

        #endregion

        #region Helpers

        private static ISch_ServerInterface GetSchServer()
        {
            try { return DXP.GlobalVars.Client?.GetServerModuleByName("SCH") as ISch_ServerInterface; }
            catch { return null; }
        }

        private static ISch_Lib GetSchLib()
        {
            try { return GetSchServer()?.GetCurrentSchDocument() as ISch_Lib; }
            catch { return null; }
        }

        private static IPCB_ServerInterface GetPcbServer()
        {
            try { return DXP.GlobalVars.Client?.GetServerModuleByName("PCB") as IPCB_ServerInterface; }
            catch { return null; }
        }

        private static IPCB_Library GetPcbLib()
        {
            try { return GetPcbServer()?.GetCurrentPCBLibrary(); }
            catch { return null; }
        }

        private static TPinElectrical MapElectrical(string s)
        {
            switch ((s ?? "").ToLower())
            {
                case "input":          return TPinElectrical.eElectricInput;
                case "output":         return TPinElectrical.eElectricOutput;
                case "bidirectional":
                case "bidir":
                case "io":             return TPinElectrical.eElectricIO;
                case "power":          return TPinElectrical.eElectricPower;
                case "opencollector":  return TPinElectrical.eElectricOpenCollector;
                case "openemitter":    return TPinElectrical.eElectricOpenEmitter;
                case "hiz":            return TPinElectrical.eElectricHiZ;
                default:               return TPinElectrical.eElectricPassive;
            }
        }

        private static string ElectricalToString(TPinElectrical e)
        {
            switch (e)
            {
                case TPinElectrical.eElectricInput:         return "input";
                case TPinElectrical.eElectricOutput:        return "output";
                case TPinElectrical.eElectricIO:            return "bidirectional";
                case TPinElectrical.eElectricPower:         return "power";
                case TPinElectrical.eElectricOpenCollector: return "opencollector";
                case TPinElectrical.eElectricOpenEmitter:   return "openemitter";
                case TPinElectrical.eElectricHiZ:           return "hiz";
                default:                                    return "passive";
            }
        }

        private static TShape MapPadShape(string s)
        {
            switch ((s ?? "").ToLower())
            {
                case "rect":
                case "rectangle":  return TShape.eRectangular;
                case "oval":
                case "oblong":     return TShape.eRoundedRectangular;
                default:           return TShape.eRounded;
            }
        }

        private static void GraphicallyInvalidate(ISch_Lib schLib)
        {
            try { schLib.GraphicallyInvalidate(); } catch { /* best-effort */ }
        }

        private static void CollectParameters(ISch_Component comp, JObject parameters)
        {
            var iter = comp.SchIterator_Create();
            try
            {
                iter.AddFilter_ObjectSet(new SCH.TObjectSet(SCH.TObjectId.eParameter));
                var obj = iter.FirstSchObject();
                while (obj != null)
                {
                    var param = obj as ISch_Parameter;
                    if (param != null)
                    {
                        string pName = ""; string pVal = "";
                        try { pName = param.GetState_Name() ?? ""; } catch { }
                        try { pVal  = param.GetState_Text() ?? ""; } catch { }
                        if (!string.IsNullOrEmpty(pName)) parameters[pName] = pVal;
                    }
                    obj = iter.NextSchObject();
                }
            }
            finally { try { comp.SchIterator_Destroy(ref iter); } catch { } }
        }

        private static string GetFocusedDocumentPath()
        {
            try
            {
                var ws  = DXP.GlobalVars.DXPWorkSpace as EDP.IWorkspace;
                var doc = ws?.DM_FocusedDocument();
                return doc?.DM_FullPath() ?? "";
            }
            catch { return ""; }
        }

        #endregion

        #region SCH Symbol Commands

        // 1. create_symbol
        [McpTool("LibCreateSymbol", "Create a new schematic symbol in the active SchLib.", "library.create_symbol")]
        [McpParam("name", "string", "Symbol name.", required: true)]
        [McpParam("designator_prefix", "string", "Designator prefix, e.g. 'U', 'R', 'C'.")]
        [McpParam("description", "string", "Symbol description.")]
        private static ApiResponse CreateSymbol(JObject p)
        {
            var schServer = GetSchServer();
            var schLib = GetSchLib();
            if (schServer == null || schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            string name   = JsonUtils.Str(p, "name");
            string prefix = JsonUtils.Str(p, "designator_prefix", "U");
            string desc   = JsonUtils.Str(p, "description", "");

            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "name is required");

            try
            {
                var comp = schServer.SchObjectFactory(SCH.TObjectId.eSchComponent, SCH.TObjectCreationMode.eCreate_Default) as ISch_Component;
                if (comp == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create schematic component");

                comp.SetState_LibReference(name);
                comp.SetState_ComponentDescription(desc);
                try { comp.GetState_SchDesignator()?.SetState_Text(prefix + "?"); } catch { /* skip if Designator unavailable */ }

                schLib.AddSchComponent(comp);
                try { schLib.SetState_Current_SchComponent(comp); } catch { /* optional */ }
                GraphicallyInvalidate(schLib);

                return ApiResponse.Ok(new JObject { ["success"] = true, ["name"] = name });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("CREATE_FAILED", $"create_symbol failed: {ex.Message}");
            }
        }

        // 2. add_pin
        [McpTool("LibAddPin", "Add a pin to the current symbol in the active SchLib.", "library.add_pin")]
        [McpParam("designator", "string", "Pin designator number.", required: true)]
        [McpParam("name", "string", "Pin name.", required: true)]
        [McpParam("x", "integer", "X position in mils.", required: true)]
        [McpParam("y", "integer", "Y position in mils.", required: true)]
        [McpParam("length", "integer", "Pin length in mils (default 200).")]
        [McpParam("rotation", "integer", "Pin rotation in degrees (0, 90, 180, 270).")]
        [McpParam("electrical_type", "string", "Electrical type: 'input', 'output', 'bidirectional', 'power', 'passive'.")]
        private static ApiResponse AddPin(JObject p)
        {
            var schServer = GetSchServer();
            var schLib    = GetSchLib();
            if (schServer == null || schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            ISch_Component comp;
            try { comp = schLib.GetState_Current_SchComponent(); } catch { comp = null; }
            if (comp == null)
                return ApiResponse.Fail("NO_COMPONENT", "No current component in schematic library");

            string designator = JsonUtils.Str(p, "designator", "1");
            string pinName    = JsonUtils.Str(p, "name", "");
            double x          = JsonUtils.Dbl(p, "x", 0);
            double y          = JsonUtils.Dbl(p, "y", 0);
            double length     = JsonUtils.Dbl(p, "length", 200);
            int    rotation   = JsonUtils.Int(p, "rotation", 0);
            string elecStr    = JsonUtils.Str(p, "electrical_type", "passive");

            try
            {
                var pin = schServer.SchObjectFactory(SCH.TObjectId.ePin, SCH.TObjectCreationMode.eCreate_Default) as ISch_Pin;
                if (pin == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create pin object");

                pin.SetState_Designator(designator);
                pin.SetState_Name(pinName);
                pin.MoveToXY(AltiumUtils.MilsToCoord(x), AltiumUtils.MilsToCoord(y));
                pin.SetState_PinLength(AltiumUtils.MilsToCoord(length));
                pin.SetState_Orientation((TRotationBy90)(rotation / 90));
                try { pin.SetState_Electrical(MapElectrical(elecStr)); } catch { /* skip if property unsupported */ }

                comp.AddSchObject(pin);
                GraphicallyInvalidate(schLib);

                return ApiResponse.Ok(new JObject { ["success"] = true, ["designator"] = designator });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ADD_FAILED", $"add_pin failed: {ex.Message}");
            }
        }

        // 3. add_symbol_rectangle
        [McpTool("LibAddSymbolRectangle", "Add a rectangle to the current symbol body.", "library.add_symbol_rectangle")]
        [McpParam("x1", "integer", "Left X in mils.", required: true)]
        [McpParam("y1", "integer", "Bottom Y in mils.", required: true)]
        [McpParam("x2", "integer", "Right X in mils.", required: true)]
        [McpParam("y2", "integer", "Top Y in mils.", required: true)]
        private static ApiResponse AddSymbolRectangle(JObject p)
        {
            var schServer = GetSchServer();
            var schLib    = GetSchLib();
            if (schServer == null || schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            ISch_Component comp;
            try { comp = schLib.GetState_Current_SchComponent(); } catch { comp = null; }
            if (comp == null)
                return ApiResponse.Fail("NO_COMPONENT", "No current component in schematic library");

            double x1 = JsonUtils.Dbl(p, "x1", 0);
            double y1 = JsonUtils.Dbl(p, "y1", 0);
            double x2 = JsonUtils.Dbl(p, "x2", 100);
            double y2 = JsonUtils.Dbl(p, "y2", 100);

            try
            {
                var rect = schServer.SchObjectFactory(SCH.TObjectId.eRectangle, SCH.TObjectCreationMode.eCreate_Default) as ISch_Rectangle;
                if (rect == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create rectangle object");

                rect.MoveToXY(AltiumUtils.MilsToCoord(x1), AltiumUtils.MilsToCoord(y1));
                var rectCorner = new DXP.Point();
                rectCorner.X = AltiumUtils.MilsToCoord(x2);
                rectCorner.Y = AltiumUtils.MilsToCoord(y2);
                rect.SetState_Corner(rectCorner);
                rect.SetState_IsSolid(false);

                comp.AddSchObject(rect);
                GraphicallyInvalidate(schLib);

                return ApiResponse.Ok(new JObject { ["success"] = true });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ADD_FAILED", $"add_symbol_rectangle failed: {ex.Message}");
            }
        }

        // 4. add_symbol_line
        [McpTool("LibAddSymbolLine", "Add a line to the current symbol.", "library.add_symbol_line")]
        [McpParam("x1", "integer", "Start X in mils.", required: true)]
        [McpParam("y1", "integer", "Start Y in mils.", required: true)]
        [McpParam("x2", "integer", "End X in mils.", required: true)]
        [McpParam("y2", "integer", "End Y in mils.", required: true)]
        [McpParam("width", "integer", "Line width 0-3 (default 0).")]
        private static ApiResponse AddSymbolLine(JObject p)
        {
            var schServer = GetSchServer();
            var schLib    = GetSchLib();
            if (schServer == null || schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            ISch_Component comp;
            try { comp = schLib.GetState_Current_SchComponent(); } catch { comp = null; }
            if (comp == null)
                return ApiResponse.Fail("NO_COMPONENT", "No current component in schematic library");

            double x1 = JsonUtils.Dbl(p, "x1", 0);
            double y1 = JsonUtils.Dbl(p, "y1", 0);
            double x2 = JsonUtils.Dbl(p, "x2", 0);
            double y2 = JsonUtils.Dbl(p, "y2", 0);
            int width = JsonUtils.Int(p, "width", 1);
            if (width < 0) width = 0;
            if (width > 3) width = 3;

            try
            {
                var line = schServer.SchObjectFactory(SCH.TObjectId.eLine, SCH.TObjectCreationMode.eCreate_Default) as ISch_Line;
                if (line == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create line object");

                line.MoveToXY(AltiumUtils.MilsToCoord(x1), AltiumUtils.MilsToCoord(y1));
                var lineCorner = new DXP.Point();
                lineCorner.X = AltiumUtils.MilsToCoord(x2);
                lineCorner.Y = AltiumUtils.MilsToCoord(y2);
                line.SetState_Corner(lineCorner);
                line.SetState_LineWidth(width);

                var processControl = (schServer as DXP.IServerModule)?.GetProcessControl();
                processControl?.PreProcess(schLib, "");
                comp.AddSchObject(line);
                processControl?.PostProcess(schLib, "");
                GraphicallyInvalidate(schLib);

                return ApiResponse.Ok(new JObject { ["success"] = true });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ADD_FAILED", $"add_symbol_line failed: {ex.Message}");
            }
        }

        // 5. add_symbol_arc
        [McpTool("LibAddSymbolArc", "Add an arc to the current symbol.", "library.add_symbol_arc")]
        [McpParam("x_center", "integer", "Center X in mils.", required: true)]
        [McpParam("y_center", "integer", "Center Y in mils.", required: true)]
        [McpParam("radius", "integer", "Arc radius in mils.", required: true)]
        [McpParam("start_angle", "number", "Start angle in degrees.", required: true)]
        [McpParam("end_angle", "number", "End angle in degrees.", required: true)]
        [McpParam("width", "integer", "Line width 0-3 (default 0).")]
        private static ApiResponse AddSymbolArc(JObject p)
        {
            var schServer = GetSchServer();
            var schLib    = GetSchLib();
            if (schServer == null || schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            ISch_Component comp;
            try { comp = schLib.GetState_Current_SchComponent(); } catch { comp = null; }
            if (comp == null)
                return ApiResponse.Fail("NO_COMPONENT", "No current component in schematic library");

            double x          = JsonUtils.Dbl(p, "x_center", 0);
            double y          = JsonUtils.Dbl(p, "y_center", 0);
            double radius     = JsonUtils.Dbl(p, "radius", 50);
            double startAngle = JsonUtils.Dbl(p, "start_angle", 0);
            double endAngle   = JsonUtils.Dbl(p, "end_angle", 360);
            int    width      = JsonUtils.Int(p, "width", 1);
            if (width < 0) width = 0;
            if (width > 3) width = 3;

            try
            {
                var arc = schServer.SchObjectFactory(SCH.TObjectId.eArc, SCH.TObjectCreationMode.eCreate_Default) as ISch_Arc;
                if (arc == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create arc object");

                arc.MoveToXY(AltiumUtils.MilsToCoord(x), AltiumUtils.MilsToCoord(y));
                arc.SetState_Radius(AltiumUtils.MilsToCoord(radius));
                arc.SetState_StartAngle(startAngle);
                arc.SetState_EndAngle(endAngle);
                arc.SetState_LineWidth(width);

                var processControl = (schServer as DXP.IServerModule)?.GetProcessControl();
                processControl?.PreProcess(schLib, "");
                comp.AddSchObject(arc);
                processControl?.PostProcess(schLib, "");
                GraphicallyInvalidate(schLib);

                return ApiResponse.Ok(new JObject { ["success"] = true });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ADD_FAILED", $"add_symbol_arc failed: {ex.Message}");
            }
        }

        // 6. add_symbol_polygon
        [McpTool("LibAddSymbolPolygon", "Add a polygon to the current symbol.", "library.add_symbol_polygon")]
        [McpParam("vertices", "string", "Comma-separated x,y coordinates: x1,y1,x2,y2,...", required: true)]
        private static ApiResponse AddSymbolPolygon(JObject p)
        {
            var schServer = GetSchServer();
            var schLib    = GetSchLib();
            if (schServer == null || schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            ISch_Component comp;
            try { comp = schLib.GetState_Current_SchComponent(); } catch { comp = null; }
            if (comp == null)
                return ApiResponse.Fail("NO_COMPONENT", "No current component in schematic library");

            string verticesStr = JsonUtils.Str(p, "vertices", "");
            if (string.IsNullOrEmpty(verticesStr))
                return ApiResponse.Fail("MISSING_PARAMS", "vertices parameter is required");

            var coords = verticesStr.Split(',');
            if (coords.Length < 6 || coords.Length % 2 != 0)
                return ApiResponse.Fail("INVALID_PARAMS", "At least 3 vertices are required (x1,y1,x2,y2,x3,y3,...)");

            int vertexCount = coords.Length / 2;

            try
            {
                var poly = schServer.SchObjectFactory(SCH.TObjectId.ePolygon, SCH.TObjectCreationMode.eCreate_Default) as ISch_Polygon;
                if (poly == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create polygon object");

                poly.SetState_VerticesCount(vertexCount);
                poly.SetState_IsSolid(true);
                poly.SetState_LineWidth((int)SCH.TSize.eSmall);

                for (int i = 0; i < vertexCount; i++)
                {
                    double px = 0, py = 0;
                    double.TryParse(coords[i * 2].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out px);
                    double.TryParse(coords[i * 2 + 1].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out py);
                    var pt = new DXP.Point();
                    pt.X = AltiumUtils.MilsToCoord(px);
                    pt.Y = AltiumUtils.MilsToCoord(py);
                    poly.SetState_Vertex(i, pt);
                }

                var processControl = (schServer as DXP.IServerModule)?.GetProcessControl();
                processControl?.PreProcess(schLib, "");
                comp.AddSchObject(poly);
                processControl?.PostProcess(schLib, "");
                GraphicallyInvalidate(schLib);

                return ApiResponse.Ok(new JObject { ["success"] = true, ["vertices"] = vertexCount });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ADD_FAILED", $"add_symbol_polygon failed: {ex.Message}");
            }
        }

        #endregion

        #region PCB Footprint Commands

        // 7. create_footprint
        [McpTool("LibCreateFootprint", "Create a new footprint in the active PCBLib.", "library.create_footprint")]
        [McpParam("name", "string", "Footprint name.", required: true)]
        [McpParam("description", "string", "Optional description.")]
        private static ApiResponse CreateFootprint(JObject p)
        {
            var pcbServer = GetPcbServer();
            var pcbLib    = GetPcbLib();
            if (pcbServer == null || pcbLib == null)
                return ApiResponse.Fail("NO_PCBLIB", "No active PCB library document");

            string name = JsonUtils.Str(p, "name");
            string desc = JsonUtils.Str(p, "description", "");

            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "name is required");

            try
            {
                var comp = pcbLib.AddComponent(name);
                if (comp == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create footprint component");

                try { comp.SetState_Description(desc); } catch { /* skip if unavailable */ }
                try { pcbLib.SetState_CurrentComponent(comp); } catch { /* optional */ }

                return ApiResponse.Ok(new JObject { ["success"] = true, ["name"] = name });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("CREATE_FAILED", $"create_footprint failed: {ex.Message}");
            }
        }

        // 8. add_footprint_pad
        [McpTool("LibAddFootprintPad", "Add a pad to the current footprint.", "library.add_footprint_pad")]
        [McpParam("name", "string", "Pad name/number.", required: true)]
        [McpParam("x", "number", "X position in mils.", required: true)]
        [McpParam("y", "number", "Y position in mils.", required: true)]
        [McpParam("layer", "string", "Layer name, e.g. 'MultiLayer' for through-hole.")]
        [McpParam("size_x", "number", "Pad X size in mils (default 60).")]
        [McpParam("size_y", "number", "Pad Y size in mils (default 60).")]
        [McpParam("hole_size", "number", "Drill hole size in mils (0 for SMD).")]
        [McpParam("shape", "string", "Pad shape: 'round', 'rect', 'oval'.")]
        private static ApiResponse AddFootprintPad(JObject p)
        {
            var pcbServer = GetPcbServer();
            var pcbLib    = GetPcbLib();
            if (pcbServer == null || pcbLib == null)
                return ApiResponse.Fail("NO_PCBLIB", "No active PCB library document");

            IPCB_LibComponent comp;
            try { comp = pcbLib.GetState_CurrentComponent(); } catch { comp = null; }
            if (comp == null)
                return ApiResponse.Fail("NO_COMPONENT", "No current footprint in PCB library");

            string padName  = JsonUtils.Str(p, "name", "1");
            double x        = JsonUtils.Dbl(p, "x", 0);
            double y        = JsonUtils.Dbl(p, "y", 0);
            string layer    = JsonUtils.Str(p, "layer", "MultiLayer");
            double sizeX    = JsonUtils.Dbl(p, "size_x", 60);
            double sizeY    = JsonUtils.Dbl(p, "size_y", 60);
            double holeSize = JsonUtils.Dbl(p, "hole_size", 0);
            string shape    = JsonUtils.Str(p, "shape", "round");

            try
            {
                var pad = pcbServer.PCBObjectFactory(PCB.TObjectId.ePadObject, TDimensionKind.eNoDimension, PCB.TObjectCreationMode.eCreate_Default) as IPCB_Pad4;
                if (pad == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create pad object");

                pad.SetState_Name(padName);
                pad.SetState_XLocation(AltiumUtils.MilsToCoord(x));
                pad.SetState_YLocation(AltiumUtils.MilsToCoord(y));
                pad.SetState_Layer((int)AltiumUtils.LayerFromString(layer));
                pad.SetState_TopXSize(AltiumUtils.MilsToCoord(sizeX));
                pad.SetState_TopYSize(AltiumUtils.MilsToCoord(sizeY));
                pad.SetState_HoleSize(AltiumUtils.MilsToCoord(holeSize));
                try { pad.SetState_TopShape(MapPadShape(shape)); } catch { /* skip if enum mismatch */ }

                pcbServer.PreProcess();
                try
                {
                    comp.AddPCBObject(pad);
                    try { pad.SwapMaskLayersIfNeeded(); } catch { }
                }
                finally { pcbServer.PostProcess(); }

                return ApiResponse.Ok(new JObject { ["success"] = true });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ADD_FAILED", $"add_footprint_pad failed: {ex.Message}");
            }
        }

        // 9. add_footprint_track
        [McpTool("LibAddFootprintTrack", "Add a track to the current footprint.", "library.add_footprint_track")]
        [McpParam("x1", "number", "Start X in mils.", required: true)]
        [McpParam("y1", "number", "Start Y in mils.", required: true)]
        [McpParam("x2", "number", "End X in mils.", required: true)]
        [McpParam("y2", "number", "End Y in mils.", required: true)]
        [McpParam("layer", "string", "Layer name (default 'TopOverlay').")]
        [McpParam("width", "number", "Track width in mils (default 5).")]
        private static ApiResponse AddFootprintTrack(JObject p)
        {
            var pcbServer = GetPcbServer();
            var pcbLib    = GetPcbLib();
            if (pcbServer == null || pcbLib == null)
                return ApiResponse.Fail("NO_PCBLIB", "No active PCB library document");

            IPCB_LibComponent comp;
            try { comp = pcbLib.GetState_CurrentComponent(); } catch { comp = null; }
            if (comp == null)
                return ApiResponse.Fail("NO_COMPONENT", "No current footprint in PCB library");

            double x1    = JsonUtils.Dbl(p, "x1", 0);
            double y1    = JsonUtils.Dbl(p, "y1", 0);
            double x2    = JsonUtils.Dbl(p, "x2", 0);
            double y2    = JsonUtils.Dbl(p, "y2", 0);
            string layer = JsonUtils.Str(p, "layer", "TopOverlay");
            double width = JsonUtils.Dbl(p, "width", 5);

            try
            {
                var track = pcbServer.PCBObjectFactory(PCB.TObjectId.eTrackObject, TDimensionKind.eNoDimension, PCB.TObjectCreationMode.eCreate_Default) as IPCB_Track;
                if (track == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create track object");

                track.SetState_X1(AltiumUtils.MilsToCoord(x1));
                track.SetState_Y1(AltiumUtils.MilsToCoord(y1));
                track.SetState_X2(AltiumUtils.MilsToCoord(x2));
                track.SetState_Y2(AltiumUtils.MilsToCoord(y2));
                track.SetState_Width(AltiumUtils.MilsToCoord(width));
                track.SetState_Layer((int)AltiumUtils.LayerFromString(layer));

                pcbServer.PreProcess();
                try { comp.AddPCBObject(track); }
                finally { pcbServer.PostProcess(); }

                return ApiResponse.Ok(new JObject { ["success"] = true });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ADD_FAILED", $"add_footprint_track failed: {ex.Message}");
            }
        }

        // 10. add_footprint_arc
        [McpTool("LibAddFootprintArc", "Add an arc to the current footprint.", "library.add_footprint_arc")]
        [McpParam("x", "number", "Center X in mils.", required: true)]
        [McpParam("y", "number", "Center Y in mils.", required: true)]
        [McpParam("radius", "number", "Arc radius in mils.", required: true)]
        [McpParam("start_angle", "number", "Start angle in degrees.", required: true)]
        [McpParam("end_angle", "number", "End angle in degrees.", required: true)]
        [McpParam("layer", "string", "Layer name (default 'TopOverlay').")]
        [McpParam("width", "number", "Line width in mils (default 5).")]
        private static ApiResponse AddFootprintArc(JObject p)
        {
            var pcbServer = GetPcbServer();
            var pcbLib    = GetPcbLib();
            if (pcbServer == null || pcbLib == null)
                return ApiResponse.Fail("NO_PCBLIB", "No active PCB library document");

            IPCB_LibComponent comp;
            try { comp = pcbLib.GetState_CurrentComponent(); } catch { comp = null; }
            if (comp == null)
                return ApiResponse.Fail("NO_COMPONENT", "No current footprint in PCB library");

            double x          = JsonUtils.Dbl(p, "x", 0);
            double y          = JsonUtils.Dbl(p, "y", 0);
            double radius     = JsonUtils.Dbl(p, "radius", 50);
            double startAngle = JsonUtils.Dbl(p, "start_angle", 0);
            double endAngle   = JsonUtils.Dbl(p, "end_angle", 360);
            string layer      = JsonUtils.Str(p, "layer", "TopOverlay");
            double width      = JsonUtils.Dbl(p, "width", 5);

            try
            {
                var arc = pcbServer.PCBObjectFactory(PCB.TObjectId.eArcObject, TDimensionKind.eNoDimension, PCB.TObjectCreationMode.eCreate_Default) as IPCB_Arc;
                if (arc == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create arc object");

                arc.SetState_CenterX(AltiumUtils.MilsToCoord(x));
                arc.SetState_CenterY(AltiumUtils.MilsToCoord(y));
                arc.SetState_Radius(AltiumUtils.MilsToCoord(radius));
                arc.SetState_StartAngle(startAngle);
                arc.SetState_EndAngle(endAngle);
                arc.SetState_LineWidth(AltiumUtils.MilsToCoord(width));
                arc.SetState_Layer((int)AltiumUtils.LayerFromString(layer));

                pcbServer.PreProcess();
                try { comp.AddPCBObject(arc); }
                finally { pcbServer.PostProcess(); }

                return ApiResponse.Ok(new JObject { ["success"] = true });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("ADD_FAILED", $"add_footprint_arc failed: {ex.Message}");
            }
        }

        #endregion

        #region Link Commands

        // 11. link_footprint
        [McpTool("LibLinkFootprint", "Link a footprint to a schematic symbol.", "library.link_footprint")]
        [McpParam("footprint_name", "string", "Footprint name in the PCBLib.", required: true)]
        [McpParam("symbol_name", "string", "Symbol name in the SchLib. Uses the currently selected component if omitted.")]
        [McpParam("library_name", "string", "Optional footprint library path or name.")]
        private static ApiResponse LinkFootprint(JObject p)
        {
            var schLib = GetSchLib();
            if (schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            string footprintName = JsonUtils.Str(p, "footprint_name");
            string symbolName    = JsonUtils.Str(p, "symbol_name", "");
            string libraryName   = JsonUtils.Str(p, "library_name", "");
            // Also accept footprint_lib as alias for library_name
            if (string.IsNullOrEmpty(libraryName))
                libraryName = JsonUtils.Str(p, "footprint_lib", "");

            if (string.IsNullOrEmpty(footprintName))
                return ApiResponse.Fail("MISSING_PARAMS", "footprint_name is required");

            try
            {
                ISch_Component comp = null;
                if (!string.IsNullOrEmpty(symbolName))
                {
                    try { comp = schLib.GetState_SchComponentByLibRef(symbolName); } catch { comp = null; }
                    if (comp == null)
                        return ApiResponse.Fail("NOT_FOUND", $"Symbol '{symbolName}' not found in library");
                }
                else
                {
                    try { comp = schLib.GetState_Current_SchComponent(); } catch { comp = null; }
                    if (comp == null)
                        return ApiResponse.Fail("NO_COMPONENT", "No component is selected in the schematic library");
                }

                var impl = comp.AddSchImplementation();
                if (impl == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create implementation object");

                impl.SetState_ModelName(footprintName);
                impl.SetState_ModelType("PCBLIB");
                if (!string.IsNullOrEmpty(libraryName))
                {
                    impl.SetState_UseComponentLibrary(false);
                    impl.AddDataFileLink(footprintName, libraryName, "PCBLIB");
                }

                GraphicallyInvalidate(schLib);
                return ApiResponse.Ok(new JObject { ["success"] = true, ["footprint"] = footprintName });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("LINK_FAILED", $"link_footprint failed: {ex.Message}");
            }
        }

        // 12. link_3d_model
        [McpTool("LibLink3dModel", "Link a 3D model to the current component in the active SchLib.", "library.link_3d_model")]
        [McpParam("model_path", "string", "Path to the 3D model file.", required: true)]
        [McpParam("model_name", "string", "Model name override. Defaults to the filename of model_path.")]
        private static ApiResponse Link3dModel(JObject p)
        {
            var schServer = GetSchServer();
            var schLib    = GetSchLib();
            if (schServer == null || schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            string modelPath = JsonUtils.Str(p, "model_path");
            if (string.IsNullOrEmpty(modelPath))
                return ApiResponse.Fail("MISSING_PARAMS", "model_path is required");

            string modelName = JsonUtils.Str(p, "model_name");
            if (string.IsNullOrEmpty(modelName))
                modelName = System.IO.Path.GetFileName(modelPath);

            var comp = schLib.GetState_Current_SchComponent();
            if (comp == null)
                return ApiResponse.Fail("NO_COMPONENT", "No component is selected in the schematic library");

            try
            {
                var impl = comp.AddSchImplementation();
                if (impl == null)
                    return ApiResponse.Fail("LINK_FAILED", "Failed to create implementation object");

                impl.SetState_ModelName(modelName);
                impl.SetState_ModelType("PCB3DModel");

                string compName = "";
                try { compName = comp.GetState_LibReference() ?? ""; } catch { }

                GraphicallyInvalidate(schLib);

                return ApiResponse.Ok(new JObject
                {
                    ["success"]        = true,
                    ["component_name"] = compName,
                    ["model_path"]     = modelPath
                });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("LINK_FAILED", $"link_3d_model failed: {ex.Message}");
            }
        }

        #endregion

        #region Query Commands

        // 13. get_components
        [McpTool("LibGetComponents", "Get all components in the active library.", "library.get_components")]
        [McpParam("library_path", "string", "Path to the library file. Uses active document if omitted.")]
        private static ApiResponse GetComponents(JObject p)
        {
            string libPath = JsonUtils.Str(p, "library_path", "").Replace("\\\\", "\\");
            if (string.IsNullOrEmpty(libPath))
                libPath = GetFocusedDocumentPath();

            if (string.IsNullOrEmpty(libPath))
                return ApiResponse.Fail("NO_LIBRARY", "No library path and no active document");

            var schServer = GetSchServer();
            ILibCompInfoReader reader = null;
            try { reader = schServer?.CreateLibCompInfoReader(libPath); } catch { }

            if (reader == null)
                return ApiResponse.Fail("READER_FAILED", "Failed to create library reader for: " + libPath);

            try
            {
                reader.ReadAllComponentInfo();
                int count      = reader.NumComponentInfos();
                var components = new JArray();
                var schLib     = GetSchLib();

                for (int i = 0; i < count; i++)
                {
                    var info = reader.GetState_ComponentInfo(i);
                    if (info == null) continue;

                    string compName = ""; string compDesc = "";
                    try { compName = info.GetState_CompName()    ?? ""; } catch { }
                    try { compDesc = info.GetState_Description() ?? ""; } catch { }

                    var parameters = new JObject();
                    if (schLib != null)
                    {
                        ISch_Component comp = null;
                        try { comp = schLib.GetState_SchComponentByLibRef(compName); } catch { }
                        if (comp != null)
                            CollectParameters(comp, parameters);
                    }

                    components.Add(new JObject
                    {
                        ["name"]        = compName,
                        ["description"] = compDesc,
                        ["parameters"]  = parameters
                    });
                }

                return ApiResponse.Ok(new JObject
                {
                    ["count"]      = count,
                    ["components"] = components
                });
            }
            finally
            {
                try { schServer?.DestroyCompInfoReader(ref reader); } catch { }
            }
        }

        // 14. search
        [McpTool("LibSearch", "Search for components using the built-in Altium library search.", "library.search")]
        [McpParam("query", "string", "Search query string.", required: true)]
        private static ApiResponse Search(JObject p)
        {
            string query = JsonUtils.Str(p, "query", "");

            DXP.Utils.RunCommand("Client:FindComponent", "Query=" + query);

            return ApiResponse.Ok(new JObject
            {
                ["success"] = true,
                ["query"]   = query
            });
        }

        // 15. get_component_details
        [McpTool("LibGetComponentDetails", "Get information about a specific component in the active library.", "library.get_component_details")]
        [McpParam("component_name", "string", "Component name.", required: true)]
        private static ApiResponse GetComponentDetails(JObject p)
        {
            string name = JsonUtils.Str(p, "component_name");
            if (string.IsNullOrEmpty(name)) name = JsonUtils.Str(p, "name");
            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "component_name is required");

            string libPath = GetFocusedDocumentPath();
            if (string.IsNullOrEmpty(libPath))
                return ApiResponse.Fail("NO_LIBRARY", "No library document is active");

            var schServer = GetSchServer();
            ILibCompInfoReader reader = null;
            try { reader = schServer?.CreateLibCompInfoReader(libPath); } catch { }

            if (reader == null)
                return ApiResponse.Fail("READER_FAILED", "Failed to create library reader");

            try
            {
                reader.ReadAllComponentInfo();
                int count = reader.NumComponentInfos();

                IComponentInfo found = null;
                for (int i = 0; i < count; i++)
                {
                    var info = reader.GetState_ComponentInfo(i);
                    if (info == null) continue;
                    string infoName = "";
                    try { infoName = info.GetState_CompName() ?? ""; } catch { }
                    if (string.Equals(infoName, name, StringComparison.Ordinal))
                    {
                        found = info;
                        break;
                    }
                }

                if (found == null)
                    return ApiResponse.Fail("COMPONENT_NOT_FOUND", $"Component not found: {name}");

                string compName = ""; string compDesc = ""; int partCount = 1;
                try { compName  = found.GetState_CompName()    ?? ""; } catch { }
                try { compDesc  = found.GetState_Description() ?? ""; } catch { }
                try { partCount = found.GetState_PartCount();         } catch { }

                return ApiResponse.Ok(new JObject
                {
                    ["name"]        = compName,
                    ["description"] = compDesc,
                    ["part_count"]  = partCount
                });
            }
            finally
            {
                try { schServer?.DestroyCompInfoReader(ref reader); } catch { }
            }
        }

        // 16. batch_set_params
        [McpTool("LibBatchSetParams", "Set parameters on library components from a pipe-delimited file.", "library.batch_set_params")]
        [McpParam("parameters_file", "string", "Path to a pipe-delimited file (CompName|ParamName|ParamValue).", required: true)]
        [McpParam("library_path", "string", "Optional path to the library file to open before processing.")]
        private static ApiResponse BatchSetParams(JObject p)
        {
            var schServer = GetSchServer();

            string libraryPath = JsonUtils.Str(p, "library_path", "").Replace("\\\\", "\\");
            if (!string.IsNullOrEmpty(libraryPath))
                DXP.Utils.RunCommand("WorkspaceManager:OpenObject", $"ObjectKind=Document|FileName={libraryPath}");

            var schLib = GetSchLib();
            if (schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            string parametersFile = JsonUtils.Str(p, "parameters_file", "").Replace("\\\\", "\\");
            if (string.IsNullOrEmpty(parametersFile))
                return ApiResponse.Fail("MISSING_PARAMS", "parameters_file is required");

            if (!System.IO.File.Exists(parametersFile))
                return ApiResponse.Fail("FILE_NOT_FOUND", $"File not found: {parametersFile}");

            int updated = 0, created = 0, failed = 0, totalLines = 0;
            var processControl = (schServer as DXP.IServerModule)?.GetProcessControl();
            processControl?.PreProcess(schLib, "");
            try
            {
                var lines = System.IO.File.ReadAllLines(parametersFile);
                foreach (var rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line)) continue;
                    totalLines++;

                    var parts = line.Split('|');
                    if (parts.Length < 3) { failed++; continue; }

                    string compName   = parts[0];
                    string paramName  = parts[1];
                    string paramValue = parts[2];

                    ISch_Component comp;
                    try { comp = schLib.GetState_SchComponentByLibRef(compName); } catch { comp = null; }
                    if (comp == null) { failed++; continue; }

                    if (paramName == "Description")
                    {
                        try { comp.SetState_ComponentDescription(paramValue); updated++; }
                        catch { failed++; }
                        continue;
                    }

                    ISch_Parameter foundParam = null;
                    var iter = comp.SchIterator_Create();
                    try
                    {
                        iter.AddFilter_ObjectSet(new SCH.TObjectSet(SCH.TObjectId.eParameter));
                        var obj = iter.FirstSchObject();
                        while (obj != null)
                        {
                            var param = obj as ISch_Parameter;
                            if (param != null)
                            {
                                string pn = "";
                                try { pn = param.GetState_Name() ?? ""; } catch { }
                                if (pn == paramName) { foundParam = param; break; }
                            }
                            obj = iter.NextSchObject();
                        }
                    }
                    finally { try { comp.SchIterator_Destroy(ref iter); } catch { } }

                    if (foundParam != null)
                    {
                        try { foundParam.SetState_Text(paramValue); updated++; }
                        catch { failed++; }
                    }
                    else
                    {
                        try
                        {
                            var newParam = schServer?.SchObjectFactory(SCH.TObjectId.eParameter, SCH.TObjectCreationMode.eCreate_Default) as ISch_Parameter;
                            if (newParam != null)
                            {
                                newParam.SetState_Name(paramName);
                                newParam.SetState_Text(paramValue);
                                comp.AddSchObject(newParam);
                                created++;
                            }
                            else failed++;
                        }
                        catch { failed++; }
                    }
                }
            }
            catch (Exception ex)
            {
                processControl?.PostProcess(schLib, "");
                return ApiResponse.Fail("BATCH_FAILED", $"batch_set_params failed: {ex.Message}");
            }

            processControl?.PostProcess(schLib, "");
            GraphicallyInvalidate(schLib);
            return ApiResponse.Ok(new JObject
            {
                ["updated"]     = updated,
                ["created"]     = created,
                ["failed"]      = failed,
                ["total_lines"] = totalLines
            });
        }

        // 17. batch_rename
        [McpTool("LibBatchRename", "Rename components in the active library from a pipe-delimited file.", "library.batch_rename")]
        [McpParam("rename_file", "string", "Path to a pipe-delimited file (OldName|NewName).", required: true)]
        [McpParam("library_path", "string", "Optional path to the library file to open before processing.")]
        private static ApiResponse BatchRename(JObject p)
        {
            string libraryPath = JsonUtils.Str(p, "library_path", "").Replace("\\\\", "\\");
            if (!string.IsNullOrEmpty(libraryPath))
                DXP.Utils.RunCommand("WorkspaceManager:OpenObject", $"ObjectKind=Document|FileName={libraryPath}");

            var schLib = GetSchLib();
            if (schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            string renameFile = JsonUtils.Str(p, "rename_file", "").Replace("\\\\", "\\");
            if (string.IsNullOrEmpty(renameFile))
                return ApiResponse.Fail("MISSING_PARAMS", "rename_file is required");

            if (!System.IO.File.Exists(renameFile))
                return ApiResponse.Fail("FILE_NOT_FOUND", $"File not found: {renameFile}");

            int renamed = 0, failed = 0, totalLines = 0;
            var processControl = (GetSchServer() as DXP.IServerModule)?.GetProcessControl();
            processControl?.PreProcess(schLib, "");
            try
            {
                var lines = System.IO.File.ReadAllLines(renameFile);
                foreach (var rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line)) continue;
                    totalLines++;

                    int pipeIdx = line.IndexOf('|');
                    if (pipeIdx < 0) { failed++; continue; }

                    string oldName = line.Substring(0, pipeIdx);
                    string newName = line.Substring(pipeIdx + 1);

                    ISch_Component comp;
                    try { comp = schLib.GetState_SchComponentByLibRef(oldName); } catch { comp = null; }
                    if (comp == null) { failed++; continue; }

                    try
                    {
                        schLib.RemoveSchComponent(comp);
                        comp.SetState_LibReference(newName);
                        schLib.AddSchComponent(comp);
                        renamed++;
                    }
                    catch { failed++; }
                }
            }
            catch (Exception ex)
            {
                processControl?.PostProcess(schLib, "");
                return ApiResponse.Fail("BATCH_FAILED", $"batch_rename failed: {ex.Message}");
            }

            processControl?.PostProcess(schLib, "");
            GraphicallyInvalidate(schLib);
            DXP.Utils.RunCommand("WorkspaceManager:SaveObject", "ObjectKind=FocusedDocument");
            return ApiResponse.Ok(new JObject
            {
                ["renamed"]     = renamed,
                ["failed"]      = failed,
                ["total_lines"] = totalLines
            });
        }

        // 18. diff_libraries
        [McpTool("LibDiffLibraries", "Compare two Altium SchLib libraries and return a diff of added, removed, and common components.", "library.diff_libraries")]
        [McpParam("library_a", "string", "Absolute path to the first library file.", required: true)]
        [McpParam("library_b", "string", "Absolute path to the second library file.", required: true)]
        private static ApiResponse DiffLibraries(JObject p)
        {
            string pathA = JsonUtils.Str(p, "library_a").Replace("\\\\", "\\");
            string pathB = JsonUtils.Str(p, "library_b").Replace("\\\\", "\\");

            if (string.IsNullOrEmpty(pathA) || string.IsNullOrEmpty(pathB))
                return ApiResponse.Fail("MISSING_PARAMS", "library_a and library_b are required");

            var schServer = GetSchServer();
            if (schServer == null)
                return ApiResponse.Fail("NO_SERVER", "SCH server not available");

            ILibCompInfoReader readerA = schServer.CreateLibCompInfoReader(pathA);
            if (readerA == null)
                return ApiResponse.Fail("READER_FAILED", "Cannot read library A");
            readerA.ReadAllComponentInfo();
            int numA = readerA.NumComponentInfos();

            ILibCompInfoReader readerB = schServer.CreateLibCompInfoReader(pathB);
            if (readerB == null)
            {
                schServer.DestroyCompInfoReader(ref readerA);
                return ApiResponse.Fail("READER_FAILED", "Cannot read library B");
            }
            readerB.ReadAllComponentInfo();
            int numB = readerB.NumComponentInfos();

            try
            {
                var onlyA   = new JArray();
                var onlyB   = new JArray();
                var common  = new JArray();

                // Components in A: check if each exists in B
                for (int i = 0; i < numA; i++)
                {
                    string nameA = readerA.GetState_ComponentInfo(i).GetState_CompName();
                    bool foundInB = false;
                    for (int j = 0; j < numB; j++)
                    {
                        if (readerB.GetState_ComponentInfo(j).GetState_CompName() == nameA)
                        {
                            foundInB = true;
                            break;
                        }
                    }
                    if (foundInB) common.Add(nameA);
                    else          onlyA.Add(nameA);
                }

                // Components only in B
                for (int i = 0; i < numB; i++)
                {
                    string nameB = readerB.GetState_ComponentInfo(i).GetState_CompName();
                    bool foundInA = false;
                    for (int j = 0; j < numA; j++)
                    {
                        if (readerA.GetState_ComponentInfo(j).GetState_CompName() == nameB)
                        {
                            foundInA = true;
                            break;
                        }
                    }
                    if (!foundInA) onlyB.Add(nameB);
                }

                return ApiResponse.Ok(new JObject
                {
                    ["only_in_a"] = onlyA,
                    ["only_in_b"] = onlyB,
                    ["common"]    = common,
                    ["count_a"]   = numA,
                    ["count_b"]   = numB,
                    ["only_a"]    = onlyA.Count,
                    ["only_b"]    = onlyB.Count,
                    ["shared"]    = common.Count
                });
            }
            finally
            {
                schServer.DestroyCompInfoReader(ref readerA);
                schServer.DestroyCompInfoReader(ref readerB);
            }
        }

        // 19. set_component_description
        [McpTool("LibSetComponentDescription", "Set the description of a library component.", "library.set_component_description")]
        [McpParam("component_name", "string", "Component name.", required: true)]
        [McpParam("description", "string", "New description.", required: true)]
        private static ApiResponse SetComponentDescription(JObject p)
        {
            string name = JsonUtils.Str(p, "component_name");
            string desc = JsonUtils.Str(p, "description", "");

            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "component_name is required");

            var schLib = GetSchLib();
            if (schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            ISch_Component comp;
            try { comp = schLib.GetState_SchComponentByLibRef(name); } catch { comp = null; }
            if (comp == null)
                return ApiResponse.Fail("COMPONENT_NOT_FOUND", $"Component '{name}' not found");

            var processControl = (GetSchServer() as DXP.IServerModule)?.GetProcessControl();
            try { processControl?.PreProcess(schLib, ""); } catch { }
            try { comp.SetState_ComponentDescription(desc); }
            catch (Exception ex)
            {
                try { processControl?.PostProcess(schLib, ""); } catch { }
                return ApiResponse.Fail("SET_FAILED", $"set_component_description failed: {ex.Message}");
            }
            try { processControl?.PostProcess(schLib, ""); } catch { }

            GraphicallyInvalidate(schLib);
            return ApiResponse.Ok(new JObject { ["success"] = true, ["component"] = name, ["description"] = desc });
        }

        // 20. get_pin_list
        [McpTool("LibGetPinList", "Get the pin list for the current schematic symbol.", "library.get_pin_list")]
        private static ApiResponse GetPinList(JObject p)
        {
            var schLib = GetSchLib();
            if (schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            ISch_Component comp;
            try { comp = schLib.GetState_Current_SchComponent(); } catch { comp = null; }
            if (comp == null)
                return ApiResponse.Fail("NO_COMPONENT", "No current component in schematic library");

            string compRef = "";
            try { compRef = comp.GetState_LibReference() ?? ""; } catch { }

            var pins = new JArray();
            try
            {
                var iter = comp.SchIterator_Create();
                try
                {
                    iter.AddFilter_ObjectSet(new SCH.TObjectSet(SCH.TObjectId.ePin));
                    var obj = iter.FirstSchObject();
                    while (obj != null)
                    {
                        var pin = obj as ISch_Pin;
                        if (pin != null)
                        {
                            string pinDes = ""; string pinName = ""; string elec = "passive";
                            double pinX = 0, pinY = 0;
                            int    pinLen = 0, orientation = 0;
                            bool   hidden = false;
                            try { pinDes  = pin.GetState_Designator() ?? ""; } catch { }
                            try { pinName  = pin.GetState_Name() ?? ""; } catch { }
                            try { elec     = ElectricalToString(pin.GetState_Electrical()); } catch { }
                            try { var loc = pin.Internal_GetState_Location(); if (loc != null) pinX = AltiumUtils.CoordToMils(loc.GetX()); } catch { }
                            try { var loc = pin.Internal_GetState_Location(); if (loc != null) pinY = AltiumUtils.CoordToMils(loc.GetY()); } catch { }
                            try { pinLen      = (int)AltiumUtils.CoordToMils(pin.GetState_PinLength()); } catch { }
                            try { orientation = (int)pin.GetState_Orientation(); } catch { }
                            try { hidden      = pin.GetState_IsHidden(); } catch { }
                            pins.Add(new JObject
                            {
                                ["designator"]      = pinDes,
                                ["name"]            = pinName,
                                ["electrical_type"] = elec,
                                ["x"]               = pinX,
                                ["y"]               = pinY,
                                ["length"]          = pinLen,
                                ["orientation"]     = orientation,
                                ["hidden"]          = hidden
                            });
                        }
                        obj = iter.NextSchObject();
                    }
                }
                finally
                {
                    try { comp.SchIterator_Destroy(ref iter); } catch { }
                }
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("QUERY_FAILED", $"get_pin_list failed: {ex.Message}");
            }

            return ApiResponse.Ok(new JObject { ["component"] = compRef, ["count"] = pins.Count, ["pins"] = pins });
        }

        // 21. copy_component
        [McpTool("LibCopyComponent", "Copy a component within the active library.", "library.copy_component")]
        [McpParam("source_name", "string", "Source component name.", required: true)]
        [McpParam("target_name", "string", "New component name.", required: true)]
        private static ApiResponse CopyComponent(JObject p)
        {
            string sourceName = JsonUtils.Str(p, "source_name");
            string targetName = JsonUtils.Str(p, "target_name");

            if (string.IsNullOrEmpty(sourceName) || string.IsNullOrEmpty(targetName))
                return ApiResponse.Fail("MISSING_PARAMS", "source_name and target_name are required");

            var schServer = GetSchServer();
            var schLib = GetSchLib();
            if (schLib == null)
                return ApiResponse.Fail("NO_SCHLIB", "No active schematic library document");

            ISch_Component srcComp;
            try { srcComp = schLib.GetState_SchComponentByLibRef(sourceName); } catch { srcComp = null; }
            if (srcComp == null)
                return ApiResponse.Fail("NOT_FOUND", $"Source component '{sourceName}' not found");

            ISch_Component existing;
            try { existing = schLib.GetState_SchComponentByLibRef(targetName); } catch { existing = null; }
            if (existing != null)
                return ApiResponse.Fail("NAME_EXISTS", $"A component named \"{targetName}\" already exists");

            try
            {
                var copy = srcComp.Replicate() as ISch_Component;
                if (copy == null)
                    return ApiResponse.Fail("COPY_FAILED", "Failed to replicate component");

                copy.SetState_LibReference(targetName);

                var processControl = (schServer as DXP.IServerModule)?.GetProcessControl();
                processControl?.PreProcess(schLib, "");
                schLib.AddSchComponent(copy);
                processControl?.PostProcess(schLib, "");

                schLib.SetState_Current_SchComponent(copy);
                GraphicallyInvalidate(schLib);

                return ApiResponse.Ok(new JObject { ["success"] = true, ["source"] = sourceName, ["new_name"] = targetName });
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("COPY_FAILED", $"copy_component failed: {ex.Message}");
            }
        }

        #endregion
    }
}
