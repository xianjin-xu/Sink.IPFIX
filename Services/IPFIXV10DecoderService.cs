using Microsoft.Extensions.Logging;

using Sink.IPFIX.Models;

using System.Collections.Concurrent;
using System.Net;

namespace Sink.IPFIX.Services;

public sealed class IPFIXV10DecoderService
{
    private readonly ILogger _logger;
    private readonly TemplateSchemaService _templateSchemaService;
    
    // (domainId,templateId) -> Template
    private readonly ConcurrentDictionary<(uint, ushort), TemplateSet> _templates = new();
    private readonly ConcurrentDictionary<(uint, ushort), OptionsTemplate> _optsTemplates = new();
    
    public record OptionsTemplate(ushort Id, ushort ScopeCount, IReadOnlyList<Field> Fields);
    
    public IPFIXV10DecoderService(ILogger<IPFIXV10DecoderService> logger, TemplateSchemaService templateSchemaService)
    {
        _logger = logger;
        _templateSchemaService = templateSchemaService;
    }

    public IPFIXMessageEntry OnPacket(byte[] packet, IPEndPoint remote)
    {
        var messageEntry = new IPFIXMessageEntry
        {
            Version = 10,
            RemoteEndPoint = remote
        };
        
        // 检查消息长度
        int declaredLength = DecoderHelper.ReadUInt16(packet, 2);
        if (declaredLength > packet.Length)
        {
            _logger?.LogWarning("IPFIX packet length mismatch: declared={DeclaredLength}, actual={ActualLength} from {Remote}", 
                declaredLength, packet.Length, remote);
            return messageEntry;
        }
        
        if (declaredLength < packet.Length)
        {
            _logger?.LogInformation("IPFIX packet larger than declared length: declared={DeclaredLength}, actual={ActualLength} from {Remote}. Processing declared portion only.",
                declaredLength, packet.Length, remote);
        }
        
        uint exportTime = DecoderHelper.ReadUInt32(packet, 4);
        uint seq = DecoderHelper.ReadUInt32(packet, 8);
        uint domainId = DecoderHelper.ReadUInt32(packet, 12);

        messageEntry.ExportTime = exportTime;
        messageEntry.SequenceNumber = seq;
        messageEntry.DomainId = domainId;

        _logger?.LogInformation("[IPFIX] Received msg-{Seq} {Remote} t={Time:yyyy-MM-dd HH:mm:ss} domain={DomainId}",
            seq, remote, DateTimeOffset.FromUnixTimeSeconds(exportTime), domainId);

        if (seq % 10 == 0) {
            _logger?.LogDebug($"[IPFIX] Received msg-{seq} Packet: {BitConverter.ToString(packet).Replace("-", " ")}");
        }
        

        // 只处理声明的长度部分
        int offset = 16;
        while (offset + 4 <= declaredLength && offset < declaredLength)
        {
            ushort setOrTemplateId = DecoderHelper.ReadUInt16(packet, offset);
            ushort dataLen = DecoderHelper.ReadUInt16(packet, offset + 2);
            if (dataLen < 4) break;
            
            // 确保不超出声明的长度范围
            if (offset + dataLen > declaredLength)
            {
                _logger?.LogWarning("IPFIX set length exceeds message bounds: setEnd={SetEnd}, messageEnd={MessageEnd}", 
                    offset + dataLen, declaredLength);
                break;
            }

            // 剔除前面4个字节的 setOrTemplateId 和 dataLen 的 Header部分, 得到纯数据部分
            ReadOnlySpan<byte> setData = packet.AsSpan(offset + 4, dataLen - 4);

            if (seq % 10 == 0)
            {
                _logger?.LogDebug($"[IPFIX] msg-{seq} Data Body: {BitConverter.ToString(setData.ToArray()).Replace("-", " ")}");
            }

            switch (setOrTemplateId)
            {
                case 0: // Padding
                    _logger?.LogWarning($"[IPFIX][msg-{seq}] size:{dataLen} skip parse Padding by setid=0");
                    break;
                case 1: // Options Template Set
                    ParseOptionsTemplateSet(setData, domainId, messageEntry);
                    break;
                case 2: // Template Set
                    messageEntry.TemplateSets = ParseTemplateSet(setData, domainId);
                    break;
                case >= 3 and <= 255: // Reserved
                    break;
                case >= 256: // Data Set
                    if (!_templates.TryGetValue((domainId, setOrTemplateId), out TemplateSet? template) || template == null)
                    {
                        _logger?.LogWarning($"[IPFIX][msg-{seq}] size:{dataLen} skip parse by templateId={setOrTemplateId} (unknown) ");
                    }
                    else {
                        messageEntry.DataRecords = ParseDataSet(template, setData);
                    }
                    break;
            }

            offset += dataLen;
        }

        return messageEntry;
    }

    private void ParseOptionsTemplateSet(ReadOnlySpan<byte> data, uint domainId, IPFIXMessageEntry messageEntry)
    {
        int pos = 0;
        while (pos + 6 <= data.Length)
        {
            ushort optsTemplateId = DecoderHelper.ReadUInt16(data, pos);
            ushort fieldCount = DecoderHelper.ReadUInt16(data, pos + 2);
            ushort scopeCount = DecoderHelper.ReadUInt16(data, pos + 4);
            pos += 6;

            var fields = new List<Field>(fieldCount);
            for (int i = 0; i < fieldCount; i++)
            {
                if (pos + 4 > data.Length) return;
                ushort type = DecoderHelper.ReadUInt16(data, pos);
                ushort len = DecoderHelper.ReadUInt16(data, pos + 2);
                pos += 4;
                if (len == 0xFFFF) len = 0;
                fields.Add(new Field(type, len));
            }
            
            messageEntry.OptionsTemplateSets.Add(new OptionsTemplateSetEntry
            {
                TemplateId = optsTemplateId,
                ScopeCount = scopeCount,
                Fields = fields
            });
            
            // 缓存时把 scopeCount 也带上，后续解析 Options Data 要用
            _optsTemplates[(domainId, optsTemplateId)] = new OptionsTemplate(optsTemplateId, scopeCount, fields);
            _logger?.LogInformation("[OptionsTemplate] domain={DomainId}  id={TemplateId}  scope={ScopeCount}  fields={FieldCount}", 
                domainId, optsTemplateId, scopeCount, fieldCount);
        }
    }


    #region Template 解析
    private Dictionary<ushort, IReadOnlyList<Field>> ParseTemplateSet(ReadOnlySpan<byte> data, uint domainId)
    {
        var templateDics = new Dictionary<ushort, IReadOnlyList<Field>>();
        int pos = 0;
        while (pos + 4 <= data.Length)
        {
            ushort templateId = DecoderHelper.ReadUInt16(data, pos);
            ushort fieldCount = DecoderHelper.ReadUInt16(data, pos + 2);
            pos += 4;
            var fields = new List<Field>(fieldCount);
            for (int i = 0; i < fieldCount; i++)
            {
                if (pos + 4 > data.Length) break;
                ushort type = DecoderHelper.ReadUInt16(data, pos);
                ushort len = DecoderHelper.ReadUInt16(data, pos + 2);
                pos += 4;
                // 处理可变长
                if (len == 0xFFFF) len = 0; // 实际长度在 Data 里
                fields.Add(new Field(type, len));
            }
            templateDics.Add(templateId, fields);
            _templates[(domainId, templateId)] = new TemplateSet(templateId, fields);
            
            // 打印模板详细信息
            _logger?.LogInformation("[IPFIX] parse template-{TemplateId} domain={DomainId} fieldCount={FieldCount}", domainId, templateId, fieldCount);
            
            // 使用TemplateSchemaService获取字段名称并打印详细信息
            fields.ForEach(f => {
                var element = _templateSchemaService.GetElement(f.Type);
                if (element != null)
                {
                    if (f.Length == element.Length) {
                    _logger?.LogInformation("      template-{TemplateId} {FieldType}-{FieldName}(DataType):{FieldLength}",
                        templateId, f.Type, element.Name, element.DataType, f.Length);

                    } else {
                        _logger?.LogWarning("      template-{TemplateId} {FieldType}-{FieldName}(DataType):{FieldLength} - element length mismatch: {ElementLength}",
                            templateId, f.Type, element.Name, element.DataType, f.Length, element.Length);
                    }
                
                }
                else
                {
                    _logger?.LogInformation("      template-{TemplateId} t{FieldType}:{FieldLength}", 
                        templateId, f.Type, f.Length);
                }
            });
        }
        return templateDics;
    }
    #endregion

    #region Data 解析
    private List<DataRecordEntry> ParseDataSet(TemplateSet template, ReadOnlySpan<byte> data)
    {
        List<DataRecordEntry> rst = new List<DataRecordEntry>(); 
        int pos = 0;
        while (pos < data.Length)
        {
            Dictionary<string, object>? record = new Dictionary<string, object>();
            
            foreach (var f in template.Fields)
            {
                if (pos >= data.Length) break;
                int len = f.Length;
                // 可变长处理
                if (len == 0)
                {
                    if (pos + 2 > data.Length) break;
                    len = DecoderHelper.ReadUInt16(data, pos);
                    pos += 2;
                }
                if (pos + len > data.Length) break;

                object val = ParseFieldValue(data, pos, f, len);
                // 使用TemplateSchemaService获取字段名称
                var fieldName = _templateSchemaService.GetElementName(f.Type);
                record[fieldName] = val;
                pos += len;
            }

            // 添加到消息条目中
            rst.Add(new DataRecordEntry
            {
                TemplateId = template.Id,
                Values = record
            });

            // 记录流数据信息
            if (record.Count > 0)
            {
                var recordInfo = string.Join("  ", record.Select(kv => $"{kv.Key}={kv.Value}"));
                _logger?.LogInformation("[Data] {RecordInfo}", recordInfo);
            }
        }
        return rst;
    }

    private static object ParseFieldValue(ReadOnlySpan<byte> data, int pos, Field f, int len)
    {
        object val;
        //先判断字段长度，然后根据字段你业务类型判断数据的值是无符号类型好事有符号类型
        switch (f.Length)
        {
            case 1:
                val = f.Type switch
                {
                    4 => (sbyte)DecoderHelper.ReadUInt8(data, pos),     // protocolIdentifier
                    5 => (sbyte)DecoderHelper.ReadUInt8(data, pos),     // ipTos
                    _ => DecoderHelper.ReadUInt8(data, pos)
                };
                break;
            case 2:
                val = f.Type switch
                {
                    7 => DecoderHelper.ReadUInt16(data, pos),         // sourceTransportPort
                    11 => DecoderHelper.ReadUInt16(data, pos),        // destinationTransportPort
                    _ => DecoderHelper.ReadUInt16(data, pos)
                };
                break;
            case 4:
                val = f.Type switch
                {
                    6 => DecoderHelper.ReadUInt32(data, pos),         // tcpControlBits
                    8 => DecoderHelper.ParseIPv4(data, pos),          // sourceIPv4Address
                    14 => DecoderHelper.ReadUInt32(data, pos),        // egressInterface
                    12 => DecoderHelper.ParseIPv4(data, pos),         // destinationIPv4Address
                    15 => DecoderHelper.ParseIPv4(data, pos),        // ipNextHopIPv4Address
                    16 => DecoderHelper.ReadUInt32(data, pos),        // ingressInterface
                    18 => DecoderHelper.ParseIPv4(data, pos),        // The IPv4 address of the next (adjacent) BGP hop.
                    95 => DecoderHelper.ReadUInt32(data, pos),         // application Identifier 一般是应用的端口号
                    152 => DecoderHelper.ReadUInt32(data, pos),       // flowStartSeconds
                    153 => DecoderHelper.ReadUInt32(data, pos),       // flowEndSeconds
                    184 => DecoderHelper.ReadUInt32(data, pos),       // tcpSequenceNumber
                    _ => DecoderHelper.ReadUInt32(data, pos)
                };
                break;
            case 6:
                val = DecoderHelper.ParseMac(data, pos);            //Mac 地址 6字节，目前 6字节的都当作 mac 地址处理
                break;
            case 8:
                val = f.Type switch
                {
                    1 => DecoderHelper.ReadUInt32(data, pos),           //octetDeltaCount (unsigned64) - 字节增量计数（8字节）
                    2 => DecoderHelper.ReadUInt32(data, pos),           //packetDeltaCount (unsigned64) - 数据包增量计数（8字节）
                    148 => DecoderHelper.ReadUInt32(data, pos),         //flowId (unsigned64)           - 自定义字段，用于唯一标识流（8字节）
                    _ => DecoderHelper.ReadUInt64(data, pos)
                };
                break;
            case 16:
                val = DecoderHelper.ParseIPv6(data, pos);           // IPv6 地址 16字节，目前 16字节的都当作 ipv6 地址处理
                break;
            default:
                // 未知长度，保持默认字符串表示
                var dd = BitConverter.ToString(data.Slice(pos, f.Length).ToArray());
                val = $"type{f.Type}:{len}B {dd}";
                break;
        }

        return val;
    }

    private static object ParseFieldValueByType(ReadOnlySpan<byte> data, int pos, Field f)
    {
        object val;
        val = f.Type switch
        {
            1 => DecoderHelper.ReadUInt32(data, pos),           // octetDeltaCount (unsigned64) - 字节增量计数（8字节）
            2 => DecoderHelper.ReadUInt32(data, pos),           // packetDeltaCount (unsigned64) - 数据包增量计数（8字节）
            4 => (sbyte)DecoderHelper.ReadUInt8(data, pos),     // protocolIdentifier
            5 => (sbyte)DecoderHelper.ReadUInt8(data, pos),     // ipTos
            6 => DecoderHelper.ReadUInt32(data, pos),         // tcpControlBits
            7 => DecoderHelper.ReadUInt16(data, pos),         // sourceTransportPort
            8 => DecoderHelper.ParseIPv4(data, pos),          // sourceIPv4Address
            9 => DecoderHelper.ReadUInt64(data, pos),         // 可根据实际含义修改解析方法
            11 => DecoderHelper.ReadUInt16(data, pos),        // destinationTransportPort
            12 => DecoderHelper.ParseIPv4(data, pos),         // destinationIPv4Address
            14 => DecoderHelper.ReadUInt32(data, pos),        // egressInterface
            15 => DecoderHelper.ParseIPv4(data, pos),        // ipNextHopIPv4Address
            18 => DecoderHelper.ParseIPv4(data, pos),        // The IPv4 address of the next (adjacent) BGP hop.
            16 => DecoderHelper.ReadUInt32(data, pos),        // ingressInterface
            27 => DecoderHelper.ParseIPv6(data, pos),         //sourceIPv6Address	
            28 => DecoderHelper.ParseIPv6(data, pos),         //destinationIPv6Address
            33 => DecoderHelper.ReadUInt8(data, pos),            //The type field of the IGMP message type.
            61 => DecoderHelper.ReadUInt8(data, pos),         //flowDirection (1字节) 0:ingress入口流, 1:egress出口流
            82 => DecoderHelper.ReadString(data, pos, f.Length),  //short name uniquely describing an interface, eg "Eth1/0".
            94 => DecoderHelper.ReadString(data, pos, f.Length),  // application name
            95 => DecoderHelper.ReadUInt32(data, pos),         // application Identifier 一般是应用的端口号
            130 => DecoderHelper.ParseIPv4(data, pos),         //exporterIPv4Address
            131 => DecoderHelper.ParseIPv6(data, pos),         //exporterIPv6Address
            148 => DecoderHelper.ReadUInt64(data, pos),        // flowId (unsigned64) - 自定义字段，用于唯一标识流（8字节）
            150 => DecoderHelper.ReadUInt32(data, pos),       // flowStartSeconds
            151 => DecoderHelper.ReadUInt32(data, pos),       // flowEndSeconds
            152 => DecoderHelper.ReadUInt32(data, pos),       // flowStartMilliseconds
            153 => DecoderHelper.ReadUInt32(data, pos),       // flowEndMilliseconds
            154 => DecoderHelper.ReadUInt32(data, pos),       // flowStartMicroseconds
            155 => DecoderHelper.ReadUInt32(data, pos),       // flowEndMicroseconds
            184 => DecoderHelper.ReadUInt32(data, pos),       // tcpSequenceNumber
            211 => DecoderHelper.ParseIPv4(data, pos),         //collectorIPv4Address
            212 => DecoderHelper.ParseIPv6(data, pos),         //collectorIPv6Address
            _ => DecoderHelper.ReadString(data, pos, f.Length)   // 默认解析为指定长度的字符串
        };
        return val;
    }

    #endregion
}