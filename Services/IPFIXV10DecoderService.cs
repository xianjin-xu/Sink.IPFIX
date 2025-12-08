using Microsoft.Extensions.Logging;

using Sink.IPFIX.Models;

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Net;
using System.Text;

namespace Sink.IPFIX.Services;

public sealed class IPFIXV10DecoderService
{
    private const ushort version = 10;
    private readonly ILogger _logger;
    private readonly TemplateSchemaService _templateSchemaService;
    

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
            Version = version,
            RemoteEndPoint = remote
        };
        
        // 检查消息长度
        int declaredLength = DecodeParser.ReadUInt16(packet, 2);
        if (declaredLength > packet.Length)
        {
            _logger?.LogWarning($"IPFIX V{version} packet length mismatch: declared={declaredLength}, actual={packet.Length} from {remote}");
            return messageEntry;
        }
        
        if (declaredLength < packet.Length)
        {
            _logger?.LogInformation($"IPFIX V{version} packet larger than declared length: declared={declaredLength}, actual={packet.Length} from {remote}. Processing declared portion only.");
        }
        
        uint exportTime = DecodeParser.ReadUInt32(packet, 4);
        uint seq = DecodeParser.ReadUInt32(packet, 8);
        uint domainId = DecodeParser.ReadUInt32(packet, 12);

        messageEntry.ExportTime = exportTime;
        messageEntry.SequenceNumber = seq;
        messageEntry.DomainId = domainId;
        var time = DateTimeOffset.FromUnixTimeSeconds(exportTime).DateTime;
        if (seq % 20 == 0) {
            _logger?.LogInformation("---------------------------------------------------------------------------------------------");
            _logger?.LogInformation($"[IPFIX] V{version} Received msg-{seq} {remote} t={time:yyyy-MM-dd HH:mm:ss} domain={domainId}");
            _logger?.LogDebug($"[IPFIX] V{version} Received msg-{seq} Packet: {BitConverter.ToString(packet).Replace("-", " ")}");
        }
        

        // 只处理声明的长度部分
        int offset = 16;
        while (offset + 4 <= declaredLength && offset < declaredLength)
        {
            ushort setOrtplId = DecodeParser.ReadUInt16(packet, offset);
            ushort dataLen = DecodeParser.ReadUInt16(packet, offset + 2);
            if (dataLen < 4) break;
            
            // 确保不超出声明的长度范围
            if (offset + dataLen > declaredLength)
            {
                _logger?.LogWarning($"IPFIX V{version} msg-{seq} set length exceeds message bounds: setEnd={offset + dataLen}, messageEnd={declaredLength}");
                break;
            }

            // 剔除前面4个字节的 setOrTemplateId 和 dataLen 的 Header部分, 得到纯数据部分
            ReadOnlySpan<byte> setData = packet.AsSpan(offset + 4, dataLen - 4);

            if (seq % 20 == 0)
            {
                _logger?.LogDebug($"[IPFIX] msg-{seq} Data Body: {BitConverter.ToString(setData.ToArray()).Replace("-", " ")}");
                _logger?.LogInformation("---------------------------------------------------------------------------------------------");
            }

            switch (setOrtplId)
            {
                case 0: // Padding
                    _logger?.LogWarning($"[IPFIX][msg-{seq}] size:{dataLen} skip parse Padding by setid=0");
                    break;
                case 1: // Options Template Set
                    ParseOptionsTemplateSet(setData, domainId, messageEntry);
                    break;
                case 2: // Template Set
                    messageEntry.TemplateSet = ParseTemplateSet(seq, setData, domainId); 
                    break;
                case >= 3 and <= 255: // Reserved
                    _logger?.LogWarning($"[IPFIX][msg-{seq}] size:{dataLen} skip parse Reserved by unknow setid={setOrtplId} ");
                    break;
                case >= 256: // Data Set
                    if (setOrtplId >= short.MaxValue)
                    {
                        _logger?.LogWarning($"[IPFIX][msg-{seq}] size:{dataLen} skip parse by invalid templateId={setOrtplId} domainId={domainId}");
                    }
                    else {
                        TemplateSet? template = _templateSchemaService.GetTemplateSet(setOrtplId, domainId, version);
                        if (template == null || template?.Fields == null)
                        {
                            _logger?.LogWarning($"[IPFIX][msg-{seq}] size:{dataLen} skip parse by tplId={setOrtplId} domainId={domainId} (unknown) ");
                        }
                        else
                        {
                            messageEntry.DataRecords = ParseDataSet(template, setData);
                        }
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
            ushort optsTemplateId = DecodeParser.ReadUInt16(data, pos);
            ushort fieldCount = DecodeParser.ReadUInt16(data, pos + 2);
            ushort scopeCount = DecodeParser.ReadUInt16(data, pos + 4);
            pos += 6;
            var fields = new List<Field>(fieldCount);
            for (int i = 0; i < fieldCount; i++)
            {
                if (pos + 4 > data.Length) return;
                ushort type = DecodeParser.ReadUInt16(data, pos);
                ushort len = DecodeParser.ReadUInt16(data, pos + 2);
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
    private TemplateSet? ParseTemplateSet(uint seq, ReadOnlySpan<byte> data, uint domainId)
    {
        ushort tplId = 0;
        ushort fieldCount = 0;
        TemplateSet? templateSet = null;
        int pos = 0;
        while (pos + 4 <= data.Length)
        {
            tplId = DecodeParser.ReadUInt16(data, pos);
            fieldCount = DecodeParser.ReadUInt16(data, pos + 2);
            // Field Count字段被设置为0xFFFF（即十进制65535）；
            //没有后续的Field Specifier（字段描述符）（因为不需要定义新字段）；
            //作用：通知Collector删除之前缓存的、对应Template ID的模板（即该模板不再有效）。
            if (fieldCount >= short.MaxValue)
            {
                _logger?.LogWarning($"[IPFIX][msg-{seq}] size:{data.Length} Template Withdrawal for tplId={tplId} domainId={domainId} fieldCount={fieldCount}");
                pos += 4;
                //_templateSchemaService.RemoveTemplate(new TemplateKey(tplId, domainId, version));
                break;
            }
            else if (tplId >= short.MaxValue)
            {
                _logger?.LogWarning($"[IPFIX][msg-{seq}] size:{data.Length} TemplateId value is too big, tplId={tplId} domainId={domainId} fieldCount={fieldCount}");
                pos += 4;
                break;
            }
            else {
                pos += 4;
                var fields = new List<Field>(fieldCount);
                for (int i = 0; i < fieldCount; i++)
                {
                    if (pos + 4 > data.Length) break;
                    ushort type = DecodeParser.ReadUInt16(data, pos);
                    ushort len = DecodeParser.ReadUInt16(data, pos + 2);
                    pos += 4;
                    // 处理可变长
                    if (len == 0xFFFF) len = 0; // 实际长度在 Data 里
                    fields.Add(new Field(type, len));
                }
                var templateKey = new TemplateKey(tplId, domainId, version);
                templateSet = new TemplateSet(tplId, fields);
                _templateSchemaService.AddTemplate(templateKey, templateSet);

                // 打印模板详细信息
                _logger?.LogInformation($"[IPFIX] parse template-{tplId} domainId={domainId} fieldCount={fieldCount}");

                // 使用TemplateSchemaService获取字段名称并打印详细信息
                fields.ForEach(f => {
                    var element = _templateSchemaService.GetElement(tplId, f.Type);
                    if (element != null)
                    {
                        if (f.Length == element.Length)
                        {
                            _logger?.LogInformation($"  tpl-{tplId} {f.Type}-{element.FullName}({element.DataType})-{f.Length}");

                        }
                        else
                        {
                            _logger?.LogWarning($"  tpl-{tplId} {f.Type}-{element.FullName}({element.DataType})-{f.Length} - element length mismatch: {element.Length}");
                        }
                    }
                    else
                    {
                        _logger?.LogInformation($"  tpl-{tplId} t{f.Type}-{f.Length}");
                    }
                });
            }
        }
        return templateSet;
    }
    #endregion

    #region Data 解析
    private static List<DataRecordEntry> ParseDataSet(TemplateSet template, ReadOnlySpan<byte> data)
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
                    var changedlen = DecodeParser.ReadUInt16(data, pos);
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
                object val = ParseFieldValue(data, pos, f, len);
                //object val = ParseFieldValueByType(data, pos, f);
                // 使用TemplateSchemaService获取字段名称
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

    private static object ParseFieldValue(ReadOnlySpan<byte> data, int pos, Field f, int len)
    {
        object val;
        //先判断字段长度，然后根据字段你业务类型判断数据的值是无符号类型好事有符号类型
        switch (f.Length)
        {
            case 0:
                // 可变长度，保持默认字符串表示
                var dd0 = Encoding.UTF8.GetString(data.Slice(pos, len).ToArray());
                val = $"type{f.Type}:{len}B {dd0}";
                break;
            case 1:
                val = f.Type switch
                {
                    4 => (sbyte)DecodeParser.ReadUInt8(data, pos),     // protocolIdentifier
                    5 => (sbyte)DecodeParser.ReadUInt8(data, pos),     // ipTos
                    _ => DecodeParser.ReadUInt8(data, pos)
                };
                break;
            case 2:
                val = f.Type switch
                {
                    7 => DecodeParser.ReadUInt16(data, pos),         // sourceTransportPort
                    11 => DecodeParser.ReadUInt16(data, pos),        // destinationTransportPort
                    _ => DecodeParser.ReadUInt16(data, pos)
                };
                break;
            case 4:
                val = f.Type switch
                {
                    6 => DecodeParser.ReadUInt32(data, pos),         // tcpControlBits
                    8 => DecodeParser.ParseIPv4(data, pos),          // sourceIPv4Address
                    14 => DecodeParser.ReadUInt32(data, pos),        // egressInterface
                    12 => DecodeParser.ParseIPv4(data, pos),         // destinationIPv4Address
                    15 => DecodeParser.ParseIPv4(data, pos),        // ipNextHopIPv4Address
                    16 => DecodeParser.ReadUInt32(data, pos),        // ingressInterface
                    18 => DecodeParser.ParseIPv4(data, pos),        // The IPv4 address of the next (adjacent) BGP hop.
                    95 => DecodeParser.ReadUInt32(data, pos),         // application Identifier 一般是应用的端口号
                    152 => DecodeParser.ReadUInt32(data, pos),       // flowStartSeconds
                    153 => DecodeParser.ReadUInt32(data, pos),       // flowEndSeconds
                    184 => DecodeParser.ReadUInt32(data, pos),       // tcpSequenceNumber
                    _ => DecodeParser.ReadUInt32(data, pos)
                };
                break;
            case 6:
                val = DecodeParser.ParseMac(data, pos);            //Mac 地址 6字节，目前 6字节的都当作 mac 地址处理
                break;
            case 8:
                val = f.Type switch
                {
                    1 => DecodeParser.ReadUInt32(data, pos),   //octetDeltaCount (unsigned64) - 字节增量计数（8字节）
                    2 => DecodeParser.ReadUInt32(data, pos),   //packetDeltaCount (unsigned64) - 数据包增量计数（8字节）
                    148 => DecodeParser.ReadUInt32(data, pos), //flowId (unsigned64)   - 自定义字段，用于唯一标识流（8字节）
                    _ => DecodeParser.ReadUInt64(data, pos)
                };
                break;
            case 16:
                val = DecodeParser.ParseIPv6(data, pos);           // IPv6 地址 16字节，目前 16字节的都当作 ipv6 地址处理
                break;
            default:
                // 未知长度，保持默认字符串表示
                var dd = Encoding.UTF8.GetString(data.Slice(pos, f.Length).ToArray());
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
            1 => DecodeParser.ReadUInt32(data, pos),           // octetDeltaCount (unsigned64) - 字节增量计数（8字节）
            2 => DecodeParser.ReadUInt32(data, pos),           // packetDeltaCount (unsigned64) - 数据包增量计数（8字节）
            4 => (sbyte)DecodeParser.ReadUInt8(data, pos),     // protocolIdentifier
            5 => (sbyte)DecodeParser.ReadUInt8(data, pos),     // ipTos
            6 => DecodeParser.ReadUInt32(data, pos),         // tcpControlBits
            7 => DecodeParser.ReadUInt16(data, pos),         // sourceTransportPort
            8 => DecodeParser.ParseIPv4(data, pos),          // sourceIPv4Address
            9 => DecodeParser.ReadUInt64(data, pos),         // 可根据实际含义修改解析方法
            11 => DecodeParser.ReadUInt16(data, pos),        // destinationTransportPort
            12 => DecodeParser.ParseIPv4(data, pos),         // destinationIPv4Address
            13 => DecodeParser.ReadUInt8(data, pos),         //destinationIPv4PrefixLength
            14 => DecodeParser.ReadUInt32(data, pos),        // egressInterface
            15 => DecodeParser.ParseIPv4(data, pos),        // ipNextHopIPv4Address
            18 => DecodeParser.ParseIPv4(data, pos),        // The IPv4 address of the next (adjacent) BGP hop.
            16 => DecodeParser.ReadUInt32(data, pos),        // ingressInterface
            21 => DecodeParser.ReadUInt32(data, pos),       //flowEndSysUpTime
            22 => DecodeParser.ReadUInt32(data, pos),       //flowStartSysUpTime
            27 => DecodeParser.ParseIPv6(data, pos),         //sourceIPv6Address	
            28 => DecodeParser.ParseIPv6(data, pos),         //destinationIPv6Address
            33 => DecodeParser.ReadUInt8(data, pos),            //The type field of the IGMP message type.
            61 => DecodeParser.ReadUInt8(data, pos),         //flowDirection (1字节) 0:ingress入口流, 1:egress出口流
            82 => DecodeParser.ReadString(data, pos, f.Length),  //short name uniquely describing an interface, eg "Eth1/0".
            94 => DecodeParser.ReadString(data, pos, f.Length),  // applicationDescription
            95 => DecodeParser.ReadUInt32(data, pos),         // application Identifier 一般是应用的端口号
            96 => DecodeParser.ReadString(data, pos, f.Length),  // application name
            130 => DecodeParser.ParseIPv4(data, pos),         //exporterIPv4Address
            131 => DecodeParser.ParseIPv6(data, pos),         //exporterIPv6Address
            148 => DecodeParser.ReadUInt64(data, pos),        // flowId (unsigned64) - 自定义字段，用于唯一标识流（8字节）
            150 => DecodeParser.ReadUInt32(data, pos),       // flowStartSeconds
            151 => DecodeParser.ReadUInt32(data, pos),       // flowEndSeconds
            152 => DecodeParser.ReadUInt32(data, pos),       // flowStartMilliseconds
            153 => DecodeParser.ReadUInt32(data, pos),       // flowEndMilliseconds
            154 => DecodeParser.ReadUInt32(data, pos),       // flowStartMicroseconds
            155 => DecodeParser.ReadUInt32(data, pos),       // flowEndMicroseconds
            184 => DecodeParser.ReadUInt32(data, pos),       // tcpSequenceNumber
            211 => DecodeParser.ParseIPv4(data, pos),         //collectorIPv4Address
            212 => DecodeParser.ParseIPv6(data, pos),         //collectorIPv6Address
            225 => DecodeParser.ParseIPv4(data, pos),         //postNATSourceIPv4Address
            226 => DecodeParser.ParseIPv4(data, pos),         //postNATDestinationIPv4Address
            227 => DecodeParser.ReadUInt16(data, pos),         //postNAPTSourceTransportPort
            228 => DecodeParser.ReadUInt16(data, pos),         //postNAPTDestinationTransportPort
            233 => DecodeParser.ReadUInt8(data, pos),         //firewallEvent
            371 => DecodeParser.ReadString(data, pos, f.Length),  // user name
            _ => DecodeParser.ReadString(data, pos, f.Length)   // 默认解析为指定长度的字符串
        };
        return val;
    }

    #endregion
}