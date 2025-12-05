using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sink.IPFIX.Models;


public record OptionsTemplateSet(ushort Id, ushort ScopeCount, IReadOnlyList<Field> Fields);

/// <summary>
/// IPFIX字段定义
/// </summary>
/// <param name="Type">字段类型</param>
/// <param name="Length">字段长度</param>
public record Field(ushort Type, ushort Length);

/// <summary>
/// IPFIX模板定义
/// </summary>
/// <param name="Id">模板ID</param>
/// <param name="Fields">字段列表</param>
public record TemplateSet(ushort Id, IReadOnlyList<Field> Fields)
{
  public ushort[] GetFieldTypes() => Fields.Select(f => f.Type).ToArray();
};

public record TemplateKey(ushort TplId, uint DomainId = 0, ushort Version = 10);



// 自定义 TemplateKey 的 JsonConverter
public class TemplateKeyJsonConverter : JsonConverter<TemplateKey>
{
    public override TemplateKey ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string? text = reader.GetString();
        var arr = text?.Split('-');
        if (arr == null || arr.Length != 3)
        {
            throw new JsonException($"Invalid TemplateKey format: {text}");
        }
        ushort tplId = ushort.Parse(arr[0]);
        uint domainId = uint.Parse(arr[1]);
        ushort version = ushort.Parse(arr[2]);
        return new TemplateKey(tplId, domainId, version);
    }

    public override void WriteAsPropertyName(Utf8JsonWriter writer, TemplateKey value, JsonSerializerOptions options)
    {
        string text = $"{value.TplId}-{value.DomainId}-{value.Version}";
        writer.WritePropertyName(text);
    }

    public override TemplateKey Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        throw new NotImplementedException("此转换器仅用于字典键，请通过 WriteAsPropertyName / ReadAsPropertyName 使用。");
    }

    public override void Write(Utf8JsonWriter writer, TemplateKey value, JsonSerializerOptions options)
    {
        throw new NotImplementedException("此转换器仅用于字典键，请通过 WriteAsPropertyName / ReadAsPropertyName 使用。");
    }
}