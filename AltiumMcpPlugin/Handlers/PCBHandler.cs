using AltiumMcpPlugin.ApiServer;
using AltiumMcpPlugin.Utils;
using DXP;
using Newtonsoft.Json.Linq;
using PCB;
using System;
using System.Collections.Generic;
using AltiumMcpPlugin.Mcp;

namespace AltiumMcpPlugin.Handlers
{
    internal static class PCBHandler
    {
        #region Dispatch

        internal static ApiResponse Handle(string action, JObject p)
        {
            switch (action)
            {
                case "get_nets":                 return GetNets();
                case "get_net_classes":          return GetNetClasses();
                case "create_net_class":         return CreateNetClass(p);
                case "get_design_rules":         return GetDesignRules();
                case "run_drc":                  return RunDrc(p);
                case "get_components":           return GetComponents();
                case "move_component":           return MoveComponent(p);
                case "get_trace_lengths":        return GetTraceLengths(p);
                case "get_layer_stackup":        return GetLayerStackup();
                case "get_board_outline":        return GetBoardOutline();
                case "get_selected_objects":     return GetSelectedObjects();
                case "set_layer_visibility":     return SetLayerVisibility(p);
                case "repour_polygons":          return RepourPolygons();
                case "place_via":               return PlaceVia(p);
                case "place_track":             return PlaceTrack(p);
                case "place_arc":               return PlaceArc(p);
                case "place_text":              return PlaceText(p);
                case "place_fill":              return PlaceFill(p);
                case "create_design_rule":       return CreateDesignRule(p);
                case "delete_design_rule":       return DeleteDesignRule(p);
                case "get_component_pads":       return GetComponentPads(p);
                case "flip_component":           return FlipComponent(p);
                case "align_components":         return AlignComponents(p);
                case "get_clearance_violations": return GetClearanceViolations();
                case "snap_to_grid":            return SnapToGrid(p);
                case "get_vias":                return GetVias();
                case "delete_object":           return DeleteObject(p);
                case "get_pad_properties":       return GetPadProperties(p);
                case "set_track_width":          return SetTrackWidth(p);
                case "get_unrouted_nets":        return GetUnroutedNets();
                case "get_polygons":            return GetPolygons();
                case "modify_polygon":           return ModifyPolygon(p);
                case "get_board_statistics":     return GetBoardStatistics();
                case "export_coordinates":       return ExportCoordinates();
                case "get_diff_pair_rules":      return GetDiffPairRules();
                case "get_room_rules":           return GetRoomRules();
                case "create_room":             return CreateRoom(p);
                case "start_polygon_placement":  return StartPolygonPlacement(p);
                default:
                    return ApiResponse.Fail("UNKNOWN_ACTION", $"Unknown PCB action: {action}");
            }
        }

        #endregion

        #region Helpers

        private static IPCB_ServerInterface GetPcbServer()
            => DXP.GlobalVars.Client.GetServerModuleByName("PCB") as IPCB_ServerInterface;

        private static ApiResponse WithBoard(Func<IPCB_ServerInterface, IPCB_Board, ApiResponse> fn)
        {
            var pcbServer = GetPcbServer();
            if (pcbServer == null)
                return ApiResponse.Fail("NO_PCB_SERVER", "PCB server module is not available");

            var board = pcbServer.GetCurrentPCBBoard();
            if (board == null)
                return ApiResponse.Fail("NO_PCB", "No PCB document is active");

            return fn(pcbServer, board);
        }

        private static IPCB_BoardIterator CreateIterator(IPCB_Board board, TObjectId objectType)
        {
            var iter = board.BoardIterator_Create();
            iter.AddFilter_ObjectSet(new TObjectSet(objectType));
            iter.AddFilter_AllLayers();
            iter.AddFilter_Method(TIterationMethod.eProcessAll);
            return iter;
        }

        private static IPCB_Net2 FindNet(IPCB_Board board, string netName)
        {
            var iter = CreateIterator(board, TObjectId.eNetObject);
            var obj = iter.FirstPCBObject();
            while (obj != null)
            {
                var net = obj as IPCB_Net2;
                if (net != null && net.GetState_Name() == netName)
                {
                    board.BoardIterator_Destroy(ref iter);
                    return net;
                }
                obj = iter.NextPCBObject();
            }
            board.BoardIterator_Destroy(ref iter);
            return null;
        }

        private static IPCB_Component FindComponent(IPCB_Board board, string designator)
        {
            var iter = CreateIterator(board, TObjectId.eComponentObject);
            var obj = iter.FirstPCBObject();
            while (obj != null)
            {
                var comp = obj as IPCB_Component;
                if (comp != null)
                {
                    string des = "";
                    try { des = comp.GetState_Name()?.GetState_Text() ?? ""; } catch { }
                    if (des == designator)
                    {
                        board.BoardIterator_Destroy(ref iter);
                        return comp;
                    }
                }
                obj = iter.NextPCBObject();
            }
            board.BoardIterator_Destroy(ref iter);
            return null;
        }

        #endregion

        #region Commands

        // 1. get_nets
        [McpTool("PcbGetNets", "Get all unique net names from the active PCB board.", "pcb.get_nets")]
        private static ApiResponse GetNets()
        {
            return WithBoard((pcbServer, board) =>
            {
                var nets = new JArray();
                var iter = CreateIterator(board, TObjectId.eNetObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var net = obj as IPCB_Net;
                    if (net != null)
                    {
                        var entry = new JObject { ["name"] = net.GetState_Name() };
                        var net2 = net as IPCB_Net2;
                        if (net2 != null)
                        {
                            try { entry["routed_length_mils"] = Math.Round(AltiumUtils.CoordToMils((int)net2.GetState_RoutedLength64()), 4); } catch { }
                            try { entry["signal_length_mils"] = Math.Round(AltiumUtils.CoordToMils((int)net2.GetState_SignalLength()), 4); } catch { }
                        }
                        nets.Add(entry);
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);
                return ApiResponse.Ok(new JObject { ["nets"] = nets, ["count"] = nets.Count });
            });
        }

        // 2. get_net_classes
        [McpTool("PcbGetNetClasses", "Get all net classes and their member nets from the active PCB board.", "pcb.get_net_classes")]
        private static ApiResponse GetNetClasses()
        {
            return WithBoard((pcbServer, board) =>
            {
                var classes = new JArray();
                var iter = CreateIterator(board, TObjectId.eClassObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var cls = obj as IPCB_ObjectClass;
                    if (cls != null && cls.GetState_MemberKind() == TClassMemberKind.eClassMemberKind_Net)
                    {
                        var members = new JArray();
                        for (int i = 0; ; i++)
                        {
                            string memberName = cls.GetState_MemberName(i);
                            if (string.IsNullOrEmpty(memberName)) break;
                            members.Add(memberName);
                        }

                        var entry = new JObject
                        {
                            ["name"] = cls.GetState_Name(),
                            ["nets"] = members
                        };

                        var cls2 = cls as IPCB_ObjectClass2;
                        if (cls2 != null)
                        {
                            try { entry["display_name"] = cls2.GetState_DisplayName(); } catch { }
                            try { entry["members_count"] = cls2.GetState_MembersCount(); } catch { }
                        }

                        classes.Add(entry);
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);
                return ApiResponse.Ok(new JObject { ["classes"] = classes });
            });
        }

        // 3. create_net_class
        [McpTool("PcbCreateNetClass", "Create a new net class on the active PCB board.", "pcb.create_net_class")]
        [McpParam("name", "string", "Net class name.", required: true)]
        [McpParam("nets", "string", "Comma-separated list of net names to add to the class.", required: true)]
        private static ApiResponse CreateNetClass(JObject p)
        {
            string name = JsonUtils.Str(p, "name", "");
            string netsParam = JsonUtils.Str(p, "nets", "");
            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "name is required");

            return WithBoard((pcbServer, board) =>
            {
                // Search for an existing net class with the same name
                IPCB_ObjectClass netClass = null;
                var searchIter = CreateIterator(board, TObjectId.eClassObject);
                var searchObj = searchIter.FirstPCBObject();
                while (searchObj != null)
                {
                    var existing = searchObj as IPCB_ObjectClass;
                    if (existing != null &&
                        existing.Internal_GetState_MemberKind() == (int)TClassMemberKind.eClassMemberKind_Net &&
                        existing.GetState_Name() == name)
                    {
                        netClass = existing;
                        break;
                    }
                    searchObj = searchIter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref searchIter);

                bool classCreated = netClass == null;
                if (classCreated)
                {
                    pcbServer.PreProcess();
                    netClass = pcbServer.PCBClassFactoryByClassMember(TClassMemberKind.eClassMemberKind_Net);
                    netClass.SetState_SuperClass(false);
                    netClass.SetState_Name(name);
                    board.AddPCBObject(netClass);
                    pcbServer.PostProcess();
                }

                int netsAdded = 0;
                if (!string.IsNullOrEmpty(netsParam))
                {
                    foreach (var net in netsParam.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string netName = net.Trim();
                        if (!string.IsNullOrEmpty(netName))
                        {
                            pcbServer.PreProcess();
                            netClass.AddMemberByName(netName);
                            pcbServer.PostProcess();
                            netsAdded++;
                        }
                    }
                }

                board.GraphicallyInvalidate();

                var result = new JObject
                {
                    ["class_name"] = name,
                    ["class_created"] = classCreated,
                    ["nets_added"] = netsAdded
                };

                var netClass2 = netClass as IPCB_ObjectClass2;
                if (netClass2 != null)
                {
                    try { result["display_name"] = netClass2.GetState_DisplayName(); } catch { }
                    try { result["members_count"] = netClass2.GetState_MembersCount(); } catch { }
                }

                return ApiResponse.Ok(result);
            });
        }

        // 4. get_design_rules
        [McpTool("PcbGetDesignRules", "Get all design rules from the active PCB board.", "pcb.get_design_rules")]
        private static ApiResponse GetDesignRules()
        {
            return WithBoard((pcbServer, board) =>
            {
                var rules = new JArray();
                var iter = CreateIterator(board, TObjectId.eRuleObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var rule = obj as IPCB_Rule;
                    if (rule != null)
                    {
                        rules.Add(new JObject
                        {
                            ["name"] = rule.GetState_Name(),
                            ["rule_kind"] = rule.Internal_GetState_RuleKind(),
                            ["scope_1"] = rule.GetState_Scope1Expression() ?? "",
                            ["scope_2"] = rule.GetState_Scope2Expression() ?? "",
                            ["enabled"] = rule.GetState_DRCEnabled(),
                            ["priority"] = rule.Priority(),
                            ["comment"] = rule.GetState_Comment() ?? "",
                            ["descriptor"] = rule.GetState_ShortDescriptorString() ?? ""
                        });
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);
                return ApiResponse.Ok(new JObject { ["rules"] = rules, ["count"] = rules.Count });
            });
        }

        // 5. run_drc
        [McpTool("PcbRunDrc", "Run the Design Rule Check (DRC) on the active PCB board and return violations.", "pcb.run_drc")]
        [McpParam("start_index", "integer", "Zero-based index of the first violation to return (default 0).")]
        [McpParam("count", "integer", "Maximum number of violations to return (default 100).")]
        private static ApiResponse RunDrc(JObject p)
        {
            int startIndex = JsonUtils.Int(p, "start_index", 0);
            int count = JsonUtils.Int(p, "count", 100);
            if (startIndex < 0) startIndex = 0;
            if (count < 1) count = 1;

            try { DXP.Utils.RunCommand("PCB:RunDRC", ""); } catch { }

            return WithBoard((pcbServer, board) =>
            {
                var violations = new JArray();
                int totalCount = 0;
                int endIndex = startIndex + count;
                var iter = CreateIterator(board, TObjectId.eViolationObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var violation = obj as IPCB_Violation;
                    if (violation != null)
                    {
                        if (totalCount >= startIndex && totalCount < endIndex)
                        {
                            try
                            {
                                violations.Add(new JObject
                                {
                                    ["name"] = violation.GetState_Name() ?? "",
                                    ["description"] = violation.GetState_Description() ?? ""
                                });
                            }
                            catch
                            {
                                violations.Add(new JObject { ["name"] = "", ["description"] = "(error reading violation)" });
                            }
                        }
                        totalCount++;
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);

                return ApiResponse.Ok(new JObject
                {
                    ["violation_count"] = totalCount,
                    ["start_index"] = startIndex,
                    ["count"] = violations.Count,
                    ["violations"] = violations
                });
            });
        }

        // 6. get_components
        [McpTool("PcbGetComponents", "Get all components on the active PCB board with their positions and layer info.", "pcb.get_components")]
        private static ApiResponse GetComponents()
        {
            return WithBoard((pcbServer, board) =>
            {
                var components = new JArray();
                var iter = CreateIterator(board, TObjectId.eComponentObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var comp = obj as IPCB_Component;
                    if (comp != null)
                    {
                        string designator = "", comment = "";
                        try { designator = comp.GetState_Name()?.GetState_Text() ?? ""; } catch { }
                        try { comment = comp.GetState_Comment()?.GetState_Text() ?? ""; } catch { }

                        components.Add(new JObject
                        {
                            ["designator"] = designator,
                            ["comment"] = comment,
                            ["layer"] = AltiumUtils.LayerToString(comp.GetState_Layer()),
                            ["x"] = AltiumUtils.CoordToMils(comp.GetState_XLocation()),
                            ["y"] = AltiumUtils.CoordToMils(comp.GetState_YLocation()),
                            ["rotation"] = comp.GetState_Rotation()
                        });
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);
                return ApiResponse.Ok(new JObject { ["components"] = components, ["count"] = components.Count });
            });
        }

        // 7. move_component
        [McpTool("PcbMoveComponent", "Move a PCB component to a new position.", "pcb.move_component")]
        [McpParam("designator", "string", "Component designator.", required: true)]
        [McpParam("x", "number", "New X position in mils.")]
        [McpParam("y", "number", "New Y position in mils.")]
        [McpParam("rotation", "number", "Rotation in degrees (optional).")]
        private static ApiResponse MoveComponent(JObject p)
        {
            string designator = JsonUtils.Str(p, "designator", "");
            if (string.IsNullOrEmpty(designator))
                return ApiResponse.Fail("MISSING_PARAMS", "designator is required");

            bool hasX   = p["x"]        != null;
            bool hasY   = p["y"]        != null;
            bool hasRot = p["rotation"] != null;
            double x   = hasX   ? JsonUtils.Dbl(p, "x",        0.0) : 0.0;
            double y   = hasY   ? JsonUtils.Dbl(p, "y",        0.0) : 0.0;
            double rot = hasRot ? JsonUtils.Dbl(p, "rotation", 0.0) : 0.0;

            return WithBoard((pcbServer, board) =>
            {
                var comp = FindComponent(board, designator);
                if (comp == null)
                    return ApiResponse.Fail("NOT_FOUND", $"Component '{designator}' not found");

                pcbServer.PreProcess();
                if (hasX || hasY)
                {
                    int newX = hasX ? AltiumUtils.MilsToCoord(x) : comp.GetState_XLocation();
                    int newY = hasY ? AltiumUtils.MilsToCoord(y) : comp.GetState_YLocation();
                    comp.MoveToXY(newX, newY);
                }
                if (hasRot) comp.SetState_Rotation(rot);
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject
                {
                    ["designator"] = designator,
                    ["x"]          = AltiumUtils.CoordToMils(comp.GetState_XLocation()),
                    ["y"]          = AltiumUtils.CoordToMils(comp.GetState_YLocation()),
                    ["rotation"]   = comp.GetState_Rotation()
                });
            });
        }

        // 8. get_trace_lengths
        [McpTool("PcbGetTraceLengths", "Get trace lengths grouped by net from the active PCB board.", "pcb.get_trace_lengths")]
        [McpParam("net", "string", "Optional net name to filter by.")]
        private static ApiResponse GetTraceLengths(JObject p)
        {
            string filterNet = JsonUtils.Str(p, "net", "");
            return WithBoard((pcbServer, board) =>
            {
                var netLengths = new Dictionary<string, double>();

                var iter = CreateIterator(board, TObjectId.eTrackObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var track = obj as IPCB_Track;
                    if (track != null)
                    {
                        string netName = "";
                        try { netName = track.GetState_Net()?.GetState_Name() ?? ""; } catch { }

                        if (!string.IsNullOrEmpty(filterNet) && netName != filterNet)
                        {
                            obj = iter.NextPCBObject();
                            continue;
                        }

                        double dx = AltiumUtils.CoordToMils(track.GetState_X2()) - AltiumUtils.CoordToMils(track.GetState_X1());
                        double dy = AltiumUtils.CoordToMils(track.GetState_Y2()) - AltiumUtils.CoordToMils(track.GetState_Y1());
                        double length = Math.Sqrt(dx * dx + dy * dy);

                        if (!netLengths.ContainsKey(netName))
                            netLengths[netName] = 0.0;
                        netLengths[netName] += length;
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);

                var result = new JArray();
                foreach (var kv in netLengths)
                    result.Add(new JObject { ["net"] = kv.Key, ["length_mils"] = Math.Round(kv.Value, 4) });

                return ApiResponse.Ok(new JObject { ["trace_lengths"] = result, ["net_count"] = netLengths.Count });
            });
        }

        // 9. get_layer_stackup
        [McpTool("PcbGetLayerStackup", "Get the layer stackup of the active PCB board.", "pcb.get_layer_stackup")]
        private static ApiResponse GetLayerStackup()
        {
            return WithBoard((pcbServer, board) =>
            {
                var layers = new JArray();
                var stack = board.GetState_LayerStack_V7();
                if (stack == null)
                    return ApiResponse.Fail("NO_STACKUP", "Could not access layer stack");

                int order = 1;
                var layerObj = stack.FirstLayer();
                while (layerObj != null)
                {
                    string layerName = "Unknown";
                    double copperThickMils = 0;
                    string dielectricType = "none";
                    double dielectricHeightMils = 0;
                    double dielectricConst = 0;

                    try { layerName = layerObj.GetState_LayerName() ?? "Unknown"; } catch { }
                    try { copperThickMils = layerObj.GetState_CopperThickness() / 10000.0; } catch { }

                    try
                    {
                        var dielectric = layerObj.Dielectric();
                        if (dielectric != null)
                        {
                            var dt = dielectric.GetState_DielectricType();
                            if (dt != TDielectricType.eNoDielectric)
                            {
                                switch (dt)
                                {
                                    case TDielectricType.eCore:            dielectricType = "Core"; break;
                                    case TDielectricType.ePrePreg:         dielectricType = "PrePreg"; break;
                                    case TDielectricType.eSurfaceMaterial: dielectricType = "SurfaceMaterial"; break;
                                    default:                               dielectricType = "Other"; break;
                                }
                                dielectricHeightMils = dielectric.GetState_DielectricHeight() / 10000.0;
                                dielectricConst = dielectric.GetState_DielectricConstant();
                            }
                        }
                    }
                    catch { }

                    layers.Add(new JObject
                    {
                        ["name"] = layerName,
                        ["order"] = order,
                        ["copper_thickness_mils"] = copperThickMils,
                        ["dielectric_type"] = dielectricType,
                        ["dielectric_height_mils"] = dielectricHeightMils,
                        ["dielectric_constant"] = dielectricConst
                    });

                    order++;
                    layerObj = stack.NextLayer(layerObj);
                }

                string boardName = "";
                try { boardName = System.IO.Path.GetFileName(board.GetState_FileName()); } catch { }
                return ApiResponse.Ok(new JObject { ["layers"] = layers, ["layer_count"] = layers.Count, ["board_name"] = boardName });
            });
        }

        // 10. get_board_outline
        [McpTool("PcbGetBoardOutline", "Get the board outline vertices and bounding rect in mils.", "pcb.get_board_outline")]
        private static ApiResponse GetBoardOutline()
        {
            return WithBoard((pcbServer, board) =>
            {
                try
                {
                    var outline = board.GetState_BoardOutline();
                    if (outline == null)
                        return ApiResponse.Fail("NO_OUTLINE", "Board has no outline defined");

                    try { outline.Invalidate(); outline.Rebuild_1(); outline.Validate(); } catch { }

                    var br = outline.XBoundingRectangle();
                    int pointCount = outline.GetState_PointCount();

                    var vertices = new JArray();
                    for (int i = 0; i < pointCount; i++)
                    {
                        var seg = outline.GetState_Segments(i);
                        if (seg == null) continue;

                        string kind = seg.Kind == TPolySegmentType.ePolySegmentLine ? "line" : "arc";
                        var entry = new JObject
                        {
                            ["index"] = i,
                            ["kind"] = kind,
                            ["x"] = AltiumUtils.CoordToMils(seg.Vx),
                            ["y"] = AltiumUtils.CoordToMils(seg.Vy)
                        };

                        if (seg.Kind != TPolySegmentType.ePolySegmentLine)
                        {
                            entry["cx"] = AltiumUtils.CoordToMils(seg.Cx);
                            entry["cy"] = AltiumUtils.CoordToMils(seg.Cy);
                            entry["angle1"] = seg.Angle1;
                            entry["angle2"] = seg.Angle2;
                        }

                        vertices.Add(entry);
                    }

                    return ApiResponse.Ok(new JObject
                    {
                        ["point_count"] = pointCount,
                        ["vertices"] = vertices,
                        ["bounding_rect"] = new JObject
                        {
                            ["left"]   = AltiumUtils.CoordToMils(br.Left),
                            ["bottom"] = AltiumUtils.CoordToMils(br.Bottom),
                            ["right"]  = AltiumUtils.CoordToMils(br.Right),
                            ["top"]    = AltiumUtils.CoordToMils(br.Top)
                        }
                    });
                }
                catch (Exception ex)
                {
                    return ApiResponse.Fail("OUTLINE_ERROR", ex.Message);
                }
            });
        }

        // 11. get_selected_objects
        [McpTool("PcbGetSelectedObjects", "Get all currently selected objects on the active PCB board.", "pcb.get_selected_objects")]
        private static ApiResponse GetSelectedObjects()
        {
            return WithBoard((pcbServer, board) =>
            {
                var selected = new JArray();
                var iter = board.BoardIterator_Create();
                iter.SetState_FilterAll();
                iter.AddFilter_AllLayers();
                iter.AddFilter_Method(TIterationMethod.eProcessAll);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    try
                    {
                        if (obj.GetState_Selected())
                        {
                            var entry = new JObject { ["type"] = obj.GetState_ObjectID().ToString() };
                            if (obj.GetState_ObjectID() == TObjectId.eComponentObject)
                            {
                                var comp = obj as IPCB_Component;
                                if (comp != null)
                                    try { entry["designator"] = comp.GetState_Name()?.GetState_Text() ?? ""; } catch { }
                            }
                            else if (obj.GetState_ObjectID() == TObjectId.eNetObject)
                            {
                                var net = obj as IPCB_Net;
                                if (net != null) entry["net"] = net.GetState_Name();
                            }
                            try { entry["layer"] = AltiumUtils.LayerToString(obj.GetState_Layer()); } catch { }
                            selected.Add(entry);
                        }
                    }
                    catch { }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);
                return ApiResponse.Ok(new JObject { ["selected"] = selected, ["count"] = selected.Count });
            });
        }

        // 12. set_layer_visibility
        [McpTool("PcbSetLayerVisibility", "Set the visibility of a PCB layer.", "pcb.set_layer_visibility")]
        [McpParam("layer", "string", "Layer name, e.g. 'TopLayer', 'BottomLayer'.", required: true)]
        [McpParam("visible", "boolean", "Whether the layer should be visible.", required: true)]
        private static ApiResponse SetLayerVisibility(JObject p)
        {
            string layerStr = JsonUtils.Str(p, "layer", "");
            bool visible = JsonUtils.Bool(p, "visible", true);
            if (string.IsNullOrEmpty(layerStr))
                return ApiResponse.Fail("MISSING_PARAMS", "layer is required");

            return WithBoard((pcbServer, board) =>
            {
                TV6_Layer layer = AltiumUtils.LayerFromString(layerStr);
                var stack = board.GetState_LayerStack();
                if (stack != null)
                {
                    var layerObj = stack.LayerObject(layer);
                    if (layerObj != null)
                    {
                        var v7Layer = new V7_LayerBase(layerObj.Internal_V7_LayerID() as IV7_Layer);
                        board.SetState_LayerIsDisplayed(v7Layer, visible);
                    }
                }
                board.GraphicallyInvalidate();
                return ApiResponse.Ok(new JObject { ["success"] = true });
            });
        }

        // 13. repour_polygons
        [McpTool("PcbRepourPolygons", "Repour all polygons on the active PCB board.", "pcb.repour_polygons")]
        private static ApiResponse RepourPolygons()
        {
            DXP.Utils.RunCommand("PCB:RepourAllPolygons", "");
            return ApiResponse.Ok(new JObject { ["repoured"] = true });
        }

        // 14. place_via
        [McpTool("PcbPlaceVia", "Place a via on the active PCB board.", "pcb.place_via")]
        [McpParam("x", "number", "X position in mils.", required: true)]
        [McpParam("y", "number", "Y position in mils.", required: true)]
        [McpParam("size", "number", "Via outer diameter in mils (default 50).")]
        [McpParam("hole_size", "number", "Via drill hole size in mils (default 28). Alias: drill.")]
        [McpParam("net", "string", "Optional net name.")]
        private static ApiResponse PlaceVia(JObject p)
        {
            double x = JsonUtils.Dbl(p, "x", 0.0);
            double y = JsonUtils.Dbl(p, "y", 0.0);
            string netName = JsonUtils.Str(p, "net", "");
            double size = JsonUtils.Dbl(p, "size", 50.0);
            double drill = p["hole_size"] != null
                ? JsonUtils.Dbl(p, "hole_size", 28.0)
                : JsonUtils.Dbl(p, "drill", 28.0);

            return WithBoard((pcbServer, board) =>
            {
                pcbServer.PreProcess();
                var via = pcbServer.PCBObjectFactory(
                    TObjectId.eViaObject,
                    TDimensionKind.eNoDimension,
                    TObjectCreationMode.eCreate_Default) as IPCB_Via;
                via.SetState_XLocation(AltiumUtils.MilsToCoord(x));
                via.SetState_YLocation(AltiumUtils.MilsToCoord(y));
                via.SetState_Size(AltiumUtils.MilsToCoord(size));
                via.SetState_HoleSize(AltiumUtils.MilsToCoord(drill));

                if (!string.IsNullOrEmpty(netName))
                {
                    var net = FindNet(board, netName);
                    if (net != null) via.SetState_Net(net);
                }

                board.AddPCBObject(via);
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["placed"] = true, ["x"] = x, ["y"] = y, ["size"] = size, ["hole_size"] = drill });
            });
        }

        // 15. place_track
        [McpTool("PcbPlaceTrack", "Place a track segment on the active PCB board.", "pcb.place_track")]
        [McpParam("x1", "number", "Start X in mils.", required: true)]
        [McpParam("y1", "number", "Start Y in mils.", required: true)]
        [McpParam("x2", "number", "End X in mils.", required: true)]
        [McpParam("y2", "number", "End Y in mils.", required: true)]
        [McpParam("layer", "string", "Layer name, e.g. 'TopLayer'.")]
        [McpParam("width", "number", "Track width in mils (default 10).")]
        [McpParam("net_name", "string", "Optional net name. Alias: net.")]
        private static ApiResponse PlaceTrack(JObject p)
        {
            double x1 = JsonUtils.Dbl(p, "x1", 0.0);
            double y1 = JsonUtils.Dbl(p, "y1", 0.0);
            double x2 = JsonUtils.Dbl(p, "x2", 0.0);
            double y2 = JsonUtils.Dbl(p, "y2", 0.0);
            string layerStr = JsonUtils.Str(p, "layer", "TopLayer");
            double width = JsonUtils.Dbl(p, "width", 10.0);
            string netName = !string.IsNullOrEmpty(JsonUtils.Str(p, "net_name", ""))
                ? JsonUtils.Str(p, "net_name", "")
                : JsonUtils.Str(p, "net", "");

            return WithBoard((pcbServer, board) =>
            {
                pcbServer.PreProcess();
                var track = pcbServer.PCBObjectFactory(
                    TObjectId.eTrackObject,
                    TDimensionKind.eNoDimension,
                    TObjectCreationMode.eCreate_Default) as IPCB_Track;
                track.SetState_X1(AltiumUtils.MilsToCoord(x1));
                track.SetState_Y1(AltiumUtils.MilsToCoord(y1));
                track.SetState_X2(AltiumUtils.MilsToCoord(x2));
                track.SetState_Y2(AltiumUtils.MilsToCoord(y2));
                track.SetState_Layer(AltiumUtils.LayerFromString(layerStr));
                track.SetState_Width(AltiumUtils.MilsToCoord(width));

                if (!string.IsNullOrEmpty(netName))
                {
                    var net = FindNet(board, netName);
                    if (net != null) track.SetState_Net(net);
                }

                board.AddPCBObject(track);
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["placed"] = true, ["x1"] = x1, ["y1"] = y1, ["x2"] = x2, ["y2"] = y2, ["width"] = width });
            });
        }

        // 16. place_arc
        [McpTool("PcbPlaceArc", "Place an arc on the active PCB board.", "pcb.place_arc")]
        [McpParam("x_center", "number", "Center X in mils.", required: true)]
        [McpParam("y_center", "number", "Center Y in mils.", required: true)]
        [McpParam("radius", "number", "Arc radius in mils.", required: true)]
        [McpParam("start_angle", "number", "Start angle in degrees.", required: true)]
        [McpParam("end_angle", "number", "End angle in degrees.", required: true)]
        [McpParam("layer", "string", "Layer name (default 'TopOverlay').")]
        [McpParam("width", "number", "Line width in mils (default 5).")]
        private static ApiResponse PlaceArc(JObject p)
        {
            double x = p["x_center"] != null ? JsonUtils.Dbl(p, "x_center", 0.0) : JsonUtils.Dbl(p, "x", 0.0);
            double y = p["y_center"] != null ? JsonUtils.Dbl(p, "y_center", 0.0) : JsonUtils.Dbl(p, "y", 0.0);
            double radius = JsonUtils.Dbl(p, "radius", 100.0);
            double startAngle = JsonUtils.Dbl(p, "start_angle", 0.0);
            double endAngle = JsonUtils.Dbl(p, "end_angle", 360.0);
            string layerStr = JsonUtils.Str(p, "layer", "TopLayer");
            double width = JsonUtils.Dbl(p, "width", 10.0);

            return WithBoard((pcbServer, board) =>
            {
                pcbServer.PreProcess();
                var arc = pcbServer.PCBObjectFactory(
                    TObjectId.eArcObject,
                    TDimensionKind.eNoDimension,
                    TObjectCreationMode.eCreate_Default) as IPCB_Arc;
                arc.SetState_CenterX(AltiumUtils.MilsToCoord(x));
                arc.SetState_CenterY(AltiumUtils.MilsToCoord(y));
                arc.SetState_Radius(AltiumUtils.MilsToCoord(radius));
                arc.SetState_StartAngle(startAngle);
                arc.SetState_EndAngle(endAngle);
                arc.SetState_Layer(AltiumUtils.LayerFromString(layerStr));
                arc.SetState_LineWidth(AltiumUtils.MilsToCoord(width));

                board.AddPCBObject(arc);
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["placed"] = true, ["x_center"] = x, ["y_center"] = y, ["radius"] = radius, ["start_angle"] = startAngle, ["end_angle"] = endAngle, ["width"] = width });
            });
        }

        // 17. place_text
        [McpTool("PcbPlaceText", "Place a text string on the active PCB board.", "pcb.place_text")]
        [McpParam("x", "number", "X position in mils.", required: true)]
        [McpParam("y", "number", "Y position in mils.", required: true)]
        [McpParam("text", "string", "Text content.", required: true)]
        [McpParam("layer", "string", "Layer name (default 'TopOverlay').")]
        [McpParam("height", "number", "Text height in mils (default 60).")]
        [McpParam("rotation", "number", "Text rotation in degrees (default 0).")]
        private static ApiResponse PlaceText(JObject p)
        {
            double x = JsonUtils.Dbl(p, "x", 0.0);
            double y = JsonUtils.Dbl(p, "y", 0.0);
            string text = JsonUtils.Str(p, "text", "");
            string layerStr = JsonUtils.Str(p, "layer", "TopOverlay");
            double height = JsonUtils.Dbl(p, "height", 60.0);
            double rotation = JsonUtils.Dbl(p, "rotation", 0.0);

            return WithBoard((pcbServer, board) =>
            {
                pcbServer.PreProcess();
                var pcbText = pcbServer.PCBObjectFactory(
                    TObjectId.eTextObject,
                    TDimensionKind.eNoDimension,
                    TObjectCreationMode.eCreate_Default) as IPCB_Text3;
                if (pcbText == null)
                    return ApiResponse.Fail("CREATE_FAILED", "Failed to create text object");
                pcbText.SetState_XLocation(AltiumUtils.MilsToCoord(x));
                pcbText.SetState_YLocation(AltiumUtils.MilsToCoord(y));
                pcbText.SetState_Text(text);
                pcbText.SetState_Layer(AltiumUtils.LayerFromString(layerStr));
                pcbText.SetState_Size(AltiumUtils.MilsToCoord(height));
                pcbText.SetState_Rotation(rotation);

                board.AddPCBObject(pcbText);
                try { pcbText.UpdateTextPosition(); } catch { }
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["placed"] = true, ["text"] = text, ["x"] = x, ["y"] = y, ["rotation"] = rotation });
            });
        }

        // 18. place_fill
        [McpTool("PcbPlaceFill", "Place a solid rectangular fill on the active PCB board.", "pcb.place_fill")]
        [McpParam("x1", "number", "Left X in mils.", required: true)]
        [McpParam("y1", "number", "Bottom Y in mils.", required: true)]
        [McpParam("x2", "number", "Right X in mils.", required: true)]
        [McpParam("y2", "number", "Top Y in mils.", required: true)]
        [McpParam("layer", "string", "Layer name, e.g. 'TopLayer'.")]
        private static ApiResponse PlaceFill(JObject p)
        {
            double x1 = JsonUtils.Dbl(p, "x1", 0.0);
            double y1 = JsonUtils.Dbl(p, "y1", 0.0);
            double x2 = JsonUtils.Dbl(p, "x2", 0.0);
            double y2 = JsonUtils.Dbl(p, "y2", 0.0);
            string layerStr = JsonUtils.Str(p, "layer", "TopLayer");

            return WithBoard((pcbServer, board) =>
            {
                pcbServer.PreProcess();
                var fill = pcbServer.PCBObjectFactory(
                    TObjectId.eFillObject,
                    TDimensionKind.eNoDimension,
                    TObjectCreationMode.eCreate_Default) as IPCB_Fill;
                fill.SetState_X1Location(AltiumUtils.MilsToCoord(x1));
                fill.SetState_Y1Location(AltiumUtils.MilsToCoord(y1));
                fill.SetState_X2Location(AltiumUtils.MilsToCoord(x2));
                fill.SetState_Y2Location(AltiumUtils.MilsToCoord(y2));
                fill.SetState_Layer(AltiumUtils.LayerFromString(layerStr));

                board.AddPCBObject(fill);
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["success"] = true });
            });
        }

        // 19. create_design_rule
        [McpTool("PcbCreateDesignRule", "Create a new design rule on the active PCB board.", "pcb.create_design_rule")]
        [McpParam("name", "string", "Rule name.", required: true)]
        [McpParam("rule_kind", "integer", "Rule kind as integer (e.g. 1=Clearance).", required: true)]
        [McpParam("scope1", "string", "Scope 1 expression (default 'All').")]
        [McpParam("scope2", "string", "Scope 2 expression (default 'All').")]
        [McpParam("constraint", "string", "Constraint value string.")]
        private static ApiResponse CreateDesignRule(JObject p)
        {
            string name = JsonUtils.Str(p, "name", "");
            int ruleKind = JsonUtils.Int(p, "rule_kind", 0);
            string scope1 = JsonUtils.Str(p, "scope1", "All");
            string scope2 = JsonUtils.Str(p, "scope2", "All");
            string constraint = JsonUtils.Str(p, "constraint", "");
            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "name is required");

            return WithBoard((pcbServer, board) =>
            {
                pcbServer.PreProcess();
                var rule = pcbServer.PCBObjectFactory(
                    TObjectId.eRuleObject,
                    TDimensionKind.eNoDimension,
                    TObjectCreationMode.eCreate_Default) as IPCB_Rule;
                rule.SetState_Name(name);
                rule.SetState_RuleKind(ruleKind);
                rule.SetState_Scope1Expression(scope1);
                rule.SetState_Scope2Expression(scope2);

                board.AddPCBObject(rule);
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["success"] = true });
            });
        }

        // 20. delete_design_rule
        [McpTool("PcbDeleteDesignRule", "Delete a design rule from the active PCB board by name.", "pcb.delete_design_rule")]
        [McpParam("name", "string", "Rule name to delete.", required: true)]
        private static ApiResponse DeleteDesignRule(JObject p)
        {
            string name = JsonUtils.Str(p, "name", "");
            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "name is required");

            return WithBoard((pcbServer, board) =>
            {
                IPCB_Rule found = null;
                var iter = CreateIterator(board, TObjectId.eRuleObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var rule = obj as IPCB_Rule;
                    if (rule != null && rule.GetState_Name() == name) { found = rule; break; }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);

                if (found == null)
                    return ApiResponse.Fail("NOT_FOUND", $"Rule '{name}' not found");

                pcbServer.PreProcess();
                board.RemovePCBObject(found);
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["success"] = true });
            });
        }

        // 21. get_component_pads
        [McpTool("PcbGetComponentPads", "Get all pads for a specific PCB component.", "pcb.get_component_pads")]
        [McpParam("designator", "string", "Component designator.", required: true)]
        private static ApiResponse GetComponentPads(JObject p)
        {
            string designator = JsonUtils.Str(p, "designator", "");
            if (string.IsNullOrEmpty(designator))
                return ApiResponse.Fail("MISSING_PARAMS", "designator is required");

            return WithBoard((pcbServer, board) =>
            {
                var comp = FindComponent(board, designator);
                if (comp == null)
                    return ApiResponse.Fail("NOT_FOUND", $"Component '{designator}' not found");

                var pads = new JArray();
                var iter = comp.GroupIterator_Create();
                iter.AddFilter_ObjectSet(new TObjectSet(TObjectId.ePadObject));
                iter.AddFilter_AllLayers();
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var pad = obj as IPCB_Pad;
                    if (pad != null)
                    {
                        string netName = "";
                        try { netName = pad.GetState_Net()?.GetState_Name() ?? ""; } catch { }

                        var padEntry = new JObject
                        {
                            ["name"] = pad.GetState_Name() ?? "",
                            ["x"] = AltiumUtils.CoordToMils(pad.GetState_XLocation()),
                            ["y"] = AltiumUtils.CoordToMils(pad.GetState_YLocation()),
                            ["layer"] = AltiumUtils.LayerToString(pad.GetState_Layer()),
                            ["net"] = netName,
                            ["size_x"] = AltiumUtils.CoordToMils(pad.GetState_TopXSize()),
                            ["size_y"] = AltiumUtils.CoordToMils(pad.GetState_TopYSize()),
                            ["hole_size"] = AltiumUtils.CoordToMils(pad.GetState_HoleSize())
                        };

                        var pad4 = pad as IPCB_Pad4;
                        if (pad4 != null)
                        {
                            try { padEntry["is_counter_hole"] = pad4.IsCounterHole(); } catch { }
                            try { padEntry["top_paste_enabled"] = pad4.GetState_IsTopPasteEnabled(); } catch { }
                            try { padEntry["bottom_paste_enabled"] = pad4.GetState_IsBottomPasteEnabled(); } catch { }
                        }

                        pads.Add(padEntry);
                    }
                    obj = iter.NextPCBObject();
                }
                comp.GroupIterator_Destroy(ref iter);

                return ApiResponse.Ok(new JObject { ["pads"] = pads, ["count"] = pads.Count });
            });
        }

        // 22. flip_component
        [McpTool("PcbFlipComponent", "Flip a PCB component from top to bottom layer or vice versa.", "pcb.flip_component")]
        [McpParam("designator", "string", "Component designator.", required: true)]
        private static ApiResponse FlipComponent(JObject p)
        {
            string designator = JsonUtils.Str(p, "designator", "");
            if (string.IsNullOrEmpty(designator))
                return ApiResponse.Fail("MISSING_PARAMS", "designator is required");

            return WithBoard((pcbServer, board) =>
            {
                var comp = FindComponent(board, designator);
                if (comp == null)
                    return ApiResponse.Fail("NOT_FOUND", $"Component '{designator}' not found");

                string oldLayer = "Unknown";
                try { oldLayer = AltiumUtils.LayerToString(comp.GetState_Layer()); } catch { }

                pcbServer.PreProcess();
                try
                {
                    var currentLayer = comp.GetState_Layer();
                    var newLayerEnum = currentLayer == TV6_Layer.eV6_TopLayer
                        ? TV6_Layer.eV6_BottomLayer
                        : TV6_Layer.eV6_TopLayer;
                    comp.SetState_Layer(newLayerEnum);
                }
                finally
                {
                    pcbServer.PostProcess();
                }

                string newLayer = "Unknown";
                try { newLayer = AltiumUtils.LayerToString(comp.GetState_Layer()); } catch { }
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["designator"] = designator, ["old_layer"] = oldLayer, ["new_layer"] = newLayer });
            });
        }

        // 23. align_components
        [McpTool("PcbAlignComponents", "Align multiple PCB components.", "pcb.align_components")]
        [McpParam("designators", "string", "Comma-separated list of designators to align.", required: true)]
        [McpParam("alignment", "string", "Alignment type: 'left', 'right', 'top', 'bottom', 'center_x', 'center_y'.", required: true)]
        private static ApiResponse AlignComponents(JObject p)
        {
            List<string> designatorList = new List<string>();
            var rawDesignators = p["designators"];
            if (rawDesignators is JArray jarr)
            {
                foreach (var d in jarr) designatorList.Add(d.ToString().Trim());
            }
            else
            {
                string desStr = rawDesignators?.ToString() ?? "";
                foreach (var d in desStr.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    designatorList.Add(d.Trim());
            }

            string alignment = !string.IsNullOrEmpty(JsonUtils.Str(p, "alignment", ""))
                ? JsonUtils.Str(p, "alignment", "left")
                : JsonUtils.Str(p, "align_to", "left");

            return WithBoard((pcbServer, board) =>
            {
                var comps = new List<IPCB_Component>();
                foreach (var d in designatorList)
                {
                    var comp = FindComponent(board, d);
                    if (comp != null) comps.Add(comp);
                }

                if (comps.Count < 2)
                    return ApiResponse.Fail("INSUFFICIENT", "Need at least 2 valid components to align");

                double minX = double.MaxValue, maxX = double.MinValue;
                double minY = double.MaxValue, maxY = double.MinValue;
                foreach (var c in comps)
                {
                    double cx = AltiumUtils.CoordToMils(c.GetState_XLocation());
                    double cy = AltiumUtils.CoordToMils(c.GetState_YLocation());
                    if (cx < minX) minX = cx;
                    if (cx > maxX) maxX = cx;
                    if (cy < minY) minY = cy;
                    if (cy > maxY) maxY = cy;
                }

                double centerX = (minX + maxX) / 2.0;
                double centerY = (minY + maxY) / 2.0;

                pcbServer.PreProcess();
                foreach (var comp in comps)
                {
                    double cx = AltiumUtils.CoordToMils(comp.GetState_XLocation());
                    double cy = AltiumUtils.CoordToMils(comp.GetState_YLocation());
                    double newX = cx, newY = cy;

                    switch (alignment)
                    {
                        case "left":     newX = minX; break;
                        case "right":    newX = maxX; break;
                        case "top":      newY = maxY; break;
                        case "bottom":   newY = minY; break;
                        case "center_x": newX = centerX; break;
                        case "center_y": newY = centerY; break;
                    }

                    comp.MoveToXY(AltiumUtils.MilsToCoord(newX), AltiumUtils.MilsToCoord(newY));
                }
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["aligned"] = true, ["alignment"] = alignment, ["component_count"] = comps.Count });
            });
        }

        // 24. get_clearance_violations
        [McpTool("PcbGetClearanceViolations", "Run DRC and return all clearance violations from the active PCB board.", "pcb.get_clearance_violations")]
        private static ApiResponse GetClearanceViolations()
        {
            try { DXP.Utils.RunCommand("PCB:RunDRC", ""); } catch { }

            return WithBoard((pcbServer, board) =>
            {
                var violations = new JArray();
                try
                {
                    var iter = CreateIterator(board, TObjectId.eViolationObject);
                    var obj = iter.FirstPCBObject();
                    while (obj != null)
                    {
                        var violation = obj as IPCB_Violation;
                        if (violation != null)
                        {
                            violations.Add(new JObject
                            {
                                ["name"] = violation.GetState_Name() ?? "",
                                ["description"] = violation.GetState_Description() ?? "",
                                ["short_description"] = violation.GetState_ShortDescriptorString() ?? ""
                            });
                        }
                        obj = iter.NextPCBObject();
                    }
                    board.BoardIterator_Destroy(ref iter);
                }
                catch { }

                return ApiResponse.Ok(new JObject { ["violations"] = violations, ["count"] = violations.Count });
            });
        }

        // 25. snap_to_grid
        [McpTool("PcbSnapToGrid", "Snap a PCB component to the nearest grid point.", "pcb.snap_to_grid")]
        [McpParam("designator", "string", "Component designator.", required: true)]
        [McpParam("grid_size", "integer", "Grid size in mils.", required: true)]
        private static ApiResponse SnapToGrid(JObject p)
        {
            string designator = JsonUtils.Str(p, "designator", "");
            int gridSize = JsonUtils.Int(p, "grid_size", 50);
            if (string.IsNullOrEmpty(designator))
                return ApiResponse.Fail("MISSING_PARAMS", "designator is required");
            if (gridSize <= 0) gridSize = 50;

            return WithBoard((pcbServer, board) =>
            {
                var comp = FindComponent(board, designator);
                if (comp == null)
                    return ApiResponse.Fail("NOT_FOUND", $"Component '{designator}' not found");

                long x = comp.GetState_XLocation();
                long y = comp.GetState_YLocation();
                long step = (long)gridSize * 10000;

                long snappedX = (long)(Math.Round((double)x / step) * step);
                long snappedY = (long)(Math.Round((double)y / step) * step);

                pcbServer.PreProcess();
                comp.MoveToXY((int)snappedX, (int)snappedY);
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject
                {
                    ["designator"] = designator,
                    ["old_x"]      = x / 10000.0,
                    ["old_y"]      = y / 10000.0,
                    ["new_x"]      = snappedX / 10000.0,
                    ["new_y"]      = snappedY / 10000.0,
                    ["grid_size"]  = gridSize
                });
            });
        }

        // 26. get_vias
        [McpTool("PcbGetVias", "Get all vias on the active PCB board.", "pcb.get_vias")]
        private static ApiResponse GetVias()
        {
            return WithBoard((pcbServer, board) =>
            {
                var vias = new JArray();
                var iter = CreateIterator(board, TObjectId.eViaObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var via = obj as IPCB_Via;
                    if (via != null)
                    {
                        string netName = "";
                        try { netName = via.GetState_Net()?.GetState_Name() ?? ""; } catch { }

                        string lowLayer = "", highLayer = "";
                        try { lowLayer = AltiumUtils.LayerToString(via.GetState_LowLayer().DEBUGV6LAYER); } catch { }
                        try { highLayer = AltiumUtils.LayerToString(via.GetState_HighLayer().DEBUGV6LAYER); } catch { }

                        vias.Add(new JObject
                        {
                            ["x"] = AltiumUtils.CoordToMils(via.GetState_XLocation()),
                            ["y"] = AltiumUtils.CoordToMils(via.GetState_YLocation()),
                            ["size"] = AltiumUtils.CoordToMils(via.GetState_Size()),
                            ["hole_size"] = AltiumUtils.CoordToMils(via.GetState_HoleSize()),
                            ["net"] = netName,
                            ["low_layer"] = lowLayer,
                            ["high_layer"] = highLayer
                        });
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);
                return ApiResponse.Ok(new JObject { ["vias"] = vias, ["count"] = vias.Count });
            });
        }

        // 27. delete_object
        [McpTool("PcbDeleteObject", "Delete a PCB object (track, via, fill, or text) by coordinate and type.", "pcb.delete_object")]
        [McpParam("x", "number", "X position in mils.", required: true)]
        [McpParam("y", "number", "Y position in mils.", required: true)]
        [McpParam("layer", "string", "Layer name (default 'TopLayer').")]
        [McpParam("object_type", "string", "Object type: 'track', 'via', 'fill', 'text'.", required: true)]
        private static ApiResponse DeleteObject(JObject p)
        {
            if (p["x"] == null || p["x"].Type == Newtonsoft.Json.Linq.JTokenType.Null)
                return ApiResponse.Fail("MISSING_PARAMS", "x is required");
            if (p["y"] == null || p["y"].Type == Newtonsoft.Json.Linq.JTokenType.Null)
                return ApiResponse.Fail("MISSING_PARAMS", "y is required");

            double targetX = JsonUtils.Dbl(p, "x", 0.0);
            double targetY = JsonUtils.Dbl(p, "y", 0.0);
            string layerStr = JsonUtils.Str(p, "layer", "TopLayer");
            string objTypeStr = JsonUtils.Str(p, "object_type", "").ToLower();

            TObjectId objType;
            switch (objTypeStr)
            {
                case "track": objType = TObjectId.eTrackObject; break;
                case "via":   objType = TObjectId.eViaObject;   break;
                case "fill":  objType = TObjectId.eFillObject;  break;
                case "text":  objType = TObjectId.eTextObject;  break;
                default:
                    return ApiResponse.Fail("INVALID_TYPE", $"Unknown object_type '{objTypeStr}'. Must be: track, via, fill, text");
            }

            TV6_Layer targetLayer = AltiumUtils.LayerFromString(layerStr);

            return WithBoard((pcbServer, board) =>
            {
                IPCB_Primitive found = null;
                double bestDist = double.MaxValue;

                var iter = CreateIterator(board, objType);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    try
                    {
                        if (obj.GetState_Layer() != targetLayer) { obj = iter.NextPCBObject(); continue; }
                    }
                    catch { obj = iter.NextPCBObject(); continue; }

                    double cx = 0, cy = 0;
                    try
                    {
                        switch (objTypeStr)
                        {
                            case "track":
                                var trk = obj as IPCB_Track;
                                if (trk != null)
                                {
                                    cx = AltiumUtils.CoordToMils((trk.GetState_X1() + trk.GetState_X2()) / 2);
                                    cy = AltiumUtils.CoordToMils((trk.GetState_Y1() + trk.GetState_Y2()) / 2);
                                }
                                break;
                            case "via":
                                var via = obj as IPCB_Via;
                                if (via != null)
                                {
                                    cx = AltiumUtils.CoordToMils(via.GetState_XLocation());
                                    cy = AltiumUtils.CoordToMils(via.GetState_YLocation());
                                }
                                break;
                            case "fill":
                                var fill = obj as IPCB_Fill;
                                if (fill != null)
                                {
                                    cx = AltiumUtils.CoordToMils((fill.GetState_X1Location() + fill.GetState_X2Location()) / 2);
                                    cy = AltiumUtils.CoordToMils((fill.GetState_Y1Location() + fill.GetState_Y2Location()) / 2);
                                }
                                break;
                            case "text":
                                var txt = obj as IPCB_Text;
                                if (txt != null)
                                {
                                    cx = AltiumUtils.CoordToMils(txt.GetState_XLocation());
                                    cy = AltiumUtils.CoordToMils(txt.GetState_YLocation());
                                }
                                break;
                        }
                    }
                    catch { obj = iter.NextPCBObject(); continue; }

                    double dx = cx - targetX, dy = cy - targetY;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        found = obj;
                    }

                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);

                if (found == null || bestDist > 100.0)
                    return ApiResponse.Fail("NOT_FOUND", $"No {objTypeStr} found within 100 mils of ({targetX}, {targetY}) on layer '{layerStr}'");

                pcbServer.PreProcess();
                board.RemovePCBObject(found);
                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["deleted"] = true, ["object_type"] = objTypeStr, ["distance_mils"] = Math.Round(bestDist, 2) });
            });
        }

        // 28. get_pad_properties
        [McpTool("PcbGetPadProperties", "Get properties of a specific pad on a PCB component.", "pcb.get_pad_properties")]
        [McpParam("designator", "string", "Component designator.", required: true)]
        [McpParam("pad_name", "string", "Pad name/number.", required: true)]
        private static ApiResponse GetPadProperties(JObject p)
        {
            string designator = JsonUtils.Str(p, "designator", "");
            string padName = JsonUtils.Str(p, "pad_name", "");
            if (string.IsNullOrEmpty(designator))
                return ApiResponse.Fail("MISSING_PARAMS", "designator is required");

            return WithBoard((pcbServer, board) =>
            {
                var comp = FindComponent(board, designator);
                if (comp == null)
                    return ApiResponse.Fail("NOT_FOUND", $"Component '{designator}' not found");

                var iter = comp.GroupIterator_Create();
                iter.AddFilter_ObjectSet(new TObjectSet(TObjectId.ePadObject));
                iter.AddFilter_AllLayers();
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var pad = obj as IPCB_Pad;
                    if (pad != null && (string.IsNullOrEmpty(padName) || pad.GetState_Name() == padName))
                    {
                        comp.GroupIterator_Destroy(ref iter);
                        string netName = "";
                        try { netName = pad.GetState_Net()?.GetState_Name() ?? ""; } catch { }

                        var padProps = new JObject
                        {
                            ["name"] = pad.GetState_Name() ?? "",
                            ["designator"] = designator,
                            ["x"] = AltiumUtils.CoordToMils(pad.GetState_XLocation()),
                            ["y"] = AltiumUtils.CoordToMils(pad.GetState_YLocation()),
                            ["layer"] = AltiumUtils.LayerToString(pad.GetState_Layer()),
                            ["net"] = netName,
                            ["size_x"] = AltiumUtils.CoordToMils(pad.GetState_TopXSize()),
                            ["size_y"] = AltiumUtils.CoordToMils(pad.GetState_TopYSize()),
                            ["hole_size"] = AltiumUtils.CoordToMils(pad.GetState_HoleSize()),
                            ["rotation"] = pad.GetState_Rotation(),
                            ["shape"] = ((PCB.TShape)pad.Internal_GetState_TopShape()).ToString()
                        };

                        var pad4 = pad as IPCB_Pad4;
                        if (pad4 != null)
                        {
                            try { padProps["is_counter_hole"] = pad4.IsCounterHole(); } catch { }
                            try { padProps["top_paste_enabled"] = pad4.GetState_IsTopPasteEnabled(); } catch { }
                            try { padProps["bottom_paste_enabled"] = pad4.GetState_IsBottomPasteEnabled(); } catch { }
                        }

                        return ApiResponse.Ok(padProps);
                    }
                    obj = iter.NextPCBObject();
                }
                comp.GroupIterator_Destroy(ref iter);
                return ApiResponse.Fail("NOT_FOUND", $"Pad '{padName}' not found on '{designator}'");
            });
        }

        // 29. set_track_width
        [McpTool("PcbSetTrackWidth", "Set the width of all tracks on a specific net.", "pcb.set_track_width")]
        [McpParam("net", "string", "Net name.", required: true)]
        [McpParam("width", "number", "New track width in mils.", required: true)]
        private static ApiResponse SetTrackWidth(JObject p)
        {
            string netName = JsonUtils.Str(p, "net", "");
            double width = JsonUtils.Dbl(p, "width", 10.0);
            if (string.IsNullOrEmpty(netName))
                return ApiResponse.Fail("MISSING_PARAMS", "net is required");

            return WithBoard((pcbServer, board) =>
            {
                int updated = 0;
                pcbServer.PreProcess();

                var iter = CreateIterator(board, TObjectId.eTrackObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var track = obj as IPCB_Track;
                    if (track != null)
                    {
                        string tn = "";
                        try { tn = track.GetState_Net()?.GetState_Name() ?? ""; } catch { }
                        if (tn == netName)
                        {
                            track.SetState_Width(AltiumUtils.MilsToCoord(width));
                            updated++;
                        }
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);

                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["success"] = true, ["updated"] = updated });
            });
        }

        // 30. get_unrouted_nets
        [McpTool("PcbGetUnroutedNets", "Get all unrouted nets (ratsnest connections) on the active PCB board.", "pcb.get_unrouted_nets")]
        private static ApiResponse GetUnroutedNets()
        {
            return WithBoard((pcbServer, board) =>
            {
                var netCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                int totalUnrouted = 0;

                var iter = CreateIterator(board, TObjectId.eConnectionObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var conn = obj as IPCB_Connection;
                    if (conn != null)
                    {
                        string netName = "";
                        try { netName = conn.GetState_Net()?.GetState_Name() ?? ""; } catch { }
                        if (!netCounts.ContainsKey(netName)) netCounts[netName] = 0;
                        netCounts[netName]++;
                        totalUnrouted++;
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);

                var unroutedNets = new JArray();
                foreach (var kv in netCounts)
                    unroutedNets.Add(new JObject { ["net"] = kv.Key, ["unrouted_connections"] = kv.Value });

                return ApiResponse.Ok(new JObject
                {
                    ["unrouted_nets"] = unroutedNets,
                    ["net_count"] = netCounts.Count,
                    ["total_unrouted"] = totalUnrouted
                });
            });
        }

        // 31. get_polygons
        [McpTool("PcbGetPolygons", "Get all polygon pours on the active PCB board.", "pcb.get_polygons")]
        private static ApiResponse GetPolygons()
        {
            return WithBoard((pcbServer, board) =>
            {
                var polygons = new JArray();
                var iter = CreateIterator(board, TObjectId.ePolyObject);
                var obj = iter.FirstPCBObject();
                int idx = 0;
                while (obj != null)
                {
                    var poly = obj as IPCB_Polygon;
                    if (poly != null)
                    {
                        string netName = "";
                        try { netName = poly.GetState_Net()?.GetState_Name() ?? ""; } catch { }

                        string polyName = "", hatchStr = "Unknown";
                        bool removeDead = false, pourOver = false;
                        try { polyName = poly.GetState_Name() ?? ""; } catch { }
                        try { removeDead = poly.GetState_RemoveDead(); } catch { }
                        try { pourOver = poly.GetState_PourOver() != TPolygonPourOver.ePolygonPourOver_None; } catch { }
                        try
                        {
                            switch (poly.GetState_PolyHatchStyle())
                            {
                                case TPolyHatchStyle.ePolyNoHatch: hatchStr = "Solid";      break;
                                case TPolyHatchStyle.ePolySolid:   hatchStr = "Solid";      break;
                                case TPolyHatchStyle.ePolyHatch45: hatchStr = "45Degree";   break;
                                case TPolyHatchStyle.ePolyHatch90: hatchStr = "90Degree";   break;
                                case TPolyHatchStyle.ePolyHHatch:  hatchStr = "Horizontal"; break;
                                case TPolyHatchStyle.ePolyVHatch:  hatchStr = "Vertical";   break;
                                default:                           hatchStr = "Other";      break;
                            }
                        }
                        catch { }

                        polygons.Add(new JObject
                        {
                            ["index"] = idx,
                            ["name"] = polyName,
                            ["net"] = netName,
                            ["layer"] = AltiumUtils.LayerToString(poly.GetState_Layer()),
                            ["hatch_style"] = hatchStr,
                            ["pour_over"] = pourOver,
                            ["remove_dead_copper"] = removeDead
                        });
                        idx++;
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);
                return ApiResponse.Ok(new JObject { ["polygons"] = polygons, ["count"] = polygons.Count });
            });
        }

        // 32. modify_polygon
        [McpTool("PcbModifyPolygon", "Modify the net or layer of an existing polygon pour on the active PCB board.", "pcb.modify_polygon")]
        [McpParam("index", "integer", "Zero-based index of the polygon (from get_polygons).", required: true)]
        [McpParam("net", "string", "New net name (omit to leave unchanged).")]
        [McpParam("layer", "string", "New layer name (omit to leave unchanged).")]
        private static ApiResponse ModifyPolygon(JObject p)
        {
            int index = JsonUtils.Int(p, "index", 0);
            string netName = JsonUtils.Str(p, "net", null);
            string layerStr = JsonUtils.Str(p, "layer", null);

            return WithBoard((pcbServer, board) =>
            {
                int idx = 0;
                IPCB_Polygon found = null;
                var iter = CreateIterator(board, TObjectId.ePolyObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var poly = obj as IPCB_Polygon;
                    if (poly != null)
                    {
                        if (idx == index) { found = poly; break; }
                        idx++;
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);

                if (found == null)
                    return ApiResponse.Fail("NOT_FOUND", $"Polygon at index {index} not found");

                pcbServer.PreProcess();

                if (!string.IsNullOrEmpty(netName))
                {
                    var net = FindNet(board, netName);
                    if (net != null) found.SetState_Net(net);
                }
                if (!string.IsNullOrEmpty(layerStr))
                    found.SetState_Layer(AltiumUtils.LayerFromString(layerStr));

                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["success"] = true });
            });
        }

        // 33. get_board_statistics
        [McpTool("PcbGetBoardStatistics", "Get overall statistics for the active PCB board.", "pcb.get_board_statistics")]
        private static ApiResponse GetBoardStatistics()
        {
            return WithBoard((pcbServer, board) =>
            {
                int components = 0, vias = 0, tracks = 0, pads = 0, polygons = 0, arcs = 0, fills = 0;

                var countMap = new[]
                {
                    new { Type = TObjectId.eComponentObject, Action = new Action<int>(n => components = n) },
                    new { Type = TObjectId.eViaObject,       Action = new Action<int>(n => vias       = n) },
                    new { Type = TObjectId.eTrackObject,     Action = new Action<int>(n => tracks     = n) },
                    new { Type = TObjectId.ePadObject,       Action = new Action<int>(n => pads       = n) },
                    new { Type = TObjectId.ePolyObject,      Action = new Action<int>(n => polygons   = n) },
                    new { Type = TObjectId.eArcObject,       Action = new Action<int>(n => arcs       = n) },
                    new { Type = TObjectId.eFillObject,      Action = new Action<int>(n => fills      = n) },
                };

                foreach (var entry in countMap)
                {
                    int count = 0;
                    var iter = CreateIterator(board, entry.Type);
                    var obj = iter.FirstPCBObject();
                    while (obj != null) { count++; obj = iter.NextPCBObject(); }
                    board.BoardIterator_Destroy(ref iter);
                    entry.Action(count);
                }

                return ApiResponse.Ok(new JObject
                {
                    ["components"] = components,
                    ["vias"] = vias,
                    ["tracks"] = tracks,
                    ["pads"] = pads,
                    ["polygons"] = polygons,
                    ["arcs"] = arcs,
                    ["fills"] = fills
                });
            });
        }

        // 34. export_coordinates
        [McpTool("PcbExportCoordinates", "Export component coordinates (centroid) from the active PCB board.", "pcb.export_coordinates")]
        private static ApiResponse ExportCoordinates()
        {
            return WithBoard((pcbServer, board) =>
            {
                var result = new JArray();
                var iter = CreateIterator(board, TObjectId.eComponentObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var comp = obj as IPCB_Component;
                    if (comp != null)
                    {
                        string designator = "", footprint = "", comment = "";
                        try { designator = comp.GetState_Name()?.GetState_Text() ?? ""; } catch { }
                        try { footprint = comp.GetState_Pattern() ?? ""; } catch { }
                        try { comment = comp.GetState_Comment()?.GetState_Text() ?? ""; } catch { }

                        TV6_Layer compLayer = TV6_Layer.eV6_TopLayer;
                        try { compLayer = comp.GetState_Layer(); } catch { }
                        string side = compLayer == TV6_Layer.eV6_BottomLayer ? "Bottom" : "Top";

                        result.Add(new JObject
                        {
                            ["designator"] = designator,
                            ["footprint"] = footprint,
                            ["comment"] = comment,
                            ["x"] = AltiumUtils.CoordToMils(comp.GetState_XLocation()),
                            ["y"] = AltiumUtils.CoordToMils(comp.GetState_YLocation()),
                            ["rotation"] = comp.GetState_Rotation(),
                            ["layer"] = AltiumUtils.LayerToString(compLayer),
                            ["side"] = side
                        });
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);

                string boardName = "";
                try { boardName = System.IO.Path.GetFileName(board.GetState_FileName()); } catch { }
                return ApiResponse.Ok(new JObject { ["placements"] = result, ["count"] = result.Count, ["board_name"] = boardName });
            });
        }

        // 35. get_diff_pair_rules
        [McpTool("PcbGetDiffPairRules", "Get all differential pair design rules from the active PCB board.", "pcb.get_diff_pair_rules")]
        private static ApiResponse GetDiffPairRules()
        {
            return WithBoard((pcbServer, board) =>
            {
                var rules = new JArray();
                var iter = CreateIterator(board, TObjectId.eRuleObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var rule = obj as IPCB_Rule;
                    if (rule != null && rule.Internal_GetState_RuleKind() == (int)TRuleKind.eRule_DifferentialPairsRouting)
                    {
                        rules.Add(new JObject
                        {
                            ["name"] = rule.GetState_Name(),
                            ["enabled"] = rule.GetState_DRCEnabled(),
                            ["scope_1"] = rule.GetState_Scope1Expression() ?? "",
                            ["scope_2"] = rule.GetState_Scope2Expression() ?? "",
                            ["comment"] = rule.GetState_Comment() ?? "",
                            ["descriptor"] = rule.GetState_ShortDescriptorString() ?? ""
                        });
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);
                return ApiResponse.Ok(new JObject { ["diff_pair_rules"] = rules, ["count"] = rules.Count });
            });
        }

        // 36. get_room_rules
        [McpTool("PcbGetRoomRules", "Get all room rules from the active PCB board.", "pcb.get_room_rules")]
        private static ApiResponse GetRoomRules()
        {
            return WithBoard((pcbServer, board) =>
            {
                var rules = new JArray();
                var iter = CreateIterator(board, TObjectId.eRuleObject);
                var obj = iter.FirstPCBObject();
                while (obj != null)
                {
                    var rule = obj as IPCB_Rule;
                    if (rule != null && rule.Internal_GetState_RuleKind() == (int)TRuleKind.eRule_ConfinementConstraint)
                    {
                        var confine = rule as IPCB_ConfinementConstraint;
                        if (confine != null)
                        {
                            string kindStr = confine.GetState_Kind() == TConfinementStyle.eConfineIn ? "ConfineIn" : "ConfineOut";
                            CoordRect br = null;
                            try { br = confine.GetState_BoundingRectangle(); } catch { }

                            var entry = new JObject
                            {
                                ["name"] = rule.GetState_Name(),
                                ["enabled"] = rule.GetState_DRCEnabled(),
                                ["kind"] = kindStr,
                                ["scope_1"] = rule.GetState_Scope1Expression() ?? "",
                                ["comment"] = rule.GetState_Comment() ?? ""
                            };

                            if (br != null)
                            {
                                entry["x1"] = AltiumUtils.CoordToMils(br.Left);
                                entry["y1"] = AltiumUtils.CoordToMils(br.Bottom);
                                entry["x2"] = AltiumUtils.CoordToMils(br.Right);
                                entry["y2"] = AltiumUtils.CoordToMils(br.Top);
                            }

                            rules.Add(entry);
                        }
                    }
                    obj = iter.NextPCBObject();
                }
                board.BoardIterator_Destroy(ref iter);
                return ApiResponse.Ok(new JObject { ["room_rules"] = rules, ["count"] = rules.Count });
            });
        }

        // 37. create_room
        [McpTool("PcbCreateRoom", "Create a room on the active PCB board.", "pcb.create_room")]
        [McpParam("name", "string", "Room name.", required: true)]
        [McpParam("x1", "number", "Room left X in mils.", required: true)]
        [McpParam("y1", "number", "Room bottom Y in mils.", required: true)]
        [McpParam("x2", "number", "Room right X in mils.", required: true)]
        [McpParam("y2", "number", "Room top Y in mils.", required: true)]
        [McpParam("layer", "string", "Layer for the room (default 'TopLayer').")]
        private static ApiResponse CreateRoom(JObject p)
        {
            string name = JsonUtils.Str(p, "name", "");
            double x1 = JsonUtils.Dbl(p, "x1", 0.0);
            double y1 = JsonUtils.Dbl(p, "y1", 0.0);
            double x2 = JsonUtils.Dbl(p, "x2", 0.0);
            double y2 = JsonUtils.Dbl(p, "y2", 0.0);
            string layerStr = JsonUtils.Str(p, "layer", "TopLayer");
            if (string.IsNullOrEmpty(name))
                return ApiResponse.Fail("MISSING_PARAMS", "name is required");

            return WithBoard((pcbServer, board) =>
            {
                pcbServer.PreProcess();

                // Room definition rule
                var rule = pcbServer.PCBObjectFactory(
                    TObjectId.eRuleObject,
                    TDimensionKind.eNoDimension,
                    TObjectCreationMode.eCreate_Default) as IPCB_Rule;
                rule.SetState_Name("Room_" + name);
                rule.SetState_RuleKind((int)TRuleKind.eRule_ConfinementConstraint);
                rule.SetState_Scope1Expression($"WithinRoom('{name}')");
                rule.SetState_Scope2Expression("All");
                board.AddPCBObject(rule);

                // Visual fill for the room boundary
                var fill = pcbServer.PCBObjectFactory(
                    TObjectId.eFillObject,
                    TDimensionKind.eNoDimension,
                    TObjectCreationMode.eCreate_Default) as IPCB_Fill;
                fill.SetState_X1Location(AltiumUtils.MilsToCoord(x1));
                fill.SetState_Y1Location(AltiumUtils.MilsToCoord(y1));
                fill.SetState_X2Location(AltiumUtils.MilsToCoord(x2));
                fill.SetState_Y2Location(AltiumUtils.MilsToCoord(y2));
                fill.SetState_Layer(AltiumUtils.LayerFromString(layerStr));
                board.AddPCBObject(fill);

                pcbServer.PostProcess();
                board.GraphicallyInvalidate();

                return ApiResponse.Ok(new JObject { ["success"] = true, ["name"] = name });
            });
        }

        // 38. start_polygon_placement
        [McpTool("PcbStartPolygonPlacement", "Start interactive polygon placement mode in Altium (equivalent to Place > Polygon Pour).", "pcb.start_polygon_placement")]
        [McpParam("layer", "string", "Layer to place the polygon on (optional).")]
        [McpParam("net_name", "string", "Net name for the polygon (optional).")]
        private static ApiResponse StartPolygonPlacement(JObject p)
        {
            string layer = JsonUtils.Str(p, "layer", "");
            string netName = JsonUtils.Str(p, "net_name", "");

            var cmdParts = new System.Collections.Generic.List<string>();
            if (!string.IsNullOrEmpty(layer))   cmdParts.Add($"Layer={layer}");
            if (!string.IsNullOrEmpty(netName)) cmdParts.Add($"Net={netName}");
            string cmdParams = string.Join("|", cmdParts);

            DXP.Utils.RunCommand("PCB:PlacePolygonPlane", cmdParams);
            return ApiResponse.Ok(new JObject
            {
                ["interactive_tool_launched"] = true,
                ["layer"] = layer,
                ["net_name"] = netName,
                ["note"] = "Interactive polygon placement tool launched. Requires user to draw the polygon boundary in Altium Designer — no polygon is created by this call."
            });
        }

        #endregion
    }
}
