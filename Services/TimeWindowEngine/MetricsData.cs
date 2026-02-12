using Sink.IPFIX.Receiver.Config;

namespace Sink.IPFIX.Services.TimeWindowEngine;

/// <summary>
/// 计算指标键值
/// </summary>
public record CalcMetricsKey(string IpAddr, ushort? Port, ushort ProtocolId, ushort FlowDirect);

/// <summary>
/// 计算指标数据项
/// </summary>
public class CalcMetricsItem
{
    /// <summary>
    /// 字节长度
    /// </summary>
    public long BytesLength { get; set; }

    /// <summary>
    /// 数据包数量
    /// </summary>
    public long PacketCount { get; set; }

    /// <summary>
    /// 流数量
    /// </summary>
    public long FlowSpendMS { get; set; }

    /// <summary>
    /// 消息数量
    /// </summary>
    public long MessageCount { get; set; }

    public CalcMetricsItem()
    {
    }

    public CalcMetricsItem(long bytesLength, long packetCount, long flowSpendMS, long messageCount)
    {
        BytesLength = bytesLength;
        PacketCount = packetCount;
        FlowSpendMS = flowSpendMS;
        MessageCount = messageCount;
    }
}