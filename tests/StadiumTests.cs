// Compile with Roslyn alongside the Stadium, RouteTemplate, LocalPoint,
// TrackFix and Trajectory source files. No UI, network or GPS provider is used.
using System;
using BinhaiRun;

internal static class StadiumTests
{
	private static void Require(bool ok, string message)
	{
		if (!ok) throw new Exception(Stadium.Names[Stadium.SelectedIndex] + ": " + message);
	}

	private static void CheckCourse(int index, string name, double latitude, double longitude, double angle)
	{
		Stadium.SelectedIndex = index;
		RouteTemplate route = Stadium.CreateTemplate();
		Require(Stadium.Names[index] == name, "picker order");
		Require(Math.Abs(latitude - route.OriginLatitude) < 0.00001 &&
		        Math.Abs(longitude - route.OriginLongitude) < 0.00001, "wrong GPS origin");
		Require(route.TargetLapMeters == 400, "lap length");

		var path = route.Centerline;
		double southAxis = Math.Atan2(path[1].East - path[0].East, path[0].North - path[1].North);
		Require(Math.Abs(southAxis * 180 / Math.PI - angle) < 0.01, "reversed or misaligned course");
		double length = 0;
		for (int i = 0; i < path.Count; ++i)
		{
			double segment = LocalPoint.Separation(path[i], path[(i + 1) % path.Count]);
			Require(segment > 0.01 && segment <= 6.01, "gap or duplicate control");
			length += segment;
		}
		Require(Math.Abs(length - route.TargetLapMeters) < 0.5, "unscaled lane");
		if (index == 0)
		{
			Require(path.Count == 72, "changed Binhai sampling");
			CheckPin(route, 0, -37.194079043972096, -4.781347283785724);
			CheckPin(route, 21, 24.015509297020998, -73.46028205705178);
		}

		var stream = Trajectory.CreateContinuous(route, 12345, 0.545);
		TrackFix last = null;
		for (int lap = 1; lap <= 3; ++lap)
		{
			var fixes = stream.NextLap();
			var start = fixes[0];
			if (last != null)
				Require(start.Seconds == last.Seconds && start.DistanceMeters == last.DistanceMeters &&
				        start.Latitude == last.Latitude && start.Longitude == last.Longitude, "lap discontinuity");
			foreach (var fix in fixes)
			{
				Require(Math.Abs(fix.Latitude - latitude) < 0.001 &&
				        Math.Abs(fix.Longitude - longitude) < 0.0013, "point outside venue");
				Require(fix.Lap == lap, "incorrect lap number");
			}
			last = fixes[fixes.Count - 1];
			Require(last.Latitude == start.Latitude && last.Longitude == start.Longitude, "open lap");
			Require(Math.Abs(last.DistanceMeters - 400 * lap) < 0.005, "distance drift");
		}
	}

	private static void CheckPin(RouteTemplate route, int index, double x, double y)
	{
		LocalPoint point = route.Centerline[index];
		Require(route.JitterCaps[index] < 1e-9 &&
		        Math.Abs(point.East - x) < 1e-6 &&
		        Math.Abs(point.North - y) < 1e-6, "Binhai marker displaced");
	}

	public static void Main()
	{
		Require(Stadium.SelectedIndex == 0 && Stadium.Names.Length == 4, "default venue");
		CheckCourse(0, "海南滨海体育场", 18.4013081, 110.0133834, 8.1);
		CheckCourse(1, "沙河运动场", 40.157597, 116.279963, 18.85);
		CheckCourse(2, "西土城运动场", 39.959210, 116.354000, 2.3);
		CheckCourse(3, "海南游泳馆旁田径场", 18.4028683, 110.0204644, 41.93);
		CheckCourse(0, "海南滨海体育场", 18.4013081, 110.0133834, 8.1);
		foreach (int invalid in new[] { -1, 4 })
		{
			try { Stadium.SelectedIndex = invalid; throw new Exception("Invalid venue accepted"); }
			catch (ArgumentOutOfRangeException) { Require(Stadium.SelectedIndex == 0, "lost current venue"); }
		}
		Console.WriteLine("PASS four venues, headings, Binhai route anchors, closed continuous laps and reset");
	}
}
