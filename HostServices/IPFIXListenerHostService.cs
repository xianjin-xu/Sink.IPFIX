using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Sink.IPFIX.Config;
using Sink.IPFIX.Models;
using Sink.IPFIX.Services;

using System.Net.Sockets;

namespace Sink.IPFIX.Receiver;

public class IPFIXListenerHostService : BackgroundService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<IPFIXListenerHostService> _logger;
    private UdpClient? UdpClient;
    private int trapUDPPort = 4739; // IPFIX默认端口
    private readonly BytesDecoderService _decoderService;
    private readonly IPFIXReceiverService _receiverService;

    public IPFIXListenerHostService(
        IConfiguration configuration,
        ILogger<IPFIXListenerHostService> logger,
        BytesDecoderService bytesDecoderService)
        : base()
    {
        _configuration = configuration;
        _logger = logger;
        _decoderService = bytesDecoderService;
        //_receiverService = services.GetService(typeof(IPFIXReceiverService)) as IPFIXReceiverService 
        //    ?? throw new InvalidOperationException("IPFIXReceiverService not registered");
    }

    private async Task StartListening(CancellationToken token)
    {
        try
        {
            var ipfixConfig = _configuration.GetSection("IPFIX").Get<IPFIXConfigurations>()!;
            trapUDPPort = ipfixConfig.listenUDPPort;
            
            // 设置较大的接收缓冲区以处理大型IPFIX消息
            UdpClient = new UdpClient(trapUDPPort);
            UdpClient.Client.ReceiveBufferSize = ipfixConfig.receiveBufferSize; // 默认1MB缓冲区

            _logger.LogInformation("Started Listening for flow messages at UDP port: {Port} with buffer size: {BufferSize} bytes ...", 
                trapUDPPort, UdpClient.Client.ReceiveBufferSize);

            while (!token.IsCancellationRequested)
            {
                try
                {
                    // 接收UDP消息
                    UdpReceiveResult receiveResult = await UdpClient.ReceiveAsync(token);

                    // 记录接收到的消息信息
                    _logger.LogInformation("[IPFIX] Received message from {RemoteEndPoint} with length: {Length} bytes", receiveResult.RemoteEndPoint, receiveResult.Buffer.Length);
                    
                    // 使用字节流解码器解析消息
                    IPFIXMessageEntry? messageEntry = _decoderService.OnPacket(receiveResult.Buffer, receiveResult.RemoteEndPoint);
                    
                    // 如果解析成功，将消息投递到接收服务
                    if (messageEntry != null && !messageEntry.IsTemplateMessage())
                    {
                        _logger.LogInformation($"[IPFIX] Decoded {messageEntry.ToLogString()}");
                        //_receiverService.EnqueueMessage(messageEntry);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error receiving or processing flow UDP message: {Message}", ex.Message);
                }
            }
        }
        finally
        {
            UdpClient?.Close();
            UdpClient?.Dispose();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation("Started Listening for flow messages at UDP port: {Port} ...", trapUDPPort);
            await StartListening(stoppingToken);
        }
        catch (TaskCanceledException e)
        {
            UdpClient?.Close();
            UdpClient?.Dispose();
            _logger.LogError(e, "Listening for flow messages UDP task cancelled.");
        }
        catch (Exception e)
        {
            UdpClient?.Close();
            UdpClient?.Dispose();
            _logger.LogError(e, "Error in flow receiver service: {Message}", e.Message);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Flow Receiver Host Service is stopping.");
        UdpClient?.Close();
        UdpClient?.Dispose();
        await base.StopAsync(cancellationToken);
    }
}