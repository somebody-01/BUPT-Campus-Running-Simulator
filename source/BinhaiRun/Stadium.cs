using System;
using System.Collections.Generic;

namespace BinhaiRun;

public static class Stadium
{
	public const double LapMeters = 400.0;
	private const double Corridor = 0.5;

	// The first venue retains the original map registration, starting line,
	// two control points and measured geometry. The other centres (WGS84)
	// and long axes are estimates from aerial imagery, not surveyed check-ins.
	private static readonly (string Name, RouteTemplate Route)[] Courses =
	{
		("海南滨海体育场", Oval(18.4013081, 110.0133834, Math.PI * 9.0 / 200.0,
			84.4, 38.5, 41.679388585435, 84.4 + 38.5 * Math.Acos(-0.35803877199618184))),
		("沙河运动场", Track(40.157597, 116.279963, 18.85, 84.39)),
		("西土城运动场", Track(39.959210, 116.354000, 2.3, 84.39)),
		("海南游泳馆旁田径场", Track(18.4028683, 110.0204644, 41.93, 80.46))
	};

	private static int selectedIndex;

	public static string[] Names => Array.ConvertAll(Courses, c => c.Name);

	public static int SelectedIndex
	{
		get => selectedIndex;
		set
		{
			if (value < 0 || value >= Courses.Length)
				throw new ArgumentOutOfRangeException(nameof(value));
			selectedIndex = value;
		}
	}

	// RouteTemplate owns immutable copies of all its control points.
	public static RouteTemplate CreateTemplate() => Courses[SelectedIndex].Route;

	public static double Latitude => CreateTemplate().OriginLatitude;
	public static double Longitude => CreateTemplate().OriginLongitude;

	// These pixel coordinates apply only to the embedded Binhai map.
	public const double CenterX = 323.705440934875;
	public const double CenterY = 327.98166116256;
	public const double MetersPerPixel = 0.6194262679060649;
	private const double ScreenUpBearing = 0.038397243543875255;

	public static double ScreenX(double east, double north)
	{
		return CenterX + (east * Math.Cos(ScreenUpBearing) - north * Math.Sin(ScreenUpBearing)) / MetersPerPixel;
	}

	public static double ScreenY(double east, double north)
	{
		return CenterY - (east * Math.Sin(ScreenUpBearing) + north * Math.Cos(ScreenUpBearing)) / MetersPerPixel;
	}

	private static RouteTemplate Track(double latitude, double longitude, double eastOfSouthDegrees, double straight)
	{
		double radius = (LapMeters / 2 - straight) / Math.PI;
		return Oval(latitude, longitude, eastOfSouthDegrees * Math.PI / 180.0, straight, radius, straight / 2);
	}

	private static RouteTemplate Oval(double latitude, double longitude, double eastOfSouth,
		double straight, double radius, double start, double? checkpoint = null)
	{
		double halfLap = straight + radius * Math.PI;
		double fullLap = 2 * halfLap;
		double scale = LapMeters / fullLap;
		double sine = Math.Sin(eastOfSouth);
		double cosine = Math.Cos(eastOfSouth);

		LocalPoint At(double arc)
		{
			bool opposite = arc >= halfLap;
			if (opposite) arc -= halfLap;
			double x = -radius, y = arc - straight / 2;
			if (arc > straight)
			{
				double angle = (arc - straight) / radius;
				x = -radius * Math.Cos(angle);
				y = straight / 2 + radius * Math.Sin(angle);
			}
			if (opposite) { x = -x; y = -y; }
			// Local x points across the track, y runs towards the southern bend.
			return new LocalPoint(scale * (x * cosine + y * sine), scale * (x * sine - y * cosine));
		}

		// Preserve the straight-to-curve transitions as exact spline controls.
		var breaks = new List<double> { start, straight };
		if (checkpoint.HasValue) breaks.Add(checkpoint.Value);
		breaks.AddRange(new[] { halfLap, halfLap + straight, fullLap, fullLap + start });
		var points = new List<LocalPoint>();
		var widths = new List<double>();
		for (int i = 0; i < breaks.Count - 1; i++)
		{
			double length = breaks[i + 1] - breaks[i];
			int samples = (int)Math.Ceiling(length / 6.0);
			for (int j = 0; j < samples; j++)
			{
				double arc = (breaks[i] + length * j / samples) % fullLap;
				points.Add(At(arc));
				double distance = Math.Abs(arc - start);
				distance = Math.Min(distance, fullLap - distance);
				if (checkpoint.HasValue)
					distance = Math.Min(distance, Math.Abs(arc - checkpoint.Value));
				widths.Add(Corridor * Math.Min(1.0, distance / 10.0));
			}
		}
		return new RouteTemplate(latitude, longitude, points, Corridor, widths, LapMeters);
	}
}
