using Sink.IPFIX.Services.TimeWindowEngine;

namespace Sink.IPFIX.Config;

public class IPFIXConfigurations
{
  public int listenUDPPort { get; set; } = 4739;

  public int udpBufferSize { get; set; } = 1024 * 1024;

  public string templateElementsFile { get; set; } = "ipfix-template-elements.json";

  public string templatePrisistFile { get; set; } = "ipfix-runtime-templates.json";

 public ushort fieldColumnSize { get; set; } = 12;

    public uint[] ignoreTemplateIds { get; set; } = Array.Empty<uint>();

   public int ReceiveChannelCapacity { get; set; } = 100000;

    public uint DebugCounter { get; set; } = 0;

   /// <summary>
   /// 时间窗口配置
   /// </summary>
   public TimeWindowConfiguration TimeWindowConfig { get; set; } = new TimeWindowConfiguration();
}