using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Sink.IPFIX.Receiver.Config
{
    public class TemplateSchemaElement
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string DataType { get; set; } = string.Empty;
        public int Length { get; set; }
        public string Description { get; set; } = string.Empty;
    }
}
