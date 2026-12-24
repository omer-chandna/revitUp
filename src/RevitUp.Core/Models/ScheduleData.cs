namespace RevitUp.Core.Models;

public sealed class GetScheduleDataRequest
{
    public long? ScheduleId { get; set; }
    public string? ScheduleName { get; set; }
    public int MaxRows { get; set; } = 200;
}

public sealed class ScheduleDataResult
{
    public long ScheduleId { get; set; }
    public string ScheduleName { get; set; } = string.Empty;
    public List<string> Headers { get; set; } = [];
    public List<List<string>> Rows { get; set; } = [];
    public int TotalRowCount { get; set; }
    public bool Truncated { get; set; }
}
