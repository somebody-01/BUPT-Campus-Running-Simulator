using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BinhaiRun;

// The URL shown by Settings can be a browser's HTTP entry. Authentication always goes to a verified loopback HTTPS endpoint.
internal static class PortalEndpoint
{
    private static int ReadPort(string name)
    {
        try
        {
            object value = Registry.GetValue(PortalOptions.PortSetting, name, null);
            return value is int n && n >= 1 && n <= 65535 ? n : 0;
        }
        catch (Exception ex) when (ex is SecurityException || ex is UnauthorizedAccessException || ex is IOException) { return 0; }
    }

    internal static int HttpPort => ReadPort("HttpPort");
    internal static int HttpsPort => ReadPort("HttpsPort");
    internal static string DetectHttpsAddress() => Format("https", "localhost", HttpsPort);

    private static string Format(string scheme, string host, int port) =>
        port < 1 ? "" : scheme + "://" + host + ":" + port.ToString(CultureInfo.InvariantCulture);

    internal static string Resolve(bool manual, string input) => ResolveWithPorts(manual, input, HttpPort, HttpsPort);

    internal static string ResolveWithPorts(bool manual, string input, int http, int https)
    {
        if (!manual)
        {
            if (https < 1 || https > 65535)
                throw new InvalidOperationException("Windows 还没有登记 HTTPS 端口。打开设备门户并保存账号后，请点“重新检测”。");
            return Format("https", "localhost", https);
        }
        string text = (input ?? "").Trim();
        if (text.Length > 120 || text.Length == 0)
            throw new ArgumentException("请填写本机门户端口，或粘贴 Windows 显示的本机地址。");
        if (Regex.IsMatch(text, @"\A[0-9]{1,5}\z", RegexOptions.CultureInvariant)) text = "localhost:" + text;
        var m = Regex.Match(text, @"\A(?:(https?)://)?(localhost|127\.0\.0\.1|\[::1\]):([0-9]{1,5})/?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!m.Success || !int.TryParse(m.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int port)
                || port < 1 || port > 65535)
            throw new ArgumentException("只接受本机地址和 1 到 65535 的端口。可填写端口号，或使用 localhost、127.0.0.1、[::1]。");
        string host = m.Groups[2].Value.ToLowerInvariant();
        bool browserHttp = string.Equals(m.Groups[1].Value, "http", StringComparison.OrdinalIgnoreCase);
        if (browserHttp && port != http)
            throw new ArgumentException("这个 HTTP 端口与 Windows 登记的入口不符。请使用本机 HTTPS 地址，或改回自动检测。");
        if (port == http)
        {
            if (m.Groups[1].Value.Equals("https", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("这个端口是 Windows 登记的 HTTP 入口。请粘贴完整的 HTTP 入口，或改填 HTTPS 端口。");
            if (https < 1 || https > 65535 || https == http)
                throw new InvalidOperationException("已找到 HTTP 入口，正在等待 Windows 分配安全连接端口。请稍后重试。");
            port = https;
        }
        return Format("https", host, port);
    }

    internal static bool AuthenticationEnabled()
    {
        try
        {
            return Registry.GetValue(PortalOptions.PortSetting, "UseDefaultAuthorizer", null) is int enabled && enabled == 1;
        }
        catch (Exception error) when (error is SecurityException || error is UnauthorizedAccessException || error is IOException)
        {
            return false;
        }
    }

    internal static string Describe(bool manual, string address)
    {
        int http = HttpPort;
        string detected = DetectHttpsAddress();
        string intro = http > 0 ? "Windows 的 HTTP 入口  " + Format("http", "localhost", http) + Environment.NewLine : "";
        if (manual && detected.Length > 0 && detected != address)
            intro += "Windows 的 HTTPS 地址  " + detected + Environment.NewLine;
        return intro + (manual ? "手动连接  " : "自动连接  ")
            + (string.IsNullOrWhiteSpace(address) ? "等待核对本机 HTTPS 地址" : address);
    }
}
