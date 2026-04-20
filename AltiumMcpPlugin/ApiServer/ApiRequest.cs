using Newtonsoft.Json.Linq;

namespace AltiumMcpPlugin.ApiServer
{
    public class ApiRequest
    {
        public string Command { get; set; }
        public JObject Params { get; set; }
    }
}
