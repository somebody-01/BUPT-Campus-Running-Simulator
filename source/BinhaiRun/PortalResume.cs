using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace BinhaiRun;

// Registered only after the user explicitly chooses to restart during setup.
// Windows consumes the entry once. It never contains a password or starts a simulation.
internal static class PortalResume
{
	internal const string Flag = "--resume-portal-setup";
	private const string Key = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
	private const string Name = "BUPTRunSimulator.ResumeSetup";
	private static string Command => "\"" + typeof(PortalResume).Assembly.Location + "\" " + Flag;

	internal static void ClearIfOwned()
	{
		try
		{
			using var key = Registry.CurrentUser.OpenSubKey(Key, true);
			if (string.Equals(key?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase))
				key.DeleteValue(Name, false);
		}
		catch (Exception) { /* A restricted account can always reopen setup manually. */ }
	}

	internal static void RestartAfterConfirmation()
	{
		string command = Command;
		if (command.Length > 259)
			throw new InvalidOperationException("程序路径过长。请手动重启电脑，然后重新打开“一键配置”。");
		using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Key))
		{
			object existing = key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
			if (existing != null && !string.Equals(existing as string, command, StringComparison.OrdinalIgnoreCase))
				throw new InvalidOperationException("已有另一个待继续的配置。可手动重启，登录后再打开“一键配置”。");
			key.SetValue(Name, command, RegistryValueKind.String);
		}
		try
		{
			// A positive shutdown timeout implies /f. Use zero and never force apps to close.
			using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0")
			{
				WorkingDirectory = Environment.SystemDirectory, UseShellExecute = false, CreateNoWindow = true
			});
			if (process == null || (process.WaitForExit(5000) && process.ExitCode != 0))
				throw new InvalidOperationException("Windows 未接受重启请求。请手动重启，登录后点“一键配置”。");
		}
		catch
		{
			ClearIfOwned();
			throw;
		}
	}
}
