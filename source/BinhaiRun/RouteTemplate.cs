using System;
using System.Collections.Generic;

namespace BinhaiRun;

public sealed class RouteTemplate
{
	public readonly double OriginLatitude;

	public readonly double OriginLongitude;

	public readonly double JitterMeters;

	public readonly double TargetLapMeters;

	public readonly IReadOnlyList<LocalPoint> Centerline;

	public readonly IReadOnlyList<double> JitterCaps;

	public RouteTemplate(double originLatitude, double originLongitude, IEnumerable<LocalPoint> centerline, double jitterMeters)
		: this(originLatitude, originLongitude, centerline, jitterMeters, null)
	{
	}

	public RouteTemplate(double originLatitude, double originLongitude, IEnumerable<LocalPoint> centerline, double jitterMeters, IEnumerable<double> jitterCaps)
		: this(originLatitude, originLongitude, centerline, jitterMeters, jitterCaps, 0.0)
	{
	}

	public RouteTemplate(double originLatitude, double originLongitude, IEnumerable<LocalPoint> centerline, double jitterMeters, IEnumerable<double> jitterCaps, double targetLapMeters)
	{
		if (!(Math.Abs(originLatitude) < 89.9) || !(Math.Abs(originLongitude) <= 180.0))
		{
			throw new ArgumentOutOfRangeException("originLatitude", "Invalid local map origin.");
		}
		if (!(jitterMeters >= 0.0) || !(jitterMeters < double.PositiveInfinity))
		{
			throw new ArgumentOutOfRangeException("jitterMeters");
		}
		if (!(targetLapMeters >= 0.0) || !(targetLapMeters < 6000.0))
		{
			throw new ArgumentOutOfRangeException("targetLapMeters");
		}
		List<LocalPoint> list = new List<LocalPoint>(centerline);
		List<double> list2 = ((jitterCaps == null) ? new List<double>() : new List<double>(jitterCaps));
		if (list.Count < 3 || (jitterCaps != null && list2.Count != list.Count))
		{
			throw new ArgumentException("A closed route requires at least three distinct controls and one width per control.");
		}
		for (int i = 0; i < list.Count; i++)
		{
			double num = LocalPoint.Separation(list[i], list[(i + 1) % list.Count]);
			if (!(num > 0.01) || !(num < double.PositiveInfinity))
			{
				throw new ArgumentException("Invalid or repeated route control.");
			}
			if (jitterCaps == null)
			{
				list2.Add(jitterMeters);
			}
			if (!(list2[i] >= 0.0) || !(list2[i] <= jitterMeters))
			{
				throw new ArgumentOutOfRangeException("jitterCaps");
			}
		}
		OriginLatitude = originLatitude;
		OriginLongitude = originLongitude;
		Centerline = list.AsReadOnly();
		JitterCaps = list2.AsReadOnly();
		JitterMeters = jitterMeters;
		TargetLapMeters = targetLapMeters;
	}
}
