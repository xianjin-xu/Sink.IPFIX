# IPFIX/NetFlowV9 解码器重构说明

## 重构概述

本次重构将 `IPFIXV10DecoderService` 和 `NetFlowV9DecoderService` 抽象化，创建了一个统一的 `IDecoderService` 接口，提高了代码的可维护性和扩展性。

## 新增文件

### 1. Models/Header.cs
定义了协议头部的统一模型类，包含：
- Version: 协议版本 (9 for NetFlow v9, 10 for IPFIX)
- Length: 消息长度
- ExportTime: 导出时间戳
- SequenceNumber: 序列号
- DomainId: 观察域ID (IPFIX) 或 源ID (NetFlow v9)
- SysUpTime: 系统启动时间 (NetFlow v9特有)
- FlowCount: 流记录数量 (NetFlow v9特有)
- SetId: 集合ID
- SetLength: 集合长度

### 2. Services/IDecoderService.cs
定义了解码器服务接口，包含4个核心方法：

#### ParseHeader(byte[] packet, IPEndPoint remote)
- **功能**: 解析头部的16个字节，得到IPFIX协议或NetFlowV9协议的通用内容
- **返回**: Header对象，包含版本号、消息长度、时间戳、序号、domainId、setId、setLen等字段
- **特点**: V10和V9中解析header的内容是不一样的

#### ParseTemplateSet(uint seq, ReadOnlySpan<byte> data, uint domainId)
- **功能**: 解析模板集合
- **参数**: 
  - seq: 序列号
  - data: 数据内容
  - domainId: 域ID
- **返回**: TemplateSet对象

#### ParseOptionsTemplateSet(ReadOnlySpan<byte> data, uint domainId, IPFIXMessageEntry messageEntry)
- **功能**: 解析选项模板集合
- **参数**: 
  - data: 数据内容
  - domainId: 域ID
  - messageEntry: 消息条目，用于存储解析结果

#### ParseDataSet(TemplateSet template, ReadOnlySpan<byte> data)
- **功能**: 解析数据集合
- **参数**: 
  - template: 模板定义
  - data: 数据内容
- **返回**: DataRecordEntry列表

#### ParseSetInfo(byte[] packet, int offset)
- **功能**: 解析Set信息（SetId和SetLength）
- **参数**: 
  - packet: 数据包字节
  - offset: Set头部的偏移量
- **返回**: (SetId, SetLength) 元组

## 重构的现有类

### 1. IPFIXMessageEntry
- **变化**: 重构为使用Header字段，避免重复定义
- **新增字段**: 
  - `Header`: 包含所有协议头部信息的Header对象
- **删除字段**: 移除了与Header重复的字段定义
- **新增便利属性**: 为了保持向后兼容性，添加了以下便利属性，它们直接访问Header中的对应字段
  - `Version` → 访问 `Header.Version`
  - `ExportTime` → 访问 `Header.ExportTime`
  - `SequenceNumber` → 访问 `Header.SequenceNumber`
  - `DomainId` → 访问 `Header.DomainId`
  - `SysUpTime` → 访问 `Header.SysUpTime`
  - `FlowCount` → 访问 `Header.FlowCount`

### 3. IPFIXV10DecoderService
- **变化**: 实现了 `IDecoderService` 接口
- **新增方法**: 
  - `ParseHeader`: 从原有的OnPacket方法中提取的头部解析逻辑
- **方法修改**: 将原有的私有方法改为公共方法以实现接口
  - `ParseTemplateSet` (原私有)
  - `ParseOptionsTemplateSet` (原私有)
  - `ParseDataSet` (原私有静态方法改为公共实例方法)

### 4. NetFlowV9DecoderService
- **变化**: 实现了 `IDecoderService` 接口
- **新增方法**: 
  - `ParseHeader`: 从原有的OnPacket方法中提取的头部解析逻辑
  - `ParseDataSet`: 新增的数据集合解析方法，包含NetFlow v9特定的字段解析逻辑
- **方法修改**: 将原有的私有方法改为公共方法以实现接口
  - `ParseTemplateFlowSet` → `ParseTemplateSet`
  - `ParseOptionsTemplateFlowSet` → `ParseOptionsTemplateSet`

### 5. BytesDecoderService
- **重构流程**: 
  1. 先解析Version
  2. 根据Version选择对应的解码器实例
  3. 调用ParseHeader解析头部（包括第一个Set的SetId和SetLength）
  4. 根据Version和SetId不同来分别调用具体的接口方法
  5. 处理多个Set时，在循环中动态更新SetId和SetLength
- **优化**: 统一了处理流程，减少了重复代码
- **解耦**: SetId和SetLength的解析逻辑移到了具体协议实现中，BytesDecoderService不再需要了解协议细节

## IPFIXMessageEntry重构详情

### 重构前的问题
- IPFIXMessageEntry中包含了与Header重复的字段定义
- Version、ExportTime、SequenceNumber、DomainId等字段在两个地方维护，容易产生不一致
- 代码冗余，维护成本高

### 重构后的解决方案
- 将所有头部信息统一封装到Header对象中
- 通过便利属性保持向后兼容性
- 减少代码重复，提高数据一致性

### 使用示例

```csharp
// 创建消息条目
var messageEntry = new IPFIXMessageEntry
{
    Header = header,  // 只需设置Header，其他属性自动可用
    RemoteEndPoint = remote
};

// 访问字段（向后兼容）
ushort version = messageEntry.Version;        // 访问 Header.Version
uint exportTime = messageEntry.ExportTime;     // 访问 Header.ExportTime
uint sequenceNumber = messageEntry.SequenceNumber; // 访问 Header.SequenceNumber

// 直接访问Header
uint domainId = messageEntry.Header.DomainId;
uint sysUpTime = messageEntry.Header.SysUpTime;
```

## 设计优势

1. **接口抽象**: 通过IDecoderService接口，两个协议的解码器有了统一的接口规范
2. **职责分离**: ParseHeader方法专门负责头部解析，其他方法专注于各自的解析逻辑
3. **可扩展性**: 未来如果需要支持新的协议版本，只需实现IDecoderService接口
4. **代码复用**: BytesDecoderService中的处理逻辑更加统一，减少了重复代码
5. **测试友好**: 接口化的设计使得单元测试更容易编写

## 使用示例

```csharp
// 创建解码器服务
var ipfixDecoder = new IPFIXV10DecoderService(logger, templateSchemaService);
var netflowDecoder = new NetFlowV9DecoderService(logger);

// 通过接口使用
IDecoderService decoder = version == 10 ? ipfixDecoder : netflowDecoder;

// 解析流程
var header = decoder.ParseHeader(packet, remote);
var templateSet = decoder.ParseTemplateSet(header.SequenceNumber, data, header.DomainId);
var dataRecords = decoder.ParseDataSet(templateSet, data);
```

## 向后兼容性

- 所有现有的公共API保持不变
- OnPacket方法的签名和行为保持不变
- 现有的调用代码无需修改