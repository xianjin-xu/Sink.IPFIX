using Microsoft.Extensions.Logging;
using Sink.IPFIX.Models;

using System.Collections.Concurrent;
using System.Net;

namespace Sink.IPFIX.Services;

/// <summary>
/// NetFlow v9 解码器服务
/// </summary>
public sealed class NetFlowV9DecoderService
{
    private readonly ILogger _logger;
    
    // (sourceId,templateId) -> Template
    private readonly ConcurrentDictionary<(uint, ushort), TemplateSet> _templates = new();
    
    public NetFlowV9DecoderService(ILogger<NetFlowV9DecoderService> logger)
    {
        _logger = logger;
    }

    public IPFIXMessageEntry OnPacket(byte[] packet, IPEndPoint remote)
    {
        var messageEntry = new IPFIXMessageEntry
        {
            Version = 9,
            RemoteEndPoint = remote
        };

        // 检查数据包最小长度
        if (packet.Length < 20) 
        {
            _logger?.LogWarning("Received NetFlow v9 packet too short: {Length} bytes from {Remote}", packet.Length, remote);
            return messageEntry;
        }
        
        // 检查版本号
        ushort version = DecoderHelper.ReadUInt16(packet, 0);
        if (version != 9) 
        {
            _logger?.LogWarning("Invalid NetFlow version: {Version} from {Remote}", version, remote);
            return messageEntry;
        }
        
        // 检查消息长度
        int declaredCount = DecoderHelper.ReadUInt16(packet, 2);
        uint sysUpTime = DecoderHelper.ReadUInt32(packet, 4);
        uint unixSecs = DecoderHelper.ReadUInt32(packet, 8);
        uint sequenceNumber = DecoderHelper.ReadUInt32(packet, 12);
        uint sourceId = DecoderHelper.ReadUInt32(packet, 16);

        messageEntry.ExportTime = unixSecs;
        messageEntry.SequenceNumber = sequenceNumber;
        messageEntry.DomainId = sourceId;
        messageEntry.SysUpTime = sysUpTime;
        messageEntry.FlowCount = declaredCount;

        _logger?.LogInformation("\n[NetFlow v9] {Remote}  uptime={UpTime}  t={Time}  seq={Seq}  source={SourceId}  flows={FlowCount}", 
            remote, sysUpTime, DateTimeOffset.FromUnixTimeSeconds(unixSecs), sequenceNumber, sourceId, declaredCount);

        // 处理数据记录
        int offset = 20;
        while (offset + 4 <= packet.Length)
        {
            if (offset + 8 > packet.Length) break;
            
            ushort flowsetId = DecoderHelper.ReadUInt16(packet, offset);
            ushort flowsetLength = DecoderHelper.ReadUInt16(packet, offset + 2);
            
            if (flowsetLength < 4) break;
            
            // 确保不超出数据包范围
            if (offset + flowsetLength > packet.Length)
            {
                _logger?.LogWarning("NetFlow v9 flowset length exceeds packet bounds: flowsetEnd={FlowsetEnd}, packetEnd={PacketEnd}", 
                    offset + flowsetLength, packet.Length);
                break;
            }
            
            ReadOnlySpan<byte> flowsetData = packet.AsSpan(offset + 4, flowsetLength - 4);

            switch (flowsetId)
            {
                case 0: // Padding
                    break;
                case 1: // Options Template FlowSet
                    ParseOptionsTemplateFlowSet(flowsetData, sourceId, messageEntry);
                    break;
                case 2: // Template Set
                    messageEntry.TemplateSets = ParseTemplateFlowSet(flowsetData, sourceId);
                    break;
                case >= 3 and <= 255: // Reserved
                    break;
                case >= 256: // Data FlowSet
                    ParseDataFlowSet(flowsetId, flowsetData, sourceId, messageEntry);
                    break;
            }

            // 对齐到4字节边界
            int alignedLength = (flowsetLength + 3) & ~3;
            offset += alignedLength;
        }

        return messageEntry;
    }

    private Dictionary<ushort, IReadOnlyList<Field>> ParseTemplateFlowSet(ReadOnlySpan<byte> data, uint sourceId)
    {
        var templateDics = new Dictionary<ushort, IReadOnlyList<Field>>();
        int pos = 0;
        while (pos + 4 <= data.Length)
        {
            ushort templateId = DecoderHelper.ReadUInt16(data, pos);
            ushort fieldCount = DecoderHelper.ReadUInt16(data, pos + 2);
            pos += 4;

            if (pos + fieldCount * 4 > data.Length) 
            {
                _logger?.LogWarning("Template FlowSet data too short for field count: {FieldCount}", fieldCount);
                break;
            }

            var fields = new List<Field>(fieldCount);
            for (int i = 0; i < fieldCount; i++)
            {
                if (pos + 4 > data.Length) break;
                ushort type = DecoderHelper.ReadUInt16(data, pos);
                ushort len = DecoderHelper.ReadUInt16(data, pos + 2);
                pos += 4;
                fields.Add(new Field(type, len));
            }

            templateDics.Add(templateId, fields);
            
            _templates[(sourceId, templateId)] = new TemplateSet(templateId, fields);
            _logger?.LogInformation("[NetFlow v9 Template] source={SourceId}  id={TemplateId}  fields={FieldCount}", 
                sourceId, templateId, fieldCount);
        }
        return templateDics;
    }

    private void ParseOptionsTemplateFlowSet(ReadOnlySpan<byte> data, uint sourceId, IPFIXMessageEntry messageEntry)
    {
        int pos = 0;
        while (pos + 6 <= data.Length)
        {
            ushort templateId = DecoderHelper.ReadUInt16(data, pos);
            ushort scopeLength = DecoderHelper.ReadUInt16(data, pos + 2);
            ushort optionLength = DecoderHelper.ReadUInt16(data, pos + 4);
            pos += 6;

            int scopeCount = scopeLength / 4;
            int optionCount = optionLength / 4;
            int totalCount = scopeCount + optionCount;

            if (pos + totalCount * 4 > data.Length) 
            {
                _logger?.LogWarning("Options Template FlowSet data too short for field count: scope={ScopeCount}, options={OptionCount}", 
                    scopeCount, optionCount);
                break;
            }

            var fields = new List<Field>(totalCount);
            // 作用域字段
            for (int i = 0; i < scopeCount; i++)
            {
                if (pos + 4 > data.Length) break;
                ushort type = DecoderHelper.ReadUInt16(data, pos);
                ushort len = DecoderHelper.ReadUInt16(data, pos + 2);
                pos += 4;
                fields.Add(new Field(type, len));
            }
            
            // 选项字段
            for (int i = 0; i < optionCount; i++)
            {
                if (pos + 4 > data.Length) break;
                ushort type = DecoderHelper.ReadUInt16(data, pos);
                ushort len = DecoderHelper.ReadUInt16(data, pos + 2);
                pos += 4;
                fields.Add(new Field(type, len));
            }
            
            messageEntry.OptionsTemplateSets.Add(new OptionsTemplateSetEntry
            {
                TemplateId = templateId,
                ScopeCount = (ushort)scopeCount,
                Fields = fields
            });
            
            _logger?.LogInformation("[NetFlow v9 Options Template] source={SourceId}  id={TemplateId}  scope={ScopeCount}  options={OptionCount}", 
                sourceId, templateId, scopeCount, optionCount);
        }
    }

    private void ParseDataFlowSet(ushort templateId, ReadOnlySpan<byte> data, uint sourceId, IPFIXMessageEntry messageEntry)
    {
        if (!_templates.TryGetValue((sourceId, templateId), out var tmpl))
        {
            _logger?.LogWarning("[NetFlow v9 Data] skip templateId={TemplateId} (unknown)", templateId);
            return;
        }
        
        int recordSize = 0;
        foreach (var field in tmpl.Fields)
        {
            recordSize += field.Length;
        }
        
        if (recordSize == 0)
        {
            _logger?.LogWarning("[NetFlow v9 Data] templateId={TemplateId} has zero record size", templateId);
            return;
        }
        
        int recordCount = data.Length / recordSize;
        _logger?.LogInformation("[NetFlow v9 Data] templateId={TemplateId}  records={RecordCount}", templateId, recordCount);
        
        for (int i = 0; i < recordCount; i++)
        {
            int pos = i * recordSize;
            var record = new Dictionary<string, object>();
            
            foreach (var f in tmpl.Fields)
            {
                if (pos + f.Length > data.Length) break;
                
                object val = f.Type switch
                {
                    8 => DecoderHelper.ParseIPv4(data, pos),          // sourceIPv4Address
                    12 => DecoderHelper.ParseIPv4(data, pos),         // destinationIPv4Address
                    7 => DecoderHelper.ReadUInt16(data, pos),         // sourceTransportPort
                    11 => DecoderHelper.ReadUInt16(data, pos),        // destinationTransportPort
                    4 => DecoderHelper.ReadUInt8(data, pos),          // protocolIdentifier
                    1 => DecoderHelper.ReadUInt32(data, pos),         // octetDeltaCount (NetFlow v9中通常是32位)
                    2 => DecoderHelper.ReadUInt32(data, pos),         // packetDeltaCount (NetFlow v9中通常是32位)
                    5 => DecoderHelper.ReadUInt8(data, pos),          // ipTos
                    999 => DecoderHelper.ReadUInt64(data, pos),       // flowId (自定义字段)
                    // 时间戳字段 - 支持多种精度 (NetFlow v9中通常使用32位，但某些实现可能使用64位)
                    150 => DecoderHelper.ReadUInt64(data, pos),       // flowStartMilliseconds
                    151 => DecoderHelper.ReadUInt64(data, pos),       // flowEndMilliseconds
                    152 => DecoderHelper.ReadUInt32(data, pos),       // flowStartSeconds (NetFlow v9中通常是32位)
                    153 => DecoderHelper.ReadUInt32(data, pos),       // flowEndSeconds (NetFlow v9中通常是32位)
                    154 => DecoderHelper.ReadUInt64(data, pos),       // flowStartMicroseconds
                    155 => DecoderHelper.ReadUInt64(data, pos),       // flowEndMicroseconds
                    156 => DecoderHelper.ReadUInt64(data, pos),       // flowStartNanoseconds
                    157 => DecoderHelper.ReadUInt64(data, pos),       // flowEndNanoseconds
                    16 => DecoderHelper.ReadUInt32(data, pos),        // ingressInterface
                    14 => DecoderHelper.ReadUInt32(data, pos),        // egressInterface
                    6 => DecoderHelper.ReadUInt32(data, pos),         // tcpControlBits
                    184 => DecoderHelper.ReadUInt32(data, pos),       // tcpSequenceNumber
                    _ => $"type{f.Type}:{f.Length}B"    // 未实现字段
                };
                
                record[$"t{f.Type}"] = val;
                pos += f.Length;
            }
            
            // 添加到消息条目中
            messageEntry.DataRecords.Add(new DataRecordEntry
            {
                TemplateId = templateId,
                Values = record
            });
            
            // 记录流数据信息
            if (record.Count > 0)
            {
                var recordInfo = string.Join("  ", record.Select(kv => $"{kv.Key}={kv.Value}"));
                _logger?.LogInformation("[NetFlow v9 Flow] {RecordInfo}", recordInfo);
            }
        }
    }
}