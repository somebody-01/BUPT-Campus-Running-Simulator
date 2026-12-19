using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Geolocation;
using Windows.Foundation;

namespace TrackSystem;

internal static class WindowsReadback
{
	private sealed class SystemFix
	{
		public ReferenceFix Point;

		public string Source;

		public double Accuracy;

		public DateTimeOffset ReceiveTime;

		public double? RawSpeed;
	}

	private const string Switch = "--read-windows-location";

	private const string MotionSwitch = "--read-windows-motion";

	private const int SampleSeconds = 14;

	private const double EarthRadius = 6371008.8;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static bool IsChild(string[] args)
	{
		if (args != null && args.Length == 1)
		{
			if (!(args[0] == "--read-windows-location"))
			{
				return args[0] == "--read-windows-motion";
			}
			return true;
		}
		return false;
	}

	private static void WriteFix(Geolocator client)
	{
		Task<Geoposition> task = client.GetGeopositionAsync(TimeSpan.Zero, TimeSpan.FromSeconds(7.0)).AsTask<Geoposition>();
		if (!task.Wait(8500))
		{
			throw new TimeoutException("Windows 定位超时");
		}
		WriteCoordinate(task.Result.Coordinate, motion: false);
	}

	private static void WriteCoordinate(Geocoordinate coordinate, bool motion)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c4: Unknown result type (might be due to invalid IL or missing references)
		BasicGeoposition position = coordinate.Point.Position;
		List<string> list = new List<string>();
		list.Add("FIX");
		list.Add(coordinate.Timestamp.UtcDateTime.Ticks.ToString(Inv));
		list.Add(DateTime.UtcNow.Ticks.ToString(Inv));
		list.Add(position.Latitude.ToString("R", Inv));
		list.Add(position.Longitude.ToString("R", Inv));
		list.Add(coordinate.Accuracy.ToString("R", Inv));
		list.Add(((object)coordinate.PositionSource).ToString());
		list.Add(coordinate.IsRemoteSource ? "1" : "0");
		List<string> list2 = list;
		if (motion)
		{
			double? speed = coordinate.Speed;
			list2.Add(speed.HasValue ? speed.Value.ToString("R", Inv) : "");
		}
		Console.Out.WriteLine(string.Join("\t", list2.ToArray()));
		Console.Out.Flush();
	}

	private static void SampleMotion(Geolocator client)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		for (int i = 0; i < 14000; i += 1000)
		{
			int num = i - (int)stopwatch.ElapsedMilliseconds;
			if (num < -450)
			{
				continue;
			}
			if (num > 0)
			{
				Thread.Sleep(num);
			}
			int num2 = Math.Min(1800, 14000 - (int)stopwatch.ElapsedMilliseconds);
			if (num2 <= 0)
			{
				break;
			}
			IAsyncOperation<Geoposition> geopositionAsync = client.GetGeopositionAsync(TimeSpan.Zero, TimeSpan.FromMilliseconds(num2));
			try
			{
				Task<Geoposition> task = geopositionAsync.AsTask<Geoposition>();
				if (task.Wait(num2))
				{
					WriteCoordinate(task.Result.Coordinate, motion: true);
				}
				else
				{
					((IAsyncInfo)geopositionAsync).Cancel();
				}
			}
			catch (AggregateException ex)
			{
				Exception baseException = ex.GetBaseException();
				if (!(baseException is TimeoutException) && baseException.HResult != -2147023436)
				{
					throw;
				}
			}
		}
	}

	public static int RunChild()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Expected O, but got Unknown
		try
		{
			Geolocator val = new Geolocator();
			val.DesiredAccuracy = (PositionAccuracy)1;
			val.ReportInterval = 1000u;
			string[] commandLineArgs = Environment.GetCommandLineArgs();
			if (commandLineArgs.Length == 2 && commandLineArgs[1] == "--read-windows-motion")
			{
				SampleMotion(val);
				return 0;
			}
			WriteFix(val);
			Thread.Sleep(8500);
			WriteFix(val);
			return 0;
		}
		catch (Exception ex)
		{
			Exception baseException = ex.GetBaseException();
			Console.Out.WriteLine("ERROR\t" + baseException.HResult.ToString("X8", Inv));
			Console.Out.Flush();
			return 1;
		}
	}

	private static string ReadIndependently(string mode, CancellationToken cancel)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, mode);
		processStartInfo.UseShellExecute = false;
		processStartInfo.CreateNoWindow = true;
		processStartInfo.RedirectStandardOutput = true;
		Process process = new Process();
		process.StartInfo = processStartInfo;
		using Process process2 = process;
		cancel.ThrowIfCancellationRequested();
		process2.Start();
		try
		{
			Task<string> task = process2.StandardOutput.ReadToEndAsync();
			Stopwatch stopwatch = Stopwatch.StartNew();
			while (!process2.WaitForExit(200))
			{
				cancel.ThrowIfCancellationRequested();
				if (stopwatch.ElapsedMilliseconds > 30000)
				{
					throw new TimeoutException("独立进程等待 Windows 定位超时。");
				}
			}
			return task.GetAwaiter().GetResult();
		}
		finally
		{
			if (!process2.HasExited)
			{
				try
				{
					process2.Kill();
				}
				catch (InvalidOperationException)
				{
				}
			}
		}
	}

	private static double Distance(ReferenceFix a, ReferenceFix b)
	{
		double num = Math.Sin((b.Latitude - a.Latitude) * (Math.PI / 180.0) / 2.0);
		double num2 = Math.Sin((b.Longitude - a.Longitude) * (Math.PI / 180.0) / 2.0);
		double d = num * num + Math.Cos(a.Latitude * (Math.PI / 180.0)) * Math.Cos(b.Latitude * (Math.PI / 180.0)) * num2 * num2;
		return 12742017.6 * Math.Asin(Math.Min(1.0, Math.Sqrt(d)));
	}

	private static SystemFix ParseFix(string[] fields, bool motion = false)
	{
		if (fields.Length != (motion ? 9 : 8) || fields[0] != "FIX")
		{
			throw new InvalidDataException("独立定位进程返回了无法解析的数据。");
		}
		SystemFix systemFix = new SystemFix();
		systemFix.Point = new ReferenceFix(double.Parse(fields[3], Inv), double.Parse(fields[4], Inv), new DateTimeOffset(long.Parse(fields[1], Inv), TimeSpan.Zero));
		systemFix.ReceiveTime = new DateTimeOffset(long.Parse(fields[2], Inv), TimeSpan.Zero);
		systemFix.Source = ((fields[7] == "1") ? "Remote" : fields[6]);
		systemFix.Accuracy = double.Parse(fields[5], Inv);
		systemFix.RawSpeed = ((motion && fields[8].Length != 0) ? new double?(double.Parse(fields[8], Inv)) : ((double?)null));
		return systemFix;
	}

	private static ProbeResult Check(string response, Func<DateTimeOffset, ReferenceFix> sampleAt)
	{
		List<SystemFix> list = new List<SystemFix>();
		string[] array = response.Split(new string[2] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			string[] array2 = text.Split('\t');
			if (array2.Length == 2 && array2[0] == "ERROR")
			{
				return new ProbeResult(passed: false, (array2[1] == "80070005") ? "Windows 拒绝读取位置。请在“隐私和安全性 → 位置”中检查桌面应用权限。" : ("Windows 定位接口返回错误 0x" + array2[1] + "。"));
			}
			list.Add(ParseFix(array2));
		}
		if (list.Count != 2)
		{
			return new ProbeResult(passed: false, "独立进程未取得两次系统位置。");
		}
		List<ReferenceFix> list2 = new List<ReferenceFix>();
		List<double> list3 = new List<double>();
		foreach (SystemFix item in list)
		{
			string text2 = "Windows 来源 " + item.Source + "，报告精度 " + item.Accuracy.ToString("0.#", Inv) + " 米。";
			double totalSeconds = (item.ReceiveTime - item.Point.Utc).TotalSeconds;
			if (totalSeconds < -1.0 || totalSeconds > 4.0)
			{
				return new ProbeResult(passed: false, text2 + "位置已过期或时间异常。");
			}
			ReferenceFix referenceFix = sampleAt(item.Point.Utc);
			if (referenceFix == null || Math.Abs((referenceFix.Utc - item.Point.Utc).TotalSeconds) > 1.25)
			{
				return new ProbeResult(passed: false, text2 + "采样时刻缺少对应的已发送轨迹点。请在播放中验证。");
			}
			double num = Distance(item.Point, referenceFix);
			if (!(num <= 5.0))
			{
				return new ProbeResult(passed: false, text2 + "与同时刻轨迹点相距 " + num.ToString("0.#", Inv) + " 米，超过 5 米比对范围。");
			}
			list2.Add(referenceFix);
			list3.Add(num);
		}
		if ((list[1].Point.Utc - list[0].Point.Utc).TotalSeconds < 5.0 || Distance(list[0].Point, list[1].Point) < 18.0 || Distance(list2[0], list2[1]) < 18.0)
		{
			return new ProbeResult(passed: false, "两次位置读数的时间或移动距离不足，尚未验证移动轨迹。");
		}
		return new ProbeResult(passed: true, string.Format(Inv, "Windows 独立进程回读两个移动点，偏差为 {0:0.#} 米、{1:0.#} 米。位置来源 {2}。", list3[0], list3[1], list[1].Source));
	}

	private static double Stride(ReferenceFix a, ReferenceFix b)
	{
		double num = (a.Latitude + b.Latitude) * (Math.PI / 180.0) / 2.0;
		double num2 = Math.Sin(num);
		double num3 = Math.Sqrt(1.0 - 0.0066943799901413165 * num2 * num2);
		double num4 = 6378137.0 / num3;
		double num5 = (b.Latitude - a.Latitude) * (Math.PI / 180.0) * num4 * 0.9933056200098587 / (num3 * num3);
		double num6 = (b.Longitude - a.Longitude + 540.0) % 360.0 - 180.0;
		double num7 = num6 * (Math.PI / 180.0) * num4 * Math.Cos(num);
		return Math.Sqrt(num5 * num5 + num7 * num7);
	}

	private static string SpeedField(List<double> speeds, int matched)
	{
		if (matched == 0)
		{
			return "无匹配位置可核对 Windows 原始 Speed";
		}
		if (speeds.Count == 0)
		{
			return "Windows 原始 Speed 未提供";
		}
		double num = double.MaxValue;
		double num2 = 0.0;
		foreach (double speed in speeds)
		{
			double val = speed;
			num = Math.Min(num, val);
			num2 = Math.Max(num2, val);
		}
		string text = ((num == num2) ? num.ToString("G4", Inv) : (num.ToString("G4", Inv) + "～" + num2.ToString("G4", Inv)));
		return "Windows 原始 Speed " + text + " m/s" + ((speeds.Count == matched) ? "" : "（部分点）");
	}

	internal static ProbeResult CheckMotion(string response, Func<DateTimeOffset, ReferenceFix> sampleAt)
	{
		List<double> list = new List<double>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		double num6 = 0.0;
		double num7 = 0.0;
		double num8 = 0.0;
		SystemFix systemFix = null;
		SystemFix systemFix2 = null;
		SystemFix systemFix3 = null;
		ReferenceFix a = null;
		bool flag = false;
		string[] array = response.Split(new string[2] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			string[] array2 = text.Split('\t');
			if (array2.Length == 2 && array2[0] == "ERROR")
			{
				return new ProbeResult(passed: false, (array2[1] == "80070005") ? "Windows 拒绝定位，请检查桌面应用的位置权限。" : ("Windows 定位错误 0x" + array2[1] + "。"));
			}
			SystemFix systemFix4 = ParseFix(array2, motion: true);
			if (systemFix2 != null && systemFix4.Point.Utc == systemFix2.Point.Utc)
			{
				num5++;
				if (Distance(systemFix2.Point, systemFix4.Point) > 0.5)
				{
					flag = true;
				}
				continue;
			}
			num++;
			if (systemFix2 != null && systemFix4.Point.Utc < systemFix2.Point.Utc)
			{
				systemFix = null;
				continue;
			}
			systemFix2 = systemFix4;
			double totalSeconds = (systemFix4.ReceiveTime - systemFix4.Point.Utc).TotalSeconds;
			ReferenceFix referenceFix = ((totalSeconds >= -1.0 && totalSeconds <= 4.0) ? sampleAt(systemFix4.Point.Utc) : null);
			if (referenceFix == null || Math.Abs((referenceFix.Utc - systemFix4.Point.Utc).TotalSeconds) > 1.25 || !(Math.Abs(systemFix4.Point.Latitude) <= 90.0) || !(Math.Abs(systemFix4.Point.Longitude) <= 180.0) || !(Distance(systemFix4.Point, referenceFix) <= 5.0))
			{
				systemFix = null;
				continue;
			}
			num2++;
			systemFix3 = systemFix4;
			if (systemFix4.RawSpeed.HasValue && systemFix4.RawSpeed.Value >= 0.0 && !double.IsInfinity(systemFix4.RawSpeed.Value))
			{
				list.Add(systemFix4.RawSpeed.Value);
			}
			if (systemFix != null)
			{
				double totalSeconds2 = (systemFix4.Point.Utc - systemFix.Point.Utc).TotalSeconds;
				double num9 = Stride(systemFix.Point, systemFix4.Point);
				if (totalSeconds2 >= 0.3 && totalSeconds2 <= 2.5 && num9 <= totalSeconds2 * 10.0)
				{
					num7 += totalSeconds2;
					num6 += num9;
					num3++;
					if (num9 >= 0.5)
					{
						num4++;
					}
					num8 += Stride(a, referenceFix);
				}
			}
			systemFix = systemFix4;
			a = referenceFix;
		}
		string text2 = SpeedField(list, num2);
		if (flag || num2 < 8 || (double)num2 < 0.8 * (double)num || num3 < 7 || num4 < 5 || num7 < 9.0 || num8 < 18.0 || num6 < 15.0 || num6 < num8 * 0.75 || num6 > num8 * 1.25)
		{
			return new ProbeResult(passed: false, string.Format(Inv, "未确认连续移动，无法估算配速。匹配 {0}/{1} 点，有效 {2:0.#} 秒，重复 {3} 次。\n{4}。", num2, num, num7, num5, text2));
		}
		double num10 = num6 / num7;
		int num11 = (int)Math.Round(1000.0 / num10, MidpointRounding.AwayFromZero);
		return new ProbeResult(passed: true, string.Format(Inv, "系统实测 {0:0.0} 米 / {1:0.0} 秒，估算 {2:0.00} m/s（{3}:{4:00}/公里）。\n末次实测 纬 {5:F6}，经 {6:F6}。\n{7}；有效 {8} 段。", num6, num7, num10, num11 / 60, num11 % 60, systemFix3.Point.Latitude, systemFix3.Point.Longitude, text2, num3));
	}

	public static Task<ProbeResult> VerifyAsync(Func<DateTimeOffset, ReferenceFix> sampleAt, CancellationToken cancel)
	{
		return VerifyModeAsync("--read-windows-location", sampleAt, cancel);
	}

	public static Task<ProbeResult> VerifyMotionAsync(Func<DateTimeOffset, ReferenceFix> sampleAt, CancellationToken cancel)
	{
		return VerifyModeAsync("--read-windows-motion", sampleAt, cancel);
	}

	private static async Task<ProbeResult> VerifyModeAsync(string mode, Func<DateTimeOffset, ReferenceFix> sampleAt, CancellationToken cancel)
	{
		try
		{
			string response = await Task.Run(() => ReadIndependently(mode, cancel), cancel);
			cancel.ThrowIfCancellationRequested();
			return (mode == "--read-windows-motion") ? CheckMotion(response, sampleAt) : Check(response, sampleAt);
		}
		catch (OperationCanceledException)
		{
			return new ProbeResult(passed: false, "验证已取消。");
		}
		catch (Exception ex2)
		{
			return new ProbeResult(passed: false, "系统位置验证失败。" + ex2.GetBaseException().Message);
		}
	}
}
