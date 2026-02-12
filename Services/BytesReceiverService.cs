using Microsoft.Extensions.Logging;

using Sink.IPFIX.Models;
using Sink.IPFIX.Receiver.Config;
using Sink.IPFIX.Receiver.Templates;

using System.Data;
using System.Net;

namespace Sink.IPFIX.Services;

/// <summary>
/// 字节流解码器服务，用于识别协议版本并分发到相应的解码器
/// https://www.iana.org/assignments/ipfix/ipfix.xhtml
/// </summary>
public  class BytesReceiverService
{
    private readonly ILogger _logger;
    private readonly IPFIXV10BytesDecoder _ipfixV10Decoder;
    private readonly NetFlowV9BytesDecoder _netFlowV9Decoder;
    private readonly TemplateElementsService _templateSchemaService;

    public BytesReceiverService(
        ILogger<BytesReceiverService> logger, 
        IPFIXV10BytesDecoder ipfixV10DecoderService,
        NetFlowV9BytesDecoder netFlowV9DecoderService,
        TemplateElementsService templateSchemaService)
    {
        _logger = logger;
        _ipfixV10Decoder = ipfixV10DecoderService;
        _netFlowV9Decoder = netFlowV9DecoderService;
        _templateSchemaService = templateSchemaService;
    }

    public MessageEntry? OnPacket(byte[] packet, IPEndPoint remote)
    {
        // 检查数据包最小长度
        if (packet.Length < Math.Min(IPFIXConstants.HeaderLengthV9, IPFIXConstants.HeaderLengthV10)) 
        {
            _logger.LogWarning("Received packet too short: {Length} bytes from {Remote}", packet.Length, remote);
            return null;
        }

        // 将消息打印为十六进制字符串（可选）
        // 这里会不会有问题？ 网络来的IPFIX 消息都是大端的， 直接用 BitConverter.ToString 可能会有问题吗？

        //_logger?.LogInformation("Received packet: {PacketHex} from {Remote}", BitConverter.ToString(packet).Replace("-", " "), remote);

        // 检查版本号
        ushort version = ValueBytesParser.ReadUInt16(packet, 0);
        BaseBytesDecoder decoder;
        
        switch (version)
        {
            case IPFIXConstants.Version9:
                decoder = _netFlowV9Decoder;    // NetFlow v9

                break;
            case IPFIXConstants.Version10:
                decoder = _ipfixV10Decoder;     // IPFIX
                break;
            default:
                _logger?.LogWarning("Unsupported flow protocol version: {Version} from {Remote}", version, remote);
                return null;
        }

        // 解析头部
        Header? header = decoder.ParseHeader(packet, remote);
        if (header == null || header.Length == 0)
        {
            _logger.LogWarning($"Failed to parse header or invalid length {packet.Length} from {remote}");
            return null;
        }

        var messageEntry = new MessageEntry
        {
            Header = header,
            RemoteAddress = remote.Address.MapToIPv4().ToString(),
            RemotePort = (ushort)remote.Port
        };

        // 处理数据记录
        int offset = decoder.GetHeaderSize(version); // NetFlow v9头部是20字节，IPFIX是16字节
        
        while (offset + 4 <= packet.Length)
        {
            // 使用解码器的ParseSetInfo方法获取当前Set的信息
            var (setId, setLength) = decoder.ParseSetInfo(packet, offset);

            if (setLength < 4)
            {
                _logger?.LogWarning($"[IPFIX] msg-{header.SeqNumber} setId={setId} Invalid flow set length: {setLength} at offset {offset}");
                break;
            }
            
            // 确保不超出数据包范围
            if (offset + setLength > packet.Length)
            {
                _logger?.LogWarning($"[IPFIX] V{version} msg-{header.SeqNumber} setId={setId} Flow set length exceeds bounds: flowsetEnd={(offset + setLength)}, packetEnd={packet.Length}");
                break;
            }

            header.SetId = setId;
            header.SetLength = setLength;

            ReadOnlySpan<byte> setData = packet.AsSpan(offset + 4, setLength - 4);

            switch (setId)
            {
                case 0: // Padding
                    _logger?.LogWarning($"[IPFIX][msg-{header.SeqNumber}] size:{setLength} skip parse Padding by setid=0");
                    break;
                case 1: // Options Template Set
                    decoder.ParseOptionsTemplateSet(setData, header.DomainId, messageEntry);
                    break;
                case 2: // Template Set
                    messageEntry.TemplateSet = decoder.ParseTemplateSet(header.SeqNumber, setData, header.DomainId);
                    break;
                case >= 3 and <= 255: // Reserved
                    if (version == 10) // IPFIX
                        _logger?.LogWarning($"[IPFIX][msg-{header.SeqNumber}] size:{setLength} skip parse Reserved by unknown setid={setId}");
                    break;
                case >= 256: // Data Set
                    if (setId >= short.MaxValue)
                    {
                        _logger?.LogWarning($"[Flow][msg-{header.SeqNumber}] size:{setLength} skip parse by invalid templateId={setId} domainId={header.DomainId}");
                    }
                    else 
                    {
                        TemplateSet? template = _templateSchemaService.GetTemplateSet(setId, header.DomainId, version);
                        if (template == null || template?.Fields == null)
                        {
                            _logger?.LogWarning($"[IPFIX][msg-{header.SeqNumber}] size:{packet.Length} skip parse by tplId={setId} domainId={header.DomainId} (unknown) ");
                        }
                        else
                        {
                            messageEntry.DataRecords = decoder.ParseDataSet(template, setData);
                        }
                    }
                    break;
            }

            // 对齐到4字节边界（NetFlow v9需要）
            int nextOffset = version == 9 ? (setLength + 3) & ~3 : setLength;
            offset += nextOffset;
        }

        return messageEntry;
    }
}