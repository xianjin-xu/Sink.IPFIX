using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Sink.IPFIX.Receiver.Config;


public class TemplateElement
{
  public ushort Id { get; set; }
  public string Name { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;

    public string DataType { get; set; } = string.Empty;
  public ushort Length { get; set; }
  public string Description { get; set; } = string.Empty;
}

public class TemplateSchema
{
  public ushort Id { get; set; }

  public List<TemplateElement> Elements { get; set; } = new();
}
