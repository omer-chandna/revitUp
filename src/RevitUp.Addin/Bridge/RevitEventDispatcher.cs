using System.Collections.Concurrent;
using Autodesk.Revit.UI;
using RevitUp.Addin.Handlers;
using RevitUp.Core.Protocol;

namespace RevitUp.Addin.Bridge;

/// <summary>
/// Marshals incoming TCP bridge requests from background threads onto Revit's single-threaded UI loop
/// via ExternalEvent + IExternalEventHandler.
/// </summary>
public sealed class RevitEventDispatcher : IExternalEventHandler
{
    private sealed record WorkItem(BridgeRequest Request, TaskCompletionSource<BridgeResponse> Completion);

    private readonly ConcurrentQueue<WorkItem> _queue = new();
    private readonly CommandRouter _router;
    private ExternalEvent? _externalEvent;

    public RevitEventDispatcher(CommandRouter router)
    {
        _router = router;
    }

    /// <summary>
    /// Must be called on Revit's main UI thread during IExternalApplication.OnStartup.
    /// </summary>
    public void Initialize()
    {
        _externalEvent = ExternalEvent.Create(this);
    }

    public Task<BridgeResponse> DispatchAsync(BridgeRequest request, CancellationToken cancellationToken)
    {
        if (_externalEvent is null)
        {
            return Task.FromResult(BridgeResponse.Fail(
                request.Id,
                "BRIDGE_NOT_INITIALIZED",
                "RevitUp ExternalEvent dispatcher is not initialized."));
        }

        var tcs = new TaskCompletionSource<BridgeResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var reg = cancellationToken.Register(() =>
            tcs.TrySetResult(BridgeResponse.Fail(
                request.Id,
                "TIMEOUT",
                "Timed out waiting for Revit's main thread. Ensure no modal dialog or active command is open in Revit.")));

        _queue.Enqueue(new WorkItem(request, tcs));
        var raiseResult = _externalEvent.Raise();
        if (raiseResult != ExternalEventRequest.Accepted && raiseResult != ExternalEventRequest.Pending)
        {
            tcs.TrySetResult(BridgeResponse.Fail(
                request.Id,
                "REVIT_BUSY",
                $"Revit could not accept the request right now (status: {raiseResult})."));
        }

        return tcs.Task;
    }

    public void Execute(UIApplication app)
    {
        while (_queue.TryDequeue(out var item))
        {
            if (item.Completion.Task.IsCompleted)
            {
                continue;
            }

            try
            {
                var response = _router.Execute(app, item.Request);
                item.Completion.TrySetResult(response);
            }
            catch (Exception ex)
            {
                item.Completion.TrySetResult(BridgeResponse.Fail(
                    item.Request.Id,
                    "UNHANDLED_REVIT_ERROR",
                    $"{ex.GetType().Name}: {ex.Message}"));
            }
        }
    }

    public string GetName() => "RevitUp MCP Command Dispatcher";
}
