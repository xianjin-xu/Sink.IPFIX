using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text;
using System.Threading.Tasks;

namespace Sink.IPFIX.Services.TimeWindowEngine;

/// <summary>
/// 每一个步长的窗口缓存管理器
/// </summary>
public class TimeStepWindowCache : IDisposable
{
    /// <summary>
    /// 步长
    /// </summary>
    private TimeSpan _windowTimeSpanSize;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<DateTime, WindowDataMetrics> _windowsDataDic;
    private readonly ConcurrentQueue<MessageDataMetrics> _pendingMessages;
    private readonly SemaphoreSlim _cacheLock;
    private DateTime? _lastCleanupTime;

    private const ushort windowTimestampBufferMinutes = 2;      //设计窗口的BufferSize是为了防止消息时间戳乱序

    private string persistFileName;

    private Timer? _persistenceTimer;

    private const int persistenceIntervalSeconds = 60;

  private readonly CancellationTokenSource _cancellationTokenSource;

    public TimeStepWindowCache(ILogger<TimeStepWindowCache> logger)
    {
        _logger = logger;
        _windowsDataDic = new ConcurrentDictionary<DateTime, WindowDataMetrics>();
        _cancellationTokenSource = new CancellationTokenSource();
        _cacheLock = new SemaphoreSlim(1, 1);
    }

  public async Task ConfigAsync(TimeSpan windowStep, string persistPathFolder) {
        _windowTimeSpanSize = windowStep;
        this.persistFileName = Path.Combine(persistPathFolder, $"ipfix_windowcache_{_windowTimeSpanSize.TotalSeconds}.json");
        await LoadCacheDataAsync();

        _persistenceTimer = new Timer(PersistDataCallback, _cancellationTokenSource.Token,
            TimeSpan.FromSeconds(persistenceIntervalSeconds),
            TimeSpan.FromSeconds(persistenceIntervalSeconds));
  }


    /// <summary>
    /// 添加消息到缓存
    /// </summary>
    public async Task AddMessageAsync(MessageDataMetrics messageData, CancellationToken cancellationToken = default)
    {
        if (!_lastCleanupTime.HasValue) _lastCleanupTime = messageData.EventTime;
        var windowStart = GetWindowStart(messageData.EventTime);
        try
        {
            var windowData = _windowsDataDic.GetOrAdd(windowStart, _ => new WindowDataMetrics(windowStart, _windowTimeSpanSize));
            windowData.AddMessageDataMetrics(messageData);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Add message data metrics to time window exception: {ex.Message}");
        }

        // 如果超过窗口阈值，清理过期窗口, 则开始做持久化处理
        if (_lastCleanupTime.Value.AddMinutes(windowTimestampBufferMinutes) <= DateTime.Now)
        {
            List<WindowDataMetrics>? expireDataList = CleanupExpiredWindowData(cancellationToken);
            if (expireDataList != null)
            {
                // 调用持久化的委托方法，进行持久化处理
            }
            _lastCleanupTime = messageData.EventTime;
            await PersistCacheDataAsync(cancellationToken);
        }

    }

    /// <summary>
    /// 获取窗口开始时间
    /// </summary>
    private DateTime GetWindowStart(DateTime timestamp)
    {
        var totalMinutes = (long)timestamp.TimeOfDay.TotalMinutes;
        var windowMinutes = (totalMinutes / (long)_windowTimeSpanSize.TotalMinutes) * (long)_windowTimeSpanSize.TotalMinutes;
        return timestamp.Date.AddMinutes(windowMinutes);
    }

    /// <summary>
    /// 清理过期窗口
    /// </summary>
    private List<WindowDataMetrics>? CleanupExpiredWindowData(CancellationToken cancellationToken)
    {
        var cutoffTime = DateTime.Now - TimeSpan.FromMinutes(windowTimestampBufferMinutes); //窗口缓存过期的数据
        
        var expiredWindows = _windowsDataDic.Keys
            .Where(eventTime => eventTime < cutoffTime)
            .ToList();

        List<WindowDataMetrics>? rstList = default;

        if (expiredWindows != null && expiredWindows.Any()) {
            rstList = new List<WindowDataMetrics>();

            foreach (var expiredWindow in expiredWindows)
            {
                if (_windowsDataDic.TryRemove(expiredWindow, out WindowDataMetrics? windowData) && windowData != null)
                {
                    rstList.Add(windowData);
                }
            }
        }

        return rstList;
    }

    /// <summary>
    /// 获取统计数据
    /// </summary>
    public WindowStatistics GetStatistics(DateTime endTime)
    {
        var windowStart = GetWindowStart(endTime);
        
        if (!_windowsDataDic.TryGetValue(windowStart, out WindowDataMetrics? window))
        {
            return new WindowStatistics
            {
                WindowSize = _windowTimeSpanSize,
                StartTime = windowStart,
                EndTime = windowStart.Add(_windowTimeSpanSize),
                MessageCount = 0
            };
        }

        var stats = window.CalculateStatistics();
        stats.EndTime = endTime;
        return stats;
    }


    /// <summary>
    /// 获取活跃窗口信息
    /// </summary>
    public ActiveWindowInfo GetActiveWindowInfo()
    {
        var currentWindowStart = GetWindowStart(DateTime.UtcNow);
        var currentWindow = _windowsDataDic.TryGetValue(currentWindowStart, out var window) ? window : null;
        
        return new ActiveWindowInfo
        {
            WindowSize = _windowTimeSpanSize,
            CurrentWindowStart = currentWindowStart,
            CurrentWindowEnd = currentWindowStart.Add(_windowTimeSpanSize),
            MessageCount = currentWindow?.MessageCount ?? 0,
            QueueSize = _pendingMessages.Count
        };
    }

    /// <summary>
    /// 定时持久化回调
    /// </summary>
    private async void PersistDataCallback(object? state)
    {
        await PersistCacheDataAsync(state != null ? (CancellationToken)state : CancellationToken.None);
    }

    /// <summary>
    /// 持久化数据
    /// </summary>
    public async Task PersistCacheDataAsync(CancellationToken cancellationToken = default)
    {
        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            //序列化缓存当前步长的所有数据
            var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
            var jsonBody = JsonSerializer.Serialize(_windowsDataDic, jsonOptions);
            await File.WriteAllTextAsync(persistFileName, jsonBody, Encoding.UTF8, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in persisting cache data: {ErrorMessage}", ex.Message);
        }
        finally
        {
            _cacheLock.Release();
        }
    }

    public async Task LoadCacheDataAsync(CancellationToken cancellationToken = default)
    {
        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(persistFileName))
            {
                var jsonBody = await File.ReadAllTextAsync(persistFileName, Encoding.UTF8, cancellationToken);
                var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
                var windowsData = JsonSerializer.Deserialize<Dictionary<DateTime, WindowDataMetrics>>(jsonBody, jsonOptions);
                if (windowsData != null)
                {
                    foreach (var window in windowsData)
                    {
                        _windowsDataDic.AddOrUpdate(window.Key, window.Value, (key, existing) => window.Value);
                    }
                }
            }
        }
        finally
        {
            _cacheLock.Release();
        }
    }

    /// <summary>
    /// 获取待处理的消息（用于上级窗口聚合）
    /// </summary>
    public List<MessageDataMetrics> GetPendingMessages()
    {
        var messages = new List<MessageDataMetrics>();
        while (_pendingMessages.TryDequeue(out var message))
        {
            messages.Add(message);
        }
        return messages;
    }

    /// <summary>
    /// 打印展示窗口中的数据情况
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public string PresentWindowCaches()
    {
        return $"[IPFIX] window cache presented. windowSize: {_windowTimeSpanSize} [{string.Join(", ", _windowsDataDic.Select(window => $"StartTime: {window.Key}, DataCount: {window.Value.MessageCount}"))}]";
  }

    public void Dispose()
    {
        _cancellationTokenSource.Cancel();
        _persistenceTimer?.Dispose();
        PersistCacheDataAsync().Wait(TimeSpan.FromSeconds(10));
        _cancellationTokenSource.Dispose();
        _cacheLock.Dispose();
    }
}

