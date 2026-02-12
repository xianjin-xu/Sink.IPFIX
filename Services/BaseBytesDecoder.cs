using Sink.IPFIX.Models;
using Sink.IPFIX.Receiver.Config;

using System.Text;

namespace Sink.IPFIX.Services;

/// <summary>
/// 解码器服务接口
/// </summary>
public abstract class BaseBytesDecoder
{
    /// <summary>
    /// 解析头部信息
    /// </summary>
    /// <param name="packet">数据包字节</param>
    /// <param name="remote">远程端点</param>
    /// <returns>解析后的头部信息</returns>
    public abstract Header ParseHeader(byte[] packet, System.Net.IPEndPoint remote);

    /// <summary>
    /// 解析Set信息（SetId和SetLength）
    /// </summary>
    /// <param name="packet">数据包字节</param>
    /// <param name="offset">Set头部的偏移量</param>
    /// <returns>SetId和SetLength的元组</returns>
    public (ushort SetId, ushort SetLength) ParseSetInfo(byte[] packet, int offset)
    {
        ushort flowsetId = ValueBytesParser.ReadUInt16(packet, offset);
        ushort flowsetLength = ValueBytesParser.ReadUInt16(packet, offset + 2);
        return (flowsetId, flowsetLength);
    }

    /// <summary>
    /// 解析模板集合
    /// </summary>
    /// <param name="seq">序列号</param>
    /// <param name="data">数据</param>
    /// <param name="domainId">域ID</param>
    /// <returns>模板集合</returns>
    public abstract TemplateSet? ParseTemplateSet(uint seq, ReadOnlySpan<byte> data, uint domainId);

    /// <summary>
    /// 解析选项模板集合
    /// </summary>
    /// <param name="data">数据</param>
    /// <param name="domainId">域ID</param>
    /// <param name="messageEntry">消息条目</param>
    public abstract void ParseOptionsTemplateSet(ReadOnlySpan<byte> data, uint domainId, MessageEntry messageEntry);

    /// <summary>
    /// 解析数据集合
    /// </summary>
    /// <param name="template">模板</param>
    /// <param name="data">数据</param>
    /// <returns>数据记录列表</returns>
    public abstract List<DataRecordEntry> ParseDataSet(TemplateSet template, ReadOnlySpan<byte> data);

    public int GetHeaderSize(ushort version) { 
        return version == IPFIXConstants.Version10 ? IPFIXConstants.HeaderLengthV10 : IPFIXConstants.HeaderLengthV9;
    }

    
    public object ParseFieldValueByLen(ReadOnlySpan<byte> data, int pos, Field f, int len)
    {
        object val;
        //先判断字段长度，然后根据字段你业务类型判断数据的值是无符号类型好事有符号类型
        switch (f.Length)
        {
            case 0:
                // 可变长度，保持默认字符串表示
                val = len > 0 ? Encoding.UTF8.GetString(data.Slice(pos, len).ToArray()) : "";
                break;
            case 1:
                val = f.Type switch
                {
                    4 => (sbyte)ValueBytesParser.ReadUInt8(data, pos),     // protocolIdentifier
                    5 => (sbyte)ValueBytesParser.ReadUInt8(data, pos),     // ipTos
                    _ => ValueBytesParser.ReadUInt8(data, pos)
                };
                break;
            case 2:
                val = f.Type switch
                {
                    7 => ValueBytesParser.ReadUInt16(data, pos),         // sourceTransportPort
                    11 => ValueBytesParser.ReadUInt16(data, pos),        // destinationTransportPort
                    _ => ValueBytesParser.ReadUInt16(data, pos)
                };
                break;
            case 4:
                val = f.Type switch
                {
                    6 => ValueBytesParser.ReadUInt32(data, pos),         // tcpControlBits
                    8 => ValueBytesParser.ParseIPv4(data, pos),          // sourceIPv4Address
                    14 => ValueBytesParser.ReadUInt32(data, pos),        // egressInterface
                    12 => ValueBytesParser.ParseIPv4(data, pos),         // destinationIPv4Address
                    15 => ValueBytesParser.ParseIPv4(data, pos),        // ipNextHopIPv4Address
                    16 => ValueBytesParser.ReadUInt32(data, pos),        // ingressInterface
                    18 => ValueBytesParser.ParseIPv4(data, pos),        // The IPv4 address of the next (adjacent) BGP hop.
                    95 => ValueBytesParser.ReadUInt32(data, pos),         // application Identifier 一般是应用的端口号
                    152 => ValueBytesParser.ReadUInt32(data, pos),       // flowStartSeconds
                    153 => ValueBytesParser.ReadUInt32(data, pos),       // flowEndSeconds
                    184 => ValueBytesParser.ReadUInt32(data, pos),       // tcpSequenceNumber
                    _ => ValueBytesParser.ReadUInt32(data, pos)
                };
                break;
            case 6:
                val = ValueBytesParser.ParseMac(data, pos);            //Mac 地址 6字节，目前 6字节的都当作 mac 地址处理
                break;
            case 8:
                val = f.Type switch
                {
                    1 => ValueBytesParser.ReadUInt64(data, pos),   //octetDeltaCount (unsigned64) - 字节增量计数（8字节）
                    2 => ValueBytesParser.ReadUInt64(data, pos),   //packetDeltaCount (unsigned64) - 数据包增量计数（8字节）
                    148 => ValueBytesParser.ReadUInt64(data, pos), //flowId (unsigned64)   - 自定义字段，用于唯一标识流（8字节）
                    _ => ValueBytesParser.ReadUInt64(data, pos)
                };
                break;
            case 16:
                val = ValueBytesParser.ParseIPv6(data, pos);           // IPv6 地址 16字节，目前 16字节的都当作 ipv6 地址处理
                break;
            default:
                // 未知长度，保持默认字符串表示
                var dd = Encoding.UTF8.GetString(data.Slice(pos, len).ToArray());
                val = $"type{f.Type}:{len}B {dd}";
                break;
        }

        return val;
    }

    public object ParseFieldValueByType(ReadOnlySpan<byte> data, int pos, Field f)
    {
        object val;
        val = f.Type switch
        {
            1 => ValueBytesParser.ReadUInt64(data, pos),           // octetDeltaCount (unsigned64) - 字节增量计数（8字节）
            2 => ValueBytesParser.ReadUInt64(data, pos),           // packetDeltaCount (unsigned64) - 数据包增量计数（8字节）
            4 => (sbyte)ValueBytesParser.ReadUInt8(data, pos),     // protocolIdentifier
            5 => (sbyte)ValueBytesParser.ReadUInt8(data, pos),     // ipTos
            6 => ValueBytesParser.ReadUInt32(data, pos),         // tcpControlBits
            7 => ValueBytesParser.ReadUInt16(data, pos),         // sourceTransportPort
            8 => ValueBytesParser.ParseIPv4(data, pos),          // sourceIPv4Address
            9 => ValueBytesParser.ReadUInt64(data, pos),         // 可根据实际含义修改解析方法
            11 => ValueBytesParser.ReadUInt16(data, pos),        // destinationTransportPort
            12 => ValueBytesParser.ParseIPv4(data, pos),         // destinationIPv4Address
            13 => ValueBytesParser.ReadUInt8(data, pos),         //destinationIPv4PrefixLength
            14 => ValueBytesParser.ReadUInt32(data, pos),        // egressInterface
            15 => ValueBytesParser.ParseIPv4(data, pos),        // ipNextHopIPv4Address
            18 => ValueBytesParser.ParseIPv4(data, pos),        // The IPv4 address of the next (adjacent) BGP hop.
            16 => ValueBytesParser.ReadUInt32(data, pos),        // ingressInterface
            21 => ValueBytesParser.ReadUInt32(data, pos),       //flowEndSysUpTime
            22 => ValueBytesParser.ReadUInt32(data, pos),       //flowStartSysUpTime
            27 => ValueBytesParser.ParseIPv6(data, pos),         //sourceIPv6Address	
            28 => ValueBytesParser.ParseIPv6(data, pos),         //destinationIPv6Address
            33 => ValueBytesParser.ReadUInt8(data, pos),            //The type field of the IGMP message type.
            61 => ValueBytesParser.ReadUInt8(data, pos),         //flowDirection (1字节) 0:ingress入口流, 1:egress出口流
            82 => ValueBytesParser.ReadString(data, pos, f.Length),  //short name uniquely describing an interface, eg "Eth1/0".
            94 => ValueBytesParser.ReadString(data, pos, f.Length),  // applicationDescription
            95 => ValueBytesParser.ReadUInt32(data, pos),         // application Identifier 一般是应用的端口号
            96 => ValueBytesParser.ReadString(data, pos, f.Length),  // application name
            130 => ValueBytesParser.ParseIPv4(data, pos),         //exporterIPv4Address
            131 => ValueBytesParser.ParseIPv6(data, pos),         //exporterIPv6Address
            148 => ValueBytesParser.ReadUInt64(data, pos),        // flowId (unsigned64) - 自定义字段，用于唯一标识流（8字节）
            150 => ValueBytesParser.ReadUInt32(data, pos),       // flowStartSeconds
            151 => ValueBytesParser.ReadUInt32(data, pos),       // flowEndSeconds
            152 => ValueBytesParser.ReadUInt32(data, pos),       // flowStartMilliseconds
            153 => ValueBytesParser.ReadUInt32(data, pos),       // flowEndMilliseconds
            154 => ValueBytesParser.ReadUInt32(data, pos),       // flowStartMicroseconds
            155 => ValueBytesParser.ReadUInt32(data, pos),       // flowEndMicroseconds
            184 => ValueBytesParser.ReadUInt32(data, pos),       // tcpSequenceNumber
            211 => ValueBytesParser.ParseIPv4(data, pos),         //collectorIPv4Address
            212 => ValueBytesParser.ParseIPv6(data, pos),         //collectorIPv6Address
            225 => ValueBytesParser.ParseIPv4(data, pos),         //postNATSourceIPv4Address
            226 => ValueBytesParser.ParseIPv4(data, pos),         //postNATDestinationIPv4Address
            227 => ValueBytesParser.ReadUInt16(data, pos),         //postNAPTSourceTransportPort
            228 => ValueBytesParser.ReadUInt16(data, pos),         //postNAPTDestinationTransportPort
            233 => ValueBytesParser.ReadUInt8(data, pos),         //firewallEvent
            371 => ValueBytesParser.ReadString(data, pos, f.Length),  // user name
            _ => ValueBytesParser.ReadString(data, pos, f.Length)   // 默认解析为指定长度的字符串
        };
        return val;
    }
}