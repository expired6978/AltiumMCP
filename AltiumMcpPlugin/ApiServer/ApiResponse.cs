using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AltiumMcpPlugin.ApiServer
{
    public class ApiResponse
    {
        [JsonProperty("success")]
        public bool Success { get; set; }

        [JsonProperty("data", NullValueHandling = NullValueHandling.Ignore)]
        public JToken Data { get; set; }

        [JsonProperty("error", NullValueHandling = NullValueHandling.Ignore)]
        public ApiError Error { get; set; }

        public static ApiResponse Ok(JToken data) => new ApiResponse { Success = true, Data = data };

        public static ApiResponse Ok(object data) => Ok(JToken.FromObject(data));

        public static ApiResponse Fail(string code, string message) => new ApiResponse
        {
            Success = false,
            Error = new ApiError { Code = code, Message = message }
        };
    }

    public class ApiError
    {
        [JsonProperty("code")]
        public string Code { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; }
    }
}
