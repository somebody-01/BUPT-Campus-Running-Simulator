using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Windows.Forms;
using TrackSystem;

namespace BinhaiRun;

internal static class Program
{
	[DllImport("kernel32.dll")]
	private static extern IntPtr GetStdHandle(int standardHandle);

	[DllImport("kernel32.dll")]
	private static extern uint GetFileType(IntPtr handle);

	private static string ReadField(TextReader reader)
	{
		char[] array = new char[300];
		try
		{
			int num = 0;
			int num2;
			while ((num2 = reader.Read()) != -1 && num2 != 10)
			{
				if (num2 == 13 && reader.Peek() == 10)
				{
					reader.Read();
					break;
				}
				if (num == array.Length || char.IsControl((char)num2))
				{
					throw new InvalidDataException();
				}
				array[num++] = (char)num2;
			}
			string text = new string(array, 0, num);
			if (string.IsNullOrWhiteSpace(text))
			{
				throw new InvalidDataException();
			}
			return text;
		}
		finally
		{
			Array.Clear(array, 0, array.Length);
		}
	}

	private static bool ReadPortalCredentials(PortalOptions options)
	{
		try
		{
			if (!Console.IsInputRedirected || GetFileType(GetStdHandle(-10)) != 3)
			{
				return false;
			}
			using StreamReader streamReader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: false);
			if (streamReader.Peek() == 65279)
			{
				streamReader.Read();
			}
			string text = ReadField(streamReader);
			string password = ReadField(streamReader);
			if (text.IndexOf(':') >= 0 || streamReader.Read() != -1)
			{
				return false;
			}
			options.User = text;
			options.Password = password;
			return true;
		}
		catch (IOException)
		{
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			return false;
		}
		catch (InvalidDataException)
		{
			return false;
		}
		catch (DecoderFallbackException)
		{
			return false;
		}
	}

	[STAThread]
	private static int Main(string[] args)
	{
		if (args.Length == 2 && args[0] == PortalSetupRunner.WorkerFlag)
		{
			return PortalSetupRunner.RunWorker(args[1]);
		}
		if (WindowsReadback.IsChild(args))
		{
			return WindowsReadback.RunChild();
		}
		PortalOptions portalOptions = null;
		bool resume = args.Length == 1 && args[0] == PortalResume.Flag;
		if (args.Length != 0 && !resume)
		{
			if (args.Length != 1 || args[0] != "--start-local-portal")
			{
				return 2;
			}
			portalOptions = new PortalOptions(loadProfile: false);
			try
			{
				portalOptions.Address = PortalOptions.DetectHttpsAddress();
			}
			catch (SecurityException)
			{
				return 3;
			}
			catch (UnauthorizedAccessException)
			{
				return 3;
			}
			catch (IOException)
			{
				return 3;
			}
			if (string.IsNullOrEmpty(portalOptions.Address))
			{
				return 3;
			}
			if (!ReadPortalCredentials(portalOptions))
			{
				return 2;
			}
			portalOptions.Enabled = true;
		}
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(defaultValue: false);
		using (RunWindow mainForm = new RunWindow(portalOptions, resume))
		{
			// Device Portal helpers exit above. Only a normal interactive launch checks for releases.
			if (args.Length == 0 || resume)
			{
				mainForm.Shown += (sender, e) => ReleaseChecker.OnShown(mainForm,
					"BUPT-Campus-Running-Simulator", "BUPT-Campus-Running-Simulator");
			}
			Application.Run(mainForm);
		}
		return 0;
	}
}
