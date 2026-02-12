using Microsoft.Extensions.Logging;
using Sink.IPFIX.Models;
using System.Collections.Concurrent;
using System.Net;
using Sink.IPFIX.Receiver.Templates;
using Sink.IPFIX.Receiver.Config;

namespace Sink.IPFIX.Services;

/// <summary>
/// NetFlow v9 解码器服务
/// </summary>
public sealed class NetFlowV9BytesDecoder : BaseBytesDecoder
{
    private readonly ILogger _logger;
    private readonly TemplateElementsService _templateSchemaService;
    private readonly ConcurrentDictionary<(uint, ushort), TemplateSet> _templates = new();
    
    public NetFlowV9BytesDecoder(ILogger<NetFlowV9BytesDecoder> logger, TemplateElementsService templateSchemaService)
    {
        _logger = logger;
        _templateSchemaService = templateSchemaService;
    }

    public override Header? ParseHeader(byte[] packet, IPEndPoint remote)
    {
        // 检查数据包最小长度
        if (packet.Length < IPFIXConstants.HeaderLengthV9) 
        {
            _logger?.LogWarning("Received NetFlow v9 packet too short: {Length} bytes from {Remote}", packet.Length, remote);
            return null;
        }

        var header = new Header
        {
            Version = IPFIXConstants.Version9
        };

        header.Length = ValueBytesParser.ReadUInt16(packet, 2);
        header.SysUpTime = ValueBytesParser.ReadUInt32(packet, 4);
        header.ExportTime = ValueBytesParser.ReadUInt32(packet, 8);
        header.SeqNumber = ValueBytesParser.ReadUInt32(packet, 12);
        header.DomainId = ValueBytesParser.ReadUInt32(packet, 16);
        header.FlowCount = header.Length;        
        return header;
    }

    public override TemplateSet? ParseTemplateSet(uint seq, ReadOnlySpan<byte> data, uint sourceId)
    {
        TemplateSet? templateSet = null;
        int pos = 0;
        while (pos + 4 <= data.Length)
        {
            ushort templateId = ValueBytesParser.ReadUInt16(data, pos);
            ushort fieldCount = ValueBytesParser.ReadUInt16(data, pos + 2);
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
                ushort type = ValueBytesParser.ReadUInt16(data, pos);
                ushort len = ValueBytesParser.ReadUInt16(data, pos + 2);
                pos += 4;
                fields.Add(new Field(type, len));
            }

            templateSet = new TemplateSet(templateId, fields);
            _templates[(sourceId, templateId)] = templateSet;

            // 同时添加到 TemplateSchemaService 以触发观察者事件
            var templateKey = new TemplateKey(templateId, sourceId, 9);
            _templateSchemaService.AddTemplate(templateKey, templateSet, seq);
        }
        return templateSet;
    }

    public override void ParseOptionsTemplateSet(ReadOnlySpan<byte> data, uint sourceId, MessageEntry messageEntry)
    {
        int pos = 0;
        while (pos + 6 <= data.Length)
        {
            ushort templateId = ValueBytesParser.ReadUInt16(data, pos);
            ushort scopeLength = ValueBytesParser.ReadUInt16(data, pos + 2);
            ushort optionLength = ValueBytesParser.ReadUInt16(data, pos + 4);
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
                ushort type = ValueBytesParser.ReadUInt16(data, pos);
                ushort len = ValueBytesParser.ReadUInt16(data, pos + 2);
                pos += 4;
                fields.Add(new Field(type, len));
            }
            
            // 选项字段
            for (int i = 0; i < optionCount; i++)
            {
                if (pos + 4 > data.Length) break;
                ushort type = ValueBytesParser.ReadUInt16(data, pos);
                ushort len = ValueBytesParser.ReadUInt16(data, pos + 2);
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

    public override List<DataRecordEntry> ParseDataSet(TemplateSet template, ReadOnlySpan<byte> data)
    {
        List<DataRecordEntry> rst = new List<DataRecordEntry>();
        int pos = 0;
        bool isBreakWhile = false;
        while (pos < data.Length)
        {
            if (isBreakWhile) break;
            Dictionary<ushort, object>? record = new Dictionary<ushort, object>();

            foreach (var f in template.Fields)
            {
                if (pos >= data.Length)
                {
                    record[f.Type] = "";
                    isBreakWhile = true;
                    break;
                }
                int len = f.Length;
                if (len == 0)
                {
                    // 如果模板定义的字段长度为0，则表示该字段是可变长度，需要先读取长度信息
                    if (pos + 2 > data.Length) break;
                    var changedlen = ValueBytesParser.ReadUInt16(data, pos);
                    pos += 2;

                    if (changedlen == 0)
                    {
                        record[f.Type] = "";
                        continue;   // 空数据，跳过解析（不读取数据）
                    }
                    else
                    {
                        len = changedlen;
                    }
                }

                if (pos + len > data.Length)
                {
                    record[f.Type] = "";
                    isBreakWhile = true;
                    break;
                }
                object val = ParseFieldValueByLen(data, pos, f, len);
                record[f.Type] = val;
                pos += len;
            }

            // 添加到消息条目中
            rst.Add(new DataRecordEntry
            {
                TemplateId = template.Id,
                FieldValues = record
            });
        }
        return rst;
    }
}