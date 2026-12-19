using System;
using System.Security.Cryptography.X509Certificates;

namespace TrackSystem;

internal sealed class PortalCertificatePin
{
	internal readonly byte[] CertificateDer;

	internal readonly DateTime NotBeforeUtc;

	public readonly DateTime NotAfterUtc;

	public readonly string Subject;

	public readonly string Sha256Fingerprint;

	public readonly bool IsRootAuthority;

	internal PortalCertificatePin(X509Certificate2 certificate, bool root)
	{
		CertificateDer = certificate.RawData;
		Subject = certificate.Subject;
		NotBeforeUtc = certificate.NotBefore.ToUniversalTime();
		NotAfterUtc = certificate.NotAfter.ToUniversalTime();
		IsRootAuthority = root;
		Sha256Fingerprint = PortalTls.Fingerprint(CertificateDer);
	}
}
