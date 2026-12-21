using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Runtime.ExceptionServices;
using System.Security.Authentication;
using System.ServiceProcess;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TrackSystem;

internal sealed class PortalSession : IDisposable
{
	private sealed class Point
	{
		public double Latitude { get; set; }

		public double Longitude { get; set; }

		public bool Matches(Point p)
		{
			if (p != null && Math.Abs(Latitude - p.Latitude) <= 2E-06)
			{
				return Math.Abs(Longitude - p.Longitude) <= 2E-06;
			}
			return false;
		}
	}

	private sealed class PortalError : IOException
	{
		public readonly int Status;

		public readonly bool TokenRejected;

		public PortalError(int status, string message, bool tokenRejected = false)
			: base(message)
		{
			Status = status;
			TokenRejected = tokenRejected;
		}
	}

	private const string OverridePath = "ext/location/override";

	private const string PositionPath = "ext/location/position";


	private readonly Uri origin;
	private readonly string expectedPeer;
	private string connectionPeer;
	private bool validationFailed;
	private bool loggedIn;
	private bool credentialsRejected;
	internal bool SavedPeerChanged { get; private set; }
	internal bool ExternalOverride { get; private set; }
	private byte[] verifiedServerCertificate;
	private readonly AuthenticationHeaderValue authorization;
	private HttpClient client;
	private CookieContainer cookies;
	private readonly SemaphoreSlim gate = new SemaphoreSlim(1);
	private readonly JavaScriptSerializer json = new JavaScriptSerializer();
	private bool ownsOverride;
	private bool awaitingEnableConfirmation;
	private Point last;
	private Point pending;
	private string writePath;
	internal bool CollectCertificateReport { private get; set; }
	internal string CertificateReport { get; private set; }
	public int ReconnectCount { get; private set; }

	public static Uri LocalAddress(string value)
	{
		if (string.IsNullOrEmpty(value) || !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
			throw new ArgumentException("请先在配置窗口核对本机 HTTPS 地址。");
		// ResolveWithPorts performs lexical validation. Never reinterpret an already selected endpoint.
		string canonical = BinhaiRun.PortalEndpoint.ResolveWithPorts(true, value, 0, 0);
		return new Uri(canonical, UriKind.Absolute);
	}

	public PortalSession(string origin, string user, string password, string certificatePath = "", string expectedPeer = "")
	{
		this.origin = LocalAddress(origin);
		if (!string.IsNullOrEmpty(certificatePath))
			throw new ArgumentException("请重新打开配置，自动核对当前设备门户的证书。");
		if (string.IsNullOrEmpty(user) != string.IsNullOrEmpty(password) ||
			(!string.IsNullOrEmpty(user) && (user.Contains(":") || user.Any(char.IsControl))))
			throw new ArgumentException("请同时填写门户用户名和密码，用户名不能包含冒号。");
		this.expectedPeer = expectedPeer ?? "";
		if (this.expectedPeer.Length != 0 && (this.expectedPeer.Length != 64 || !this.expectedPeer.All(Uri.IsHexDigit)))
			throw new ArgumentException("已保存的证书信息无效，请重新登录。");
		connectionPeer = this.expectedPeer;
		if (!string.IsNullOrEmpty(user))
			authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + password)));
		client = CreateClient();
	}

	private bool ValidateServer(HttpRequestMessage request, X509Certificate2 cert, X509Chain chain, SslPolicyErrors errors)
	{
		bool valid = cert != null && PortalTls.Validate(origin, request, cert, chain, errors);
		string actual = valid ? PortalTls.Fingerprint(cert.RawData) : "";
		if (valid && connectionPeer.Length > 0 && !string.Equals(connectionPeer, actual, StringComparison.OrdinalIgnoreCase))
		{
			valid = false;
			SavedPeerChanged = true;
			CertificateReport = "设备门户证书已变化。请重新核对地址并输入密码。";
		}
		if (!valid)
		{
			validationFailed = true;
			verifiedServerCertificate = null;
			if (!SavedPeerChanged)
			{
				string reason = cert == null ? "门户没有提供证书。" :
					(errors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0 ? "证书与当前本机地址不匹配。" :
					cert.NotAfter.ToUniversalTime() < DateTime.UtcNow || cert.NotBefore.ToUniversalTime() > DateTime.UtcNow
						? "证书不在有效期内，请核对系统时间。" : "证书与 Windows 登记的门户信息不匹配。";
				CertificateReport = reason + " 请检查设备门户和端口，再点“重新检测”。";
			}
			return false;
		}
		connectionPeer = actual;
		verifiedServerCertificate = cert.RawData;
		if (CollectCertificateReport)
			CertificateReport = (errors == SslPolicyErrors.None ? "Windows 信任链核对通过" : "本机门户证书和端口核对通过")
				+ Environment.NewLine + PortalTls.DescribeCertificate(cert);
		return true;
	}

	private HttpClient CreateClient()
	{
		loggedIn = false;
		cookies = new CookieContainer();
		var handler = new HttpClientHandler {
			AllowAutoRedirect = false, UseProxy = false, UseDefaultCredentials = false, UseCookies = true,
			CookieContainer = cookies, SslProtocols = SslProtocols.None, ServerCertificateCustomValidationCallback = ValidateServer
		};
		var http = new HttpClient(handler) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 65536 };
		http.DefaultRequestHeaders.TryAddWithoutValidation("Origin", origin.GetLeftPart(UriPartial.Authority));
		// Never attach Basic credentials until an anonymous probe has authenticated the TLS peer.
		return http;
	}

	internal static bool MatchesLocalRedirect(Uri original, Uri target, string absolutePath)
	{
		if (original == null || target == null || !original.IsAbsoluteUri || !target.IsAbsoluteUri) return false;
		return original.IsLoopback && original.Scheme == Uri.UriSchemeHttps && target.Scheme == Uri.UriSchemeHttps
			&& original.Port == target.Port && target.IsLoopback
			&& string.Equals(original.DnsSafeHost, target.DnsSafeHost, StringComparison.OrdinalIgnoreCase)
			&& target.UserInfo.Length == 0 && target.Query.Length == 0 && target.Fragment.Length == 0
			&& string.Equals(target.AbsolutePath, absolutePath, StringComparison.OrdinalIgnoreCase);
	}

	private static bool Temporary(int code) => code == 408 || code == 429 || code == 502 || code == 503 || code == 504;

	private async Task ProbeOnceAsync(CancellationToken token)
	{
		using var first = await client.GetAsync(origin, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
		if (verifiedServerCertificate == null) throw new AuthenticationException("未取得可信的门户证书。");
		if ((int)first.StatusCode == 307 && MatchesLocalRedirect(origin, first.Headers.Location, "/certprompt.htm")
				&& BinhaiRun.PortalEndpoint.HttpsPort == origin.Port)
		{
			// On a new WDP installation, all requests may first be sent to the security prompt.
			// Choose HTTPS for this service session only. Never follow a supplied redirect or select HTTP.
			first.Dispose();
			using var choice = await client.GetAsync("api/authorize/setSslState?sslState=https&remember=false",
				HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
			if (!choice.IsSuccessStatusCode && !((int)choice.StatusCode == 307 &&
					MatchesLocalRedirect(origin, choice.Headers.Location, "/")))
				throw new InvalidDataException("门户没有确认 HTTPS 连接。请检查 Windows 中的门户设置，再点“重新检测”。");
			choice.Dispose();
			using var confirmation = await client.GetAsync(origin, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
			CheckProbe(confirmation);
			return;
		}
		CheckProbe(first);
	}

	private static void CheckProbe(HttpResponseMessage response)
	{
		int status = (int)response.StatusCode;
		if (status == 401 || status == 200) return;
		if (Temporary(status)) throw new HttpRequestException("门户还在启动，返回 HTTP " + status + "。");
		if (status >= 300 && status < 400)
			throw new InvalidDataException("门户要求跳转到其他页面，已停止连接。请核对本机 HTTPS 地址后重试。");
		throw new InvalidDataException("门户尚未接受连接（HTTP " + status + "）。请检查身份验证和访问权限。");
	}

	private static async Task WaitForServiceAsync(CancellationToken token)
	{
		// The loopback port may start accepting requests before the service
		// has finished creating the permanent HTTPS bindings for this boot.
		using var service = new ServiceController("WebManagement");
		try
		{
			while (service.Status == ServiceControllerStatus.StartPending)
			{
				await Task.Delay(300, token).ConfigureAwait(false);
				service.Refresh();
			}
			if (service.Status != ServiceControllerStatus.Running)
				throw new IOException("设备门户还没有运行。请先打开设备门户，或点“一键配置”。");
		}
		catch (InvalidOperationException error)
		{
			throw new IOException("无法确认设备门户服务状态。请先点“一键配置”检查系统组件。", error);
		}
	}

	public async Task<byte[]> ReadServerCertificateAsync(CancellationToken token)
	{
		loggedIn = false;
		client.DefaultRequestHeaders.Authorization = null;
		if (!BinhaiRun.PortalEndpoint.AuthenticationEnabled())
			throw new InvalidOperationException("请在 Windows 的设备门户中开启身份验证并保存账号，再点“重新检测”。");
		using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
		limit.CancelAfter(TimeSpan.FromSeconds(12));
		await WaitForServiceAsync(limit.Token).ConfigureAwait(false);
		for (int attempt = 0; ; attempt++)
		{
			limit.Token.ThrowIfCancellationRequested();
			try
			{
				await ProbeOnceAsync(limit.Token).ConfigureAwait(false);
				if (verifiedServerCertificate == null) throw new AuthenticationException("未取得可信的门户证书。");
				return (byte[])verifiedServerCertificate.Clone();
			}
			catch (Exception ex) when (validationFailed || ex.GetBaseException() is AuthenticationException)
			{
				throw new AuthenticationException(CertificateReport ?? "未能核对 HTTPS 证书。请检查系统时间和门户地址。", ex);
			}
			catch (Exception ex) when (!limit.IsCancellationRequested &&
				(ex is HttpRequestException || ex is TaskCanceledException))
			{
				if (attempt >= 4) throw new HttpRequestException("本机 HTTPS 地址尚未响应。请检查端口和设备门户开关，再点“重新检测”。", ex);
				await Task.Delay(350 * (attempt + 1), limit.Token).ConfigureAwait(false);
			}
		}
	}

	private async Task OpenPortal(CancellationToken token)
	{
		await ReadServerCertificateAsync(token).ConfigureAwait(false);
		if (authorization == null) throw new InvalidOperationException("请先登录设备门户。");
		if (credentialsRejected)
			throw new InvalidOperationException("门户拒绝了这组凭据，请重新登录。");
		if (!BinhaiRun.PortalEndpoint.AuthenticationEnabled())
			throw new InvalidOperationException("设备门户身份验证已关闭，未发送密码。请打开身份验证并重新登录。");
		client.DefaultRequestHeaders.Authorization = authorization;
		using var response = await client.GetAsync(origin, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
		if (!response.IsSuccessStatusCode)
		{
			int status = (int)response.StatusCode;
			credentialsRejected = status == 401 || status == 403;
			throw new PortalError(status, "设备门户登录未通过（HTTP " + status + "）。请检查门户账号和身份验证。");
		}
		loggedIn = true;
	}

	public async Task<bool> TestConnectionAsync(CancellationToken token)
	{
		await OpenPortal(token).ConfigureAwait(false);
		return await IsOverridden(token).ConfigureAwait(false);
	}

	private async Task<string> Request(string path, object body, CancellationToken token)
	{
		Uri target = new Uri(client.BaseAddress, path);
		using HttpRequestMessage req = new HttpRequestMessage((body == null) ? HttpMethod.Get : HttpMethod.Put, target);
		if (body != null)
		{
			req.Content = new StringContent(json.Serialize(body), Encoding.UTF8, "application/json");
			Cookie cookie = cookies.GetCookies(target)["CSRF-Token"];
			if (cookie != null)
			{
				req.Headers.TryAddWithoutValidation("X-CSRF-Token", cookie.Value);
			}
		}
		using HttpResponseMessage res = await client.SendAsync(req, token).ConfigureAwait(continueOnCapturedContext: false);
		int status = (int)res.StatusCode;
		if (!res.IsSuccessStatusCode)
		{
			bool flag = status == 403 && (res.ReasonPhrase ?? "").IndexOf("CSRF", StringComparison.OrdinalIgnoreCase) >= 0;
			string text = flag ? "门户会话令牌已失效。" :
				status == 401 || status == 403 ? "请检查门户账号、密码和访问权限。" :
				status >= 300 && status < 400 ? "请重新核对门户的 HTTPS 地址。" : "";
			if (status == 401 || (status == 403 && !flag)) { loggedIn = false; credentialsRejected = true; }
			throw new PortalError(status, "设备门户 " + path + " 返回 HTTP " + status + "。" + text, flag);
		}
		return await res.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false);
	}

	private Dictionary<string, object> ObjectFrom(string body)
	{
		if (!(json.DeserializeObject(body) is Dictionary<string, object> result))
		{
			throw new InvalidDataException("设备门户返回了无法识别的数据。");
		}
		return result;
	}

	private async Task<bool> IsOverridden(CancellationToken token)
	{
		Dictionary<string, object> dictionary = ObjectFrom(await Request("ext/location/override", null, token).ConfigureAwait(continueOnCapturedContext: false));
		Dictionary<string, object> body = dictionary;
		if (body.TryGetValue("Override", out var value))
		{
			if (value is bool)
			{
				return (bool)value;
			}
			if (value is int && ((int)value == 0 || (int)value == 1))
			{
				return (int)value == 1;
			}
		}
		throw new InvalidDataException("此设备门户未报告定位覆盖状态。");
	}

	private async Task<Point> ReadPoint(CancellationToken token)
	{
		Dictionary<string, object> dictionary = ObjectFrom(await Request("ext/location/position", null, token).ConfigureAwait(continueOnCapturedContext: false));
		Dictionary<string, object> body = dictionary;
		if (!body.TryGetValue("Latitude", out var lat) || !body.TryGetValue("Longitude", out var lon) || lat == null || lon == null)
		{
			throw new InvalidDataException("设备门户未返回有效的经纬度。");
		}
		return MakePoint(Convert.ToDouble(lat, CultureInfo.InvariantCulture), Convert.ToDouble(lon, CultureInfo.InvariantCulture));
	}

	private static Point MakePoint(double lat, double lon)
	{
		if (!(lat >= -90.0) || !(lat <= 90.0) || !(lon >= -180.0) || !(lon <= 180.0))
		{
			throw new ArgumentOutOfRangeException("经纬度超出有效范围。");
		}
		Point point = new Point();
		point.Latitude = lat;
		point.Longitude = lon;
		return point;
	}

	private async Task SetEnabled(bool enabled, CancellationToken token)
	{
		await Request("ext/location/override", new
		{
			Override = enabled
		}, token).ConfigureAwait(continueOnCapturedContext: false);
		if (await IsOverridden(token).ConfigureAwait(continueOnCapturedContext: false) != enabled)
		{
			throw new InvalidDataException("设备门户未确认定位覆盖开关。");
		}
	}

	private async Task SetFirstPoint(Point p, CancellationToken token)
	{
		pending = p;
		// The first endpoint varies by Device Portal version. Keep the one that confirms the write.
		foreach (string path in new[] { PositionPath, OverridePath })
		{
			try
			{
				await Request(path, p, token).ConfigureAwait(false);
				if (p.Matches(await ReadPoint(token).ConfigureAwait(false)) && await IsOverridden(token).ConfigureAwait(false))
				{
					writePath = path;
					last = p;
					pending = null;
					return;
				}
			}
			catch (PortalError error) when (path == PositionPath &&
				(error.Status == 400 || error.Status == 404 || error.Status == 405 || error.Status == 501))
			{
				// Older portals accept the point at the override endpoint.
			}
		}
		throw new InvalidDataException("设备门户没有回读起点。请检查设备门户版本和定位设置。");
	}

	public async Task StartAsync(double latitude, double longitude, CancellationToken token)
	{
		Point first = MakePoint(latitude, longitude);
		await gate.WaitAsync(token).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (ownsOverride || awaitingEnableConfirmation)
			{
				throw new InvalidOperationException("设备门户定位会话已开始。");
			}
			await OpenPortal(token).ConfigureAwait(continueOnCapturedContext: false);
			if (await IsOverridden(token).ConfigureAwait(continueOnCapturedContext: false))
			{
				ExternalOverride = true;
				throw new InvalidOperationException("设备门户已有定位覆盖会话。请先在原应用中结束该会话。");
			}
			awaitingEnableConfirmation = true;
			Exception original = null;
			try
			{
				await SetEnabled(enabled: true, token).ConfigureAwait(continueOnCapturedContext: false);
				ownsOverride = true;
				awaitingEnableConfirmation = false;
				await SetFirstPoint(first, token).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				original = ex;
			}
			if (original != null)
			{
				try
				{
					await ReleaseOverride().ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception ex2)
				{
					throw new IOException("启动失败：" + original.Message + " 自动恢复尚未确认。请在设备门户的 Location 页确认会话归属后重试恢复。" + ex2.Message, original);
				}
				ExceptionDispatchInfo.Capture(original).Throw();
			}
		}
		finally
		{
			gate.Release();
		}
	}

	public async Task SendAsync(double latitude, double longitude, CancellationToken token)
	{
		Point current = MakePoint(latitude, longitude);
		await gate.WaitAsync(token).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (!ownsOverride || last == null)
			{
				throw new InvalidOperationException("设备门户定位会话尚未就绪。");
			}
			await WithRecovery(() => SendPoint(current, token), token).ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			gate.Release();
		}
	}

	private async Task SendPoint(Point current, CancellationToken token)
	{
		Point point = ((await IsOverridden(token).ConfigureAwait(continueOnCapturedContext: false)) ? (await ReadPoint(token).ConfigureAwait(continueOnCapturedContext: false)) : null);
		Point actual = point;
		if (pending != null && pending.Matches(actual))
		{
			last = pending;
		}
		if (!last.Matches(actual))
		{
			ExternalOverride = actual != null;
			Forget();
			throw new InvalidOperationException(ExternalOverride ? "门户坐标已由其他会话更改，已停止发送并保留其定位覆盖。" : "门户定位覆盖已关闭，本轮模拟已停止。");
		}
		if (!current.Matches(actual))
		{
			pending = current;
			await Request(writePath, current, token).ConfigureAwait(continueOnCapturedContext: false);
			if (!current.Matches(await ReadPoint(token).ConfigureAwait(continueOnCapturedContext: false)))
			{
				throw new InvalidDataException("设备门户未确认本次轨迹坐标。");
			}
		}
		last = current;
		pending = null;
	}

	private static bool CanReconnect(Exception error, int attempt)
	{
		if (error is PortalError portalError)
		{
			if (portalError.TokenRejected)
			{
				return attempt == 0;
			}
			if (portalError.Status != 408 && portalError.Status != 429 && portalError.Status != 502 && portalError.Status != 503)
			{
				return portalError.Status == 504;
			}
			return true;
		}
		if (error.GetBaseException() is AuthenticationException)
		{
			return false;
		}
		if (!(error is HttpRequestException))
		{
			return error is TaskCanceledException;
		}
		return true;
	}

	private async Task WithRecovery(Func<Task> operation, CancellationToken token)
	{
		int attempt = 0;
		while (true)
		{
			try
			{
				if (attempt > 0)
				{
					await Task.Delay(250 * attempt, token).ConfigureAwait(continueOnCapturedContext: false);
					client.Dispose();
					client = CreateClient();
					await OpenPortal(token).ConfigureAwait(continueOnCapturedContext: false);
				}
				await operation().ConfigureAwait(continueOnCapturedContext: false);
				if (attempt > 0)
				{
					ReconnectCount++;
				}
				break;
			}
			catch (Exception error)
			{
				if (attempt >= 2 || token.IsCancellationRequested || !CanReconnect(error, attempt))
				{
					throw;
				}
			}
			attempt++;
		}
	}

	private void Forget()
	{
		ownsOverride = false;
		awaitingEnableConfirmation = false;
		pending = null;
		last = null;
		writePath = null;
	}

	private async Task ReleaseOverride()
	{
		if (!ownsOverride && !awaitingEnableConfirmation)
		{
			return;
		}
		// A failed anonymous reconnect leaves the new client without a login.
		// Revalidate the same pinned TLS peer before an explicit recovery attempt.
		if (!loggedIn)
		{
			if (credentialsRejected) throw new InvalidOperationException("设备门户登录已失效。请在门户中核对位置覆盖状态。");
			await OpenPortal(CancellationToken.None).ConfigureAwait(false);
		}
		if (await IsOverridden(CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false))
		{
			// The portal can also be used by other sessions. An interrupted enable
			// is not proof that the active override belongs to this instance.
			if (!ownsOverride || (last == null && pending == null))
				throw new InvalidOperationException("不能确认当前定位覆盖属于本次模拟，已保留。请在门户中核对后再重试恢复。");
			Point observed = await ReadPoint(CancellationToken.None).ConfigureAwait(false);
			bool matchesLast = last != null && last.Matches(observed);
			bool matchesPending = pending != null && pending.Matches(observed);
			if (!matchesLast && !matchesPending)
			{
				if (last == null)
					throw new InvalidOperationException("无法确认当前坐标属于本轮模拟，请在门户中核对。");
				ExternalOverride = true;
				Forget();
				return;
			}
			await SetEnabled(enabled: false, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		}
		Forget();
	}

	public async Task StopAsync()
	{
		await gate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			if (ownsOverride || awaitingEnableConfirmation)
			{
				await WithRecovery(ReleaseOverride, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		finally
		{
			gate.Release();
		}
	}

	public void Dispose()
	{
		client.Dispose();
		gate.Dispose();
	}
}
