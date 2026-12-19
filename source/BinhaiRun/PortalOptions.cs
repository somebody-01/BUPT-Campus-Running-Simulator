using System;
using System.IO;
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
	}

	internal const string ProfileKey = "Software\\BinhaiRun\\DevicePortal";

	internal const string PortSetting = "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WebManagement\\Service";

	public string Address = "";

	public string User = "";

	public string Password = "";

	public string CertificatePath = "";

	public bool Enabled;

	public PortalOptions()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\BinhaiRun\\DevicePortal");
			string text = ((registryKey == null) ? null : (registryKey.GetValue("Profile") as string));
			if (!string.IsNullOrEmpty(text) && text.Length <= 32768)
			{
				Profile profile = new JavaScriptSerializer().Deserialize<Profile>(text);
				if (profile != null)
				{
					Address = profile.Address ?? "";
					User = profile.User ?? "";
					CertificatePath = profile.CertificatePath ?? "";
					Enabled = profile.Enabled;
				}
			}
		}
		catch (Exception)
		{
		}
	}

	internal void Apply(bool enabled, string address, string user, string password, string certificatePath)
	{
		Profile profile = new Profile();
		profile.Enabled = enabled;
		profile.Address = address;
		profile.User = user;
		profile.CertificatePath = certificatePath;
		Profile obj = profile;
		string value = new JavaScriptSerializer().Serialize(obj);
		using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\BinhaiRun\\DevicePortal"))
		{
			registryKey.SetValue("Profile", value, RegistryValueKind.String);
		}
		Enabled = enabled;
		Address = address;
		User = user;
		Password = password;
		CertificatePath = certificatePath;
	}

	internal static string CertificateFolder()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BinhaiRun", "Certificates");
		Directory.CreateDirectory(text);
		return text;
	}

	public static string DetectHttpsAddress()
	{
		object value = Registry.GetValue("HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WebManagement\\Service", "HttpsPort", null);
		if (!(value is int) || (int)value <= 0 || (int)value > 65535)
		{
			return "";
		}
		return "https://localhost:" + value.ToString();
	}

	public void DetectAddress()
	{
		if (string.IsNullOrWhiteSpace(Address))
		{
			Address = DetectHttpsAddress();
		}
	}
}
