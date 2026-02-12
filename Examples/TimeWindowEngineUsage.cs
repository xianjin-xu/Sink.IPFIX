//using Microsoft.Extensions.Logging;
//using Sink.IPFIX.Models;
//using Sink.IPFIX.Services;
//using Sink.IPFIX.Services.TimeWindowEngine;
//using System.Net;

//namespace Sink.IPFIX.Examples;

///// <summary>
///// 时间窗口引擎使用示例
///// </summary>
//public class TimeWindowEngineUsage
//{
//    private readonly ILogger<TimeWindowEngineUsage> _logger;
//    private readonly IPFIXCalculateService _calculateService;

//    public TimeWindowEngineUsage(
//        ILogger<TimeWindowEngineUsage> logger,
//        IPFIXCalculateService calculateService)
//    {
//        _logger = logger;
//        _calculateService = calculateService;
//    }

//    /// <summary>
//    /// 演示如何使用时间窗口引擎进行数据统计
//    /// </summary>
//    public async Task DemonstrateTimeWindowStatisticsAsync()
//    {
//        _logger.LogInformation("=== 时间窗口引擎统计演示 ===");

//        try
//        {
//            // 获取所有活跃窗口
//            var activeWindows = _calculateService.GetActiveWindows().ToList();
            
//            _logger.LogInformation($"当前活跃窗口数量: {activeWindows.Count}");
            
//            foreach (var window in activeWindows)
//            {
//                _logger.LogInformation($"窗口大小: {window.WindowSize.TotalMinutes}分钟, " +
//                                    $"当前消息数: {window.MessageCount:N0}, " +
//                                    $"队列大小: {window.QueueSize:N0}");
                
//                // 获取详细统计信息
//                var stats = _calculateService.GetWindowStatistics((int)window.WindowSize.TotalMinutes);
//                if (stats != null)
//                {
//                    _logger.LogInformation($"  统计时间: {stats.StartTime:yyyy-MM-dd HH:mm:ss} - {stats.EndTime:yyyy-MM-dd HH:mm:ss}");
//                    _logger.LogInformation($"  总消息数: {stats.MessageCount:N0}");
//                    _logger.LogInformation($"  总字节数: {stats.TotalBytes:N0}");
//                    _logger.LogInformation($"  源IP数量: {stats.SourceIPs.Count}");
//                    _logger.LogInformation($"  目标IP数量: {stats.DestinationIPs.Count}");
                    
//                    // 显示关键指标
//                    foreach (var metric in stats.Metrics.Take(5))
//                    {
//                        _logger.LogInformation($"  {metric.Key}: {metric.Value}");
//                    }
//                }
//            }
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, "获取时间窗口统计时出错");
//        }

//        _logger.LogInformation("========================");
//    }

//    /// <summary>
//    /// 演示如何查询特定时间窗口的数据
//    /// </summary>
//    public async Task QuerySpecificWindowAsync()
//    {
//        _logger.LogInformation("=== 查询特定时间窗口数据 ===");

//        try
//        {
//            // 查询最近1分钟的统计
//            var oneMinuteStats = _calculateService.GetWindowStatistics(1);
//            if (oneMinuteStats != null)
//            {
//                _logger.LogInformation($"最近1分钟统计:");
//                _logger.LogInformation($"  消息数: {oneMinuteStats.MessageCount:N0}");
//                _logger.LogInformation($"  字节数: {oneMinuteStats.TotalBytes:N0}");
                
//                if (oneMinuteStats.Metrics.ContainsKey("packetDeltaCount"))
//                {
//                    _logger.LogInformation($"  数据包总数: {oneMinuteStats.Metrics["packetDeltaCount"]}");
//                }
//            }

//            // 查询最近10分钟的统计
//            var tenMinuteStats = _calculateService.GetWindowStatistics(10);
//            if (tenMinuteStats != null)
//            {
//                _logger.LogInformation($"最近10分钟统计:");
//                _logger.LogInformation($"  消息数: {tenMinuteStats.MessageCount:N0}");
//                _logger.LogInformation($"  字节数: {tenMinuteStats.TotalBytes:N0}");
//                _logger.LogInformation($"  源IP数: {tenMinuteStats.SourceIPs.Count}");
//                _logger.LogInformation($"  目标IP数: {tenMinuteStats.DestinationIPs.Count}");
//            }

//            // 查询最近1小时的统计
//            var oneHourStats = _calculateService.GetWindowStatistics(60);
//            if (oneHourStats != null)
//            {
//                _logger.LogInformation($"最近1小时统计:");
//                _logger.LogInformation($"  消息数: {oneHourStats.MessageCount:N0}");
//                _logger.LogInformation($"  字节数: {oneHourStats.TotalBytes:N0}");
//                _logger.LogInformation($"  唯一源IP数: {oneHourStats.SourceIPs.Count}");
//                _logger.LogInformation($"  唯一目标IP数: {oneHourStats.DestinationIPs.Count}");
//            }
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, "查询特定时间窗口时出错");
//        }

//        _logger.LogInformation("========================");
//    }

//    /// <summary>
//    /// 演示如何查询历史时间窗口数据
//    /// </summary>
//    public async Task QueryHistoricalWindowAsync()
//    {
//        _logger.LogInformation("=== 查询历史时间窗口数据 ===");

//        try
//        {
//            // 查询5分钟前的1分钟窗口
//            var historicalTime = DateTime.UtcNow.AddMinutes(-5);
//            var historicalStats = _calculateService.GetWindowStatistics(1, historicalTime);
            
//            if (historicalStats != null)
//            {
//                _logger.LogInformation($"5分钟前的1分钟窗口统计:");
//                _logger.LogInformation($"  时间范围: {historicalStats.StartTime:yyyy-MM-dd HH:mm:ss} - {historicalStats.EndTime:yyyy-MM-dd HH:mm:ss}");
//                _logger.LogInformation($"  消息数: {historicalStats.MessageCount:N0}");
//                _logger.LogInformation($"  字节数: {historicalStats.TotalBytes:N0}");
//            }
//            else
//            {
//                _logger.LogInformation("5分钟前的1分钟窗口数据不存在");
//            }
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, "查询历史时间窗口时出错");
//        }

//        _logger.LogInformation("========================");
//    }

//    /// <summary>
//    /// 演示监控窗口性能
//    /// </summary>
//    public async Task MonitorWindowPerformanceAsync()
//    {
//        _logger.LogInformation("=== 窗口性能监控 ===");

//        try
//        {
//            var activeWindows = _calculateService.GetActiveWindows().ToList();
            
//            foreach (var window in activeWindows)
//            {
//                // 计算消息处理速率
//                var stats = _calculateService.GetWindowStatistics((int)window.WindowSize.TotalMinutes);
//                if (stats != null)
//                {
//                    var windowDurationSeconds = (stats.EndTime - stats.StartTime).TotalSeconds;
//                    var messagesPerSecond = windowDurationSeconds > 0 ? stats.MessageCount / windowDurationSeconds : 0;
//                    var bytesPerSecond = windowDurationSeconds > 0 ? stats.TotalBytes / windowDurationSeconds : 0;
                    
//                    _logger.LogInformation($"窗口大小: {window.WindowSize.TotalMinutes}分钟");
//                    _logger.LogInformation($"  消息处理速率: {messagesPerSecond:F2} msg/sec");
//                    _logger.LogInformation($"  数据处理速率: {bytesPerSecond:F2} bytes/sec");
//                    _logger.LogInformation($"  队列积压: {window.QueueSize:N0} 条消息");
                    
//                    // 性能警告
//                    if (window.QueueSize > 1000)
//                    {
//                        _logger.LogWarning($"⚠️  窗口 {window.WindowSize.TotalMinutes}分钟 队列积压过多: {window.QueueSize:N0}");
//                    }
                    
//                    if (messagesPerSecond > 1000)
//                    {
//                        _logger.LogInformation($"📈 窗口 {window.WindowSize.TotalMinutes}分钟 处理速率很高: {messagesPerSecond:F2} msg/sec");
//                    }
//                }
//            }
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, "监控窗口性能时出错");
//        }

//        _logger.LogInformation("========================");
//    }
//}