using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Sink.IPFIX.Receiver.Models
{

    public record CalcMetricsKey(string IpAddr, ushort? Port, ushort ProtoId);

    public record CalcMetricsData(CalcMetricsKey MetricsKey, CalcMetricsDataItem DataItem);

    public record CalcMetricsDataItem(long BytesLength, ulong PacketCount, uint FlowMS, int MsgCount);
}
