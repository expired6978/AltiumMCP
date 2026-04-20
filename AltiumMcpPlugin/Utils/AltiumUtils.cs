using EDP;
using PCB;
using System.Collections.Generic;

namespace AltiumMcpPlugin.Utils
{
    public static class AltiumUtils
    {
        public static int MilsToCoord(double mils) => EDP.Utils.MilsToCoord((int)mils);
        public static double CoordToMils(int coord) => coord / 10000.0;
        public static int MMToCoord(double mm) => EDP.Utils.MMsToCoord(mm);
        public static double CoordToMM(int coord) => coord * 25.4 / 10000000.0;

        private static readonly Dictionary<string, TV6_Layer> LayerMap = new Dictionary<string, TV6_Layer>
        {
            { "TopLayer",        TV6_Layer.eV6_TopLayer },
            { "BottomLayer",     TV6_Layer.eV6_BottomLayer },
            { "TopOverlay",      TV6_Layer.eV6_TopOverlay },
            { "BottomOverlay",   TV6_Layer.eV6_BottomOverlay },
            { "TopPaste",        TV6_Layer.eV6_TopPaste },
            { "BottomPaste",     TV6_Layer.eV6_BottomPaste },
            { "TopSolder",       TV6_Layer.eV6_TopSolder },
            { "BottomSolder",    TV6_Layer.eV6_BottomSolder },
            { "MultiLayer",      TV6_Layer.eV6_MultiLayer },
            { "KeepOutLayer",    TV6_Layer.eV6_KeepOutLayer },
            { "DrillGuide",      TV6_Layer.eV6_DrillGuide },
            { "DrillDrawing",    TV6_Layer.eV6_DrillDrawing },
            { "MidLayer1",       TV6_Layer.eV6_MidLayer1 },
            { "MidLayer2",       TV6_Layer.eV6_MidLayer2 },
            { "MidLayer3",       TV6_Layer.eV6_MidLayer3 },
            { "MidLayer4",       TV6_Layer.eV6_MidLayer4 },
            { "MidLayer5",       TV6_Layer.eV6_MidLayer5 },
            { "MidLayer6",       TV6_Layer.eV6_MidLayer6 },
            { "MidLayer7",       TV6_Layer.eV6_MidLayer7 },
            { "MidLayer8",       TV6_Layer.eV6_MidLayer8 },
            { "MidLayer9",       TV6_Layer.eV6_MidLayer9 },
            { "MidLayer10",      TV6_Layer.eV6_MidLayer10 },
            { "InternalPlane1",  TV6_Layer.eV6_InternalPlane1 },
            { "InternalPlane2",  TV6_Layer.eV6_InternalPlane2 },
            { "InternalPlane3",  TV6_Layer.eV6_InternalPlane3 },
            { "InternalPlane4",  TV6_Layer.eV6_InternalPlane4 },
            { "Mechanical1",     TV6_Layer.eV6_Mechanical1 },
            { "Mechanical2",     TV6_Layer.eV6_Mechanical2 },
            { "Mechanical3",     TV6_Layer.eV6_Mechanical3 },
            { "Mechanical4",     TV6_Layer.eV6_Mechanical4 },
            { "Mechanical5",     TV6_Layer.eV6_Mechanical5 },
            { "Mechanical6",     TV6_Layer.eV6_Mechanical6 },
            { "Mechanical7",     TV6_Layer.eV6_Mechanical7 },
            { "Mechanical8",     TV6_Layer.eV6_Mechanical8 },
            { "Mechanical9",     TV6_Layer.eV6_Mechanical9 },
            { "Mechanical10",    TV6_Layer.eV6_Mechanical10 },
            { "Mechanical11",    TV6_Layer.eV6_Mechanical11 },
            { "Mechanical12",    TV6_Layer.eV6_Mechanical12 },
            { "Mechanical13",    TV6_Layer.eV6_Mechanical13 },
            { "Mechanical14",    TV6_Layer.eV6_Mechanical14 },
            { "Mechanical15",    TV6_Layer.eV6_Mechanical15 },
            { "Mechanical16",    TV6_Layer.eV6_Mechanical16 },
        };

        public static TV6_Layer LayerFromString(string name)
        {
            if (name != null && LayerMap.TryGetValue(name, out TV6_Layer layer))
                return layer;
            return TV6_Layer.eV6_TopLayer;
        }

        public static string LayerToString(TV6_Layer layer)
        {
            foreach (var kv in LayerMap)
                if (kv.Value == layer) return kv.Key;
            return layer.ToString();
        }
    }
}
