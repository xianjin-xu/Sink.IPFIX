namespace Sink.IPFIX.Services.TimeWindowEngine;

/// <summary>
/// 时间窗口引擎配置
/// </summary>
public class TimeWindowConfiguration
{
    /// <summary>
    /// 是否启用时间窗口计算
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 是否保存原始消息数据
    /// </summary>
    public bool SaveRawMessages { get; set; } = true;

    /// <summary>
    /// 原始消息数据保存路径
    /// </summary>
    public string RawMessageSavePath { get; set; } = "data/raw_messages";

    /// <summary>
    /// 时间窗口步长配置（分钟）
    /// </summary>
    public int[] WindowSteps { get; set; } = { 1, 60 };

    /// <summary>
    /// 基础窗口大小（分钟），默认为1分钟
    /// </summary>
    public int BaseWindowSizeMinutes { get; set; } = 1;

    /// <summary>
    /// 窗口数据过期时间（小时）
    /// </summary>
    public int DataExpirationHours { get; set; } = 24;

    /// <summary>
    /// 最大内存缓存消息数量
    /// </summary>
    public int MaxCachedMessages { get; set; } = 10000;

    /// <summary>
    /// 是否启用异步持久化
    /// </summary>
    public bool EnableAsyncPersistence { get; set; } = true;

    /// <summary>
    /// 持久化批次大小
    /// </summary>
    public int PersistenceBatchSize { get; set; } = 100;

    /// <summary>
    /// 持久化间隔（秒）
    /// </summary>
    public int PersistenceIntervalSeconds { get; set; } = 30;

    /// <summary>
    /// 是否启用指标提取
    /// </summary>
    public bool EnableMetricsExtraction { get; set; } = true;

    /// <summary>
    /// 要提取的字段名称
    /// </summary>
    public string[] ExtractedFields { get; set; } = 
    {
        "sourceIPv4Address", "destinationIPv4Address", "sourceTransportPort", 
        "destinationTransportPort", "packetDeltaCount", "octetDeltaCount",
        "flowStartSysUpTime", "flowEndSysUpTime"
    };

    /// <summary>
    /// 自定义聚合函数配置
    /// </summary>
    public Dictionary<string, string> AggregationFunctions { get; set; } = new()
    {
        { "packetDeltaCount", "Sum" },
        { "octetDeltaCount", "Sum" },
        { "sourceIPv4Address", "DistinctCount" },
        { "destinationIPv4Address", "DistinctCount" },
        { "flowDuration", "Average" }
    };
}