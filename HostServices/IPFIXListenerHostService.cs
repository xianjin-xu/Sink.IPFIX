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
    private readonly TemplateSchemaService templateSchemaService;

    public IPFIXListenerHostService(
        IConfiguration configuration,
        ILogger<IPFIXListenerHostService> logger,
        BytesDecoderService bytesDecoderService,
        TemplateSchemaService templateSchemaService)
        : base()
    {
        _configuration = configuration;
        _logger = logger;
        _decoderService = bytesDecoderService;
        this.templateSchemaService = templateSchemaService;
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

            _logger.LogInformation($"Started Listening for flow messages at UDP port: {trapUDPPort} with buffer size: {UdpClient.Client.ReceiveBufferSize} bytes ...");

            var lastTPLId = 0;
            uint lastDomainId = 0;
            var counter = 0;

            while (!token.IsCancellationRequested)
            {
                try
                {
                    // 接收UDP消息
                    UdpReceiveResult receiveResult = await UdpClient.ReceiveAsync(token);
                    
                    // 使用字节流解码器解析消息
                    IPFIXMessageEntry? msgEntry = _decoderService.OnPacket(receiveResult.Buffer, receiveResult.RemoteEndPoint);

                    // 如果解析成功，将消息投递到接收服务
                    if (msgEntry != null && msgEntry.IsDataMessage())
                    {
                        string format = "{0,-" + ipfixConfig.fieldColumnSize + "}";

                        foreach (DataRecordEntry dataRecord in msgEntry.DataRecords!)
                        {
                            if ((lastTPLId != dataRecord.TemplateId || lastDomainId != msgEntry.DomainId) || counter % 100 == 0)
                            {
                                //打印模板 列 名称 
                                var fieldNames = templateSchemaService.GetRunTimeElementNames(dataRecord.TemplateId, msgEntry.DomainId, msgEntry.Version);
                                if (fieldNames != null)
                                {
                                    var template = string.Join(" ", fieldNames.Select(x => string.Format(format, x)));
                                    _logger.LogInformation($"tpl-{dataRecord.TemplateId} {template}");
                                }
                                else
                                {
                                    _logger.LogWarning($"tpl-{dataRecord.TemplateId} is not found, and there was no column header name");
                                }
                                lastTPLId = dataRecord.TemplateId;
                                lastDomainId = msgEntry.DomainId;

                                _logger.LogInformation($"tpl-{dataRecord.TemplateId} {dataRecord.ToLogString(format)}");
                            }
                            else
                            {
                                _logger.LogInformation($"tpl-{dataRecord.TemplateId} {dataRecord.ToLogString(format)}");
                            }
                            counter++;
                        }
                    }
                    else if (msgEntry != null && msgEntry.IsTemplateMessage())
                    {
                        // 记录接收到的模板消息信息
                        _logger.LogInformation($"[IPFIX] Received template message from {receiveResult.RemoteEndPoint} with {msgEntry.TemplateSet?.Id}  template sets {msgEntry.TemplateSet?.Fields?.Count}");
                    }
                    else if (msgEntry == null) {
                        // 记录接收到的消息信息
                        _logger.LogWarning($"[IPFIX] Received unknown message from {receiveResult.RemoteEndPoint} with length: {receiveResult.Buffer.Length} bytes ");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[IPFIX] Error with flow UDP message: {Message}", ex.Message);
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