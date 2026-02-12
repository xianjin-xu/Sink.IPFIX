using Sink.IPFIX.Models;

namespace Sink.IPFIX.Receiver.Templates;

public enum TemplateEventType
{
    Added,
    Updated,
    Removed
}

/// <summary>
/// 模板添加事件参数
/// </summary>
public class TemplateEventArgs : EventArgs
{
    public uint MsgSeqNumber { get; set; }
    public TemplateKey TemplateKey { get; }
    public TemplateSet TemplateSet { get; }
    public ushort FieldCount { get; }

    public TemplateEventType EventType { get; set; }

    public TemplateEventArgs(TemplateKey templateKey, TemplateSet templateSet, uint msgSeqNumber)
    {
        TemplateKey = templateKey;
        TemplateSet = templateSet;
        MsgSeqNumber = msgSeqNumber;
        FieldCount = (ushort)(templateSet.Fields?.Count ?? 0);
    }
}