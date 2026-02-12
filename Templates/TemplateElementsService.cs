using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

using Sink.IPFIX.Config;
using Sink.IPFIX.Models;
using Sink.IPFIX.Receiver.Config;

using System.Collections.Concurrent;
using System.Text.Json;

namespace Sink.IPFIX.Receiver.Templates;


public class TemplateElementsService: IDisposable
{
    private readonly bool skipDomainWhenTemplateKey = true;
    private ILogger logger;
    private IPFIXConfigurations ipfixConfig;

    /// <summary>
    /// 模板添加事件
    /// </summary>
    public event IPFIXTemplateEventHandler TemplateAddEvents;
    private TemplateEventObserver eventObserver;
    private Dictionary<ushort, Dictionary<ushort, TemplateElement>> templateElementsDic;

    // (version,domainId,templateId) -> Template
    private readonly ConcurrentDictionary<TemplateKey, TemplateSet> _runtimeOfTemplates = new();
    private readonly ConcurrentDictionary<TemplateKey, OptionsTemplateSet> _optsTemplates = new();

    private ConcurrentDictionary<ushort, string[]> _runtimeTemplateNames = new();

    private object lockTemplatePrisistFile = new object();
    private string templatePrisistFile => ipfixConfig.templatePrisistFile;
    private string templateElementsFile => ipfixConfig.templateElementsFile;

    public TemplateElementsService(
        ILogger<TemplateElementsService> logger,
        IPFIXConfigurations ipfixConfigurations,
        TemplateEventObserver eventObserver)
    {
        this.logger = logger;
        ipfixConfig = ipfixConfigurations;
        LoadSchema();
        LoadTemplateCachedFile();

        // 注册模板打印观察者
        this.eventObserver = eventObserver;
        TemplateAddEvents += eventObserver.OnTemplateAdded;
    }

    private void LoadSchema()
    {
        try
        {
            var jsonString = File.ReadAllText(templateElementsFile);
            var jsonOptions = new JsonSerializerOptions();
            jsonOptions.PropertyNameCaseInsensitive = true;
            var list = JsonSerializer.Deserialize<List<TemplateSchema>>(jsonString, jsonOptions);
            if (list != null)
            {
                templateElementsDic = list.ToDictionary(list => list.Id, list => list.Elements.ToDictionary(el => el.Id, el => el));
            }
            else
            {
                templateElementsDic = new Dictionary<ushort, Dictionary<ushort, TemplateElement>>();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Failed to load IPFIX template elements file {ipfixConfig.templateElementsFile}, exception: {ex.Message}");
        }
    }

    private void LoadTemplateCachedFile()
    {
        if (File.Exists(templatePrisistFile))
        {
            logger.LogInformation($"Loading IPFIX runtime cached templates from file: {templatePrisistFile}");
            try
            {
                var jsonString = File.ReadAllText(templatePrisistFile);
                var jsonOptions = new JsonSerializerOptions();
                jsonOptions.PropertyNameCaseInsensitive = true;
                jsonOptions.Converters.Add(new TemplateKeyJsonConverter());
                var dict = JsonSerializer.Deserialize<Dictionary<TemplateKey, TemplateSet>>(jsonString, jsonOptions);
                if (dict != null)
                {
                    foreach (var kvp in dict)
                    {
                        _runtimeOfTemplates[kvp.Key] = kvp.Value;
                        logger.LogInformation($"Loaded cached template: TplId={kvp.Key.TplId}, DomainId={kvp.Key.DomainId}, Version={kvp.Key.Version}, FieldsCount={kvp.Value.Fields.Count}");
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"Failed to load IPFIX runtime cached templates file {ipfixConfig.templatePrisistFile}, exception: {ex.Message}");
            }
        }
        else
        {
            logger.LogInformation($"IPFIX runtime cached templates file {templatePrisistFile} does not exist.");
        }
    }

    public void SaveTemplateCacheFile()
    {
        try
        {
            var jsonOptions = new JsonSerializerOptions
            {
                Converters = { new TemplateKeyJsonConverter() },
                WriteIndented = true
            };
            var jsonString = JsonSerializer.Serialize(_runtimeOfTemplates.ToDictionary(kvp => kvp.Key, kvp => kvp.Value), jsonOptions);
            lock (lockTemplatePrisistFile)
            {
                File.WriteAllText(templatePrisistFile, jsonString);
            }

            logger.LogInformation($"Saved IPFIX runtime cached templates to file: {templatePrisistFile}");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Failed to save IPFIX runtime cached templates to file {templatePrisistFile}, exception: {ex.Message}");
        }
    }

    public void AddTemplate(TemplateKey templateKey, TemplateSet templateSet, uint msgSeqNumber)
    {
        if (skipDomainWhenTemplateKey) {
            templateKey = new TemplateKey(templateKey.TplId, 0, templateKey.Version);
        }
        _runtimeOfTemplates[templateKey] = templateSet;

        SaveTemplateCacheFile();

        // 触发模板添加事件
        OnTemplateAdded(new TemplateEventArgs(templateKey, templateSet, msgSeqNumber));
    }

    /// <summary>
    /// 触发模板添加事件
    /// </summary>
    /// <param name="e">事件参数</param>
    protected virtual void OnTemplateAdded(TemplateEventArgs e)
    {
        this.TemplateAddEvents?.Invoke(this, e);
    }

    public TemplateSet? GetTemplateSet(TemplateKey templateKey)
    {
        if (skipDomainWhenTemplateKey) {
            templateKey = new TemplateKey(templateKey.TplId, 0, templateKey.Version);
        }
        if (_runtimeOfTemplates.TryGetValue(templateKey, out var templateSet) && templateSet != null) {
            return templateSet;
        } else {
            //尝试取出模板中的最后一个匹配的
            return _runtimeOfTemplates.Where(x => x.Key.TplId == templateKey.TplId && x.Key.Version == templateKey.Version)
                .Select(x => x.Value)
                .LastOrDefault();
        }
    }

    public TemplateSet? GetTemplateSet(ushort tplId, uint domainId = 0, ushort version = 10)
    {
        var templateKey = new TemplateKey(tplId, domainId, version);
        return GetTemplateSet(templateKey);
    }


    public void AddOptionsTemplate(TemplateKey templateKey, OptionsTemplateSet optionsTemplateSet)
    {
        if (skipDomainWhenTemplateKey)
        {
            templateKey = new TemplateKey(templateKey.TplId, 0, templateKey.Version);
        }

        _optsTemplates[templateKey] = optionsTemplateSet;
    }

    public TemplateElement? GetElement(ushort tplId, ushort fieldId)
    {
        var xId = templateElementsDic.ContainsKey(tplId) ? tplId : (ushort)0;
        if (templateElementsDic.TryGetValue(xId, out Dictionary<ushort, TemplateElement>? elementDic) && elementDic != null)
        {
            return elementDic.TryGetValue(fieldId, out var element) ? element : null;
        }
        return null;
    }

    /// <summary>
    /// 根据模板Id获取运行时已经发送过来的元素名称列表
    /// </summary>
    /// <param name="tplId"></param>
    /// <returns></returns>
    public string[] GetRunTimeElementNames(ushort tplId, uint domainId, ushort version)
    {
        if (_runtimeTemplateNames.TryGetValue(tplId, out string[]? rstNames) && rstNames != null) {
            return rstNames;
        }
        var templateSet = GetTemplateSet(tplId, domainId, version);
        if (templateSet != null)
        {
            var typeIds = templateSet.GetFieldTypes();
            var xId = templateElementsDic.ContainsKey(tplId) ? tplId : (ushort)0;
            if (templateElementsDic.TryGetValue(xId, out var elementList) && elementList != null)
            {
                List<string> names = new List<string>();
                foreach (var typeId in typeIds)
                {
                    if (elementList.TryGetValue(typeId, out var element))
                    {
                        names.Add(element.Name);
                    }
                    else
                    {
                        names.Add($"t{typeId}");
                    }
                }
                _runtimeTemplateNames[tplId] = names.ToArray();
                return names.ToArray();

            }
        }
        return Array.Empty<string>();
    }

    public string GetElementName(ushort tplId, ushort fieldId)
    {
        var element = GetElement(tplId, fieldId);
        return element != null ? element.Name : $"t{fieldId}";
    }

    public void Dispose()
    {
        this.TemplateAddEvents -= eventObserver.OnTemplateAdded;
        _runtimeOfTemplates.Clear();
        _optsTemplates.Clear();
        _runtimeTemplateNames.Clear();
    }
}