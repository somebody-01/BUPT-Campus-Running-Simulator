using System;
using System.Collections.Generic;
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
		public bool? ManualAddress { get; set; }
		public bool Enabled { get; set; }
		public string PeerSha256 { get; set; }
		public string ProtectedPassword { get; set; }
	}

	internal const string ProfileKey = @"Software\BinhaiRun\DevicePortal";
	internal const string PortSetting = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\WebManagement\Service";

	public string Address = "";
	public string User = "";
	public string Password = "";
	public bool Enabled;
	public bool ManualAddress;
	internal bool RememberPassword { get; private set; }
	internal bool SavedSecretUnreadable { get; private set; }
	internal string PeerSha256 { get; private set; } = "";
	private Profile saved;
	// Preserve the previous file-bound DPAPI record only while switching to
	// preview. The old credential is never decrypted or used for a new target.
	private Dictionary<string, object> legacyProfile;

	public PortalOptions() : this(loadProfile: true) { }

	internal PortalOptions(bool loadProfile)
	{
		if (!loadProfile) return;
		LegacyCertificateCleanup.RunOnce();
		try
		{
			using RegistryKey key = Registry.CurrentUser.OpenSubKey(ProfileKey);
			string text = key?.GetValue("Profile", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
			if (!string.IsNullOrEmpty(text) && text.Length <= 32768) ReadProfile(text);
		}
		catch (Exception)
		{
			// Keep a damaged profile untouched. A fresh login can replace it.
			SavedSecretUnreadable = true;
		}
	}

	internal bool NeedsLogin
	{
		get
		{
			if (!Enabled) return false;
			if (SavedSecretUnreadable || !ValidUser(User) || string.IsNullOrEmpty(Password)) return true;
			try { return Address != PortalEndpoint.Resolve(ManualAddress, Address); }
			catch (Exception) { return true; }
		}
	}

	internal string EndpointSummary
	{
		get
		{
			try { return PortalEndpoint.Describe(ManualAddress, Address); }
			catch (Exception) { return "暂时无法读取设备门户地址，请重新检测。"; }
		}
	}

	public static string DetectHttpsAddress() => PortalEndpoint.DetectHttpsAddress();

	public void DetectAddress()
	{
		if (!ManualAddress && string.IsNullOrWhiteSpace(Address)) Address = DetectHttpsAddress();
	}

	// Keep the empty fourth field so v1 automatic profiles retain their original DPAPI binding.
	private static byte[] Context(Profile p) =>
		Encoding.UTF8.GetBytes(string.Join("\0", "BUPT-Portal-v1", p.Address, p.User, "", p.PeerSha256));

	internal static bool ValidUser(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 300 &&
		value == value.Trim() && !value.Contains(":") && !Array.Exists(value.ToCharArray(), char.IsControl);

	private static bool IsSecure(Profile p) =>
		!string.IsNullOrEmpty(p.Address) && p.Address.StartsWith("https://", StringComparison.Ordinal) &&
		ValidUser(p.User) && p.PeerSha256 != null && p.PeerSha256.Length == 64 &&
		Array.TrueForAll(p.PeerSha256.ToCharArray(), Uri.IsHexDigit) && p.Address == PortalEndpoint.Resolve(true, p.Address);

	private void ReadProfile(string text)
	{
		var json = new JavaScriptSerializer();
		var fields = json.Deserialize<Dictionary<string, object>>(text);
		if (fields == null) return;
		var p = json.ConvertToType<Profile>(fields);
		Address = p.Address ?? "";
		User = p.User ?? "";
		Enabled = p.Enabled;
		// In v1.0.2 only automatic setup could remember a password. A changed
		// system port must never turn that old automatic address into a manual override.
		ManualAddress = p.ManualAddress ?? (string.IsNullOrEmpty(p.ProtectedPassword) &&
			Address.Length != 0 && (DetectHttpsAddress().Length > 0 ? Address != DetectHttpsAddress() :
			!Address.StartsWith("https://localhost:", StringComparison.OrdinalIgnoreCase)));
		p.ManualAddress = ManualAddress;
		saved = p;

		// An old file-based profile must be verified again. Never open or use that file.
		foreach (var entry in fields)
		{
			if (string.Equals(entry.Key, "CertificatePath", StringComparison.OrdinalIgnoreCase) &&
				entry.Value != null && !string.Equals(entry.Value as string, "", StringComparison.Ordinal))
			{
				SavedSecretUnreadable = true;
				legacyProfile = fields;
				return;
			}
		}
		if (string.IsNullOrEmpty(p.ProtectedPassword)) return;
		SavedSecretUnreadable = true;
		if (!IsSecure(p)) return;
		byte[] bytes = null;
		try
		{
			bytes = ProtectedData.Unprotect(Convert.FromBase64String(p.ProtectedPassword), Context(p), DataProtectionScope.CurrentUser);
			string value = new UTF8Encoding(false, true).GetString(bytes);
			if (value.Length == 0 || value.Length > 300) return;
			Password = value;
			PeerSha256 = p.PeerSha256;
			RememberPassword = true;
			SavedSecretUnreadable = false;
		}
		finally { if (bytes != null) Array.Clear(bytes, 0, bytes.Length); }
	}

	private static void Write(object p)
	{
		string text = new JavaScriptSerializer().Serialize(p);
		if (text.Length > 32768) throw new InvalidDataException("设置内容过长，请检查门户地址和用户名。");
		using RegistryKey key = Registry.CurrentUser.CreateSubKey(ProfileKey);
		key.SetValue("Profile", text, RegistryValueKind.String);
	}

	// Commit the validated credentials only after the whole profile was saved successfully.
	internal void Apply(bool enabled, string address, string user, string password, bool manualAddress,
		bool remember = false, string peer = "")
	{
		var p = new Profile { Address = address, User = user, ManualAddress = manualAddress,
			Enabled = enabled, PeerSha256 = peer };
		if (!IsSecure(p) || string.IsNullOrEmpty(password) || password.Length > 300 ||
			PortalEndpoint.Resolve(manualAddress, address) != address)
			throw new InvalidOperationException("请先核对本机 HTTPS 地址，再验证门户账号。");
		if (remember)
		{
			byte[] bytes = new UTF8Encoding(false, true).GetBytes(password);
			try
			{
				p.ProtectedPassword = Convert.ToBase64String(ProtectedData.Protect(bytes, Context(p), DataProtectionScope.CurrentUser));
			}
			catch (CryptographicException error)
			{
				throw new InvalidOperationException("Windows 无法保护密码。可取消勾选“在这台电脑上记住密码”后重试。", error);
			}
			finally { Array.Clear(bytes, 0, bytes.Length); }
		}
		else p.PeerSha256 = "";
		Write(p);
		Enabled = enabled;
		ManualAddress = manualAddress;
		Address = address;
		User = user;
		Password = password;
		saved = p;
		legacyProfile = null;
		RememberPassword = remember;
		PeerSha256 = peer;
		SavedSecretUnreadable = false;
	}

	// These two explicit actions operate on the saved profile, never on unsaved edits.
	internal void SetRouteOnly()
	{
		if (!Enabled) return;
		if (legacyProfile != null)
		{
			var preview = new Dictionary<string, object>(legacyProfile);
			foreach (var key in legacyProfile.Keys)
				if (string.Equals(key, "Enabled", StringComparison.OrdinalIgnoreCase)) preview[key] = false;
			Write(preview);
			legacyProfile = preview;
		}
		else if (saved != null)
		{
			var p = new Profile { Enabled = false, Address = saved.Address, ManualAddress = saved.ManualAddress,
				User = saved.User, PeerSha256 = saved.PeerSha256, ProtectedPassword = saved.ProtectedPassword };
			Write(p);
			saved = p;
		}
		Enabled = false;
	}

	internal void ForgetPassword()
	{
		if (saved != null || SavedSecretUnreadable)
		{
			var p = new Profile { Enabled = Enabled, Address = Address, ManualAddress = ManualAddress, User = User };
			Write(p);
			saved = p;
		}
		legacyProfile = null;
		RememberPassword = SavedSecretUnreadable = false;
		Password = PeerSha256 = "";
	}
}
