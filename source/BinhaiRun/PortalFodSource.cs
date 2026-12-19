using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace BinhaiRun;

internal static class PortalFodSource
{
	private struct SystemInfo
	{
		public ushort Architecture;

		public ushort Reserved;

		public uint PageSize;

		public IntPtr MinimumAddress;

		public IntPtr MaximumAddress;

		public IntPtr ActiveProcessorMask;

		public uint Processors;

		public uint Type;

		public uint Granularity;

		public ushort Level;

		public ushort Revision;
	}

	internal const string CabName = "Microsoft-OneCore-DeveloperMode-Desktop-Package~31bf3856ad364e35~amd64~~.cab";

	internal const string CabSha256 = "F3651249F6595E79882DBBFBADEE88F5AB3C039DBB9BB7A33A099ECC92CF9204";

	private const string ResourceName = "PortalDeveloperMode.cab";

	private const string Media = "https://software-static.download.prss.microsoft.com/dbazure/888969d5-f34g-4e03-ac9d-1f9786c66749/26100.1.240331-1435.ge_release_amd64fre_CLIENT_LOF_PACKAGES_OEM.iso";

	private const long MediaLength = 6251841536L;

	private const long StartByte = 266522624L;

	private const int CabLength = 4190121;

	[DllImport("kernel32.dll")]
	private static extern void GetNativeSystemInfo(out SystemInfo info);

	internal static bool TryGetOfficialMedia(out string description)
	{
		try
		{
			GetNativeSystemInfo(out var info);
			using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
			{
				using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion");
				string text = ((registryKey2 == null) ? "" : Convert.ToString(registryKey2.GetValue("InstallationType")));
				string text2 = ((registryKey2 == null) ? "" : Convert.ToString(registryKey2.GetValue("BuildLabEx")));
				string[] array = text2.Split('.');
				if (info.Architecture == 9 && text.Equals("Client", StringComparison.OrdinalIgnoreCase) && array.Length >= 3 && array[0] == "26100" && array[2].Equals("amd64fre", StringComparison.OrdinalIgnoreCase))
				{
					string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "servicing", "Packages");
					if (Directory.EnumerateFiles(path, "Microsoft-Windows-Client-Features-Package~31bf3856ad364e35~amd64~~10.0.26100.*.mum").Any())
					{
						description = "Windows 客户端 x64 · 组件基线 26100 · 开发者模式包 4.0 MiB";
						return true;
					}
				}
			}
			description = "本机与内置的 x64 / 26100 组件包不匹配。请选择匹配的 Windows 语言和可选功能镜像，或选用 Windows Update。";
		}
		catch (Exception ex)
		{
			description = "读取本机 Windows 组件基线失败。" + ex.GetBaseException().Message;
		}
		return false;
	}

	internal static Task<string> PrepareOfficialAsync(Action<string> progress, CancellationToken token)
	{
		return Prepare(bundled: false, progress, token);
	}

	internal static Task<string> PrepareBundledAsync(Action<string> progress, CancellationToken token)
	{
		return Prepare(bundled: true, progress, token);
	}

	private static Task<string> Prepare(bool bundled, Action<string> notify, CancellationToken token)
	{
		IProgress<string> progress = ((notify == null) ? null : new Progress<string>(notify));
		return Task.Run(async delegate
		{
			if (!TryGetOfficialMedia(out var description))
			{
				throw new InvalidOperationException(description);
			}
			return await PrepareInDirectory(cache: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BinhaiRun", "FoD", "26100-amd64", "F3651249F6595E79882DBBFBADEE88F5AB3C039DBB9BB7A33A099ECC92CF9204"), bundled: bundled, progress: progress, token: token).ConfigureAwait(continueOnCapturedContext: false);
		}, token);
	}

	private static void Report(IProgress<string> progress, string message)
	{
		progress?.Report(message);
	}

	private static bool Verified(string path)
	{
		if (!File.Exists(path))
		{
			return false;
		}
		using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
		if (fileStream.Length != 4190121)
		{
			return false;
		}
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(fileStream)).Replace("-", "") == "F3651249F6595E79882DBBFBADEE88F5AB3C039DBB9BB7A33A099ECC92CF9204";
	}

	private static async Task<string> PrepareInDirectory(bool bundled, string cache, IProgress<string> progress, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		Directory.CreateDirectory(cache);
		string destination = Path.Combine(cache, "Microsoft-OneCore-DeveloperMode-Desktop-Package~31bf3856ad364e35~amd64~~.cab");
		if (Verified(destination))
		{
			Report(progress, "已核验缓存的开发者模式包，SHA-256 匹配。");
			return cache;
		}
		string staged = Path.Combine(cache, Guid.NewGuid().ToString("N") + ".partial");
		try
		{
			using (FileStream output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true))
			{
				if (bundled)
				{
					Report(progress, "正在提取随程序附带的开发者模式包，约 4.0 MiB。");
					using Stream resource = typeof(PortalFodSource).Assembly.GetManifestResourceStream("PortalDeveloperMode.cab");
					if (resource == null)
					{
						throw new InvalidDataException("程序缺少内置组件包。可改用微软镜像或自选介质。");
					}
					await CopyPackage(resource, output, token).ConfigureAwait(continueOnCapturedContext: false);
				}
				else
				{
					Report(progress, "正在从微软官方可选功能镜像下载开发者模式包，约 4.0 MiB。");
					await DownloadPackage(output, token).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			token.ThrowIfCancellationRequested();
			if (!Verified(staged))
			{
				throw new InvalidDataException("开发者模式包 SHA-256 校验失败。请重新获取，或选择匹配的本地介质。");
			}
			try
			{
				if (File.Exists(destination))
				{
					File.Replace(staged, destination, null);
				}
				else
				{
					File.Move(staged, destination);
				}
			}
			catch (IOException)
			{
				if (!Verified(destination))
				{
					throw;
				}
			}
			Report(progress, "开发者模式包已准备好，SHA-256 匹配。");
			return cache;
		}
		finally
		{
			if (File.Exists(staged))
			{
				File.Delete(staged);
			}
		}
	}

	private static async Task DownloadPackage(Stream output, CancellationToken token)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
		using HttpClientHandler handler = new HttpClientHandler
		{
			AllowAutoRedirect = false,
			UseCookies = false,
			SslProtocols = SslProtocols.Tls12
		};
		using HttpClient http = new HttpClient(handler);
		using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "https://software-static.download.prss.microsoft.com/dbazure/888969d5-f34g-4e03-ac9d-1f9786c66749/26100.1.240331-1435.ge_release_amd64fre_CLIENT_LOF_PACKAGES_OEM.iso");
		timeout.CancelAfter(TimeSpan.FromSeconds(75.0));
		long end = 270712744L;
		request.Headers.Range = new RangeHeaderValue(266522624L, end);
		try
		{
			using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(continueOnCapturedContext: false);
			using (timeout.Token.Register(response.Dispose))
			{
				ContentRangeHeaderValue span = response.Content.Headers.ContentRange;
				if (response.StatusCode != HttpStatusCode.PartialContent || span == null || span.Unit != "bytes" || span.From != 266522624 || span.To != end || span.Length != 6251841536L || (response.Content.Headers.ContentLength.HasValue && response.Content.Headers.ContentLength.Value != 4190121))
				{
					throw new InvalidDataException("微软镜像未返回匹配的组件区段（HTTP " + (int)response.StatusCode + "）。可改用内置包或本地介质。");
				}
				using Stream source = await response.Content.ReadAsStreamAsync().ConfigureAwait(continueOnCapturedContext: false);
				await CopyPackage(source, output, timeout.Token).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		catch (Exception)
		{
			token.ThrowIfCancellationRequested();
			if (timeout.IsCancellationRequested)
			{
				throw new TimeoutException("微软镜像下载超时。可重试，或选择内置包。");
			}
			throw;
		}
	}

	private static async Task CopyPackage(Stream input, Stream output, CancellationToken token)
	{
		byte[] buffer = new byte[65536];
		int written = 0;
		while (true)
		{
			int num;
			int count = (num = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(continueOnCapturedContext: false));
			if (num <= 0)
			{
				break;
			}
			if (count > 4190121 - written)
			{
				throw new InvalidDataException("收到的组件包超过预期大小。");
			}
			await output.WriteAsync(buffer, 0, count, token).ConfigureAwait(continueOnCapturedContext: false);
			written += count;
		}
		if (written != 4190121)
		{
			throw new EndOfStreamException("组件包传输不完整，请重试。");
		}
	}
}
