using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using RevitUp.Core.Protocol;

namespace RevitUp.McpServer;

public interface IBridgeClient
{
    Task<TResult> SendAsync<TPayload, TResult>(string command, TPayload? payload, CancellationToken cancellationToken = default);
}

public sealed class BridgeClient : IBridgeClient
{
    private readonly string? _configPathOverride;

    public BridgeClient(string? configPathOverride = null)
    {
        _configPathOverride = configPathOverride;
    }

    public async Task<TResult> SendAsync<TPayload, TResult>(
        string command,
        TPayload? payload,
        CancellationToken cancellationToken = default)
    {
        var conn = BridgeConnectionInfo.Load(_configPathOverride);
        if (conn is null)
        {
            throw new InvalidOperationException(
                $"RevitUp bridge connection file not found at '{_configPathOverride ?? BridgeConnectionInfo.GetDefaultConfigPath()}'. " +
                "Make sure Autodesk Revit 2026 is running with the RevitUp add-in enabled (or set REVITUP_PORT and REVITUP_TOKEN).");
        }

        using var tcp = new TcpClient();
        try
        {
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectCts.CancelAfter(TimeSpan.FromSeconds(5));
            await tcp.ConnectAsync(conn.Host, conn.Port, connectCts.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            throw new InvalidOperationException(
                $"Could not connect to the RevitUp add-in at {conn.Host}:{conn.Port}. " +
                "Verify Autodesk Revit 2026 is open and the RevitUp Bridge is running.",
                ex);
        }

        using var stream = tcp.GetStream();
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true)
        {
            AutoFlush = true
        };
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);

        var request = BridgeRequest.Create(command, payload, conn.Token);
        var requestJson = JsonSerializer.Serialize(request, BridgeJson.Options);
        await writer.WriteLineAsync(requestJson.AsMemory(), cancellationToken).ConfigureAwait(false);

        using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        readCts.CancelAfter(TimeSpan.FromSeconds(120));
        var responseLine = await reader.ReadLineAsync(readCts.Token).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(responseLine))
        {
            throw new InvalidOperationException("RevitUp add-in closed the connection without returning a response.");
        }

        var response = JsonSerializer.Deserialize<BridgeResponse>(responseLine, BridgeJson.Options)
            ?? throw new InvalidOperationException("Received invalid JSON response from RevitUp add-in.");

        if (!response.Success)
        {
            throw new InvalidOperationException($"[{response.ErrorCode ?? "REVIT_ERROR"}] {response.ErrorMessage ?? "Unknown Revit error."}");
        }

        var data = response.DeserializeData<TResult>();
        if (data is null)
        {
            throw new InvalidOperationException($"RevitUp returned an empty payload for command '{command}'.");
        }

        return data;
    }
}
