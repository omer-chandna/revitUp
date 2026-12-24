using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using RevitUp.Core.Models;
using RevitUp.Core.Protocol;
using RevitUp.McpServer;
using RevitUp.McpServer.Tools;
using Xunit;

namespace RevitUp.Core.Tests;

public sealed class BridgeProtocolTests
{
    [Fact]
    public void WriteCommands_AreClassifiedCorrectlyForReadOnlyGuard()
    {
        Assert.False(BridgeCommands.IsWriteCommand(BridgeCommands.Ping));
        Assert.False(BridgeCommands.IsWriteCommand(BridgeCommands.GetProjectInventory));
        Assert.False(BridgeCommands.IsWriteCommand(BridgeCommands.GetScheduleData));
        Assert.False(BridgeCommands.IsWriteCommand(BridgeCommands.ExportViewThumbnails));
        Assert.False(BridgeCommands.IsWriteCommand(BridgeCommands.ExportSheetPreview));
        Assert.False(BridgeCommands.IsWriteCommand(BridgeCommands.ExportPdfPackage));

        Assert.True(BridgeCommands.IsWriteCommand(BridgeCommands.AssembleSheet));
        Assert.True(BridgeCommands.IsWriteCommand(BridgeCommands.PopulateExistingSheet));
        Assert.True(BridgeCommands.IsWriteCommand(BridgeCommands.AssembleReportPackage));
    }

    [Fact]
    public async Task BridgeClient_RoundTripsPingAndEnforcesAuthToken()
    {
        const string expectedToken = "test-secret-token-123";
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var serverTask = Task.Run(async () =>
        {
            for (var i = 0; i < 2; i++)
            {
                using var client = await listener.AcceptTcpClientAsync(cts.Token);
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };

                var line = await reader.ReadLineAsync(cts.Token);
                var req = JsonSerializer.Deserialize<BridgeRequest>(line!, BridgeJson.Options)!;

                var resp = req.Token == expectedToken
                    ? BridgeResponse.Ok(req.Id, new RevitUp.Core.Models.PingResult
                    {
                        Status = "ok",
                        RevitVersion = "2026",
                        HasActiveDocument = true,
                        ActiveDocumentTitle = "Tower_Design.rvt"
                    })
                    : BridgeResponse.Fail(req.Id, "UNAUTHORIZED", "Bad token");

                await writer.WriteLineAsync(JsonSerializer.Serialize(resp, BridgeJson.Options));
            }
        }, cts.Token);

        var tempConfig = Path.Combine(Path.GetTempPath(), $"revitup_test_{Guid.NewGuid():N}.json");
        try
        {
            // 1. Valid token succeeds
            BridgeConnectionInfo.Save(new BridgeConnectionInfo
            {
                Host = "127.0.0.1",
                Port = port,
                Token = expectedToken
            }, tempConfig);

            var bridgeClient = new BridgeClient(tempConfig);
            var ping = await bridgeClient.SendAsync<object?, RevitUp.Core.Models.PingResult>(BridgeCommands.Ping, null, cts.Token);
            Assert.Equal("2026", ping.RevitVersion);
            Assert.Equal("Tower_Design.rvt", ping.ActiveDocumentTitle);

            // 2. Invalid token fails cleanly
            BridgeConnectionInfo.Save(new BridgeConnectionInfo
            {
                Host = "127.0.0.1",
                Port = port,
                Token = "wrong-token"
            }, tempConfig);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                bridgeClient.SendAsync<object?, RevitUp.Core.Models.PingResult>(BridgeCommands.Ping, null, cts.Token));
            Assert.Contains("UNAUTHORIZED", ex.Message);

            await serverTask;
        }
        finally
        {
            if (File.Exists(tempConfig)) File.Delete(tempConfig);
        }
    }

    [Fact]
    public async Task ExportTools_ReturnsTextAndImageContentBlocks()
    {
        var fakeBridge = new FakeBridgeClient(new ExportedImageItem
        {
            ViewId = 42,
            ViewName = "A001 - Cover Sheet",
            ViewType = "DrawingSheet",
            FilePath = "C:\\temp\\preview.png",
            MimeType = "image/png",
            Base64Png = Convert.ToBase64String([137, 80, 78, 71]) // PNG magic bytes
        });

        var tools = new RevitExportTools(fakeBridge);
        var result = await tools.ExportSheetPreviewAsync(sheetNumber: "A001");

        Assert.Equal(2, result.Content.Count);
        Assert.IsType<TextContentBlock>(result.Content[0]);
        var img = Assert.IsType<ImageContentBlock>(result.Content[1]);
        Assert.Equal("image/png", img.MimeType);
    }

    private sealed class FakeBridgeClient(object responseObj) : IBridgeClient
    {
        public Task<TResult> SendAsync<TPayload, TResult>(
            string command,
            TPayload? payload,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult((TResult)responseObj);
        }
    }
}
