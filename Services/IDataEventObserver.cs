using Sink.IPFIX.Models;
using Sink.IPFIX.Receiver.Templates;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Sink.IPFIX.Receiver.Services
{
    public interface IDataEventObserver
    {
        void OnDataMessageAdded(MessageEntry entry);
    }
}
