using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace BinhaiRun;

internal static class PortalSetupRunner
{
	internal const string WorkerFlag = "--configure-device-portal";
	private const string PipePrefix = "BinhaiRun.PortalSetup.";
	private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);

	internal static Task<PortalSetupReport> InspectAsync() => Task.Run(() => RunScript(false));

	internal static Task<PortalSetupReport> ConfigureAsync() =>
		IsAdmin() ? Task.Run(() => RunScript(true)) : Task.Run(ThroughWorkerAsync);

	private static bool IsAdmin()
	{
		using WindowsIdentity current = WindowsIdentity.GetCurrent();
		return new WindowsPrincipal(current).IsInRole(WindowsBuiltInRole.Administrator);
	}

	private static async Task<PortalSetupReport> ThroughWorkerAsync()
	{
		try
		{
			string id = Guid.NewGuid().ToString("N");
			var security = new PipeSecurity();
			using (var user = WindowsIdentity.GetCurrent())
				security.AddAccessRule(new PipeAccessRule(user.User, PipeAccessRights.FullControl, AccessControlType.Allow));
			security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
				PipeAccessRights.ReadWrite, AccessControlType.Allow));
			using var pipe = new NamedPipeServerStream(PipePrefix + id, PipeDirection.In, 1,
				PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, security);
			var start = new ProcessStartInfo(typeof(PortalSetupRunner).Assembly.Location, WorkerFlag + " " + id)
			{
				UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory
			};
			using var worker = Process.Start(start);
			Task connected = pipe.WaitForConnectionAsync();
			Task exited = Task.Run(() => worker.WaitForExit());
			await Task.WhenAny(connected, exited, Task.Delay(25000)).ConfigureAwait(false);
			if (!connected.IsCompleted) throw new IOException("配置进程没有响应，请重新检测。");
			await connected.ConfigureAwait(false);
			if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint peer) || peer != worker.Id)
				throw new IOException("配置进程身份不匹配，请重试。");
			using var reader = new StreamReader(pipe, Utf8, false, 4096, true);
			string response = await reader.ReadLineAsync().ConfigureAwait(false);
			await exited.ConfigureAwait(false);
			return Decode(response, worker.ExitCode);
		}
		catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
		{
			return new PortalSetupReport { Status = "Canceled", Code = 14, Stage = "已取消", Message = "你取消了管理员授权。需要时再点“一键配置”即可。" };
		}
		catch (Exception ex) { return PortalSetupReport.Failure("启动配置进程", ex.GetBaseException().Message); }
	}

	internal static int RunWorker(string id)
	{
		if (!Guid.TryParseExact(id, "N", out var guid) || !IsAdmin()) return 1;
		try
		{
			using var pipe = new NamedPipeClientStream(".", PipePrefix + guid.ToString("N"),
				PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Identification);
			pipe.Connect(15000);
			var result = RunScript(true);
			using var writer = new StreamWriter(pipe, Utf8, 4096, true) { AutoFlush = true };
			writer.WriteLine(new JavaScriptSerializer().Serialize(result));
			return result.Code;
		}
		catch (Exception) { return 1; }
	}

	private static PortalSetupReport RunScript(bool configure)
	{
		try
		{
			string system = Environment.SystemDirectory;
			string file = Path.Combine(system, @"WindowsPowerShell\v1.0\powershell.exe");
			// Send the two verified CABs as separate Base64 lines, followed by the embedded script.
			// Credentials never enter a process command line, worker pipe or script.
			string mode = configure ? "Configure" : "Inspect";
			string cab = configure ? PortalFodSource.ReadDeveloperMode() : "";
			string webDriver = configure ? PortalFodSource.ReadWebDriver() : "";
			using Stream stream = typeof(PortalSetupRunner).Assembly.GetManifestResourceStream("PortalSetup.ps1");
			using var reader = new StreamReader(stream, Utf8, true);
			string script = reader.ReadToEnd();
			var start = new ProcessStartInfo(file, "-NoLogo -NoProfile -NonInteractive -Command \""
				+ "[Console]::InputEncoding = New-Object Text.UTF8Encoding($false); "
				+ "$cab = [Console]::In.ReadLine(); $wd = [Console]::In.ReadLine(); $body = [Console]::In.ReadToEnd(); "
				+ "& ([ScriptBlock]::Create($body)) -Mode " + mode + " -Bundled $cab -WebDriver $wd; exit $LASTEXITCODE\"")
			{
				WorkingDirectory = system, UseShellExecute = false, CreateNoWindow = true,
				RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
				StandardOutputEncoding = Utf8, StandardErrorEncoding = Encoding.UTF8
			};
			start.EnvironmentVariables["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			start.EnvironmentVariables["PSModulePath"] = Path.Combine(Path.GetDirectoryName(file), "Modules");
			using Process process = Process.Start(start);
			Task<string> stdout = process.StandardOutput.ReadToEndAsync();
			Task<string> stderr = process.StandardError.ReadToEndAsync();
			using (var input = new StreamWriter(process.StandardInput.BaseStream, Utf8, 8192))
			{
				input.WriteLine(cab);
				input.WriteLine(webDriver);
				input.Write(script);
			}
			if (!configure && !process.WaitForExit(35000))
			{
				try { process.Kill(); } catch (InvalidOperationException) { }
				return PortalSetupReport.Failure("检测超时", "Windows 暂未返回结果，请稍后重新检测。");
			}
			process.WaitForExit();
			string error = stderr.GetAwaiter().GetResult().Trim();
			string output = stdout.GetAwaiter().GetResult();
			if (string.IsNullOrWhiteSpace(output) && error.Length != 0)
				throw new IOException(error.Length > 600 ? error.Substring(0, 600) : error);
			return Decode(output, process.ExitCode);
		}
		catch (Exception ex) { return PortalSetupReport.Failure("检查 Windows 组件", ex.GetBaseException().Message); }
	}

	private static PortalSetupReport Decode(string json, int code)
	{
		if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("没有收到 Windows 的配置结果。");
		var report = new JavaScriptSerializer().Deserialize<PortalSetupReport>(json);
		if (report == null || string.IsNullOrWhiteSpace(report.Message) ||
			string.IsNullOrWhiteSpace(report.Status) || report.Code != code)
			throw new InvalidDataException("配置状态与返回码不一致，请重新检测。");
		return report;
	}
}
