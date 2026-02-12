using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Sink.IPFIX.Receiver.Config
{
    public static class IPFIXConstants
    {
        public const ushort Version10 = 10;

        public const ushort Version9 = 9;

        public const ushort TemplateSetId = 2;

        public const ushort OptionsTemplateSetId = 1;

        public const int HeaderLengthV10 = 16;

        public const int HeaderLengthV9 = 20;

        public const ushort DustIpAddrFieldId = 12;

        public const ushort DustPortFieldId = 11;

        public const ushort ProtocolFieldId = 4;

        public const ushort OctetDeltaCountFieldId = 1;

        public const ushort PacketDeltaCountFieldId = 2;

        public const ushort SourceIpAddrFieldId = 8;

        public const ushort FlowDirectionFieldId = 61;

        public const ushort FlowStartSysUpTimeFieldId = 22;

        public const ushort FlowEndSysUpTimeFieldId = 21;
    }
}
