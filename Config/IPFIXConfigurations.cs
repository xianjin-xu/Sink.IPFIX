namespace Sink.IPFIX.Config;

public class IPFIXConfigurations
{
  public int listenUDPPort { get; set; } = 4739;

  public int receiveBufferSize { get; set; } = 1024 * 1024;

  public string templateElementsFile { get; set; } = "ipfix-template-elements.json";

  public string templatePrisistFile { get; set; } = "ipfix-runtime-templates.json";

 public ushort fieldColumnSize { get; set; } = 12;

    public uint[] ignoreTemplateIds { get; set; } = Array.Empty<uint>();
   
}