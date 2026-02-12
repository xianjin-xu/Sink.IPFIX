# 模板观察者模式重构说明

## 概述

将原有的模板打印逻辑重构为观察者设计模式，当 `templateSchemaService.AddTemplate` 时触发事件，可以灵活地添加多个观察者来处理不同的业务逻辑。

## 架构设计

### 1. 事件系统
- **TemplateAddedEventArgs**: 事件参数类，包含模板相关信息
- **TemplateSchemaService.TemplateAdded**: 模板添加事件

### 2. 观察者接口
- **ITemplateObserver**: 观察者接口，定义 `OnTemplateAdded` 方法

### 3. 具体观察者
- **TemplatePrintObserver**: 模板打印观察者（原有功能）
- **TemplateStatisticsObserver**: 模板统计观察者（示例扩展功能）

## 使用方法

### 1. 注册观察者
在解码器的构造函数中注册观察者：

```csharp
public IPFIXV10BytesDecoder(ILogger<IPFIXV10BytesDecoder> logger, TemplateSchemaService templateSchemaService)
{
    _logger = logger;
    _templateSchemaService = templateSchemaService;
    
    // 注册模板打印观察者
    var templatePrintObserver = new TemplatePrintObserver(logger, templateSchemaService);
    _templateSchemaService.TemplateAdded += templatePrintObserver.OnTemplateAdded;
    
    // 注册模板统计观察者（可选）
    var templateStatisticsObserver = new TemplateStatisticsObserver(logger);
    _templateSchemaService.TemplateAdded += templateStatisticsObserver.OnTemplateAdded;
}
```

### 2. 创建自定义观察者
实现 `ITemplateObserver` 接口：

```csharp
public class CustomTemplateObserver : ITemplateObserver
{
    public void OnTemplateAdded(object? sender, TemplateAddedEventArgs e)
    {
        // 自定义处理逻辑
        Console.WriteLine($"Template {e.TemplateKey.TplId} added with {e.FieldCount} fields");
    }
}
```

### 3. 动态注册/注销观察者
```csharp
// 注册
var observer = new CustomTemplateObserver();
templateSchemaService.TemplateAdded += observer.OnTemplateAdded;

// 注销
templateSchemaService.TemplateAdded -= observer.OnTemplateAdded;
```

## 优势

1. **解耦**: 模板添加逻辑与具体的处理逻辑分离
2. **扩展性**: 可以轻松添加新的观察者而不修改现有代码
3. **灵活性**: 可以动态注册/注销观察者
4. **复用性**: 观察者可以在多个地方复用

## 文件结构

```
Events/
├── TemplateAddedEventArgs.cs     # 事件参数类

Observers/
├── ITemplateObserver.cs          # 观察者接口
├── TemplatePrintObserver.cs      # 模板打印观察者
└── TemplateStatisticsObserver.cs # 模板统计观察者

Services/
├── TemplateSchemaService.cs      # 修改后包含事件
├── IPFIXV10BytesDecoder.cs       # 修改后注册观察者
└── NetFlowV9BytesDecoder.cs      # 修改后注册观察者
```

## 兼容性

- 保持原有功能不变
- 现有的模板打印功能通过 `TemplatePrintObserver` 实现
- 可以根据需要选择性地注册不同的观察者
- 不影响现有的模板缓存和处理逻辑