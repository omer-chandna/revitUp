using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RevitUp.Core.Protocol;

namespace RevitUp.Addin.Bridge;

/// <summary>
/// Loopback-only (127.0.0.1) NDJSON TCP listener running inside Revit.
/// Authenticates each request against a per-session random secret persisted in %LOCALAPPDATA%\RevitUp\bridge.json.
/// </summary>
public sealed class LocalBridgeServer : IDisposable
{
    private readonly Func<BridgeRequest, CancellationToken, Task<BridgeResponse>> _handler;
    private readonly string _revitVersion;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoop;

    public int Port { get; private set; }
    public string Token { get; private set; } = string.Empty;
    public bool IsRunning => _listener is not null && _cts is { IsCancellationRequested: false };

    public LocalBridgeServer(
        Func<BridgeRequest, CancellationToken, Task<BridgeResponse>> handler,
        string revitVersion = "2026")
    {
        _handler = handler;
        _revitVersion = revitVersion;
    }

    public void Start(int preferredPort = BridgeConnectionInfo.DefaultPort)
    {
        if (IsRunning)
        {
            return;
        }

        Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _cts = new CancellationTokenSource();

        try
        {
            _listener = new TcpListener(IPAddress.Loopback, preferredPort);
            _listener.Start();
        }
        catch (SocketException)
        {
            // Fall back to an ephemeral loopback port if preferred port is occupied (e.g., second Revit instance).
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
        }

        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;

        BridgeConnectionInfo.Save(new BridgeConnectionInfo
        {
            Host = BridgeConnectionInfo.DefaultHost,
            Port = Port,
            Token = Token,
            RevitVersion = _revitVersion,
            ProcessId = Environment.ProcessId,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        });

        _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        if (_cts is not null)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
        }

        try
        {
            _listener?.Stop();
        }
        catch
        {
            // Ignore shutdown races.
        }
        finally
        {
            _listener = null;
        }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is not null)
        {
            TcpClient? client = null;
            try
            {
                client = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch
            {
                client?.Dispose();
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true)
                {
                    AutoFlush = true
                };

                while (!ct.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line is null)
                    {
                        break;
                    }

                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    BridgeResponse response;
                    try
                    {
                        var request = JsonSerializer.Deserialize<BridgeRequest>(line, BridgeJson.Options);
                        if (request is null || string.IsNullOrWhiteSpace(request.Command))
                        {
                            response = BridgeResponse.Fail(string.Empty, "INVALID_REQUEST", "Malformed bridge request.");
                        }
                        else if (!ConstantTimeEquals(request.Token, Token))
                        {
                            response = BridgeResponse.Fail(request.Id, "UNAUTHORIZED", "Invalid or missing bridge authentication token.");
                        }
                        else
                        {
                            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                            timeoutCts.CancelAfter(TimeSpan.FromSeconds(120));
                            response = await _handler(request, timeoutCts.Token).ConfigureAwait(false);
                        }
                    }
                    catch (JsonException ex)
                    {
                        response = BridgeResponse.Fail(string.Empty, "INVALID_JSON", ex.Message);
                    }
                    catch (Exception ex)
                    {
                        response = BridgeResponse.Fail(string.Empty, "BRIDGE_ERROR", ex.Message);
                    }

                    var responseJson = JsonSerializer.Serialize(response, BridgeJson.Options);
                    await writer.WriteLineAsync(responseJson.AsMemory(), ct).ConfigureAwait(false);
                }
            }
            catch
            {
                // Client disconnected or canceled.
            }
        }
    }

    private static bool ConstantTimeEquals(string? provided, string expected)
    {
        if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(expected))
        {
            return false;
        }

        var a = Encoding.UTF8.GetBytes(provided);
        var b = Encoding.UTF8.GetBytes(expected);
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    public void Dispose() => Stop();
}
