using System;
using System.IO;
using System.Security.Cryptography;

namespace BinhaiRun;

// The elevated helper accepts only these resources from its own assembly.
internal static class PortalFodSource
{
	internal static string ReadDeveloperMode() => ReadVerified("PortalDeveloperMode.cab", 4190121,
		"F3651249F6595E79882DBBFBADEE88F5AB3C039DBB9BB7A33A099ECC92CF9204");

	internal static string ReadWebDriver() => ReadVerified("PortalWebDriver.cab", 184712,
		"A57827455E0A441AFE4E3D508E8B5613711183985FC96A896AE7D30DA907652C");

	private static string ReadVerified(string resource, int length, string digest)
	{
		using Stream stream = typeof(PortalFodSource).Assembly.GetManifestResourceStream(resource);
		if (stream == null || stream.Length != length) throw new InvalidDataException("内置组件不完整，请重新下载完整安装包。");
		using BinaryReader reader = new BinaryReader(stream);
		byte[] cab = reader.ReadBytes(length);
		using SHA256 sha = SHA256.Create();
		if (cab.Length != length || BitConverter.ToString(sha.ComputeHash(cab)).Replace("-", "") != digest)
			throw new InvalidDataException("内置组件校验失败，请重新下载完整安装包。");
		return Convert.ToBase64String(cab);
	}
}
