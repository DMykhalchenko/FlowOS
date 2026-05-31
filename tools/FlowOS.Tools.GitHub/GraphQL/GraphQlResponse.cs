using System.Text.Json;

namespace FlowOS.Tools.GitHub.GraphQL;

public sealed record GraphQlRateLimit(int? Limit, int? Cost, int? Remaining, int? ResetAt);

public sealed record GraphQlResponse(JsonElement Data, IReadOnlyList<GraphQlError> Errors, GraphQlRateLimit? RateLimit)
{
    public bool HasErrors => Errors?.Count > 0;

    public T? DeserializeData<T>()
    {
        if (Data.ValueKind == JsonValueKind.Null || Data.ValueKind == JsonValueKind.Undefined)
        {
            return default;
        }

        return JsonSerializer.Deserialize<T>(Data.GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
}
