using Sink.IPFIX.Models;
using System.Collections.Concurrent;

namespace Sink.IPFIX.Services.TimeWindowEngine;

/// <summary>
/// 窗口统计数据
/// </summary>
public class WindowStatistics
{
    public TimeSpan WindowSize { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public long MessageCount { get; set; }
    public long TotalBytes { get; set; }
    public int IPCount { get; set; }
    public int PortCount { get; set; }
    public int ProtocolCount { get; set; }
}

/// <summary>
/// 活跃窗口信息
/// </summary>
public class ActiveWindowInfo
{
    public TimeSpan WindowSize { get; set; }
    public DateTime CurrentWindowStart { get; set; }
    public DateTime CurrentWindowEnd { get; set; }
    public long MessageCount { get; set; }
    public long QueueSize { get; set; }
}

/// <summary>
/// 窗口消息数据
/// </summary>
public class MessageDataMetrics
{
    public DateTime EventTime { get; set; }

    public ulong DataTime { get; set; }

    public ulong MsgBytesLen { get; set; }

    /// <summary>
    /// 业务数据指标
    /// </summary>
    public Dictionary<CalcMetricsKey, CalcMetricsItem> DataMetrics { get; set; } = new();

    //还需要增加自定义的统计指标
    public Dictionary<string, object> CustomMetrics = new();
}
