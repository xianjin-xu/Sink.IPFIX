using Sink.IPFIX.Services.TimeWindowEngine;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Sink.IPFIX.Services.TimeWindowEngine;

/// <summary>
/// 窗口数据
/// </summary>
public class WindowDataMetrics
{
    private readonly DateTime _windowStart;
    private readonly TimeSpan _windowSize;
    private readonly ConcurrentDictionary<CalcMetricsKey, CalcMetricsItem> _aggregatedMetrics;
    private readonly object _lock = new object();

    public DateTime WindowStart => _windowStart;
    public DateTime WindowEnd => _windowStart.Add(_windowSize);
    public long MessageCount { get; private set; }
    public ulong MsgBytesLen { get; private set; }

    public WindowDataMetrics(DateTime windowStart, TimeSpan windowSize)
    {
        _windowStart = windowStart;
        _windowSize = windowSize;
        _aggregatedMetrics = new ConcurrentDictionary<CalcMetricsKey, CalcMetricsItem>();
    }

    /// <summary>
    /// 添加消息
    /// </summary>
    public void AddMessageDataMetrics(MessageDataMetrics windowDataMetrics)
    {
        lock (_lock)
        {
            MessageCount++;
            MsgBytesLen += windowDataMetrics.MsgBytesLen;
            // 聚合指标
            AggregateDataMetrics(windowDataMetrics);
        }
    }

    /// <summary>
    /// 聚合指标
    /// </summary>
    private void AggregateDataMetrics(MessageDataMetrics dataMetrics)
    {
        foreach (var metric in dataMetrics.DataMetrics)
        {
            // 简单的聚合逻辑，可以根据需要扩展
            _aggregatedMetrics.AddOrUpdate(metric.Key, metric.Value, (key, existing) =>
            {
                existing.BytesLength += metric.Value.BytesLength;
                existing.PacketCount += metric.Value.PacketCount;
                existing.FlowSpendMS += metric.Value.FlowSpendMS;
                existing.MessageCount += metric.Value.MessageCount;
                return existing;
            });
        }
    }

    public WindowStatistics CalculateStatistics()
    {
        lock (_lock)
        {
            var stats = new WindowStatistics
            {
                WindowSize = _windowSize,
                StartTime = _windowStart,
                EndTime = _windowStart.Add(_windowSize),
                MessageCount = _aggregatedMetrics.Count,
            };
            return stats;
        }
    }

    /// <summary>
    /// 计算统计数据
    /// </summary>
    //public WindowStatistics CalculateStatistics()
    //{
    //    lock (_lock)
    //    {
    //        var stats = new WindowStatistics
    //        {
    //            WindowSize = _windowSize,
    //            StartTime = _windowStart,
    //            EndTime = _windowStart.Add(_windowSize),
    //            MessageCount = _messages.Count,
    //            TotalBytes = MessageBytes,
    //            ProcessingTime = TimeSpan.Zero
    //        };

    //        // 收集源IP和目标IP
    //        var sourceIPs = new HashSet<string>();
    //        var destIPs = new HashSet<string>();

    //        foreach (var message in _messages)
    //        {
    //            foreach (var record in message.MessageEntry.DataRecords)
    //            {
    //                //if (record.FieldValues.TryGetValue("sourceIPv4Address", out var sourceIP))
    //                //{
    //                //    sourceIPs.Add(sourceIP.ToString() ?? "");
    //                //}
    //                //if (record.FieldValues.TryGetValue("destinationIPv4Address", out var destIP))
    //                //{
    //                //    destIPs.Add(destIP.ToString() ?? "");
    //                //}
    //            }
    //        }

    //        stats.SourceIPs = sourceIPs.ToList();
    //        stats.DestinationIPs = destIPs.ToList();

    //        // 转换聚合指标
    //        foreach (var metric in _aggregatedMetrics)
    //        {
    //            if (metric.Value is HashSet<string> set)
    //            {
    //                stats.Metrics[metric.Key.Replace("_Set", "_Count")] = set.Count;
    //                stats.Metrics[metric.Key.Replace("_Set", "_Values")] = set.ToList();
    //            }
    //            else
    //            {
    //                stats.Metrics[metric.Key] = metric.Value;
    //            }
    //        }

    //        return stats;
    //    }
    //}


}
