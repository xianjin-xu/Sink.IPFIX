//using Microsoft.Extensions.Logging;
//using Sink.IPFIX.Models;
//using Sink.IPFIX.Services;
//using Sink.IPFIX.Services.TimeWindowEngine;
//using System.Net;

//namespace Sink.IPFIX.Examples;

///// <summary>
///// 指标提取使用示例
///// </summary>
//public class MetricsExtractionExample
//{
//    private readonly ILogger<MetricsExtractionExample> _logger;
//    private readonly IPFIXCalculateService _calculateService;

//    public MetricsExtractionExample(
//        ILogger<MetricsExtractionExample> logger,
//        IPFIXCalculateService calculateService)
//    {
//        _logger = logger;
//        _calculateService = calculateService;
//    }

//    /// <summary>
//    /// 演示指标提取功能
//    /// </summary>
//    public async Task DemonstrateMetricsExtractionAsync()
//    {
//        _logger.LogInformation("=== 指标提取功能演示 ===");

//        try
//        {
//            // 获取1分钟窗口的统计数据
//            var stats = _calculateService.GetWindowStatistics(1);
//            if (stats != null)
//            {
//                _logger.LogInformation("=== 基础统计信息 ===");
//                _logger.LogInformation($"消息数量: {stats.MessageCount:N0}");
//                _logger.LogInformation($"总字节数: {stats.TotalBytes:N0}");
//                _logger.LogInformation($"源IP数量: {stats.SourceIPs.Count}");
//                _logger.LogInformation($"目标IP数量: {stats.DestinationIPs.Count}");
//                _logger.LogInformation($"处理时间: {stats.ProcessingTime.TotalMilliseconds:F2}ms");

//                // 显示提取的指标
//                if (stats.Metrics.Any())
//                {
//                    _logger.LogInformation("=== 提取的指标 ===");
//                    foreach (var metric in stats.Metrics.Take(10))
//                    {
//                        _logger.LogInformation($"{metric.Key}: {FormatMetricValue(metric.Value)}");
//                    }

//                    // 显示聚合指标详情
//                    if (stats.Metrics.ContainsKey("AggregatedMetrics") && 
//                        stats.Metrics["AggregatedMetrics"] is List<CalcMetricsDataItem> aggregatedMetrics)
//                    {
//                        _logger.LogInformation("=== 聚合指标详情 ===");
//                        foreach (var item in aggregatedMetrics.Take(5))
//                        {
//                            _logger.LogInformation($"目标IP: {GetKeyFromAggregatedMetric(item)}, " +
//                                              $"字节数: {item.BytesLength:N0}, " +
//                                              $"包数: {item.PacketCount:N0}, " +
//                                              $"消息数: {item.MessageCount:N0}");
//                        }
//                    }
//                }
//            }

//            // 获取10分钟窗口的统计
//            var tenMinStats = _calculateService.GetWindowStatistics(10);
//            if (tenMinStats != null)
//            {
//                _logger.LogInformation("=== 10分钟窗口聚合统计 ===");
//                _logger.LogInformation($"总消息数: {tenMinStats.MessageCount:N0}");
//                _logger.LogInformation($"总字节数: {tenMinStats.TotalBytes:N0}");
                
//                // 显示聚合函数结果
//                if (tenMinStats.Metrics.Any())
//                {
//                    _logger.LogInformation("10分钟窗口聚合指标:");
//                    foreach (var metric in tenMinStats.Metrics.Take(8))
//                    {
//                        _logger.LogInformation($"  {metric.Key}: {FormatMetricValue(metric.Value)}");
//                    }
//                }
//            }
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, "演示指标提取功能时出错");
//        }

//        _logger.LogInformation("========================");
//    }

//    /// <summary>
//    /// 格式化指标值显示
//    /// </summary>
//    private string FormatMetricValue(object value)
//    {
//        return value switch
//        {
//            ulong ul => $"{ul:N0}",
//            long l => $"{l:N0}",
//            int i => $"{i:N0}",
//            double d => $"{d:F2}",
//            float f => $"{f:F2}",
//            List<string> list => $"[{list.Count} 项] {string.Join(", ", list.Take(3))}{(list.Count > 3 ? "..." : "")}",
//            List<long> list => $"[{list.Count} 项] 平均: {list.Average():F2}",
//            _ => value.ToString() ?? "null"
//        };
//    }

//    /// <summary>
//    /// 从聚合指标中获取键信息（简化版）
//    /// </summary>
//    private string GetKeyFromAggregatedMetric(CalcMetricsDataItem item)
//    {
//        // 这里简化处理，实际应用中可能需要从聚合上下文获取更多信息
//        return "目标IP";
//    }

//    /// <summary>
//    /// 演示实时指标监控
//    /// </summary>
//    public async Task DemonstrateRealTimeMonitoringAsync()
//    {
//        _logger.LogInformation("=== 实时指标监控演示 ===");

//        try
//        {
//            var activeWindows = _calculateService.GetActiveWindows().ToList();
            
//            foreach (var window in activeWindows)
//            {
//                var stats = _calculateService.GetWindowStatistics((int)window.WindowSize.TotalMinutes);
//                if (stats != null)
//                {
//                    // 计算实时速率
//                    var timeSpan = DateTime.UtcNow - stats.StartTime;
//                    var messagesPerSecond = timeSpan.TotalSeconds > 0 ? stats.MessageCount / timeSpan.TotalSeconds : 0;
//                    var bytesPerSecond = timeSpan.TotalSeconds > 0 ? stats.TotalBytes / timeSpan.TotalSeconds : 0;

//                    _logger.LogInformation($"窗口大小: {window.WindowSize.TotalMinutes}分钟");
//                    _logger.LogInformation($"  实时消息速率: {messagesPerSecond:F2} msg/sec");
//                    _logger.LogInformation($"  实时数据速率: {bytesPerSecond / 1024 / 1024:F2} MB/sec");
//                    _logger.LogInformation($"  队列积压: {window.QueueSize:N0}");
//                    _logger.LogInformation($"  消息总数: {stats.MessageCount:N0}");
//                    _logger.LogInformation($"  数据总量: {stats.TotalBytes / 1024 / 1024:F2} MB");

//                    // 显示关键性能指标
//                    if (stats.Metrics.ContainsKey("TotalBytes"))
//                    {
//                        _logger.LogInformation($"  总字节数: {(ulong)stats.Metrics["TotalBytes"]:N0}");
//                    }
//                    if (stats.Metrics.ContainsKey("TotalPackets"))
//                    {
//                        _logger.LogInformation($"  总包数: {(ulong)stats.Metrics["TotalPackets"]:N0}");
//                    }
//                    if (stats.Metrics.ContainsKey("TotalFlows"))
//                    {
//                        _logger.LogInformation($"  总流数: {(ulong)stats.Metrics["TotalFlows"]:N0}");
//                    }
//                    if (stats.Metrics.ContainsKey("AverageFlowDuration"))
//                    {
//                        _logger.LogInformation($"  平均流持续时间: {(ulong)stats.Metrics["AverageFlowDuration"]:N0}ms");
//                    }

//                    _logger.LogInformation("");
//                }
//            }
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, "实时指标监控时出错");
//        }

//        _logger.LogInformation("========================");
//    }

//    /// <summary>
//    /// 演示历史数据分析
//    /// </summary>
//    public async Task DemonstrateHistoricalAnalysisAsync()
//    {
//        _logger.LogInformation("=== 历史数据分析演示 ===");

//        try
//        {
//            var currentTime = DateTime.UtcNow;
//            var timeIntervals = new[] { 1, 5, 15, 30, 60 }; // 分钟

//            foreach (var interval in timeIntervals)
//            {
//                var historicalTime = currentTime.AddMinutes(-interval);
//                var stats = _calculateService.GetWindowStatistics(1, historicalTime);
                
//                if (stats != null)
//                {
//                    _logger.LogInformation($"{interval}分钟前 (1分钟窗口):");
//                    _logger.LogInformation($"  时间范围: {stats.StartTime:HH:mm:ss} - {stats.EndTime:HH:mm:ss}");
//                    _logger.LogInformation($"  消息数: {stats.MessageCount:N0}");
//                    _logger.LogInformation($"  字节数: {stats.TotalBytes / 1024:N0} KB");

//                    if (stats.Metrics.ContainsKey("UniqueSourceCount"))
//                    {
//                        _logger.LogInformation($"  源IP数: {(ulong)stats.Metrics["UniqueSourceCount"]:N0}");
//                    }
//                    if (stats.Metrics.ContainsKey("UniqueDestinationCount"))
//                    {
//                        _logger.LogInformation($"  目标IP数: {(ulong)stats.Metrics["UniqueDestinationCount"]:N0}");
//                    }
//                }
//                else
//                {
//                    _logger.LogInformation($"{interval}分钟前: 无数据");
//                }
//            }
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, "历史数据分析时出错");
//        }

//        _logger.LogInformation("========================");
//    }
//}