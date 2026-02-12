# 时间窗口计算引擎文档

## 概述

时间窗口计算引擎是一个高性能的多级时间窗口数据聚合系统，采用装饰器模式设计，支持多种时间窗口步长的实时统计和历史数据查询。

## 架构设计

### 核心组件

1. **ITimeWindowEngine** - 时间窗口引擎接口
2. **TimeWindowEngine** - 基础时间窗口引擎实现
3. **AggregatedTimeWindowEngine** - 聚合时间窗口引擎（装饰器）
4. **WindowCache** - 窗口缓存管理器
5. **WindowData** - 窗口数据结构

### 装饰器模式

```
IPFIXCalculateService
    ↓
AggregatedTimeWindowEngine (装饰器)
    ↓  
TimeWindowEngine (基础实现)
```

## 功能特性

### 1. 多级窗口支持
- **基础窗口**: 1分钟（可配置）
- **聚合窗口**: 10分钟、30分钟、1小时等（可配置）
- **自动聚合**: 基础窗口自动聚合成上级窗口

### 2. 实时计算
- 消息实时处理
- 多窗口并行计算
- 异步持久化支持

### 3. 数据存储
- 原始消息保存（可选）
- 窗口统计数据持久化
- 历史数据查询

### 4. 性能优化
- Channel 消息队列
- 内存缓存管理
- 批量数据持久化
- 自动过期清理

## 配置说明

### appsettings.json 配置

```json
{
  "IPFIX": {
    "TimeWindowConfig": {
      "Enabled": true,                              // 是否启用时间窗口计算
      "SaveRawMessages": true,                      // 是否保存原始消息数据
      "RawMessageSavePath": "data/raw_messages",    // 原始消息保存路径
      "WindowSteps": [ 1, 10, 30, 60 ],            // 时间窗口步长（分钟）
      "BaseWindowSizeMinutes": 1,                  // 基础窗口大小（分钟）
      "DataExpirationHours": 24,                    // 数据过期时间（小时）
      "MaxCachedMessages": 10000,                   // 最大缓存消息数
      "EnableAsyncPersistence": true,               // 是否启用异步持久化
      "PersistenceBatchSize": 100,                  // 持久化批次大小
      "PersistenceIntervalSeconds": 30,             // 持久化间隔（秒）
      "EnableMetricsExtraction": true,              // 是否启用指标提取
      "ExtractedFields": [                          // 要提取的字段
        "sourceIPv4Address", 
        "destinationIPv4Address", 
        "sourceTransportPort",
        "destinationTransportPort", 
        "packetDeltaCount", 
        "octetDeltaCount",
        "flowStartSysUpTime", 
        "flowEndSysUpTime"
      ],
      "AggregationFunctions": {                     // 聚合函数配置
        "packetDeltaCount": "Sum",
        "octetDeltaCount": "Sum",
        "sourceIPv4Address": "DistinctCount",
        "destinationIPv4Address": "DistinctCount",
        "flowDuration": "Average"
      }
    }
  }
}
```

### 聚合函数支持

| 函数名 | 描述 | 示例 |
|--------|------|------|
| Sum | 求和 | 数据包总数、字节总数 |
| Average/Avg | 平均值 | 平均流持续时间 |
| Min | 最小值 | 最小数据包大小 |
| Max | 最大值 | 最大数据包大小 |
| Count | 计数 | 消息数量 |
| DistinctCount | 去重计数 | 唯一IP地址数量 |

## 使用方法

### 1. 基本使用

```csharp
// 在服务中注入 IPFIXCalculateService
public class YourService
{
    private readonly IPFIXCalculateService _calculateService;

    public YourService(IPFIXCalculateService calculateService)
    {
        _calculateService = calculateService;
    }

    // 获取窗口统计
    public void GetStatistics()
    {
        // 获取最近1分钟统计
        var oneMinStats = _calculateService.GetWindowStatistics(1);
        
        // 获取最近10分钟统计
        var tenMinStats = _calculateService.GetWindowStatistics(10);
        
        // 获取所有活跃窗口
        var activeWindows = _calculateService.GetActiveWindows();
    }
}
```

### 2. 查询历史数据

```csharp
// 查询特定时间的窗口数据
var historicalTime = DateTime.UtcNow.AddMinutes(-30);
var historicalStats = _calculateService.GetWindowStatistics(1, historicalTime);
```

### 3. 性能监控

```csharp
// 监控窗口性能
foreach (var window in _calculateService.GetActiveWindows())
{
    var stats = _calculateService.GetWindowStatistics((int)window.WindowSize.TotalMinutes);
    if (stats != null)
    {
        var rate = stats.MessageCount / (stats.EndTime - stats.StartTime).TotalSeconds;
        Console.WriteLine($"处理速率: {rate:F2} msg/sec");
    }
}
```

## 数据结构

### WindowStatistics

```csharp
public class WindowStatistics
{
    public TimeSpan WindowSize { get; set; }           // 窗口大小
    public DateTime StartTime { get; set; }            // 开始时间
    public DateTime EndTime { get; set; }              // 结束时间
    public long MessageCount { get; set; }             // 消息数量
    public long TotalBytes { get; set; }               // 总字节数
    public Dictionary<string, object> Metrics { get; set; } // 聚合指标
    public List<string> SourceIPs { get; set; }         // 源IP列表
    public List<string> DestinationIPs { get; set; }    // 目标IP列表
    public TimeSpan ProcessingTime { get; set; }       // 处理时间
}
```

## 性能特性

### 1. 内存管理
- 自动清理过期窗口数据
- 可配置最大缓存消息数量
- 高效的数据结构设计

### 2. 并发处理
- Channel 支持多生产者多消费者
- 无锁数据结构优化
- 异步IO操作

### 3. 持久化策略
- 批量数据写入
- 异步后台持久化
- 压缩存储支持

## 监控和调试

### 1. 日志输出
- 窗口统计信息定期输出
- 错误和性能警告
- 聚合计算进度

### 2. 性能指标
- 消息处理速率
- 队列积压情况
- 内存使用情况

### 3. 健康检查
- 窗口数据一致性
- 持久化状态
- 聚合计算延迟

## 扩展性

### 1. 自定义聚合函数
可以通过配置添加新的聚合函数：

```csharp
// 在配置中添加自定义聚合
"CustomAggregationFunctions": {
    "customField": "CustomFunction"
}
```

### 2. 新窗口步长
在 `WindowSteps` 数组中添加新的步长：

```json
"WindowSteps": [ 1, 5, 10, 30, 60, 120 ]  // 添加5分钟和2小时窗口
```

### 3. 自定义指标提取
在 `ExtractedFields` 中添加要提取的新字段。

## 故障排除

### 1. 常见问题

**Q: 窗口统计数据不准确**
A: 检查系统时间同步，确认消息时间戳正确

**Q: 内存使用过高**
A: 调整 `MaxCachedMessages` 和 `DataExpirationHours` 配置

**Q: 处理延迟过高**
A: 检查队列积压，考虑调整 `PersistenceIntervalSeconds`

### 2. 调试技巧

- 启用 Debug 日志级别查看详细处理信息
- 监控 `data/` 目录下的数据文件
- 使用性能分析工具检查热点方法

## 最佳实践

1. **合理配置窗口步长**: 根据业务需求选择合适的时间粒度
2. **监控资源使用**: 定期检查内存和磁盘使用情况
3. **配置数据保留策略**: 根据存储空间调整数据过期时间
4. **使用异步持久化**: 在高吞吐量场景下启用异步持久化
5. **定期清理数据**: 设置合适的数据过期时间避免磁盘空间耗尽

## 总结

时间窗口计算引擎提供了强大而灵活的实时数据分析能力，通过装饰器模式实现了良好的可扩展性，适合在高性能的网络流量分析场景中使用。