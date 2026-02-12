# IPFIX 指标提取指南

## 概述

时间窗口引擎包含强大的指标提取功能，能够从 IPFIX 消息中自动提取和聚合各种网络流量指标。

## 支持的指标

### 基础网络指标

| 指标名称 | 描述 | 数据类型 | 字段ID |
|----------|------|----------|--------|
| sourceIPv4Address | 源IP地址 | string | 8 |
| destinationIPv4Address | 目标IP地址 | string | 12 |
| sourceTransportPort | 源端口 | ushort | 7 |
| destinationTransportPort | 目标端口 | ushort | 11 |
| protocolId | 协议ID | ushort | 4 |

### 流量统计指标

| 指标名称 | 描述 | 数据类型 | 字段ID |
|----------|------|----------|--------|
| octetDeltaCount | 字节增量计数 | ulong | 1 |
| packetDeltaCount | 数据包增量计数 | ulong | 2 |
| flowStartSysUpTime | 流开始时间 | long | 150 |
| flowEndSysUpTime | 流结束时间 | long | 151 |

## 聚合功能

### 1. 按目标分组聚合

系统自动按以下维度对流记录进行分组聚合：

```csharp
new CalcMetricsKey(
    DustIpAddr,    // 目标IP地址
    DustPort,       // 目标端口  
    ProtocolId      // 协议ID
)
```

### 2. 聚合指标计算

每个分组自动计算以下指标：

- **BytesLength**: 总字节数 (Sum of octetDeltaCount)
- **PacketCount**: 总数据包数 (Sum of packetDeltaCount)
- **FlowCount**: 流数量 (每个分组计为1个流)
- **MessageCount**: 消息数量 (分组中的记录数)

### 3. 窗口级聚合

在时间窗口级别，系统会计算：

- **TotalBytes**: 窗口内总字节数
- **TotalPackets**: 窗口内总包数
- **TotalFlows**: 窗口内总流数
- **TotalMessages**: 窗口内总消息数
- **AverageBytesPerFlow**: 平均每流字节数
- **AveragePacketsPerFlow**: 平均每流包数

### 4. IP地址分析

- **SourceIPs**: 源IP地址列表
- **DestinationIPs**: 目标IP地址列表
- **UniqueSourceCount**: 唯一源IP数量
- **UniqueDestinationCount**: 唯一目标IP数量

### 5. 流持续时间分析

- **FlowDurations**: 所有流的持续时间列表
- **AverageFlowDuration**: 平均流持续时间
- **MinFlowDuration**: 最小流持续时间
- **MaxFlowDuration**: 最大流持续时间

## 配置说明

### 启用指标提取

```json
{
  "TimeWindowConfig": {
    "EnableMetricsExtraction": true,
    "ExtractedFields": [
      "sourceIPv4Address", 
      "destinationIPv4Address", 
      "sourceTransportPort",
      "destinationTransportPort", 
      "packetDeltaCount", 
      "octetDeltaCount",
      "flowStartSysUpTime", 
      "flowEndSysUpTime"
    ]
  }
}
```

### 自定义聚合函数

```json
{
  "TimeWindowConfig": {
    "AggregationFunctions": {
      "packetDeltaCount": "Sum",
      "octetDeltaCount": "Sum",
      "sourceIPv4Address": "DistinctCount",
      "destinationIPv4Address": "DistinctCount",
      "flowDuration": "Average"
    }
  }
}
```

## 使用示例

### 1. 获取基础统计信息

```csharp
var stats = _calculateService.GetWindowStatistics(1); // 1分钟窗口
if (stats != null)
{
    Console.WriteLine($"消息数: {stats.MessageCount:N0}");
    Console.WriteLine($"字节数: {stats.TotalBytes:N0}");
    Console.WriteLine($"源IP数: {stats.SourceIPs.Count}");
    Console.WriteLine($"目标IP数: {stats.DestinationIPs.Count}");
}
```

### 2. 访问提取的指标

```csharp
if (stats.Metrics.ContainsKey("TotalBytes"))
{
    var totalBytes = (ulong)stats.Metrics["TotalBytes"];
    Console.WriteLine($"总字节数: {totalBytes:N0}");
}

if (stats.Metrics.ContainsKey("AggregatedMetrics") && 
    stats.Metrics["AggregatedMetrics"] is List<CalcMetricsDataItem> aggregatedMetrics)
{
    foreach (var item in aggregatedMetrics)
    {
        Console.WriteLine($"目标流 - 字节: {item.BytesLength}, 包: {item.PacketCount}");
    }
}
```

### 3. 实时性能监控

```csharp
var activeWindows = _calculateService.GetActiveWindows();
foreach (var window in activeWindows)
{
    var stats = _calculateService.GetWindowStatistics((int)window.WindowSize.TotalMinutes);
    if (stats != null)
    {
        var timeSpan = DateTime.UtcNow - stats.StartTime;
        var messagesPerSecond = timeSpan.TotalSeconds > 0 ? 
            stats.MessageCount / timeSpan.TotalSeconds : 0;
        
        Console.WriteLine($"{window.WindowSize.TotalMinutes}分钟窗口: {messagesPerSecond:F2} msg/sec");
    }
}
```

## 性能优化

### 1. 选择性提取

只提取需要的字段以提高性能：

```json
{
  "ExtractedFields": [
    "octetDeltaCount",
    "packetDeltaCount",
    "destinationIPv4Address"
  ]
}
```

### 2. 批量处理

系统自动使用以下优化策略：

- 批量数据持久化
- 异步后台处理
- 内存缓存管理
- 自动数据过期

### 3. 配置调优

```json
{
  "TimeWindowConfig": {
    "MaxCachedMessages": 10000,           // 最大缓存消息数
    "PersistenceBatchSize": 100,           // 持久化批次大小
    "PersistenceIntervalSeconds": 30,      // 持久化间隔
    "DataExpirationHours": 24              // 数据过期时间
  }
}
```

## 数据结构

### CalcMetricsKey

```csharp
public record CalcMetricsKey(string DustIpAddr, ushort DustPort, ushort ProtocolId);
```

### CalcMetricsDataItem

```csharp
public class CalcMetricsDataItem
{
    public ulong BytesLength { get; set; }      // 总字节数
    public ulong PacketCount { get; set; }      // 总包数
    public ulong FlowCount { get; set; }        // 流数量
    public ulong MessageCount { get; set; }     // 消息数量
}
```

## 扩展功能

### 1. 添加自定义指标

可以通过修改 `ExtractMetrics` 方法添加自定义指标：

```csharp
private void ExtractMetrics(WindowMessageData windowData)
{
    // 添加自定义指标计算
    var customMetric = CalculateCustomMetric(windowData.MessageEntry);
    windowData.ExtractedMetrics["CustomMetric"] = customMetric;
}
```

### 2. 自定义聚合函数

在配置中添加新的聚合函数：

```json
{
  "AggregationFunctions": {
    "customField": "CustomAggregationFunction"
  }
}
```

### 3. 扩展字段ID

在 `IPFIXConstants.cs` 中添加新的字段常量：

```csharp
public const ushort CustomFieldId = 256;
```

## 故障排除

### 常见问题

**Q: 指标提取为空**
A: 检查消息记录中是否包含指定字段，确认字段ID正确

**Q: 聚合数据不准确**
A: 验证时间窗口配置，检查消息时间戳是否正确

**Q: 内存使用过高**
A: 调整 `MaxCachedMessages` 和 `DataExpirationHours` 参数

### 调试技巧

1. **启用详细日志**:
   ```json
   {
     "Logging": {
       "Sink.IPFIX.Services.TimeWindowEngine": "Debug"
     }
   }
   ```

2. **检查原始数据**:
   查看 `data/raw_messages/` 目录下的原始消息文件

3. **监控性能指标**:
   定期检查窗口处理时间和队列积压情况

## 最佳实践

1. **合理选择提取字段**: 只提取业务需要的字段以节省内存
2. **配置适当的时间窗口**: 根据业务需求选择合适的窗口大小
3. **定期清理数据**: 设置合理的数据过期时间避免磁盘空间耗尽
4. **监控性能指标**: 关注处理延迟和队列积压情况
5. **使用批量操作**: 启用异步持久化以提高性能

## 总结

IPFIX 指标提取功能提供了强大而灵活的网络流量分析能力，通过自动化的指标聚合和实时计算，能够满足各种网络监控和分析需求。合理配置和使用这些功能，可以构建高效的网络流量分析系统。