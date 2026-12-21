using System;
using System.Linq;
using System.Net.Http;
using System.Net.Security;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace TrackSystem;

internal static class PortalTls
{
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

	public static bool Validate(Uri origin, HttpRequestMessage request, X509Certificate2 peer, X509Chain chain, SslPolicyErrors errors)
	{
		if (origin == null || !origin.IsAbsoluteUri || request == null || request.RequestUri == null || !request.RequestUri.IsAbsoluteUri || origin.Scheme != "https" || !origin.IsLoopback || !origin.IsBaseOf(request.RequestUri) || !string.Equals(origin.DnsSafeHost, request.RequestUri.DnsSafeHost, StringComparison.OrdinalIgnoreCase) || origin.Port != request.RequestUri.Port || origin.Scheme != request.RequestUri.Scheme)
		{
			return false;
		}
		if (peer == null || chain == null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0)
			return false;
		try
		{
			// A valid localhost TLS certificate alone does not identify Device Portal.
			// If HTTP.sys reports a binding, it must belong to WDP and match the peer.
			var registered = HttpCertificateBinding.ReadRegistration(origin);
			byte[] expected;
			if (registered != null)
			{
				expected = HttpCertificateBinding.FindPeer(origin, peer.RawData, u =>
					u == origin ? registered : HttpCertificateBinding.ReadRegistration(u));
			}
			else
			{
				// Limited accounts may not be allowed to query HTTP.sys. Restrict the
				// fallback to the registered WDP port and exact machine-store leaf.
				if (origin.Port != BinhaiRun.PortalEndpoint.HttpsPort) return false;
				expected = HttpCertificateBinding.PortalLeaf(peer.Thumbprint);
			}
			return MatchBoundLeaf(peer, chain, expected, DateTime.UtcNow);
		}
		catch (Exception ex) when (ex is CryptographicException || ex is SecurityException ||
			ex is UnauthorizedAccessException || ex is EntryPointNotFoundException || ex is DllNotFoundException)
		{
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

	// A valid trusted chain is also acceptable. The caller separately
	// verifies server name, WDP ownership, exact DER bytes and validity dates.
	internal static bool AllowedChainStatus(X509ChainStatusFlags status) => (status & ~MissingAnchor) == 0;

	internal static bool MatchBoundLeaf(X509Certificate2 peer, X509Chain chain, byte[] boundDer, DateTime utc)
	{
		if (peer == null || chain == null || boundDer == null || !peer.RawData.SequenceEqual(boundDer) || utc < peer.NotBefore.ToUniversalTime() || utc > peer.NotAfter.ToUniversalTime())
		{
			return false;
		}
		return AllowedChainStatus(Status(chain));
	}
}
