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

	private static readonly UTF8Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);

	internal static Task<PortalSetupReport> InspectAsync()
	{
		return Task.Run(() => RunScript("Inspect", ""));
	}

	internal static Task<PortalSetupReport> ConfigureAsync(string source)
	{
		if (!IsAdmin())
		{
			return Task.Run(() => ThroughWorkerAsync("Configure", source, elevate: true));
		}
		return Task.Run(() => RunScript("Configure", source));
	}

	private static bool IsAdmin()
	{
		using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
		return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
	}

	private static async Task<PortalSetupReport> ThroughWorkerAsync(string mode, string source, bool elevate)
	{
		try
		{
			string id = Guid.NewGuid().ToString("N");
			PipeSecurity security = new PipeSecurity();
			using (WindowsIdentity windowsIdentity = WindowsIdentity.GetCurrent())
			{
				security.AddAccessRule(new PipeAccessRule(windowsIdentity.User, PipeAccessRights.FullControl, AccessControlType.Allow));
			}
			security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
			using NamedPipeServerStream pipe = new NamedPipeServerStream("BinhaiRun.PortalSetup." + id, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, security);
			ProcessStartInfo start = new ProcessStartInfo(typeof(PortalSetupRunner).Assembly.Location, "--configure-device-portal " + id)
			{
				UseShellExecute = true,
				WindowStyle = ProcessWindowStyle.Hidden,
				WorkingDirectory = Environment.SystemDirectory
			};
			if (elevate)
			{
				start.Verb = "runas";
			}
			Process worker = Process.Start(start);
			try
			{
				Task connected = pipe.WaitForConnectionAsync();
				Task exited = Task.Run(delegate
				{
					worker.WaitForExit();
				});
				if (await Task.WhenAny(connected, exited, Task.Delay(20000)).ConfigureAwait(continueOnCapturedContext: false) != connected && !connected.IsCompleted)
				{
					throw new IOException("配置进程未连接，请重新尝试。");
				}
				await connected.ConfigureAwait(continueOnCapturedContext: false);
				if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var peer) || peer != worker.Id)
				{
					throw new IOException("未能核对配置进程。请重试。");
				}
				using StreamReader reader = new StreamReader(pipe, Utf8, detectEncodingFromByteOrderMarks: false, 4096, leaveOpen: true);
				using StreamWriter writer = new StreamWriter(pipe, Utf8, 4096, leaveOpen: true)
				{
					AutoFlush = true
				};
				await writer.WriteLineAsync(mode).ConfigureAwait(continueOnCapturedContext: false);
				await writer.WriteLineAsync(Convert.ToBase64String(Utf8.GetBytes(source ?? ""))).ConfigureAwait(continueOnCapturedContext: false);
				string response = await reader.ReadLineAsync().ConfigureAwait(continueOnCapturedContext: false);
				await exited.ConfigureAwait(continueOnCapturedContext: false);
				return Decode(response, worker.ExitCode);
			}
			finally
			{
				if (worker != null)
				{
					((IDisposable)worker).Dispose();
				}
			}
		}
		catch (Win32Exception ex)
		{
			if (ex.NativeErrorCode == 1223)
			{
				PortalSetupReport portalSetupReport = new PortalSetupReport();
				portalSetupReport.Status = "Canceled";
				portalSetupReport.Code = 14;
				portalSetupReport.Stage = "管理员确认";
				portalSetupReport.Message = "已取消管理员确认。可再次点击「获取并自动配置」。";
				return portalSetupReport;
			}
			return PortalSetupReport.Failure("启动配置进程", ex.Message);
		}
		catch (Exception ex2)
		{
			return PortalSetupReport.Failure("接收配置结果", ex2.GetBaseException().Message);
		}
	}

	internal static int RunWorker(string id)
	{
		if (!Guid.TryParseExact(id, "N", out var result))
		{
			return 1;
		}
		try
		{
			using NamedPipeClientStream namedPipeClientStream = new NamedPipeClientStream(".", "BinhaiRun.PortalSetup." + result.ToString("N"), PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Identification);
			namedPipeClientStream.Connect(15000);
			using StreamReader streamReader = new StreamReader(namedPipeClientStream, Utf8, detectEncodingFromByteOrderMarks: false, 4096, leaveOpen: true);
			StreamWriter streamWriter = new StreamWriter(namedPipeClientStream, Utf8, 4096, leaveOpen: true);
			streamWriter.AutoFlush = true;
			using StreamWriter streamWriter2 = streamWriter;
			string text = streamReader.ReadLine();
			string text2 = Utf8.GetString(Convert.FromBase64String(streamReader.ReadLine() ?? ""));
			if (text2.Length > 32767 || (text != "Configure" && text != "Inspect"))
			{
				return 1;
			}
			PortalSetupReport portalSetupReport;
			if (!(text == "Configure") || IsAdmin())
			{
				portalSetupReport = RunScript(text, text2);
			}
			else
			{
				PortalSetupReport portalSetupReport2 = new PortalSetupReport();
				portalSetupReport2.Status = "NeedsAdmin";
				portalSetupReport2.Code = 11;
				portalSetupReport2.Stage = "管理员确认";
				portalSetupReport2.Message = "配置进程需要管理员权限。";
				portalSetupReport = portalSetupReport2;
			}
			PortalSetupReport portalSetupReport3 = portalSetupReport;
			streamWriter2.WriteLine(new JavaScriptSerializer().Serialize(portalSetupReport3));
			return portalSetupReport3.Code;
		}
		catch (Exception)
		{
			return 1;
		}
	}

	private static PortalSetupReport RunScript(string mode, string source)
	{
		try
		{
			string systemDirectory = Environment.SystemDirectory;
			string text = Path.Combine(systemDirectory, "WindowsPowerShell\\v1.0\\powershell.exe");
			ProcessStartInfo processStartInfo = new ProcessStartInfo(text, "-NoLogo -NoProfile -NonInteractive -Command \"[Console]::InputEncoding = New-Object Text.UTF8Encoding($false); $body = [Console]::In.ReadToEnd(); & ([ScriptBlock]::Create($body)) -Mode $env:BinhaiPortalScriptMode -SourcePath $env:BinhaiPortalScriptSource; exit $LASTEXITCODE\"");
			processStartInfo.WorkingDirectory = systemDirectory;
			processStartInfo.UseShellExecute = false;
			processStartInfo.CreateNoWindow = true;
			processStartInfo.RedirectStandardInput = true;
			processStartInfo.RedirectStandardOutput = true;
			processStartInfo.RedirectStandardError = true;
			processStartInfo.StandardOutputEncoding = Utf8;
			processStartInfo.StandardErrorEncoding = Encoding.UTF8;
			ProcessStartInfo processStartInfo2 = processStartInfo;
			processStartInfo2.EnvironmentVariables["BinhaiPortalScriptMode"] = mode;
			processStartInfo2.EnvironmentVariables["BinhaiPortalScriptSource"] = source ?? "";
			processStartInfo2.EnvironmentVariables["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			processStartInfo2.EnvironmentVariables["PSModulePath"] = Path.Combine(Path.GetDirectoryName(text), "Modules");
			using Stream stream = typeof(PortalSetupRunner).Assembly.GetManifestResourceStream("PortalSetup.ps1");
			using StreamReader streamReader = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: true);
			using Process process = Process.Start(processStartInfo2);
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			Task<string> task2 = process.StandardError.ReadToEndAsync();
			byte[] bytes = Utf8.GetBytes(streamReader.ReadToEnd());
			using (Stream stream2 = process.StandardInput.BaseStream)
			{
				stream2.Write(bytes, 0, bytes.Length);
			}
			process.WaitForExit();
			string text2 = task2.GetAwaiter().GetResult().Trim();
			string result = task.GetAwaiter().GetResult();
			if (string.IsNullOrWhiteSpace(result) && text2.Length > 0)
			{
				throw new IOException(text2);
			}
			return Decode(result, process.ExitCode);
		}
		catch (Exception ex)
		{
			return PortalSetupReport.Failure("运行配置脚本", ex.GetBaseException().Message);
		}
	}

	private static PortalSetupReport Decode(string json, int code)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			throw new InvalidDataException("配置进程没有返回结果，退出码 " + code + "。");
		}
		PortalSetupReport portalSetupReport = new JavaScriptSerializer().Deserialize<PortalSetupReport>(json);
		if (portalSetupReport == null || string.IsNullOrWhiteSpace(portalSetupReport.Message) || string.IsNullOrWhiteSpace(portalSetupReport.Status) || portalSetupReport.Code != code)
		{
			throw new InvalidDataException("配置结果与退出码不一致（" + code + "）。请重新检测状态。");
		}
		return portalSetupReport;
	}
}
