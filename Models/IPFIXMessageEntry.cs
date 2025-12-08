using System.Net;

namespace Sink.IPFIX.Models;

/// <summary>
/// IPFIX消息条目，表示解析后的IPFIX/NetFlow数据
/// </summary>
public class IPFIXMessageEntry
{
    /// <summary>
    /// 协议版本 (9 for NetFlow v9, 10 for IPFIX)
    /// </summary>
    public ushort Version { get; set; }

    /// <summary>
    /// 发送方IP地址
    /// </summary>
    public IPEndPoint RemoteEndPoint { get; set; } = null!;

    /// <summary>
    /// 导出时间戳 (Unix时间戳)
    /// </summary>
    public uint ExportTime { get; set; }

    /// <summary>
    /// 序列号
    /// </summary>
    public uint SequenceNumber { get; set; }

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
    public int FlowCount { get; set; }

    /// <summary>
    /// 模板集合
    /// </summary>
    public TemplateSet? TemplateSet { get; set; }

    /// <summary>
    /// 选项模板集合
    /// </summary>
    public List<OptionsTemplateSetEntry>? OptionsTemplateSets { get; set; }

    /// <summary>
    /// 数据记录集合
    /// </summary>
    public List<DataRecordEntry>? DataRecords { get; set; }

    public string[] ToLogString(string format) {
        if (!IsTemplateMessage()) {

            if (DataRecords != null)
            {
                DataRecords.Select(dr =>
                {
                    return string.Join(" ", dr.ToLogString(format));
                });
            }   
        }
        return [];
    }

    public bool IsTemplateMessage()
    {
        return (TemplateSet != null && TemplateSet.Fields.Count > 0) || 
               (OptionsTemplateSets != null && OptionsTemplateSets.Count > 0);
    }

    public bool IsDataMessage()
    {
        return DataRecords != null && DataRecords.Count > 0;
    }
}

/// <summary>
/// 选项模板集合条目
/// </summary>
public class OptionsTemplateSetEntry
{
    /// <summary>
    /// 模板ID
    /// </summary>
    public ushort TemplateId { get; set; }

    /// <summary>
    /// 作用域字段数量
    /// </summary>
    public ushort ScopeCount { get; set; }

    /// <summary>
    /// 字段定义列表
    /// </summary>
    public List<Field> Fields { get; set; } = new();
}

/// <summary>
/// 数据记录条目
/// </summary>
public class DataRecordEntry
{
    /// <summary>
    /// 模板ID
    /// </summary>
    public ushort TemplateId { get; set; }

    /// <summary>
    /// 数据字段值映射
    /// </summary>
    public Dictionary<ushort, object> FieldValues { get; set; } = new();

    public string ToLogString(string format)
    {
        return string.Join(" ", FieldValues.Select(x => string.Format(format, x.Value)));
    }
}