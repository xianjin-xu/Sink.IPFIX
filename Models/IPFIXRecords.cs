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
public record TemplateSet(ushort Id, IReadOnlyList<Field> Fields);