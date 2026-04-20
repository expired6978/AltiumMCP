using AltiumMcpPlugin.ApiServer;
using Newtonsoft.Json.Linq;
using System;

namespace AltiumMcpPlugin.Handlers
{
    /// <summary>
    /// Routes commands of the form "category.action" to the appropriate handler.
    /// </summary>
    internal static class Dispatcher
    {
        internal static ApiResponse Dispatch(ApiRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Command))
                return ApiResponse.Fail("MISSING_COMMAND", "command is required");

            int dot = request.Command.IndexOf('.');
            if (dot < 1)
                return ApiResponse.Fail("INVALID_COMMAND", $"Command must be 'category.action', got: {request.Command}");

            string category = request.Command.Substring(0, dot).ToLower();
            string action   = request.Command.Substring(dot + 1).ToLower();
            var p = request.Params ?? new JObject();

            try
            {
                switch (category)
                {
                    case "application": return ApplicationHandler.Handle(action, p);
                    case "app":         return ApplicationHandler.Handle(action, p);
                    case "generic":     return GenericHandler.Handle(action, p);
                    case "sch":         return GenericHandler.Handle(action, p);
                    case "pcb":         return PCBHandler.Handle(action, p);
                    case "library":     return LibraryHandler.Handle(action, p);
                    case "lib":         return LibraryHandler.Handle(action, p);
                    case "project":     return ProjectHandler.Handle(action, p);
                    case "proj":        return ProjectHandler.Handle(action, p);
                    default:
                        return ApiResponse.Fail("UNKNOWN_CATEGORY",
                            $"Unknown category '{category}'. Valid: application, generic, pcb, library, project");
                }
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail("HANDLER_ERROR", ex.Message);
            }
        }
    }
}
