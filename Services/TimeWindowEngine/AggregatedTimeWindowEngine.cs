//using Microsoft.Extensions.Logging;
//using Microsoft.Extensions.Options;
//using Sink.IPFIX.Models;

//using System.Collections.Concurrent;

//namespace Sink.IPFIX.Services.TimeWindowEngine;

///// <summary>
///// 聚合时间窗口引擎 - 装饰器模式实现
///// 在基础时间窗口引擎之上提供多级聚合功能
///// </summary>
//public class AggregatedTimeWindowEngine : ITimeWindowEngine, IDisposable
//{
//    private readonly ITimeWindowEngine _baseEngine;
//    private readonly ILogger<AggregatedTimeWindowEngine> _logger;
//    private readonly TimeWindowConfiguration _config;
//    private readonly Timer? _aggregationTimer;
//    private readonly CancellationTokenSource _cancellationTokenSource;
//    private readonly ConcurrentDictionary<TimeSpan, List<WindowStatistics>> _aggregatedData;
//    private readonly SemaphoreSlim _aggregationLock;

//    public AggregatedTimeWindowEngine(
//        ITimeWindowEngine baseEngine,
//        ILogger<AggregatedTimeWindowEngine> logger,
//        IOptions<TimeWindowConfiguration> config)
//    {
//        _baseEngine = baseEngine;
//        _logger = logger;
//        _config = config.Value;
//        _cancellationTokenSource = new CancellationTokenSource();
//        this._aggregationLock = new SemaphoreSlim(1, 1);
//        _aggregatedData = new ConcurrentDictionary<TimeSpan, List<WindowStatistics>>();

//        // 初始化聚合数据缓存
//        InitializeAggregatedData();

//        // 启动聚合定时器
//        var aggregationInterval = TimeSpan.FromMinutes(Math.Max(_config.BaseWindowSizeMinutes, 1));
//        _aggregationTimer = new Timer(PerformAggregation, null, aggregationInterval, aggregationInterval);

//        _logger.LogInformation("Aggregated Time Window Engine initialized with multi-level aggregation");
//    }

//    /// <summary>
//    /// 初始化聚合数据缓存
//    /// </summary>
//    private void InitializeAggregatedData()
//    {
//        foreach (var stepMinutes in _config.WindowSteps)
//        {
//            if (stepMinutes > _config.BaseWindowSizeMinutes) // 只处理大于基础窗口的步长
//            {
//                var windowSize = TimeSpan.FromMinutes(stepMinutes);
//                _aggregatedData.TryAdd(windowSize, new List<WindowStatistics>());
//            }
//        }
//    }

//    /// <summary>
//    /// 处理消息 - 委托给基础引擎
//    /// </summary>
//    public async Task CalculateMessageAsync(MessageEntry messageEntry, CancellationToken cancellationToken = default)
//    {
//        await _baseEngine.CalculateMessageAsync(messageEntry, cancellationToken);
//    }

//    /// <summary>
//    /// 获取窗口统计数据 - 优先返回聚合数据
//    /// </summary>
//    public WindowStatistics? GetWindowStatistics(TimeSpan windowSize, DateTime? endTime = null)
//    {
//        var actualEndTime = endTime ?? DateTime.UtcNow;

//        // 如果是基础窗口，直接返回基础引擎的数据
//        if (windowSize == TimeSpan.FromMinutes(_config.BaseWindowSizeMinutes))
//        {
//            return _baseEngine.GetWindowStatistics(windowSize, actualEndTime);
//        }

//        // 尝试返回聚合数据
//        if (_aggregatedData.TryGetValue(windowSize, out var aggregatedList))
//        {
//            var targetWindow = aggregatedList.FirstOrDefault(w => 
//                w.StartTime <= actualEndTime && w.EndTime > actualEndTime);
            
//            if (targetWindow != null)
//            {
//                return targetWindow;
//            }
//        }

//        // 如果没有聚合数据，返回基础引擎计算的数据
//        return _baseEngine.GetWindowStatistics(windowSize, actualEndTime);
//    }

//    /// <summary>
//    /// 获取所有活跃窗口
//    /// </summary>
//    public IEnumerable<ActiveWindowInfo> GetActiveWindows()
//    {
//        var baseWindows = _baseEngine.GetActiveWindows().ToList();
        
//        // 添加聚合窗口信息
//        foreach (var kvp in _aggregatedData)
//        {
//            var windowSize = kvp.Key;
//            var aggregatedList = kvp.Value;
            
//            if (aggregatedList.Any())
//            {
//                var latestWindow = aggregatedList.OrderByDescending(w => w.StartTime).First();
                
//                baseWindows.Add(new ActiveWindowInfo
//                {
//                    WindowSize = windowSize,
//                    CurrentWindowStart = latestWindow.StartTime,
//                    CurrentWindowEnd = latestWindow.EndTime,
//                    MessageCount = latestWindow.MessageCount,
//                    QueueSize = 0 // 聚合窗口没有队列
//                });
//            }
//        }

//        return baseWindows;
//    }

//    /// <summary>
//    /// 执行聚合计算
//    /// </summary>
//    private async void PerformAggregation(object? state)
//    {
//        if (_cancellationTokenSource.Token.IsCancellationRequested)
//            return;

//        try
//        {
//            await _aggregationLock.WaitAsync(_cancellationTokenSource.Token);
//            await PerformMultiLevelAggregationAsync(_cancellationTokenSource.Token);
//        }
//        catch (OperationCanceledException)
//        {
//            _logger.LogInformation("Aggregation cancelled");
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, "Error during aggregation");
//        }
//        finally
//        {
//            _aggregationLock.Release();
//        }
//    }

//    /// <summary>
//    /// 执行多级聚合
//    /// </summary>
//    private async Task PerformMultiLevelAggregationAsync(CancellationToken cancellationToken)
//    {
//        var currentTime = DateTime.UtcNow;
//        var baseWindowSize = TimeSpan.FromMinutes(_config.BaseWindowSizeMinutes);

//        foreach (var targetStepMinutes in _config.WindowSteps)
//        {
//            if (targetStepMinutes <= _config.BaseWindowSizeMinutes)
//                continue;

//            var targetWindowSize = TimeSpan.FromMinutes(targetStepMinutes);
//            var baseWindowsCount = (int)(targetStepMinutes / _config.BaseWindowSizeMinutes);

//            // 计算当前目标窗口的开始时间
//            var targetWindowStart = GetWindowStart(currentTime, targetWindowSize);
            
//            // 获取需要聚合的基础窗口
//            var baseWindows = new List<WindowStatistics>();
//            for (int i = 0; i < baseWindowsCount; i++)
//            {
//                var baseWindowTime = targetWindowStart.Add(TimeSpan.FromMinutes(i * _config.BaseWindowSizeMinutes));
//                var baseWindowStats = _baseEngine.GetWindowStatistics(baseWindowSize, baseWindowTime.Add(baseWindowSize));
                
//                if (baseWindowStats != null)
//                {
//                    baseWindows.Add(baseWindowStats);
//                }
//            }

//            if (baseWindows.Any())
//            {
//                // 执行聚合计算
//                var aggregatedStats = AggregateWindows(baseWindows, targetWindowSize, targetWindowStart);
                
//                // 保存聚合结果
//                await SaveAggregatedStatisticsAsync(targetWindowSize, aggregatedStats, cancellationToken);
                
//                _logger.LogDebug($"Aggregated {baseWindows.Count} base windows into {targetStepMinutes}-minute window");
//            }
//        }
//    }

//    /// <summary>
//    /// 聚合多个窗口统计数据
//    /// </summary>
//    private WindowStatistics AggregateWindows(List<WindowStatistics> windows, TimeSpan targetWindowSize, DateTime targetWindowStart)
//    {
//        var aggregatedStats = new WindowStatistics
//        {
//            WindowSize = targetWindowSize,
//            StartTime = targetWindowStart,
//            EndTime = targetWindowStart.Add(targetWindowSize),
//            MessageCount = windows.Sum(w => w.MessageCount),
//            TotalBytes = windows.Sum(w => w.TotalBytes),
//            ProcessingTime = TimeSpan.FromTicks(windows.Sum(w => w.ProcessingTime.Ticks)),
//            SourceIPs = windows.SelectMany(w => w.SourceIPs).Distinct().ToList(),
//            DestinationIPs = windows.SelectMany(w => w.DestinationIPs).Distinct().ToList()
//        };

//        // 聚合指标
//        foreach (var aggConfig in _config.AggregationFunctions)
//        {
//            var fieldName = aggConfig.Key;
//            var function = aggConfig.Value.ToLowerInvariant();

//            var values = windows
//                .Where(w => w.Metrics.ContainsKey(fieldName))
//                .Select(w => w.Metrics[fieldName])
//                .Where(v => v != null && IsNumeric(v))
//                .ToList();

//            if (values.Any())
//            {
//                var numericValues = values.Select(v => Convert.ToDouble(v)).ToList();
//                aggregatedStats.Metrics[fieldName] = function switch
//                {
//                    "sum" => numericValues.Sum(),
//                    "average" or "avg" => numericValues.Average(),
//                    "min" => numericValues.Min(),
//                    "max" => numericValues.Max(),
//                    "count" => numericValues.Count,
//                    "distinctcount" => numericValues.Distinct().Count(),
//                    _ => numericValues.Sum() // 默认求和
//                };
//            }
//        }

//        return aggregatedStats;
//    }

//    /// <summary>
//    /// 检查值是否为数字
//    /// </summary>
//    private static bool IsNumeric(object value)
//    {
//        return value is sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal;
//    }

//    /// <summary>
//    /// 获取窗口开始时间
//    /// </summary>
//    private DateTime GetWindowStart(DateTime timestamp, TimeSpan windowSize)
//    {
//        var totalMinutes = (long)timestamp.TimeOfDay.TotalMinutes;
//        var windowMinutes = (totalMinutes / (long)windowSize.TotalMinutes) * (long)windowSize.TotalMinutes;
//        return timestamp.Date.AddMinutes(windowMinutes);
//    }

//    /// <summary>
//    /// 保存聚合统计数据
//    /// </summary>
//    private async Task SaveAggregatedStatisticsAsync(TimeSpan windowSize, WindowStatistics stats, CancellationToken cancellationToken)
//    {
//        if (!_aggregatedData.TryGetValue(windowSize, out var aggregatedList))
//        {
//            aggregatedList = new List<WindowStatistics>();
//            _aggregatedData.TryAdd(windowSize, aggregatedList);
//        }

//        // 添加到列表并保持最近24小时的数据
//        aggregatedList.Add(stats);
//        var cutoffTime = DateTime.UtcNow - TimeSpan.FromHours(24);
//        aggregatedList.RemoveAll(w => w.StartTime < cutoffTime);

//        // 异步持久化
//        _ = Task.Run(async () =>
//        {
//            try
//            {
//                await PersistAggregatedDataAsync(windowSize, stats, cancellationToken);
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, $"Failed to persist aggregated data for {windowSize.TotalMinutes} minute window");
//            }
//        }, cancellationToken);
//    }

//    /// <summary>
//    /// 持久化聚合数据
//    /// </summary>
//    private async Task PersistAggregatedDataAsync(TimeSpan windowSize, WindowStatistics stats, CancellationToken cancellationToken)
//    {
//        var fileName = $"aggregated_{(int)windowSize.TotalMinutes}min_{stats.StartTime:yyyyMMdd_HHmmss}.json";
//        var filePath = Path.Combine("data/aggregated_windows", fileName);
        
//        Directory.CreateDirectory(Path.GetDirectoryName(filePath) ?? "data");
        
//        var jsonOptions = new System.Text.Json.JsonSerializerOptions { WriteIndented = true };
//        var json = System.Text.Json.JsonSerializer.Serialize(stats, jsonOptions);
        
//        await File.WriteAllTextAsync(filePath, json, cancellationToken);
//    }

//    public void Dispose()
//    {
//        _cancellationTokenSource.Cancel();
//        _aggregationTimer?.Dispose();
//        _aggregationLock.Dispose();
//        _cancellationTokenSource.Dispose();
        
//        if (_baseEngine is IDisposable disposableBase)
//        {
//            disposableBase.Dispose();
//        }
//    }
//}