using System;
using System.IO;
using System.Security.Cryptography;

namespace BinhaiRun;

// The only component source is a resource in this application. The elevated
// helper reads its own image, never a path or a package supplied by a caller.
internal static class PortalFodSource
{
	internal const string CabSha256 = "F3651249F6595E79882DBBFBADEE88F5AB3C039DBB9BB7A33A099ECC92CF9204";
	internal const int CabLength = 4190121;

	internal static string ReadBundled()
	{
		using Stream stream = typeof(PortalFodSource).Assembly.GetManifestResourceStream("PortalDeveloperMode.cab");
		if (stream == null || stream.Length != CabLength) throw new InvalidDataException("内置组件不完整，请重新下载完整安装包。");
		using BinaryReader reader = new BinaryReader(stream);
		byte[] cab = reader.ReadBytes(CabLength);
		using SHA256 sha = SHA256.Create();
		if (cab.Length != CabLength || BitConverter.ToString(sha.ComputeHash(cab)).Replace("-", "") != CabSha256)
			throw new InvalidDataException("内置组件校验失败，请重新下载完整安装包。");
		return Convert.ToBase64String(cab);
	}
}
