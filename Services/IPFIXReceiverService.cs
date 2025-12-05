using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sink.IPFIX.Models;

using System.Collections.Concurrent;

namespace Sink.IPFIX.Services;

/// <summary>
/// IPFIX接收服务，负责处理解析后的IPFIX消息并将其投递到Channel中
/// </summary>
public class IPFIXReceiverService : IHostedService
{
    private readonly ILogger<IPFIXReceiverService> _logger;
    private readonly ConcurrentQueue<IPFIXMessageEntry> _messageQueue = new();
    private readonly SemaphoreSlim _semaphore = new(0);
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _processingTask;

    public IPFIXReceiverService(ILogger<IPFIXReceiverService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// 将解析后的IPFIX消息添加到处理队列中
    /// </summary>
    /// <param name="messageEntry">IPFIX消息条目</param>
    public void EnqueueMessage(IPFIXMessageEntry messageEntry)
    {
        _messageQueue.Enqueue(messageEntry);
        _semaphore.Release();
        _logger.LogDebug("Enqueued IPFIX message from {RemoteEndPoint}, queue size: {QueueSize}", 
            messageEntry.RemoteEndPoint, _messageQueue.Count);
    }

    /// <summary>
    /// 启动后台处理任务
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _processingTask = Task.Run(ProcessMessagesAsync, _cancellationTokenSource.Token);
        _logger.LogInformation("IPFIX Receiver Service started.");
        return Task.CompletedTask;
    }

    /// <summary>
    /// 停止后台处理任务
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Stopping IPFIX Receiver Service...");
        
        if (_cancellationTokenSource != null)
        {
            _cancellationTokenSource.Cancel();
            
            if (_processingTask != null)
            {
                try
                {
                    await _processingTask.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning("IPFIX Receiver Service stop timed out.");
                }
            }
            
            _cancellationTokenSource.Dispose();
        }
        
        _logger.LogInformation("IPFIX Receiver Service stopped.");
    }

    /// <summary>
    /// 后台处理消息的方法
    /// </summary>
    /// <returns></returns>
    private async Task ProcessMessagesAsync()
    {
        _logger.LogInformation("IPFIX Receiver Service message processing started.");
        
        try
        {
            while (!_cancellationTokenSource!.Token.IsCancellationRequested)
            {
                // 等待有消息到达
                await _semaphore.WaitAsync(_cancellationTokenSource.Token);
                
                // 处理队列中的所有消息
                while (_messageQueue.TryDequeue(out var messageEntry))
                {
                    try
                    {
                        await HandleMessageAsync(messageEntry, _cancellationTokenSource.Token);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error handling IPFIX message from {RemoteEndPoint}", messageEntry.RemoteEndPoint);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("IPFIX Receiver Service message processing cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in IPFIX Receiver Service message processing.");
        }
        finally
        {
            _logger.LogInformation("IPFIX Receiver Service message processing finished.");
        }
    }

    /// <summary>
    /// 处理单个IPFIX消息
    /// </summary>
    /// <param name="messageEntry">IPFIX消息条目</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    private async Task HandleMessageAsync(IPFIXMessageEntry messageEntry, CancellationToken cancellationToken)
    {
        //// 这里可以添加具体的业务逻辑处理
        //_logger.LogInformation("Processing IPFIX message v{Version} from {RemoteEndPoint} with {DataRecordCount} data records",
        //    messageEntry.Version, messageEntry.RemoteEndPoint, messageEntry.DataRecords.Count);

        //// 示例：打印一些关键信息
        //foreach (var record in messageEntry.DataRecords)
        //{
        //    var values = string.Join(", ", record.FieldValues.Select(kv => $"{kv.Key}={kv.Value}"));
        //    _logger.LogDebug("Data Record (Template {TemplateId}): {Values}", record.TemplateId, values);
        //}

        // 模拟异步处理
        await Task.Delay(1, cancellationToken);
    }
}