using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Sink.IPFIX.Models;
using Sink.IPFIX.Receiver.Config;

using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Tasks;

namespace Sink.IPFIX.Services.TimeWindowEngine;

/// <summary>
/// 时间窗口计算引擎基础实现
/// </summary>
public class TimeWindowCalculateEngine : IDisposable
{
    private readonly ILogger<TimeWindowCalculateEngine> _logger;
    private readonly TimeWindowConfiguration _config;
    private readonly ConcurrentDictionary<TimeSpan, TimeStepWindowCache> _windowCaches;
    private readonly SemaphoreSlim _presentWindowSemaphore;
    private readonly Timer? _persistenceTimer;
    private readonly CancellationTokenSource _cancellationTokenSource;
    private readonly ServiceProvider serviceProvider;

    public TimeWindowCalculateEngine(
        ILogger<TimeWindowCalculateEngine> logger,
        ServiceProvider serviceProvider,
        IOptions<TimeWindowConfiguration> config)
    {
        _logger = logger;
        this.serviceProvider = serviceProvider;
        _config = config.Value;
        _cancellationTokenSource = new CancellationTokenSource();
        _presentWindowSemaphore = new SemaphoreSlim(1, 1);

        // 初始化窗口缓存
        _windowCaches = new ConcurrentDictionary<TimeSpan, TimeStepWindowCache>();

        if (_config.Enabled)
        {
            // 启动后台持久化任务
            _persistenceTimer = new Timer(
                async _ => await PresentAllWindowCachesAsync(_cancellationTokenSource.Token),
                null,
                TimeSpan.FromSeconds(_config.PersistenceIntervalSeconds),
                TimeSpan.FromSeconds(_config.PersistenceIntervalSeconds));
        }

        _ = InitializeWindowCaches();
        
        _logger.LogInformation($"Time Window Engine initialized with steps: [{string.Join(", ", _config.WindowSteps)}] minutes");
    }

    /// <summary>
    /// 初始化窗口缓存
    /// </summary>
    private async Task InitializeWindowCaches()
    {
        foreach (var stepMinutes in _config.WindowSteps)
        {
            var windowSize = TimeSpan.FromMinutes(stepMinutes);
            var timeWindowCache = serviceProvider.GetService<TimeStepWindowCache>();
            await timeWindowCache!.ConfigAsync(windowSize, _config.RawMessageSavePath);
            _windowCaches.TryAdd(windowSize, timeWindowCache);
        }
    }

    /// <summary>
    /// 处理IPFIX消息
    /// </summary>
    public async Task CalculateMessageAsync(MessageEntry messageEntry, CancellationToken cancellationToken = default)
    {
        if (!_config.Enabled)
            return;

        var processStartTime = DateTime.UtcNow;

        try
        {
            // 生成指标数据
            var windowDataMatrics = GeneralWindowMessageDataMetrics(messageEntry);

            // 处理各个时间窗口
            var processingTasks = _windowCaches.Values.Select(cache => 
                cache.AddMessageAsync(windowDataMatrics, cancellationToken));

            await Task.WhenAll(processingTasks);

            var processingTime = DateTime.UtcNow - processStartTime;
            if (processingTime.TotalMilliseconds > 100) // 记录处理时间超过100ms的消息
            {
                _logger.LogWarning($"Slow processing: message {messageEntry.SeqNumber} took {processingTime.TotalMilliseconds:F2}ms");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Error processing message {messageEntry.SeqNumber}");
        }
    }

    /// <summary>
    /// 创建窗口消息数据
    /// </summary>
    private MessageDataMetrics GeneralWindowMessageDataMetrics(MessageEntry messageEntry)
    {
        var windowDataMetrics = new MessageDataMetrics
        {
            EventTime = DateTime.Now,
            DataTime =messageEntry.ExportTime,
            MsgBytesLen = messageEntry.Header.Length,
        };

        // 提取业务指标
        windowDataMetrics.DataMetrics = ExtractToDataMetrics(messageEntry);

        // 提取自定义指标


        return windowDataMetrics;
    }

    /// <summary>
    /// 提取消息指标
    /// </summary>
    private Dictionary<CalcMetricsKey,CalcMetricsItem> ExtractToDataMetrics(MessageEntry messageEntry)
    {
        var timestamp = messageEntry.ExportTime;

        // 按目标IP、端口、协议分组聚合
        var aggregatedMetrics = messageEntry.DataRecords
            .Where(record => !string.IsNullOrEmpty(record.GetValue<string>(IPFIXConstants.DustIpAddrFieldId)))
            .GroupBy(record => 
            {
                var dustIpAddr = record.GetValue<string>(IPFIXConstants.DustIpAddrFieldId, "")!;
                var dustPort = record.GetValue<ushort>(IPFIXConstants.DustPortFieldId, 0);
                var protoId = record.GetValue<ushort>(IPFIXConstants.ProtocolFieldId, 0);
                var flowDirect = record.GetValue<ushort>(IPFIXConstants.FlowDirectionFieldId, 0);
                return new CalcMetricsKey(dustIpAddr, dustPort, protoId, flowDirect);
            })
            .ToDictionary(k => k.Key ,g => new CalcMetricsItem
            {
                BytesLength = g.Select(x => x.GetValue<long>(IPFIXConstants.OctetDeltaCountFieldId, 0)).Sum(),
                PacketCount = g.Select(x => x.GetValue<long>(IPFIXConstants.PacketDeltaCountFieldId, 0)).Sum(),
                FlowSpendMS = g.Select(x => x.GetValue<long>(IPFIXConstants.FlowEndSysUpTimeFieldId)- x.GetValue<long>(IPFIXConstants.FlowStartSysUpTimeFieldId)).Sum(),
                MessageCount = g.Count()
            });

        return aggregatedMetrics;
    }

    private void ExtractToCustomMetrics(MessageEntry messageEntry) {
        //// 将聚合结果存储到窗口数据的指标中
        //windowData.ExtractedMetrics["AggregatedMetrics"] = aggregatedMetrics;

        //// 计算总体指标
        //var totalBytes = aggregatedMetrics.Sum(m => m.BytesLength);
        //var totalPackets = aggregatedMetrics.Sum(m => m.PacketCount);
        //var totalFlows = (ulong)aggregatedMetrics.Count;
        //var totalMessages = aggregatedMetrics.Sum(m => m.MessageCount);

        //windowData.ExtractedMetrics["TotalBytes"] = totalBytes;
        //windowData.ExtractedMetrics["TotalPackets"] = totalPackets;
        //windowData.ExtractedMetrics["TotalFlows"] = totalFlows;
        //windowData.ExtractedMetrics["TotalMessages"] = totalMessages;
        //windowData.ExtractedMetrics["AverageBytesPerFlow"] = totalFlows > 0 ? totalBytes / totalFlows : 0;
        //windowData.ExtractedMetrics["AveragePacketsPerFlow"] = totalFlows > 0 ? totalPackets / totalFlows : 0;

        //// 收集源IP和目标IP信息
        //var sourceIPs = messageEntry.DataRecords
        //    .Where(r => !string.IsNullOrEmpty(r.GetValue<string>(IPFIXConstants.SourceIpAddrFieldId)))
        //    .Select(r => r.GetValue<string>(IPFIXConstants.SourceIpAddrFieldId)!)
        //    .Distinct()
        //    .ToList();

        //var destIPs = messageEntry.DataRecords
        //    .Where(r => !string.IsNullOrEmpty(r.GetValue<string>(IPFIXConstants.DustIpAddrFieldId)))
        //    .Select(r => r.GetValue<string>(IPFIXConstants.DustIpAddrFieldId)!)
        //    .Distinct()
        //    .ToList();

        //windowData.ExtractedMetrics["SourceIPs"] = sourceIPs;
        //windowData.ExtractedMetrics["DestinationIPs"] = destIPs;
        //windowData.ExtractedMetrics["UniqueSourceCount"] = (ulong)sourceIPs.Count;
        //windowData.ExtractedMetrics["UniqueDestinationCount"] = (ulong)destIPs.Count;

        //// 计算流持续时间
        //var flowDurations = new List<long>();
        //foreach (var record in messageEntry.DataRecords)
        //{
        //    var startTime = record.GetValue<long>(IPFIXConstants.FlowStartSysUpTimeFieldId, 0);
        //    var endTime = record.GetValue<long>(IPFIXConstants.FlowEndSysUpTimeFieldId, 0);

        //    if (startTime > 0 && endTime > startTime)
        //    {
        //        flowDurations.Add(endTime - startTime);
        //    }
        //}

        //if (flowDurations.Any())
        //{
        //    windowData.ExtractedMetrics["FlowDurations"] = flowDurations;
        //    windowData.ExtractedMetrics["AverageFlowDuration"] = (ulong)flowDurations.Average();
        //    windowData.ExtractedMetrics["MinFlowDuration"] = (ulong)flowDurations.Min();
        //    windowData.ExtractedMetrics["MaxFlowDuration"] = (ulong)flowDurations.Max();
        //}
    }

    /// <summary>
    /// 获取窗口统计数据
    /// </summary>
    public WindowStatistics? GetWindowStatistics(TimeSpan windowSize, DateTime? endTime = null)
    {
        var actualEndTime = endTime ?? DateTime.UtcNow;
        
        if (_windowCaches.TryGetValue(windowSize, out var cache))
        {
            return cache.GetStatistics(actualEndTime);
        }
        
        return null;
    }

    /// <summary>
    /// 获取所有活跃窗口
    /// </summary>
    public IEnumerable<ActiveWindowInfo> GetActiveWindows()
    {
        return _windowCaches.Values.Select(cache => cache.GetActiveWindowInfo());
    }

  /// <summary>
  /// 定时打印展示窗口中的数据情况
  /// </summary>
  private async Task PresentAllWindowCachesAsync(CancellationToken cancellationToken)
    {
        if (!await _presentWindowSemaphore.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken))
            return;

        try
        {
            foreach (var cache in _windowCaches)
            {
                var logContent = cache.Value.PresentWindowCaches();
                _logger.LogInformation(logContent);
            }
        }
        finally
        {
            _presentWindowSemaphore.Release();
        }
    }

    public void Dispose()
    {
        _cancellationTokenSource.Cancel();
        _persistenceTimer?.Dispose();
        _presentWindowSemaphore.Dispose();
        _cancellationTokenSource.Dispose();
    }
}