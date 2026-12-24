using Autodesk.Revit.DB;

namespace RevitUp.Addin.Bridge;

/// <summary>
/// Suppresses non-fatal Revit warning dialogs during automated sheet assembly
/// so modal UI popups cannot block the MCP bridge.
/// </summary>
public sealed class SilentFailuresPreprocessor : IFailuresPreprocessor
{
    public List<string> CapturedMessages { get; } = [];

    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        var failures = failuresAccessor.GetFailureMessages();
        if (failures.Count == 0)
        {
            return FailureProcessingResult.Continue;
        }

        foreach (var failure in failures)
        {
            var severity = failure.GetSeverity();
            var description = failure.GetDescriptionText();
            if (!string.IsNullOrWhiteSpace(description))
            {
                CapturedMessages.Add($"[{severity}] {description}");
            }

            if (severity == FailureSeverity.Warning)
            {
                failuresAccessor.DeleteWarning(failure);
            }
            else if (severity == FailureSeverity.Error && failure.HasResolutions())
            {
                failuresAccessor.ResolveFailure(failure);
                return FailureProcessingResult.ProceedWithCommit;
            }
        }

        return FailureProcessingResult.Continue;
    }
}
