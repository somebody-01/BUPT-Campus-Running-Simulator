using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class ReleaseChecker
{
    private const int MaxBytes = 512 * 1024;
    private const string Owner = "somebody-01";

    private static int started;

    // A new interactive process gets one background check, regardless of the last launch.
    internal static void OnShown(Form owner, string repository, string assetPrefix)
    {
        if (owner == null || !SafeName(repository) || !SafeName(assetPrefix))
            return;

        if (System.Threading.Interlocked.Exchange(ref started, 1) != 0) return;
        _ = Task.Run(async () =>
        {
            try
            {
                Version assembly = typeof(ReleaseChecker).Assembly.GetName().Version;
                var current = new Version(assembly.Major, assembly.Minor, assembly.Build);
                string json = await GetLatestAsync(repository, current).ConfigureAwait(false);
                string url = FindUpdate(json, repository, assetPrefix, current, out string tag);
                if (url != null)
                    owner.BeginInvoke(new Action(() => Prompt(owner, current, tag, url)));
            }
            catch (Exception)
            {
                // An unavailable service or a closed window must not interrupt startup.
            }
        });
    }

    private static bool SafeName(string value)
    {
        return value != null && Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9._-]{0,127}\z")
            && !value.EndsWith(".", StringComparison.Ordinal);
    }

    private static async Task<string> GetLatestAsync(string repository, Version current)
    {
        using (var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseDefaultCredentials = false,
            SslProtocols = SslProtocols.Tls12
        })
        using (var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize = MaxBytes
        })
        {
            client.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LocalApps-UpdateCheck/" + current);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            string api = "https://api.github.com/repos/" + Owner + "/" + repository + "/releases/latest";
            // ResponseContentRead applies the timeout and size cap to the body, including chunked data.
            using (var response = await client.GetAsync(api, HttpCompletionOption.ResponseContentRead).ConfigureAwait(false))
            {
                if (response.StatusCode != HttpStatusCode.OK)
                    return null;
                byte[] data = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                return new UTF8Encoding(false, true).GetString(data);
            }
        }
    }

    // Build the only URL we may open locally. The server-supplied URL is used for equality checks only.
    internal static string FindUpdate(string json, string repository, string assetPrefix, Version current, out string tag)
    {
        tag = null;
        if (string.IsNullOrEmpty(json) || json.Length > MaxBytes || !SafeName(repository) || !SafeName(assetPrefix))
            return null;

        var serializer = new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 32 };
        var release = serializer.DeserializeObject(json) as IDictionary<string, object>;
        if (release == null ||
            !release.TryGetValue("draft", out object draft) || !false.Equals(draft) ||
            !release.TryGetValue("prerelease", out object preview) || !false.Equals(preview) ||
            !release.TryGetValue("tag_name", out object value) || !(value is string candidate) ||
            !Regex.IsMatch(candidate, @"\Av(?:0|[1-9][0-9]{0,9})(?:\.(?:0|[1-9][0-9]{0,9})){2}\z") ||
            !Version.TryParse(candidate.Substring(1), out Version latest) || latest.CompareTo(current) <= 0 ||
            !release.TryGetValue("assets", out object assets) || !(assets is IList files))
            return null;

        string fileName = assetPrefix + "-" + candidate + "-Setup-x64.exe";
        string expected = "https://github.com/" + Owner + "/" + repository + "/releases/download/" + candidate + "/" + fileName;
        foreach (object item in files)
        {
            if (item is IDictionary<string, object> file &&
                file.TryGetValue("state", out object state) && "uploaded".Equals(state) &&
                file.TryGetValue("name", out object name) && fileName.Equals(name) &&
                file.TryGetValue("browser_download_url", out object url) && expected.Equals(url))
            {
                tag = candidate;
                return expected;
            }
        }
        return null;
    }

    private static void Prompt(Form owner, Version current, string tag, string url)
    {
        try
        {
            if (owner.IsDisposed || owner.Disposing || !owner.IsHandleCreated || !owner.Visible)
                return;
            if (!owner.Enabled)
            {
                EventHandler retry = null;
                retry = (sender, e) => {
                    if (!owner.Enabled) return;
                    owner.Activated -= retry;
                    if (owner.IsHandleCreated && !owner.Disposing && !owner.IsDisposed)
                        owner.BeginInvoke(new Action(() => Prompt(owner, current, tag, url)));
                };
                owner.Activated += retry;
                return;
            }
            string text = "当前版本为 v" + current + "，最新版本为 " + tag + "。\r\n\r\n"
                + "要在浏览器中下载新版安装包吗？\r\n请先结束模拟并确认定位已恢复，退出程序后打开安装包确认原地升级。安装位置、快捷方式和设置会保留。";
            if (MessageBox.Show(owner, text, "发现新版本", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception)
        {
            // A browser or window may no longer be available.
        }
    }
}
