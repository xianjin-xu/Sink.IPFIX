using Microsoft.Extensions.Logging;

using Sink.IPFIX.Models;

namespace Sink.IPFIX.Receiver.Templates;

public class TemplateEventObserver : ITemplateEventObserver
{
    private readonly ILogger _logger;

    public TemplateEventObserver(ILogger<TemplateEventObserver> logger)
    {
        _logger = logger;
    }

    public void OnTemplateAdded(TemplateElementsService templateService, TemplateEventArgs e)
    {
        var tplId = e.TemplateKey.TplId;
        var domainId = e.TemplateKey.DomainId;
        var fieldCount = e.FieldCount;

        // 打印模板基本信息
        _logger?.LogInformation($"[IPFIX] msg-{e.MsgSeqNumber} parse template-{tplId} domainId={domainId} fieldCount={fieldCount}");

        // 使用TemplateSchemaService获取字段名称并打印详细信息
        if (e.TemplateSet.Fields != null)
        {
            foreach (var f in e.TemplateSet.Fields)
            {
                var element = templateService.GetElement(tplId, f.Type);
                if (element != null)
                {
                    if (f.Length == element.Length)
                    {
                        _logger?.LogInformation($"msg-{e.MsgSeqNumber}  tpl-{tplId} {f.Type}-{element.FullName}({element.DataType})-{f.Length}");
                    }
                    else
                    {
                        _logger?.LogWarning($"msg-{e.MsgSeqNumber}  tpl-{tplId} {f.Type}-{element.FullName}({element.DataType})-{f.Length} - element length mismatch: {element.Length}");
                    }
                }
                else
                {
                    _logger?.LogInformation($"msg-{e.MsgSeqNumber}  tpl-{tplId} t{f.Type}-{f.Length}");
                }
            }
        }
    }
}