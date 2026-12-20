using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace BinhaiRun;

internal sealed class PortalOptions
{
	private sealed class Profile
	{
		public string Address { get; set; }
		public string User { get; set; }
		public string CertificatePath { get; set; }
		public bool Enabled { get; set; }
		public string PeerSha256 { get; set; }
		public string ProtectedPassword { get; set; }
	}

	internal const string ProfileKey = @"Software\BinhaiRun\DevicePortal";
	internal const string PortSetting = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\WebManagement\Service";

	public string Address = "";
	public string User = "";
	public string Password = "";
	public string CertificatePath = "";
	public bool Enabled;
	internal bool RememberPassword { get; private set; }
	internal bool SavedSecretUnreadable { get; private set; }
	internal string PeerSha256 { get; private set; } = "";

	public PortalOptions()
	{
		try
		{
			using RegistryKey key = Registry.CurrentUser.OpenSubKey(ProfileKey);
			string text = key?.GetValue("Profile") as string;
			if (!string.IsNullOrEmpty(text) && text.Length <= 32768)
			{
				ReadProfile(text);
			}
		}
		catch (Exception)
		{
			// The setup page is still usable if a previous profile cannot be read.
		}
	}

	// Bind the protected value to this profile, portal address, user and verified TLS peer.
	private static byte[] Context(Profile p) =>
		Encoding.UTF8.GetBytes(string.Join("\0", "BUPT-Portal-v1", p.Address, p.User, p.CertificatePath, p.PeerSha256));

	private static bool IsSecure(Profile p)
	{
		return Uri.TryCreate(p.Address, UriKind.Absolute, out var uri)
			&& uri.Scheme == Uri.UriSchemeHttps && uri.IsLoopback && uri.UserInfo.Length == 0
			&& uri.AbsolutePath == "/" && uri.Query.Length == 0 && uri.Fragment.Length == 0
			&& !string.IsNullOrWhiteSpace(p.User) && !p.User.Contains(":")
			&& p.PeerSha256 != null && p.PeerSha256.Length == 64
			&& Array.TrueForAll(p.PeerSha256.ToCharArray(), Uri.IsHexDigit);
	}

	private void ReadProfile(string text)
	{
		Profile p = new JavaScriptSerializer().Deserialize<Profile>(text);
		if (p == null) return;
		Address = p.Address ?? "";
		User = p.User ?? "";
		CertificatePath = p.CertificatePath ?? "";
		Enabled = p.Enabled;
		if (string.IsNullOrEmpty(p.ProtectedPassword)) return;
		SavedSecretUnreadable = true;
		if (!IsSecure(p)) return;
		byte[] bytes = null;
		try
		{
			bytes = ProtectedData.Unprotect(Convert.FromBase64String(p.ProtectedPassword), Context(p), DataProtectionScope.CurrentUser);
			Password = new UTF8Encoding(false, true).GetString(bytes);
			if (Password.Length == 0) return;
			PeerSha256 = p.PeerSha256;
			RememberPassword = true;
			SavedSecretUnreadable = false;
		}
		finally { if (bytes != null) Array.Clear(bytes, 0, bytes.Length); }
	}

	internal void Apply(bool enabled, string address, string user, string password, string certificatePath,
		bool remember = false, string peer = "")
	{
		var p = new Profile { Address = address ?? "", User = user ?? "", CertificatePath = certificatePath ?? "",
			Enabled = enabled, PeerSha256 = remember ? peer : "" };
		if (remember)
		{
			if (!IsSecure(p) || string.IsNullOrEmpty(password))
				throw new InvalidOperationException("请先通过本机 HTTPS 连接验证账号，再记住密码。");
			byte[] bytes = Encoding.UTF8.GetBytes(password);
			try
			{
				p.ProtectedPassword = Convert.ToBase64String(ProtectedData.Protect(bytes, Context(p), DataProtectionScope.CurrentUser));
			}
			catch (CryptographicException error)
			{
				throw new InvalidOperationException("Windows 无法保护密码。可取消勾选“记住密码”后重试。", error);
			}
			finally { Array.Clear(bytes, 0, bytes.Length); }
		}

		// Replace the entire record in one write. Opting out also removes any old encrypted value.
		string text = new JavaScriptSerializer().Serialize(p);
		if (text.Length > 32768) throw new InvalidDataException("设置内容过长，请检查地址和证书路径。");
		using (RegistryKey key = Registry.CurrentUser.CreateSubKey(ProfileKey)) key.SetValue("Profile", text, RegistryValueKind.String);
		Enabled = enabled;
		Address = p.Address;
		User = p.User;
		Password = password ?? "";
		CertificatePath = p.CertificatePath;
		RememberPassword = remember;
		PeerSha256 = peer ?? "";
		SavedSecretUnreadable = false;
	}

	internal void ForgetPassword() => Apply(Enabled, Address, User, "", CertificatePath, false);

	internal static string CertificateFolder()
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BinhaiRun", "Certificates");
		Directory.CreateDirectory(path);
		return path;
	}

	public static string DetectHttpsAddress()
	{
		object port = Registry.GetValue(PortSetting, "HttpsPort", null);
		return port is int n && n > 0 && n <= 65535 ? "https://localhost:" + n.ToString() : "";
	}

	public void DetectAddress()
	{
		if (string.IsNullOrWhiteSpace(Address)) Address = DetectHttpsAddress();
	}
}
