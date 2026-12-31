using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace BinhaiRun;

// One guard per simulation. The estimate can start reading, but it is
// deliberately not an input to Observe, which only accepts mini-program data.
internal sealed class WeChatPauseGuard
{
	internal enum Result
	{
		Unreadable, Tracking, MissingPoints, UnknownPoints, IncompleteSet, Confirming, Pause, WindowChanged, Inconsistent, TooLate
	}

	internal const double PauseKm = 5.00;
	internal const double UpperLimitKm = 6.00;

	private IntPtr window;
	internal readonly WeChatDistanceReader.PointScope PointScope = new();
	private readonly HashSet<string> seenPoints = new(StringComparer.Ordinal);
	private double? lastKm;
	private double lastReadAt;
	private double? lastTenthStep;
	private bool confirming;

	internal static double DrawStartKm()
	{
		// All 89 hundredths are equally likely. Leave room below 6 km
		// for a one-decimal display and a second, independent sample.
		using var random = RandomNumberGenerator.Create();
		byte[] draw = new byte[1];
		do { random.GetBytes(draw); } while (draw[0] >= 178);
		return (501 + draw[0] % 89) / 100.0;
	}

	internal static bool CanRead(double estimatedKm, double startKm) =>
		startKm >= 5.01 && startKm <= 5.89 && estimatedKm >= startKm && !double.IsInfinity(estimatedKm);

	// Re-enabling the switch requires two new reads. Never forget the bound
	// window or a point that disappeared from a later accessibility snapshot.
	internal void Interrupt() => confirming = false;

	// Called once per fresh read, with monotonically increasing stopwatch time.
	internal Result Observe(IntPtr handle, double? kilometres, double seconds, int? remainingPoints, string checkpointKey)
	{
		bool candidate = confirming;
		confirming = false;
		if (window != IntPtr.Zero && handle != IntPtr.Zero && handle != window)
			return Result.WindowChanged;
		if (handle == IntPtr.Zero) return Result.Unreadable;
		window = handle;
		string[] points = checkpointKey?.Split('\n') ?? Array.Empty<string>();
		bool completeSet = points.Length >= 2 && !Array.Exists(points, string.IsNullOrWhiteSpace);
		if (points.Length != 0)
		{
			int before = seenPoints.Count;
			foreach (string point in points)
				if (!string.IsNullOrWhiteSpace(point)) seenPoints.Add(point);
			if (seenPoints.Count != before) candidate = false;
			completeSet &= points.Length == seenPoints.Count && seenPoints.SetEquals(points);
		}
		if (!kilometres.HasValue || !(kilometres.Value >= 0) ||
			double.IsInfinity(kilometres.Value))
			return Result.Unreadable;

		double km = kilometres.Value;
		if (km >= UpperLimitKm) return Result.TooLate;
		double interval = seconds - lastReadAt;
		double delta = km - lastKm.GetValueOrDefault();
		if (lastKm.HasValue)
		{
			// Some pages show only one decimal. A single step from 5.4 to
			// 5.5 is legitimate even if two polls are just seconds apart.
			bool tenthStep = Math.Abs(delta - 0.10) < 1E-6 && Math.Abs(km * 10 - Math.Round(km * 10)) < 1E-6;
			if (interval < 0 || delta < 0 ||
				(tenthStep ? lastTenthStep.HasValue && seconds - lastTenthStep.Value < 12 :
					delta > 0.02 + 0.006 * Math.Min(interval, 60)))
				return Result.Inconsistent;
			if (tenthStep) lastTenthStep = seconds;
		}

		lastKm = km;
		lastReadAt = seconds;
		if (!completeSet) return Result.IncompleteSet;
		if (!remainingPoints.HasValue || remainingPoints.Value < 0) return Result.UnknownPoints;
		if (remainingPoints.Value != 0) return Result.MissingPoints;
		if (km <= PauseKm) return Result.Tracking;
		if (candidate && interval >= 1 && interval <= 8 && delta <= 0.03)
			return Result.Pause;
		confirming = true;
		return Result.Confirming;
	}
}
