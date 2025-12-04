using System.Net;
using System.Text;

namespace Sink.IPFIX.Services;

/// <summary>
/// 解码器辅助工具类，包含所有解码过程中使用的静态工具方法
/// </summary>
public static class DecoderHelper
{
    #region 二进制数据读取工具
    /// <summary>
    /// 从字节数组中读取16位无符号整数
    /// </summary>
    /// <param name="data">字节数组</param>
    /// <param name="offset">偏移量</param>
    /// <returns>16位无符号整数</returns>
    public static ushort ReadUInt16(byte[] data, int offset) =>
        (ushort)((data[offset] << 8) | data[offset + 1]);

    /// <summary>
    /// 从字节跨度中读取16位无符号整数
    /// </summary>
    /// <param name="data">字节跨度</param>
    /// <param name="offset">偏移量</param>
    /// <returns>16位无符号整数</returns>
    public static ushort ReadUInt16(ReadOnlySpan<byte> data, int offset) =>
        (ushort)((data[offset] << 8) | data[offset + 1]);

    /// <summary>
    /// 从字节跨度中读取8位无符号整数
    /// </summary>
    /// <param name="data">字节跨度</param>
    /// <param name="offset">偏移量</param>
    /// <returns>8位无符号整数</returns>
    public static byte ReadUInt8(ReadOnlySpan<byte> data, int offset) => data[offset];

    /// <summary>
    /// 从字节跨度中读取32位无符号整数
    /// </summary>
    /// <param name="data">字节跨度</param>
    /// <param name="offset">偏移量</param>
    /// <returns>32位无符号整数</returns>
    public static uint ReadUInt32(ReadOnlySpan<byte> data, int offset) =>
        (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);

    /// <summary>
    /// 从字节数组中读取32位无符号整数
    /// </summary>
    /// <param name="data">字节数组</param>
    /// <param name="offset">偏移量</param>
    /// <returns>32位无符号整数</returns>
    public static uint ReadUInt32(byte[] data, int offset) =>
        (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);

    /// <summary>
    /// 从字节跨度中读取64位无符号整数
    /// </summary>
    /// <param name="data">字节跨度</param>
    /// <param name="offset">偏移量</param>
    /// <returns>64位无符号整数</returns>
    public static ulong ReadUInt64(ReadOnlySpan<byte> data, int offset) =>
        ((ulong)ReadUInt32(data, offset) << 32) | ReadUInt32(data, offset + 4);
    #endregion

    #region 数据格式化工具
    /// <summary>
    /// 将4字节数据解析为IPv4地址字符串
    /// </summary>
    /// <param name="data">字节跨度</param>
    /// <param name="offset">偏移量</param>
    /// <returns>IPv4地址字符串</returns>
    public static string ParseIPv4(ReadOnlySpan<byte> data, int offset) =>
        $"{data[offset]}.{data[offset + 1]}.{data[offset + 2]}.{data[offset + 3]}";

    /// <summary>
    /// 从字节数组的指定位置解析 IPv6 地址
    /// </summary>
    /// <param name="data">包含 IPv6 地址数据的字节数组</param>
    /// <param name="offset">IPv6 地址数据在字节数组中的起始位置</param>
    /// <returns>以常见文本格式表示的 IPv6 地址字符串</returns>
    public static string ParseIPv6(ReadOnlySpan<byte> data, int offset)
    {
        IPAddress ipAddress = new IPAddress(data.Slice(offset, 16));
        return ipAddress.ToString();
    }

    /// <summary>
    /// 从字节数组的指定位置解析 MAC 地址
    /// </summary>
    /// <param name="data">包含 MAC 地址数据的字节数组</param>
    /// <param name="offset">MAC 地址数据在字节数组中的起始位置</param>
    /// <returns>以 XX:XX:XX:XX:XX:XX 格式表示的 MAC 地址字符串</returns>
    public static string ParseMac(ReadOnlySpan<byte> data, int offset)
    {
        return $"{data[offset]:X2}:{data[offset+1]:X2}:{data[offset+2]:X2}:{data[offset+3]:X2}:{data[offset + 4]:X2}:{data[offset + 5]:X2}";
    }

    /// <summary>
    /// 从字节数组的指定位置读取字符串
    /// </summary>
    /// <param name="data">包含字符串数据的字节数组</param>
    /// <param name="pos">字符串数据在字节数组中的起始位置</param>
    /// <param name="maxLength">字符串的最大长度</param>
    /// <returns>读取到的字符串</returns>
    public static string ReadString(ReadOnlySpan<byte> data, int pos, int len)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }
        if (pos < 0 || pos >= data.Length)
        {
            throw new ArgumentException("指定的位置超出字节数组范围", nameof(pos));
        }
        if (len <= 0)
        {
            throw new ArgumentException("读取字符串长度必须大于 0", nameof(len));
        }

        int remainingBytes = data.Length - pos;
        int bytesToRead = Math.Min(remainingBytes, len);
        ReadOnlySpan<byte> stringBytes = data.Slice(pos, bytesToRead);
        return Encoding.UTF8.GetString(stringBytes);
    }
    #endregion
}