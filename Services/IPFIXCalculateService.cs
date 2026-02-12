using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Sink.IPFIX.Config;
using Sink.IPFIX.Models;
using Sink.IPFIX.Services.TimeWindowEngine;

using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Sink.IPFIX.Services;

/// <summary>
/// IPFIX接收服务，负责处理解析后的IPFIX消息并将其投递到Channel中，并进行时间窗口计算
/// </summary>
public class IPFIXCalculateService
{
    private readonly ILogger<IPFIXCalculateService> _logger;
    private readonly Channel<MessageEntry> _channel;
    private readonly TimeWindowCalculateEngine _timeWindowEngine;
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _processingTask;

    public IPFIXCalculateService(
        ILogger<IPFIXCalculateService> logger,
        IPFIXConfigurations ipfixConfig,
        TimeWindowCalculateEngine timeWindowEngine
        )
    {
        _logger = logger;
        _timeWindowEngine = timeWindowEngine;
        
        // 创建有界 Channel 用于消息处理
        var capacity = ipfixConfig.ReceiveChannelCapacity > 0 
            ? ipfixConfig.ReceiveChannelCapacity 
            : int.MaxValue;
        var options = new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false,
            SingleWriter = false
        };
        _channel = Channel.CreateBounded<MessageEntry>(options);
    }

    /// <summary>
    /// 将解析后的IPFIX消息添加到处理队列中
    /// </summary>
    /// <param name="messageEntry">IPFIX消息条目</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task WriteEntryAsync(MessageEntry messageEntry, CancellationToken cancellationToken = default)
    {
        await _channel.Writer.WriteAsync(messageEntry, cancellationToken);
    }

    /// <summary>
    /// 启动后台处理任务
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _processingTask = Task.Run( async () => {
            await ProcessMessagesAsync(_cancellationTokenSource.Token);
        });
        _logger.LogInformation("IPFIX Calculate Service started ...");
        return Task.CompletedTask;
    }

    /// <summary>
    /// 停止后台处理任务
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Stopping IPFIX Calculate Service...");
        
        // 完成写入器，不再接受新消息
        _channel.Writer.Complete();
        
        if (_cancellationTokenSource != null)
        {
            _cancellationTokenSource.Cancel();
            
            if (_processingTask != null)
            {
                try
                {
                    await Task.WhenAny(_processingTask, Task.Delay(TimeSpan.FromSeconds(5), cancellationToken));
                    if (!_processingTask.IsCompleted)
                    {
                        _logger.LogWarning("IPFIX Calculate Service stop timed out.");
                    }
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning("IPFIX Calculate Service stop cancelled.");
                }
            }
            
            _cancellationTokenSource.Dispose();
        }
        
        _logger.LogInformation("IPFIX Calculate Service stopped.");
    }

    /// <summary>
    /// 后台处理消息的方法
    /// </summary>
    /// <returns></returns>
    private async Task ProcessMessagesAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("IPFIX Calculate Service message processing started.");
        
        try
        {
            while (!cancellationToken.IsCancellationRequested && await _channel.Reader.WaitToReadAsync(cancellationToken))
            {
                if (_channel.Reader.TryRead(out MessageEntry? messageEntry))
                {
                    try
                    {
                        await HandleMessageAsync(messageEntry, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, $"handling IPFIX msg-{messageEntry.SeqNumber} Exception: {ex.Message}");
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("IPFIX Calculate Service message processing cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in IPFIX Calculate Service message processing.");
        }
    }

    /// <summary>
    /// 处理单个IPFIX消息
    /// </summary>
    /// <param name="messageEntry">IPFIX消息条目</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    private async Task HandleMessageAsync(MessageEntry messageEntry, CancellationToken cancellationToken)
    {
        try
        {
            // 保存原始消息
            //if (_config.SaveRawMessages)
            //{
            //    await SaveRawMessageAsync(windowData, cancellationToken);
            //}

            // 将消息投递到时间窗口引擎进行计算
            await _timeWindowEngine.CalculateMessageAsync(messageEntry, cancellationToken);

            // 定期输出统计信息（每100条消息或每分钟）
            if (messageEntry.SeqNumber % 100 == 0 || 
                (DateTime.UtcNow.Second == 0 && messageEntry.SeqNumber % 10 == 0))
            {
                await LogWindowStatisticsAsync(cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Error processing IPFIX message {messageEntry.SeqNumber} in time window engine");
        }

        // 保持原有的最小延迟
        await Task.Delay(1, cancellationToken);
    }

    /// <summary>
    /// 记录窗口统计信息
    /// </summary>
    private async Task LogWindowStatisticsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var activeWindows = _timeWindowEngine.GetActiveWindows().ToList();
            
            if (activeWindows.Any())
            {
                _logger.LogInformation("=== Time Window Statistics ===");
                
                foreach (var window in activeWindows)
                {
                    var stats = _timeWindowEngine.GetWindowStatistics(window.WindowSize);
                    if (stats != null)
                    {
                        _logger.LogInformation(
                            $"Window: {window.WindowSize.TotalMinutes}min, " +
                            $"Messages: {stats.MessageCount:N0}, " +
                            "Bytes: {TotalBytes:N0}, ",
                            stats.MessageCount,
                            stats.TotalBytes);
                    }
                }
                
                _logger.LogInformation("==============================");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error logging window statistics");
        }
    }

    /// <summary>
    /// 获取指定窗口的统计数据（公共接口）
    /// </summary>
    /// <param name="windowSizeMinutes">窗口大小（分钟）</param>
    /// <param name="endTime">结束时间</param>
    /// <returns>窗口统计数据</returns>
    public WindowStatistics? GetWindowStatistics(int windowSizeMinutes, DateTime? endTime = null)
    {
        return _timeWindowEngine.GetWindowStatistics(TimeSpan.FromMinutes(windowSizeMinutes), endTime);
    }

    /// <summary>
    /// 获取所有活跃窗口信息
    /// </summary>
    /// <returns>活跃窗口列表</returns>
    public IEnumerable<ActiveWindowInfo> GetActiveWindows()
    {
        return _timeWindowEngine.GetActiveWindows();
    }
}