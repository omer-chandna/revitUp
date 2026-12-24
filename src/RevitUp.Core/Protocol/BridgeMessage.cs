using System.Text.Json;
using System.Text.Json.Serialization;

namespace RevitUp.Core.Protocol;

public static class BridgeJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static readonly JsonSerializerOptions IndentedOptions = new(Options)
    {
        WriteIndented = true
    };
}

public sealed class BridgeRequest
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Command { get; set; } = string.Empty;
    public string? Token { get; set; }
    public JsonElement? Payload { get; set; }

    public static BridgeRequest Create<TPayload>(string command, TPayload? payload, string? token = null)
    {
        JsonElement? element = payload is null
            ? null
            : JsonSerializer.SerializeToElement(payload, BridgeJson.Options);

        return new BridgeRequest
        {
            Id = Guid.NewGuid().ToString("N"),
            Command = command,
            Token = token,
            Payload = element
        };
    }

    public TPayload? DeserializePayload<TPayload>()
    {
        if (Payload is null || Payload.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return default;
        }

        return Payload.Value.Deserialize<TPayload>(BridgeJson.Options);
    }
}

public sealed class BridgeResponse
{
    public string Id { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public JsonElement? Data { get; set; }

    public static BridgeResponse Ok<TData>(string requestId, TData data)
    {
        return new BridgeResponse
        {
            Id = requestId,
            Success = true,
            Data = JsonSerializer.SerializeToElement(data, BridgeJson.Options)
        };
    }

    public static BridgeResponse Fail(string requestId, string errorCode, string errorMessage)
    {
        return new BridgeResponse
        {
            Id = requestId,
            Success = false,
            ErrorCode = errorCode,
            ErrorMessage = errorMessage
        };
    }

    public TData? DeserializeData<TData>()
    {
        if (Data is null || Data.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return default;
        }

        return Data.Value.Deserialize<TData>(BridgeJson.Options);
    }
}
