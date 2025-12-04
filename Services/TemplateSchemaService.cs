using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

using Sink.IPFIX.Config;
using Sink.IPFIX.Receiver.Config;

using System.Text.Json;

namespace Sink.IPFIX.Services;


public class TemplateSchemaService
{
    private readonly Dictionary<int, TemplateSchemaElement> _elements = new();
    private ILogger logger;
    private IPFIXConfigurations ipfixConfig;

    public TemplateSchemaService(ILogger<TemplateSchemaService> logger, IConfiguration configuration)
    {
        this.logger = logger;
        this.ipfixConfig = configuration.GetSection("IPFIX").Get<IPFIXConfigurations>()!;
        LoadSchema(ipfixConfig.templateElementsFile);
    }
    
    private void LoadSchema(string templateElementsFile)
    {
        try
        {
            var jsonString = File.ReadAllText(templateElementsFile);
            var elements = JsonSerializer.Deserialize<List<TemplateSchemaElement>>(jsonString);
            
            if (elements != null)
            {
                foreach (var element in elements)
                {
                    _elements[element.Id] = element;
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Failed to load IPFIX template elements file {ipfixConfig.templateElementsFile}, exception: {ex.Message}");
        }
    }
    
    public TemplateSchemaElement? GetElement(int id)
    {
        return _elements.TryGetValue(id, out var element) ? element : null;
    }
    
    public string GetElementName(int id)
    {
        return _elements.TryGetValue(id, out var element) ? element.Name : $"t{id}";
    }
}