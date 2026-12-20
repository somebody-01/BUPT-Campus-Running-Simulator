using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Win32;

namespace TrackSystem;

internal static class PortalTls
{
	private const string ServerAuth = "1.3.6.1.5.5.7.3.1";

	private const X509ChainStatusFlags MissingAnchor = X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain;

	internal static string Fingerprint(byte[] der)
	{
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(der)).Replace("-", "");
	}

	internal static string DescribeCertificate(X509Certificate2 cert)
	{
		return "主题\u3000" + cert.Subject + Environment.NewLine + "签发者\u3000" + cert.Issuer + Environment.NewLine + "有效期\u3000" + cert.NotBefore.ToString("yyyy-MM-dd HH:mm") + " 至 " + cert.NotAfter.ToString("yyyy-MM-dd HH:mm") + "（本地时间）" + Environment.NewLine + "SHA-256\u3000" + Fingerprint(cert.RawData);
	}

	[DllImport("crypt32.dll", ExactSpelling = true)]
	private static extern bool CryptVerifyCertificateSignatureEx(IntPtr provider, uint encoding, uint subjectType, IntPtr subject, uint issuerType, IntPtr issuer, uint flags, IntPtr extra);

	public static PortalCertificatePin LoadPin(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			throw new ArgumentException("请选择本机的公有证书文件。");
		}
		string fullPath = Path.GetFullPath(path);
		if (fullPath.StartsWith("\\\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(fullPath)).DriveType == DriveType.Network)
		{
			throw new ArgumentException("请选择本机磁盘上的公有证书文件。");
		}
		byte[] array;
		using (FileStream fileStream = File.OpenRead(fullPath))
		{
			using BinaryReader binaryReader = new BinaryReader(fileStream);
			if (fileStream.Length < 1 || fileStream.Length > 1048576)
			{
				throw new InvalidDataException("请选择只含一张公有证书的 DER 或 PEM 文件。不能使用私钥、PFX 或证书集合。");
			}
			array = binaryReader.ReadBytes((int)fileStream.Length);
		}
		if (array[0] != 48)
		{
			string text = Encoding.UTF8.GetString(array).TrimStart('\ufeff').Trim();
			if (!text.StartsWith("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal) || !text.EndsWith("-----END CERTIFICATE-----", StringComparison.Ordinal))
			{
				throw new InvalidDataException("请选择只含一张公有证书的 DER 或 PEM 文件。不能使用私钥、PFX 或证书集合。");
			}
			try
			{
				array = Convert.FromBase64String(text.Substring("-----BEGIN CERTIFICATE-----".Length, text.Length - "-----BEGIN CERTIFICATE-----".Length - "-----END CERTIFICATE-----".Length));
			}
			catch (FormatException innerException)
			{
				throw new InvalidDataException("请选择只含一张公有证书的 DER 或 PEM 文件。不能使用私钥、PFX 或证书集合。", innerException);
			}
		}
		try
		{
			if (X509Certificate2.GetCertContentType(array) != X509ContentType.Cert)
			{
				throw new InvalidDataException("请选择只含一张公有证书的 DER 或 PEM 文件。不能使用私钥、PFX 或证书集合。");
			}
			using X509Certificate2 x509Certificate = new X509Certificate2(array);
			if (x509Certificate.HasPrivateKey || !array.SequenceEqual(x509Certificate.RawData))
			{
				throw new InvalidDataException("请选择只含一张公有证书的 DER 或 PEM 文件。不能使用私钥、PFX 或证书集合。");
			}
			DateTime utcNow = DateTime.UtcNow;
			if (utcNow < x509Certificate.NotBefore.ToUniversalTime() || utcNow > x509Certificate.NotAfter.ToUniversalTime())
			{
				throw new InvalidDataException("所选证书已过期或尚未生效。请使用有效的公有证书。");
			}
			bool flag = x509Certificate.Extensions.OfType<X509BasicConstraintsExtension>().FirstOrDefault()?.CertificateAuthority ?? false;
			bool flag2 = x509Certificate.SubjectName.RawData.SequenceEqual(x509Certificate.IssuerName.RawData);
			if (flag && !flag2)
			{
				throw new InvalidDataException("请选择服务器叶证书或自签名根 CA 证书。");
			}
			if (flag2 && !CryptVerifyCertificateSignatureEx(IntPtr.Zero, 1u, 2u, x509Certificate.Handle, 2u, x509Certificate.Handle, 1u, IntPtr.Zero))
			{
				throw new InvalidDataException("所选证书的自签名无效。");
			}
			X509KeyUsageExtension x509KeyUsageExtension = x509Certificate.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault();
			if (flag && x509KeyUsageExtension != null && (x509KeyUsageExtension.KeyUsages & X509KeyUsageFlags.KeyCertSign) == 0)
			{
				throw new InvalidDataException("所选 CA 证书不能签发证书。");
			}
			X509EnhancedKeyUsageExtension x509EnhancedKeyUsageExtension = x509Certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().FirstOrDefault();
			if (x509EnhancedKeyUsageExtension != null && !x509EnhancedKeyUsageExtension.EnhancedKeyUsages.Cast<Oid>().Any((Oid o) => o.Value == "1.3.6.1.5.5.7.3.1" || o.Value == "2.5.29.37.0"))
			{
				throw new InvalidDataException("所选证书的用途不包括 TLS 服务器身份验证。");
			}
			return new PortalCertificatePin(x509Certificate, flag);
		}
		catch (CryptographicException innerException2)
		{
			throw new InvalidDataException("请选择只含一张公有证书的 DER 或 PEM 文件。不能使用私钥、PFX 或证书集合。", innerException2);
		}
	}

	public static bool Validate(Uri origin, HttpRequestMessage request, X509Certificate2 peer, X509Chain chain, SslPolicyErrors errors)
	{
		return Validate(origin, request, peer, chain, errors, null);
	}

	public static bool Validate(Uri origin, HttpRequestMessage request, X509Certificate2 peer, X509Chain chain, SslPolicyErrors errors, PortalCertificatePin pin)
	{
		if (origin == null || !origin.IsAbsoluteUri || request == null || request.RequestUri == null || !request.RequestUri.IsAbsoluteUri || origin.Scheme != "https" || !origin.IsLoopback || !origin.IsBaseOf(request.RequestUri) || !string.Equals(origin.DnsSafeHost, request.RequestUri.DnsSafeHost, StringComparison.OrdinalIgnoreCase) || origin.Port != request.RequestUri.Port || origin.Scheme != request.RequestUri.Scheme)
		{
			return false;
		}
		if (pin != null)
		{
			if (!origin.DnsSafeHost.Equals("localhost", StringComparison.OrdinalIgnoreCase) && (!IPAddress.TryParse(origin.DnsSafeHost, out var address) || !IPAddress.IsLoopback(address)))
			{
				return false;
			}
			if (peer == null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != SslPolicyErrors.None)
			{
				return false;
			}
			try
			{
				return MatchPin(peer, chain, errors, pin, DateTime.UtcNow);
			}
			catch (CryptographicException)
			{
				return false;
			}
		}
		switch (errors)
		{
		case SslPolicyErrors.None:
			return true;
		case SslPolicyErrors.RemoteCertificateChainErrors:
			if (peer != null && chain != null)
			{
				try
				{
					byte[] boundDer = HttpCertificateBinding.FindPeer(origin, peer.RawData, HttpCertificateBinding.ReadRegistration);
					if (MatchBoundLeaf(peer, chain, boundDer, DateTime.UtcNow)) return true;
					// Windows may restrict HTTP.sys queries for a standard user. Only accept
					// the identical leaf in the machine's WDP store at the registered HTTPS port.
					if (boundDer != null || !(Registry.GetValue(
						@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\WebManagement\Service",
						"HttpsPort", null) is int port) || port != origin.Port) return false;
					byte[] local = HttpCertificateBinding.PortalLeaf(peer.Thumbprint);
					return MatchBoundLeaf(peer, chain, local, DateTime.UtcNow);
				}
				catch (CryptographicException)
				{
					return false;
				}
				catch (SecurityException)
				{
					return false;
				}
				catch (UnauthorizedAccessException)
				{
					return false;
				}
				catch (EntryPointNotFoundException)
				{
					return false;
				}
				catch (DllNotFoundException)
				{
					return false;
				}
			}
			goto default;
		default:
			return false;
		}
	}

	private static X509ChainStatusFlags Status(X509Chain chain)
	{
		X509ChainStatusFlags x509ChainStatusFlags = X509ChainStatusFlags.NoError;
		X509ChainStatus[] chainStatus = chain.ChainStatus;
		foreach (X509ChainStatus x509ChainStatus in chainStatus)
		{
			x509ChainStatusFlags |= x509ChainStatus.Status;
		}
		return x509ChainStatusFlags;
	}

	private static bool MatchPin(X509Certificate2 peer, X509Chain chain, SslPolicyErrors errors, PortalCertificatePin pin, DateTime now)
	{
		if (now < pin.NotBeforeUtc || now > pin.NotAfterUtc || now < peer.NotBefore.ToUniversalTime() || now > peer.NotAfter.ToUniversalTime())
		{
			return false;
		}
		if (!pin.IsRootAuthority)
		{
			if (peer.RawData.SequenceEqual(pin.CertificateDer))
			{
				if (errors != SslPolicyErrors.None)
				{
					if (chain != null)
					{
						return MatchBoundLeaf(peer, chain, pin.CertificateDer, now);
					}
					return false;
				}
				return true;
			}
			return false;
		}
		if (chain == null || chain.ChainElements.Count == 0 || !chain.ChainElements[0].Certificate.RawData.SequenceEqual(peer.RawData))
		{
			return false;
		}
		X509ChainStatusFlags x509ChainStatusFlags = Status(chain);
		if ((x509ChainStatusFlags & ~(X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain)) != X509ChainStatusFlags.NoError)
		{
			return false;
		}
		if (MatchesRoot(chain, pin))
		{
			return true;
		}
		using X509Certificate2 certificate = new X509Certificate2(pin.CertificateDer);
		using X509Chain x509Chain = new X509Chain();
		x509Chain.ChainPolicy.RevocationMode = chain.ChainPolicy.RevocationMode;
		x509Chain.ChainPolicy.RevocationFlag = chain.ChainPolicy.RevocationFlag;
		x509Chain.ChainPolicy.UrlRetrievalTimeout = chain.ChainPolicy.UrlRetrievalTimeout;
		x509Chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
		X509ChainElementEnumerator enumerator = chain.ChainElements.GetEnumerator();
		while (enumerator.MoveNext())
		{
			X509ChainElement current = enumerator.Current;
			x509Chain.ChainPolicy.ExtraStore.Add(current.Certificate);
		}
		x509Chain.ChainPolicy.ExtraStore.Add(certificate);
		x509Chain.Build(peer);
		return MatchesRoot(x509Chain, pin);
	}

	private static bool MatchesRoot(X509Chain chain, PortalCertificatePin pin)
	{
		int count = chain.ChainElements.Count;
		if (count > 0 && (Status(chain) & ~X509ChainStatusFlags.UntrustedRoot) == 0)
		{
			return chain.ChainElements[count - 1].Certificate.RawData.SequenceEqual(pin.CertificateDer);
		}
		return false;
	}

	internal static bool MatchBoundLeaf(X509Certificate2 peer, X509Chain chain, byte[] boundDer, DateTime utc)
	{
		if (boundDer == null || !peer.RawData.SequenceEqual(boundDer) || utc < peer.NotBefore.ToUniversalTime() || utc > peer.NotAfter.ToUniversalTime())
		{
			return false;
		}
		X509ChainStatusFlags x509ChainStatusFlags = Status(chain);
		if (x509ChainStatusFlags != X509ChainStatusFlags.NoError)
		{
			return (x509ChainStatusFlags & ~(X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain)) == 0;
		}
		return false;
	}
}
