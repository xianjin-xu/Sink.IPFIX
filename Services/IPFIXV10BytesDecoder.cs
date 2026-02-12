using Microsoft.Extensions.Logging;

using Sink.IPFIX.Models;

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Net;
using System.Text;
using Sink.IPFIX.Receiver.Templates;

namespace Sink.IPFIX.Services;

public sealed class IPFIXV10BytesDecoder : BaseBytesDecoder
{
    private const ushort version = 10;
    private readonly ILogger _logger;
    private readonly TemplateElementsService _templateSchemaService;
    

    private readonly ConcurrentDictionary<(uint, ushort), OptionsTemplate> _optsTemplates = new();
    
    public record OptionsTemplate(ushort Id, ushort ScopeCount, IReadOnlyList<Field> Fields);
    
    public IPFIXV10BytesDecoder(ILogger<IPFIXV10BytesDecoder> logger, TemplateElementsService templateSchemaService)
    {
        _logger = logger;
        _templateSchemaService = templateSchemaService;
    }

    public override Header ParseHeader(byte[] packet, IPEndPoint remote)
    {
        var header = new Header
        {
            Version = version
        };
        
        // 检查消息长度
        int declaredLength = ValueBytesParser.ReadUInt16(packet, 2);
        if (declaredLength > packet.Length)
        {
            _logger?.LogWarning($"IPFIX V{version} packet length mismatch: declared={declaredLength}, actual={packet.Length} from {remote}");
            return header;
        }
        
        header.Length = (ushort)declaredLength;
        header.ExportTime = ValueBytesParser.ReadUInt32(packet, 4);
        header.SeqNumber = ValueBytesParser.ReadUInt32(packet, 8);
        header.DomainId = ValueBytesParser.ReadUInt32(packet, 12);
        
        if (declaredLength < packet.Length)
        {
            _logger?.LogInformation($"IPFIX V{version} packet larger than declared length: declared={declaredLength}, actual={packet.Length} from {remote}. Processing declared portion only.");
        }
        
        var time = DateTimeOffset.FromUnixTimeSeconds(header.ExportTime).DateTime;
        if (header.SeqNumber % 20 == 0) {
            _logger?.LogInformation("---------------------------------------------------------------------------------------------");
            _logger?.LogInformation($"[IPFIX] V{version} Received msg-{header.SeqNumber} {remote} t={time:yyyy-MM-dd HH:mm:ss} domain={header.DomainId}");
            _logger?.LogDebug($"[IPFIX] V{version} Received msg-{header.SeqNumber} Packet: {BitConverter.ToString(packet).Replace("-", " ")}");
        }
        
        return header;
    }

    public MessageEntry OnPacket(byte[] packet, IPEndPoint remote)
    {
        var header = ParseHeader(packet, remote);
        
        var messageEntry = new MessageEntry
        {
            Header = header,
            RemoteAddress = remote.Address.MapToIPv4().ToString(),
            RemotePort = (ushort)remote.Port
        };
        
        if (header.Length == 0) return messageEntry;
        

        // 只处理声明的长度部分
        int offset = 16;
        while (offset + 4 <= header.Length && offset < header.Length)
        {
            header.SetId = ValueBytesParser.ReadUInt16(packet, offset);
            header.SetLength = ValueBytesParser.ReadUInt16(packet, offset + 2);
            if (header.SetLength < 4) break;
            
            // 确保不超出声明的长度范围
            if (offset + header.SetLength > header.Length)
            {
                _logger?.LogWarning($"IPFIX V{version} msg-{header.SeqNumber} set length exceeds message bounds: setEnd={offset + header.SetLength}, messageEnd={header.Length}");
                break;
            }

            // 剔除前面4个字节的 setOrTemplateId 和 dataLen 的 Header部分, 得到纯数据部分
            ReadOnlySpan<byte> setData = packet.AsSpan(offset + 4, header.SetLength - 4);

            if (header.SeqNumber % 20 == 0)
            {
                _logger?.LogDebug($"[IPFIX] msg-{header.SeqNumber} Data Body: {BitConverter.ToString(setData.ToArray()).Replace("-", " ")}");
                _logger?.LogInformation("---------------------------------------------------------------------------------------------");
            }

            switch (header.SetId)
            {
                case 0: // Padding
                    _logger?.LogWarning($"[IPFIX][msg-{header.SeqNumber}] size:{header.SetLength} skip parse Padding by setid=0");
                    break;
                case 1: // Options Template Set
                    ParseOptionsTemplateSet(setData, header.DomainId, messageEntry);
                    break;
                case 2: // Template Set
                    messageEntry.TemplateSet = ParseTemplateSet(header.SeqNumber, setData, header.DomainId); 
                    break;
                case >= 3 and <= 255: // Reserved
                    _logger?.LogWarning($"[IPFIX][msg-{header.SeqNumber}] size:{header.SetLength} skip parse Reserved by unknow setid={header.SetId} ");
                    break;
                case >= 256: // Data Set
                    if (header.SetId >= short.MaxValue)
                    {
                        _logger?.LogWarning($"[IPFIX][msg-{header.SeqNumber}] size:{header.SetLength} skip parse by invalid templateId={header.SetId} domainId={header.DomainId}");
                    }
                    else {
                        TemplateSet? template = _templateSchemaService.GetTemplateSet(header.SetId, header.DomainId, version);
                        if (template == null || template?.Fields == null)
                        {
                            _logger?.LogWarning($"[IPFIX][msg-{header.SeqNumber}] size:{header.SetLength} skip parse by tplId={header.SetId} domainId={header.DomainId} (unknown) ");
                        }
                        else
                        {
                            messageEntry.DataRecords = ParseDataSet(template, setData);
                        }
                    }
                    break;
            }

            offset += header.SetLength;
        }

        return messageEntry;
    }

    public override void ParseOptionsTemplateSet(ReadOnlySpan<byte> data, uint domainId, MessageEntry messageEntry)
    {
        int pos = 0;
        while (pos + 6 <= data.Length)
        {
            ushort optsTemplateId = ValueBytesParser.ReadUInt16(data, pos);
            ushort fieldCount = ValueBytesParser.ReadUInt16(data, pos + 2);
            ushort scopeCount = ValueBytesParser.ReadUInt16(data, pos + 4);
            pos += 6;
            var fields = new List<Field>(fieldCount);
            for (int i = 0; i < fieldCount; i++)
            {
                if (pos + 4 > data.Length) return;
                ushort type = ValueBytesParser.ReadUInt16(data, pos);
                ushort len = ValueBytesParser.ReadUInt16(data, pos + 2);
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
    public override TemplateSet? ParseTemplateSet(uint seq, ReadOnlySpan<byte> data, uint domainId)
    {
        ushort tplId = 0;
        ushort fieldCount = 0;
        TemplateSet? templateSet = null;
        int pos = 0;
        while (pos + 4 <= data.Length)
        {
            tplId = ValueBytesParser.ReadUInt16(data, pos);
            fieldCount = ValueBytesParser.ReadUInt16(data, pos + 2);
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
                _logger?.LogWarning($"[IPFIX][msg-{seq}] size:{data.Length} TemplateId is too big, tplId={tplId} domainId={domainId} fieldCount={fieldCount}");
                pos += 4;
                break;
            }
            else {
                pos += 4;
                var fields = new List<Field>(fieldCount);
                for (int i = 0; i < fieldCount; i++)
                {
                    if (pos + 4 > data.Length) break;
                    ushort type = ValueBytesParser.ReadUInt16(data, pos);
                    ushort len = ValueBytesParser.ReadUInt16(data, pos + 2);
                    pos += 4;
                    // 处理可变长
                    if (len == 0xFFFF) len = 0; // 实际长度在 Data 里
                    fields.Add(new Field(type, len));
                }
                var templateKey = new TemplateKey(tplId, domainId, version);
                templateSet = new TemplateSet(tplId, fields);
                _templateSchemaService.AddTemplate(templateKey, templateSet, seq);
            }
        }
        return templateSet;
    }
    #endregion

    #region Data 解析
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
                var isChangedLen = false;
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
                        isChangedLen = true;
                    }
                }

                if (pos + len > data.Length)
                {
                    record[f.Type] = "";
                    isBreakWhile = true;
                    break;
                }
                object val = ParseFieldValueByLen(data, pos, f, len);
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

    #endregion
}