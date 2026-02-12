//using Sink.IPFIX.Models;
//using Sink.IPFIX.Services;

//using System;
//using System.Collections.Generic;
//using System.Linq;
//using System.Net;
//using System.Text;
//using System.Threading.Tasks;

//namespace Sink.IPFIX.Receiver
//{
//    public class TestProgram
//    {
//        public static void Main()
//        {
//            byte[] data = new byte[]
//            {
//                0x00, 0x0A, 0x00, 0x94, 0x69, 0x32, 0xA1, 0x87, 0x00, 0x83, 0xB2, 0xEC, 0x00, 0x00, 0x00, 0x00,
//                0x01, 0x01, 0x00, 0x84, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x28, 0x00, 0x00, 0x00, 0x00,
//                0x00, 0x00, 0x00, 0x01, 0x06, 0x00, 0x00, 0x01, 0x00, 0x00, 0xC7, 0xD9, 0xAC, 0x1D, 0x40, 0x11,
//                0x00, 0x00, 0x00, 0x0E, 0x04, 0x04, 0xAC, 0x1D, 0x40, 0x81, 0x00, 0x00, 0x00, 0x0E, 0x71, 0x32,
//                0xF0, 0xBA, 0x71, 0x32, 0xF0, 0xB9, 0x03, 0x74, 0x63, 0x70, 0x01, 0x00, 0x00, 0x00, 0x00, 0xDA,
//                0x1A, 0xC2, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
//                0x00, 0x00, 0x06, 0x00, 0x01, 0x01, 0x00, 0x00, 0xC7, 0xD9, 0xAC, 0x1D, 0x40, 0x11, 0x00, 0x00,
//                0x00, 0x0E, 0x04, 0x04, 0xAC, 0x1D, 0x40, 0x81, 0x00, 0x00, 0x00, 0x0E, 0x71, 0x32, 0xF0, 0xBA,
//                0x71, 0x32, 0xF0, 0xB9, 0x03, 0x74, 0x63, 0x70, 0x01, 0x00, 0x00, 0x00, 0x00, 0xDA, 0x1A, 0xC2,
//                0x00, 0x00, 0x00
//            };

//            var fields = new List<Field>
//                {
//                    new Field(1, 8 ),    // sourceIPv4Address
//                    new Field (2, 8 ),   // destinationIPv4Address
//                    new Field (4, 1 ),    // sourceTransportPort
//                    new Field (5, 1 ),   // destinationTransportPort
//                    new Field (61, 1 ),    // protocolIdentifier
//                    new Field (233, 1 ),    // ipTos
//                    new Field (6, 2 ),    // octetDeltaCount
//                    new Field (7, 2 ),     // packetDeltaCount
//                    new Field (8, 4 ),
//                    new Field (10, 4 ),
//                    new Field (11, 2 ),
//                    new Field (12, 4 ),
//                    new Field (14, 4 ),
//                    new Field (21, 4 ),
//                    new Field (22, 4 ),
//                    new Field (96, 0 ),
//                    new Field (148, 8 ),
//                    new Field (371, 0 ),
//                };

//            TemplateSet template = new TemplateSet(257, fields);
//            var rst = ParseDataSet(template, data);

//            Console.ReadLine();
//        }


//        private static List<DataRecordEntry> ParseDataSet(TemplateSet template, ReadOnlySpan<byte> data)
//        {
//            List<DataRecordEntry> rst = new List<DataRecordEntry>();
//            int pos = 0;
//            bool isBreakWhile = false;
//            while (pos < data.Length)
//            {
//                if (isBreakWhile) break;
//                Dictionary<ushort, object>? record = new Dictionary<ushort, object>();

//                foreach (var f in template.Fields)
//                {
//                    if (pos >= data.Length)
//                    {
//                        record[f.Type] = null;
//                        isBreakWhile = true;
//                        break;
//                    }
//                    int len = f.Length;
//                    if (len == 0)
//                    {
//                        // 如果模板定义的字段长度为0，则表示该字段是可变长度，需要先读取长度信息
//                        if (pos + 2 > data.Length) break;
//                        var changedlen = DecodeParser.ReadUInt16(data, pos);
//                        pos += 2;

//                        if (changedlen == 0)
//                        {
//                            record[f.Type] = null;
//                            continue;   // 空数据，跳过解析（不读取数据）
//                        }
//                        else
//                        {
//                            len = changedlen;
//                        }
//                    }

//                    if (pos + len > data.Length)
//                    {
//                        record[f.Type] = null;
//                        isBreakWhile = true;
//                        break;
//                    }
//                    object val = ParseFieldValue(data, pos, f, len);
//                    //object val = ParseFieldValueByType(data, pos, f);
//                    // 使用TemplateSchemaService获取字段名称
//                    record[f.Type] = val;
//                    pos += len;
//                }

//                // 添加到消息条目中
//                rst.Add(new DataRecordEntry
//                {
//                    TemplateId = template.Id,
//                    FieldValues = record
//                });
//            }
//            return rst;
//        }

//        private static object ParseFieldValue(ReadOnlySpan<byte> data, int pos, Field f, int len)
//        {
//            object val;
//            //先判断字段长度，然后根据字段你业务类型判断数据的值是无符号类型好事有符号类型
//            switch (f.Length)
//            {
//                case 1:
//                    val = f.Type switch
//                    {
//                        4 => (sbyte)DecodeParser.ReadUInt8(data, pos),     // protocolIdentifier
//                        5 => (sbyte)DecodeParser.ReadUInt8(data, pos),     // ipTos
//                        _ => DecodeParser.ReadUInt8(data, pos)
//                    };
//                    break;
//                case 2:
//                    val = f.Type switch
//                    {
//                        7 => DecodeParser.ReadUInt16(data, pos),         // sourceTransportPort
//                        11 => DecodeParser.ReadUInt16(data, pos),        // destinationTransportPort
//                        _ => DecodeParser.ReadUInt16(data, pos)
//                    };
//                    break;
//                case 4:
//                    val = f.Type switch
//                    {
//                        6 => DecodeParser.ReadUInt32(data, pos),         // tcpControlBits
//                        8 => DecodeParser.ParseIPv4(data, pos),          // sourceIPv4Address
//                        14 => DecodeParser.ReadUInt32(data, pos),        // egressInterface
//                        12 => DecodeParser.ParseIPv4(data, pos),         // destinationIPv4Address
//                        15 => DecodeParser.ParseIPv4(data, pos),        // ipNextHopIPv4Address
//                        16 => DecodeParser.ReadUInt32(data, pos),        // ingressInterface
//                        18 => DecodeParser.ParseIPv4(data, pos),        // The IPv4 address of the next (adjacent) BGP hop.
//                        95 => DecodeParser.ReadUInt32(data, pos),         // application Identifier 一般是应用的端口号
//                        152 => DecodeParser.ReadUInt32(data, pos),       // flowStartSeconds
//                        153 => DecodeParser.ReadUInt32(data, pos),       // flowEndSeconds
//                        184 => DecodeParser.ReadUInt32(data, pos),       // tcpSequenceNumber
//                        _ => DecodeParser.ReadUInt32(data, pos)
//                    };
//                    break;
//                case 6:
//                    val = DecodeParser.ParseMac(data, pos);            //Mac 地址 6字节，目前 6字节的都当作 mac 地址处理
//                    break;
//                case 8:
//                    val = f.Type switch
//                    {
//                        1 => DecodeParser.ReadUInt32(data, pos),           //octetDeltaCount (unsigned64) - 字节增量计数（8字节）
//                        2 => DecodeParser.ReadUInt32(data, pos),           //packetDeltaCount (unsigned64) - 数据包增量计数（8字节）
//                        148 => DecodeParser.ReadUInt32(data, pos),         //flowId (unsigned64)           - 自定义字段，用于唯一标识流（8字节）
//                        _ => DecodeParser.ReadUInt64(data, pos)
//                    };
//                    break;
//                case 16:
//                    val = DecodeParser.ParseIPv6(data, pos);           // IPv6 地址 16字节，目前 16字节的都当作 ipv6 地址处理
//                    break;
//                default:
//                    // 未知长度，保持默认字符串表示
//                    var dd = Encoding.UTF8.GetString(data.Slice(pos, f.Length).ToArray());
//                    val = $"type{f.Type}:{len}B {dd}";
//                    break;
//            }

//            return val;
//        }
//    }
//}
