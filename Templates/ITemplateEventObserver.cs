namespace Sink.IPFIX.Receiver.Templates;

/// <summary>
/// 模板观察者接口
/// </summary>
public interface ITemplateEventObserver
{
    /// <summary>
    /// 处理模板添加事件
    /// </summary>
    /// <param name="sender">事件发送者</param>
    /// <param name="e">事件参数</param>
    void OnTemplateAdded(TemplateElementsService templateService, TemplateEventArgs e);
}

public delegate void IPFIXTemplateEventHandler(TemplateElementsService templateService, TemplateEventArgs e);