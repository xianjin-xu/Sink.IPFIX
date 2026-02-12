using Sink.IPFIX.Receiver.Config;

namespace Sink.IPFIX.Models;

/// <summary>
/// IPFIX/NetFlow 协议头部信息
/// </summary>
public class Header
{
    /// <summary>
    /// 协议版本 (9 for NetFlow v9, 10 for IPFIX)
    /// </summary>
    public ushort Version { get; set; }

    /// <summary>
    /// 消息长度
    /// </summary>
    public ushort Length { get; set; }

    /// <summary>
    /// 导出时间戳 (Unix时间戳)
    /// </summary>
    public uint ExportTime { get; set; }

    /// <summary>
    /// 序列号
    /// </summary>
    public uint SeqNumber { get; set; }

    /// <summary>
    /// 观察域ID (IPFIX) 或 源ID (NetFlow v9)
    /// </summary>
    public uint DomainId { get; set; }

    /// <summary>
    /// 系统启动时间 (NetFlow v9特有)
    /// </summary>
    public uint SysUpTime { get; set; }

    /// <summary>
    /// 流记录数量 (NetFlow v9特有)
    /// </summary>
    public uint FlowCount { get; set; }

    /// <summary>
    /// 集合ID (Set ID)
    /// </summary>
    public ushort SetId { get; set; }

    /// <summary>
    /// 集合长度 (Set Length)
    /// </summary>
    public ushort SetLength { get; set; }

    public string ToLogString()
    {
        if (Version == IPFIXConstants.Version10)
        {
            return $"[IPFIX] V{Version} len={Length} time={ExportTime} seq={SeqNumber} domain={DomainId}";
        }
        else {
            return $"[IPFIX] V{Version} len={Length} time={ExportTime} seq={SeqNumber} domain={DomainId} flowCount={FlowCount} sysUpTime={SysUpTime}";
        }
        
    }
}