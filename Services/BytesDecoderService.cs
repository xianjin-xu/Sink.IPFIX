using Microsoft.Extensions.Logging;
using Sink.IPFIX.Models;

using System.Net;

namespace Sink.IPFIX.Services;

/// <summary>
/// 字节流解码器服务，用于识别协议版本并分发到相应的解码器
/// https://www.iana.org/assignments/ipfix/ipfix.xhtml
/// </summary>
public  class BytesDecoderService
{
    private readonly ILogger? _logger;
    private readonly IPFIXV10DecoderService _ipfixV10Decoder;
    private readonly NetFlowV9DecoderService _netFlowV9Decoder;
    
    public BytesDecoderService(
        ILogger<BytesDecoderService> logger, 
        IPFIXV10DecoderService ipfixV10DecoderService,
        NetFlowV9DecoderService netFlowV9DecoderService)
    {
        _logger = logger;
        _ipfixV10Decoder = ipfixV10DecoderService;
        _netFlowV9Decoder = netFlowV9DecoderService;
    }

    public IPFIXMessageEntry? OnPacket(byte[] packet, IPEndPoint remote)
    {
        // 检查数据包最小长度
        if (packet.Length < 16) 
        {
            _logger?.LogWarning("Received packet too short: {Length} bytes from {Remote}", packet.Length, remote);
            return null;
        }

        // 将消息打印为十六进制字符串（可选）
        // 这里会不会有问题？ 网络来的IPFIX 消息都是大端的， 直接用 BitConverter.ToString 可能会有问题吗？

        //_logger?.LogInformation("Received packet: {PacketHex} from {Remote}", BitConverter.ToString(packet).Replace("-", " "), remote);

        // 检查版本号
        ushort version = DecoderHelper.ReadUInt16(packet, 0);
        switch (version)
        {
            case 9:
                // NetFlow v9
                return _netFlowV9Decoder.OnPacket(packet, remote);
            case 10:
                // IPFIX
                return _ipfixV10Decoder.OnPacket(packet, remote);
            default:
                _logger?.LogWarning("Unsupported flow protocol version: {Version} from {Remote}", version, remote);
                return null;
        }
    }
}