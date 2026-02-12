# IPFIX 配置依赖注入使用指南

## 概述

本项目使用 ASP.NET Core 的依赖注入系统来自动映射 `appsettings.json` 中的配置节到 `IPFIXConfigurations` 对象，并支持通过构造函数注入获取配置实例。

## 配置文件结构

在 `appsettings.json` 中，`IPFIX` 节对应 `IPFIXConfigurations` 类：

```json
{
  "IPFIX": {
    "listenUDPPort": 4739,
    "udpBufferSize": 1048576,
    "templateElementsFile": "ipfix-template-elements.json",
    "templatePrisistFile": "ipfix-runtime-templates.json",
    "fieldColumnSize": 12,
    "ignoreTemplateIds": [ 260, 32773 ],
    "ReceiveChannelCapacity": 100000,
    "DebugCounter": 0
  }
}
```

## 依赖注入配置

在 `Program.cs` 中已配置：

```csharp
// 注册 IPFIX 配置
services.Configure<IPFIXConfigurations>(hostContext.Configuration.GetSection("IPFIX"));
services.AddSingleton<IPFIXConfigurations>(sp => 
    sp.GetRequiredService<IOptions<IPFIXConfigurations>>().Value);
```

## 在服务中使用配置

### 1. 构造函数注入

任何服务都可以通过构造函数注入 `IPFIXConfigurations`：

```csharp
public class YourService
{
    private readonly IPFIXConfigurations _config;
    private readonly ILogger<YourService> _logger;

    public YourService(
        ILogger<YourService> logger, 
        IPFIXConfigurations config)
    {
        _logger = logger;
        _config = config;
        
        // 直接使用配置
        _logger.LogInformation($"UDP Port: {_config.listenUDPPort}");
    }

    public void DoSomething()
    {
        var port = _config.listenUDPPort;
        var bufferSize = _config.udpBufferSize;
        // 使用配置进行业务逻辑...
    }
}
```

### 2. 注册服务

确保在 `Program.cs` 中注册您的服务：

```csharp
services.AddSingleton<YourService>();
// 或
services.AddScoped<YourService>();
// 或
services.AddTransient<YourService>();
```

## 优势

1. **类型安全**: 配置对象是强类型的，编译时检查
2. **自动映射**: 自动从 `appsettings.json` 映射到对象属性
3. **热重载**: 支持配置文件热重载（需要 IOptionsMonitor）
4. **易于测试**: 可以在单元测试中轻松模拟配置对象
5. **集中管理**: 配置逻辑集中在 `IPFIXConfigurations` 类中

## 扩展配置

如果需要添加新的配置项：

1. 在 `IPFIXConfigurations` 类中添加属性：

```csharp
public class IPFIXConfigurations
{
    // 现有属性...
    
    public string NewProperty { get; set; } = "defaultValue";
}
```

2. 在 `appsettings.json` 中添加对应配置：

```json
{
  "IPFIX": {
    // 现有配置...
    "newProperty": "yourValue"
  }
}
```

3. 在需要的地方直接使用：

```csharp
var newValue = _config.NewProperty;
```

## 示例

参考 `Examples/ConfigurationExampleService.cs` 查看完整的使用示例。

## 注意事项

1. 属性名在 JSON 中默认使用 camelCase，C# 中使用 PascalCase
2. 配置节名称 `"IPFIX"` 必须与 `GetSection("IPFIX")` 中的参数一致
3. 确保在 `Program.cs` 中正确注册配置和需要注入配置的服务