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

	private readonly PortalCertificatePin certificatePin;
	private readonly string expectedPeer;
	internal bool SavedPeerChanged { get; private set; }

	private byte[] verifiedServerCertificate;

	private readonly AuthenticationHeaderValue authorization;

	private HttpClient client;

	private CookieContainer cookies;

	private readonly SemaphoreSlim gate = new SemaphoreSlim(1);

	private readonly JavaScriptSerializer json = new JavaScriptSerializer();

	private bool ownsOverride;

	private Point last;

	private Point pending;

	private string writePath;

	internal bool CollectCertificateReport { private get; set; }

	internal string CertificateReport { get; private set; }

	public int ReconnectCount { get; private set; }

	public static Uri LocalAddress(string origin)
	{
		if (!Uri.TryCreate(origin, UriKind.Absolute, out var result) || (result.Scheme != Uri.UriSchemeHttp && result.Scheme != Uri.UriSchemeHttps) || !result.IsLoopback || result.UserInfo != "" || result.Query != "" || result.Fragment != "" || result.AbsolutePath != "/")
		{
			throw new ArgumentException("请输入设备门户显示的本机网址和端口，例如 https://localhost:50043 。");
		}
		if (!result.DnsSafeHost.Equals("localhost", StringComparison.OrdinalIgnoreCase) && (!IPAddress.TryParse(result.DnsSafeHost, out var address) || !IPAddress.IsLoopback(address)))
		{
			throw new ArgumentException("设备门户地址须为本机回环地址。");
		}
		return result;
	}

	public PortalSession(string origin, string user, string password)
		: this(origin, user, password, "")
	{
	}

	public PortalSession(string origin, string user, string password, string certificatePath, string expectedPeer = "")
	{
		Uri uri = LocalAddress(origin);
		bool flag = !string.IsNullOrEmpty(user);
		if (!flag && !string.IsNullOrEmpty(password))
		{
			throw new ArgumentException("请同时填写设备门户用户名。");
		}
		if (flag && (uri.Scheme != Uri.UriSchemeHttps || user.Contains(":")))
		{
			throw new ArgumentException("使用门户凭据时须填写 HTTPS 网址，且用户名中不能包含冒号。");
		}
		this.origin = uri;
		this.expectedPeer = expectedPeer ?? "";
		if (this.expectedPeer.Length != 0 && uri.Scheme != Uri.UriSchemeHttps)
			throw new ArgumentException("记住的密码只能用于原来的本机 HTTPS 地址。");
		if (!string.IsNullOrWhiteSpace(certificatePath))
		{
			if (uri.Scheme != Uri.UriSchemeHttps)
			{
				throw new ArgumentException("指定证书时请使用本机 HTTPS 地址。");
			}
			certificatePin = PortalTls.LoadPin(certificatePath);
		}
		if (flag)
		{
			authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + (password ?? ""))));
		}
		client = CreateClient();
	}

	private HttpClient CreateClient()
	{
		cookies = new CookieContainer();
		HttpClientHandler httpClientHandler = new HttpClientHandler();
		httpClientHandler.AllowAutoRedirect = false;
		httpClientHandler.UseProxy = false;
		httpClientHandler.UseCookies = true;
		httpClientHandler.CookieContainer = cookies;
		httpClientHandler.SslProtocols = SslProtocols.None;
		HttpClientHandler httpClientHandler2 = httpClientHandler;
		if (origin.Scheme == Uri.UriSchemeHttps)
		{
			httpClientHandler2.ServerCertificateCustomValidationCallback = delegate(HttpRequestMessage request, X509Certificate2 cert, X509Chain chain, SslPolicyErrors errors)
			{
				bool flag = PortalTls.Validate(origin, request, cert, chain, errors, certificatePin);
				if (flag && expectedPeer.Length > 0 &&
					(cert == null || !string.Equals(PortalTls.Fingerprint(cert.RawData), expectedPeer, StringComparison.OrdinalIgnoreCase)))
				{
					SavedPeerChanged = true;
					CertificateReport = "门户证书已更换。请重新核对并输入密码。";
					verifiedServerCertificate = null;
					return false;
				}
				verifiedServerCertificate = ((flag && cert != null) ? cert.RawData : null);
				if (CollectCertificateReport)
				{
					string text = ((certificatePin == null) ? (errors switch
					{
						SslPolicyErrors.RemoteCertificateChainErrors => flag ? "本机门户证书或 HTTP.sys 端口绑定" : "Windows 信任链及本机门户证书或 HTTP.sys 端口绑定",
						SslPolicyErrors.None => "Windows 系统信任链", 
						_ => "Windows TLS 校验", 
					}) : (certificatePin.IsRootAuthority ? "所选根证书" : "所选门户证书"));
					string text2 = (flag ? ("已通过" + text + "核对") : ("核对失败（" + text + "）"));
					if (!flag)
					{
						if (errors != SslPolicyErrors.None)
						{
							text2 = text2 + " · " + errors;
						}
						if (chain != null && chain.ChainStatus.Length > 0)
						{
							text2 = text2 + " · " + string.Join("、", chain.ChainStatus.Select((X509ChainStatus s) => s.Status.ToString()));
						}
						if (certificatePin != null)
						{
							text2 += "。所选证书与本次连接不匹配或证书链无效";
						}
					}
					CertificateReport = text2 + Environment.NewLine + ((cert == null) ? "服务器未提供证书。" : ("服务器证书" + Environment.NewLine + PortalTls.DescribeCertificate(cert)));
				}
				return flag;
			};
		}
		HttpClient httpClient = new HttpClient(httpClientHandler2);
		httpClient.BaseAddress = origin;
		httpClient.Timeout = TimeSpan.FromSeconds(5.0);
		httpClient.MaxResponseContentBufferSize = 65536L;
		HttpClient httpClient2 = httpClient;
		httpClient2.DefaultRequestHeaders.TryAddWithoutValidation("Origin", origin.GetLeftPart(UriPartial.Authority));
		httpClient2.DefaultRequestHeaders.Authorization = authorization;
		return httpClient2;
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
			object obj;
			if (!flag)
			{
				switch (status)
				{
				default:
					obj = "";
					break;
				case 300:
				case 301:
				case 302:
				case 303:
				case 304:
				case 305:
				case 306:
				case 307:
				case 308:
				case 309:
				case 310:
				case 311:
				case 312:
				case 313:
				case 314:
				case 315:
				case 316:
				case 317:
				case 318:
				case 319:
				case 320:
				case 321:
				case 322:
				case 323:
				case 324:
				case 325:
				case 326:
				case 327:
				case 328:
				case 329:
				case 330:
				case 331:
				case 332:
				case 333:
				case 334:
				case 335:
				case 336:
				case 337:
				case 338:
				case 339:
				case 340:
				case 341:
				case 342:
				case 343:
				case 344:
				case 345:
				case 346:
				case 347:
				case 348:
				case 349:
				case 350:
				case 351:
				case 352:
				case 353:
				case 354:
				case 355:
				case 356:
				case 357:
				case 358:
				case 359:
				case 360:
				case 361:
				case 362:
				case 363:
				case 364:
				case 365:
				case 366:
				case 367:
				case 368:
				case 369:
				case 370:
				case 371:
				case 372:
				case 373:
				case 374:
				case 375:
				case 376:
				case 377:
				case 378:
				case 379:
				case 380:
				case 381:
				case 382:
				case 383:
				case 384:
				case 385:
				case 386:
				case 387:
				case 388:
				case 389:
				case 390:
				case 391:
				case 392:
				case 393:
				case 394:
				case 395:
				case 396:
				case 397:
				case 398:
				case 399:
					obj = "请改用门户显示的本机 HTTPS 端口。";
					break;
				case 401:
				case 403:
					obj = "请检查门户账号、密码和访问权限。";
					break;
				}
			}
			else
			{
				obj = "门户的会话令牌失效。";
			}
			string text = (string)obj;
			throw new PortalError(status, "设备门户 " + path + " 返回 HTTP " + status + "。" + text, flag);
		}
		return await res.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false);
	}

	private async Task OpenPortal(CancellationToken token)
	{
		using HttpResponseMessage response = await client.GetAsync(client.BaseAddress, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(continueOnCapturedContext: false);
		if (!response.IsSuccessStatusCode)
		{
			throw new PortalError((int)response.StatusCode, "打开设备门户首页失败。HTTP " + (int)response.StatusCode + "。请检查本机地址和门户登录设置。");
		}
	}

	public async Task<bool> TestConnectionAsync(CancellationToken token)
	{
		await OpenPortal(token).ConfigureAwait(continueOnCapturedContext: false);
		return await IsOverridden(token).ConfigureAwait(continueOnCapturedContext: false);
	}

	public async Task<byte[]> ReadServerCertificateAsync(CancellationToken token)
	{
		if (origin.Scheme != Uri.UriSchemeHttps)
		{
			throw new ArgumentException("读取门户证书需要使用本机 HTTPS 地址，HTTP 连接没有 TLS 证书。");
		}
		using (await client.GetAsync(origin, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(continueOnCapturedContext: false))
		{
			if (verifiedServerCertificate == null)
			{
				throw new InvalidDataException("未能读取已验证的门户证书。");
			}
			return (byte[])verifiedServerCertificate.Clone();
		}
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
			if (ownsOverride)
			{
				throw new InvalidOperationException("设备门户定位会话已开始。");
			}
			await OpenPortal(token).ConfigureAwait(continueOnCapturedContext: false);
			if (await IsOverridden(token).ConfigureAwait(continueOnCapturedContext: false))
			{
				throw new InvalidOperationException("设备门户已有定位覆盖会话。请先结束该会话。");
			}
			ownsOverride = true;
			Exception original = null;
			try
			{
				await SetEnabled(enabled: true, token).ConfigureAwait(continueOnCapturedContext: false);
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
					throw new IOException("启动失败：" + original.Message + " 自动恢复尚未确认。请重试停止，或在设备门户的 Location 页关闭覆盖。" + ex2.Message, original);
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
			Forget();
			throw new InvalidOperationException("设备门户覆盖状态或坐标已被其他操作更改，系统位置回放已停止。");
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
			if (portalError.Status == 401 || portalError.TokenRejected)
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
		pending = null;
		last = null;
		writePath = null;
	}

	private async Task ReleaseOverride()
	{
		if (!ownsOverride)
		{
			return;
		}
		if (await IsOverridden(CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false))
		{
			if (last != null)
			{
				Point observed = await ReadPoint(CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
				if (!last.Matches(observed) && (pending == null || !pending.Matches(observed)))
				{
					Forget();
					throw new InvalidOperationException("门户位置已由其他会话更改，其覆盖已保留。");
				}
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
			if (ownsOverride)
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
