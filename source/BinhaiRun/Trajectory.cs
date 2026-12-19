using System;
using System.Collections.Generic;

namespace BinhaiRun;

public sealed class Trajectory
{
	private struct LaneSample
	{
		public LocalPoint Point;

		public double NormalEast;

		public double NormalNorth;

		public double Width;

		public double Arc;
	}

	private struct PathVertex
	{
		public LocalPoint Point;

		public int Lap;

		public double Arc;
	}

	internal sealed class ContinuousLaps
	{
		private readonly Trajectory generator;

		private readonly List<LaneSample> lane;

		private readonly double lapMeters;

		private TrackFix previousEnd;

		private double carriedStride;

		internal ContinuousLaps(RouteTemplate template, int seed, double positionRate)
		{
			if (template.TargetLapMeters <= 0.0)
			{
				throw new ArgumentException("Continuous playback requires a measured lap.", "template");
			}
			generator = new Trajectory(template, new Random(seed), positionRate);
			generator.InitializePace();
			lane = BuildLane(template);
			lapMeters = template.TargetLapMeters;
		}

		internal IReadOnlyList<TrackFix> NextLap()
		{
			int firstLap = ((previousEnd == null) ? 1 : checked(previousEnd.Lap + 1));
			List<PathVertex> path = generator.BuildCourse(lane, 1);
			List<TrackFix> list = generator.WalkMeasuredLaps(path, lapMeters, firstLap, previousEnd, ref carriedStride);
			previousEnd = list[list.Count - 1];
			return list.AsReadOnly();
		}
	}

	private const double Rad = Math.PI / 180.0;

	private const double EquatorialRadius = 6378137.0;

	private const double EccentricitySquared = 0.0066943799901413165;

	public readonly IReadOnlyList<TrackFix> Fixes;

	private readonly double latitude;

	private readonly double longitude;

	private readonly double latDegreesPerMeter;

	private readonly double lonDegreesPerMeter;

	private readonly Random random;

	private readonly bool measuredLaps;

	private readonly double positionRate;

	private double paceStart;

	private double paceEnd;

	private int paceStep;

	private int paceSteps;

	public Trajectory(RouteTemplate template, int seed)
		: this(template, seed, 1.0)
	{
	}

	private Trajectory(RouteTemplate template, Random random, double positionRate)
	{
		if (!(positionRate > 0.0) || !(positionRate <= 1.0))
		{
			throw new ArgumentOutOfRangeException("positionRate");
		}
		this.positionRate = positionRate;
		latitude = template.OriginLatitude;
		longitude = template.OriginLongitude;
		this.random = random;
		measuredLaps = template.TargetLapMeters > 0.0;
		double num = Math.Sin(latitude * (Math.PI / 180.0));
		double num2 = Math.Sqrt(1.0 - 0.0066943799901413165 * num * num);
		latDegreesPerMeter = num2 * num2 * num2 / 110574.27582159435;
		lonDegreesPerMeter = num2 / (6378137.0 * Math.Cos(latitude * (Math.PI / 180.0)) * (Math.PI / 180.0));
	}

	internal Trajectory(RouteTemplate template, int seed, double positionRate)
		: this(template, new Random(seed), positionRate)
	{
		List<LaneSample> lane = BuildLane(template);
		int num = 0;
		if (template.TargetLapMeters > 0.0)
		{
			int num2 = (int)Math.Floor(5000.0 / template.TargetLapMeters) + 1;
			int num3 = (int)Math.Ceiling(6000.0 / template.TargetLapMeters) - 1;
			if (num2 > num3)
			{
				throw new ArgumentException("No whole number of laps fits the requested distance.");
			}
			num = random.Next(num2, num3 + 1);
		}
		List<PathVertex> path = BuildCourse(lane, num);
		InitializePace();
		double carriedStride = 0.0;
		Fixes = ((num == 0) ? WalkCourse(path) : WalkMeasuredLaps(path, template.TargetLapMeters, 1, null, ref carriedStride)).AsReadOnly();
	}

	private void InitializePace()
	{
		paceStart = PaceTarget();
		paceEnd = PaceTarget();
		paceSteps = random.Next(5, 15);
	}

	internal static ContinuousLaps CreateContinuous(RouteTemplate template, int seed, double positionRate)
	{
		return new ContinuousLaps(template, seed, positionRate);
	}

	private static double Ease(double t)
	{
		return t * t * (3.0 - 2.0 * t);
	}

	private static double Mix(double a, double b, double t)
	{
		return a + (b - a) * t;
	}

	private static LocalPoint UnitDirection(LocalPoint a, LocalPoint b)
	{
		double num = LocalPoint.Separation(a, b);
		return new LocalPoint((b.East - a.East) / num, (b.North - a.North) / num);
	}

	private static LocalPoint Tangent(IReadOnlyList<LocalPoint> controls, int i)
	{
		int count = controls.Count;
		LocalPoint localPoint = UnitDirection(controls[(i + count - 1) % count], controls[i]);
		LocalPoint localPoint2 = UnitDirection(controls[i], controls[(i + 1) % count]);
		LocalPoint b = new LocalPoint(localPoint.East + localPoint2.East, localPoint.North + localPoint2.North);
		if (LocalPoint.Separation(default(LocalPoint), b) < 0.0001)
		{
			throw new ArgumentException("A closed running lane cannot reverse at a control point.");
		}
		return UnitDirection(default(LocalPoint), b);
	}

	private static List<LaneSample> BuildLane(RouteTemplate template)
	{
		List<LaneSample> list = new List<LaneSample>();
		IReadOnlyList<LocalPoint> centerline = template.Centerline;
		double num = 0.0;
		for (int i = 0; i < centerline.Count; i++)
		{
			int num2 = (i + 1) % centerline.Count;
			LocalPoint a = centerline[i];
			LocalPoint b = centerline[num2];
			double num3 = LocalPoint.Separation(a, b);
			LocalPoint localPoint = Tangent(centerline, i);
			LocalPoint localPoint2 = Tangent(centerline, num2);
			int num4 = Math.Max(3, (int)Math.Ceiling(num3 / 0.6));
			for (int j = 0; j < num4; j++)
			{
				double num5 = (double)j / (double)num4;
				double num6 = num5 * num5;
				double t = Ease(num5);
				double num7 = num5 * (1.0 - num5) * (1.0 - num5);
				double num8 = (0.0 - num6) * (1.0 - num5);
				LocalPoint localPoint3 = new LocalPoint(Mix(a.East, b.East, t) + num3 * (num7 * localPoint.East + num8 * localPoint2.East), Mix(a.North, b.North, t) + num3 * (num7 * localPoint.North + num8 * localPoint2.North));
				double num9 = 6.0 * num5 * (1.0 - num5);
				double num10 = 1.0 - 4.0 * num5 + 3.0 * num6;
				double num11 = 3.0 * num6 - 2.0 * num5;
				double num12 = num9 * (b.East - a.East) + num3 * (num10 * localPoint.East + num11 * localPoint2.East);
				double num13 = num9 * (b.North - a.North) + num3 * (num10 * localPoint.North + num11 * localPoint2.North);
				double num14 = Math.Sqrt(num12 * num12 + num13 * num13);
				if (list.Count > 0)
				{
					num += LocalPoint.Separation(list[list.Count - 1].Point, localPoint3);
				}
				list.Add(new LaneSample
				{
					Point = localPoint3,
					NormalEast = (0.0 - num13) / num14,
					NormalNorth = num12 / num14,
					Width = Mix(template.JitterCaps[i], template.JitterCaps[num2], t),
					Arc = num
				});
			}
		}
		LaneSample item = list[0];
		item.Arc = num + LocalPoint.Separation(list[list.Count - 1].Point, item.Point);
		list.Add(item);
		return list;
	}

	private double LatitudeOf(LocalPoint p)
	{
		return latitude + p.North * latDegreesPerMeter;
	}

	private double LongitudeOf(LocalPoint p)
	{
		return longitude + p.East * lonDegreesPerMeter;
	}

	private double GeographicDistance(LocalPoint a, LocalPoint b)
	{
		double num = (b.North - a.North) * latDegreesPerMeter * (Math.PI / 180.0);
		double num2 = (b.East - a.East) * lonDegreesPerMeter * (Math.PI / 180.0);
		double num3 = Math.Sin(num / 2.0);
		double num4 = Math.Sin(num2 / 2.0);
		double d = num3 * num3 + Math.Cos(LatitudeOf(a) * (Math.PI / 180.0)) * Math.Cos(LatitudeOf(b) * (Math.PI / 180.0)) * num4 * num4;
		return 12742017.6 * Math.Asin(Math.Min(1.0, Math.Sqrt(d)));
	}

	private double Heading(LocalPoint a, LocalPoint b)
	{
		double num = LatitudeOf(a) * (Math.PI / 180.0);
		double num2 = LatitudeOf(b) * (Math.PI / 180.0);
		double num3 = (b.East - a.East) * lonDegreesPerMeter * (Math.PI / 180.0);
		return (Math.Atan2(Math.Sin(num3) * Math.Cos(num2), Math.Cos(num) * Math.Sin(num2) - Math.Sin(num) * Math.Cos(num2) * Math.Cos(num3)) / (Math.PI / 180.0) + 360.0) % 360.0;
	}

	private List<PathVertex> BuildCourse(List<LaneSample> lane, int fixedLaps)
	{
		List<PathVertex> list = new List<PathVertex>();
		List<int> list2 = new List<int>();
		double num = 0.0;
		double arc = lane[lane.Count - 1].Arc;
		list.Add(new PathVertex
		{
			Point = lane[0].Point,
			Lap = 1,
			Arc = 0.0
		});
		int num2 = 0;
		while ((fixedLaps > 0) ? (num2 < fixedLaps) : (num < 5960.0))
		{
			num2++;
			int num3 = Math.Max(4, (int)Math.Ceiling(arc / 19.0));
			double[] array = new double[num3 + 1];
			for (int i = 1; i < num3; i++)
			{
				array[i] = random.NextDouble() * 2.0 - 1.0;
			}
			for (int j = 1; j < lane.Count; j++)
			{
				LaneSample laneSample = lane[j];
				double num4 = (double)num3 * laneSample.Arc / arc;
				int num5 = Math.Min(num3 - 1, (int)num4);
				double num6 = laneSample.Width * Mix(array[num5], array[num5 + 1], Ease(Math.Min(1.0, num4 - (double)num5)));
				LocalPoint localPoint = new LocalPoint(laneSample.Point.East + laneSample.NormalEast * num6, laneSample.Point.North + laneSample.NormalNorth * num6);
				LocalPoint point = list[list.Count - 1].Point;
				num += ((fixedLaps > 0) ? Wgs84Distance(point, localPoint) : GeographicDistance(point, localPoint));
				list.Add(new PathVertex
				{
					Point = localPoint,
					Lap = num2,
					Arc = num
				});
			}
			if (fixedLaps == 0 && num >= 5060.0 && num <= 5950.0)
			{
				list2.Add(list.Count - 1);
			}
		}
		if (fixedLaps > 0)
		{
			return list;
		}
		if (list2.Count > 0)
		{
			int num7 = list2[random.Next(list2.Count)];
			list.RemoveRange(num7 + 1, list.Count - num7 - 1);
		}
		else
		{
			double goal = 5100.0 + 800.0 * random.NextDouble();
			int num8 = list.FindIndex((PathVertex p) => p.Arc >= goal);
			list.RemoveRange(num8 + 1, list.Count - num8 - 1);
		}
		return list;
	}

	private double NextPaceSpeed()
	{
		if (paceStep >= paceSteps)
		{
			paceStart = paceEnd;
			paceEnd = PaceTarget();
			paceSteps = random.Next(5, 15);
			paceStep = 0;
		}
		return Mix(paceStart, paceEnd, Ease((double)(++paceStep) / (double)paceSteps));
	}

	private static LocalPoint PositionAt(List<PathVertex> path, ref int upper, double arc)
	{
		while (path[upper].Arc < arc)
		{
			upper++;
		}
		PathVertex pathVertex = path[upper - 1];
		PathVertex pathVertex2 = path[upper];
		double t = (arc - pathVertex.Arc) / (pathVertex2.Arc - pathVertex.Arc);
		return new LocalPoint(Mix(pathVertex.Point.East, pathVertex2.Point.East, t), Mix(pathVertex.Point.North, pathVertex2.Point.North, t));
	}

	private double Wgs84Distance(LocalPoint a, LocalPoint b)
	{
		double num = LatitudeOf(a);
		double num2 = LatitudeOf(b);
		double num3 = (num + num2) * (Math.PI / 360.0);
		double num4 = Math.Sin(num3);
		double num5 = 1.0 - 0.0066943799901413165 * num4 * num4;
		double num6 = 6378137.0 / Math.Sqrt(num5);
		double num7 = (LongitudeOf(b) - LongitudeOf(a)) * (Math.PI / 180.0) * num6 * Math.Cos(num3);
		double num8 = (num2 - num) * (Math.PI / 180.0) * num6 * 0.9933056200098587 / num5;
		return Math.Sqrt(num7 * num7 + num8 * num8);
	}

	private List<TrackFix> WalkMeasuredLaps(List<PathVertex> path, double target, int firstLap, TrackFix previousEnd, ref double carriedStride)
	{
		List<TrackFix> list = new List<TrackFix>();
		LocalPoint point = path[0].Point;
		double num = previousEnd?.Seconds ?? 0.0;
		double num2 = previousEnd?.DistanceMeters ?? 0.0;
		double speed = previousEnd?.SpeedMps ?? paceStart;
		double heading = previousEnd?.HeadingDegrees ?? Heading(point, path[1].Point);
		list.Add(new TrackFix(num, point, LatitudeOf(point), LongitudeOf(point), speed, heading, num2, firstLap));
		int num3 = 0;
		while (num3 + 1 < path.Count)
		{
			int i = num3 + 1;
			int lap;
			for (lap = path[i].Lap; i + 1 < path.Count && path[i + 1].Lap == lap; i++)
			{
			}
			int lap2 = firstLap + (lap - 1);
			List<double> list2 = new List<double>();
			double num4;
			double num5;
			for (num4 = 0.0; num4 < target; num4 += num5)
			{
				num5 = ((carriedStride > 0.0) ? carriedStride : NextPaceSpeed());
				carriedStride = 0.0;
				if (list2.Count > 0 && target - num4 <= num5 / 2.0)
				{
					carriedStride = num5;
					break;
				}
				list2.Add(num5);
			}
			int upper = num3 + 1;
			List<LocalPoint> list3 = new List<LocalPoint>();
			list3.Add(point);
			List<LocalPoint> list4 = list3;
			double num6 = 0.0;
			double num7 = 0.0;
			for (int j = 0; j < list2.Count; j++)
			{
				num6 += list2[j];
				LocalPoint localPoint = ((j == list2.Count - 1) ? point : PositionAt(path, ref upper, Mix(path[num3].Arc, path[i].Arc, num6 / num4)));
				num7 += Wgs84Distance(list4[j], localPoint);
				list4.Add(localPoint);
			}
			double t = target / num7;
			LocalPoint a = point;
			for (int k = 1; k < list4.Count; k++)
			{
				LocalPoint localPoint2 = new LocalPoint(Mix(point.East, list4[k].East, t), Mix(point.North, list4[k].North, t));
				double num8 = Wgs84Distance(a, localPoint2);
				num2 += num8;
				list.Add(new TrackFix(num + (double)list.Count, localPoint2, LatitudeOf(localPoint2), LongitudeOf(localPoint2), num8, Heading(a, localPoint2), num2, lap2));
				a = localPoint2;
			}
			num3 = i;
		}
		return list;
	}

	private List<TrackFix> WalkCourse(List<PathVertex> path)
	{
		List<TrackFix> list = new List<TrackFix>();
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		LocalPoint localPoint = path[0].Point;
		list.Add(new TrackFix(0.0, localPoint, LatitudeOf(localPoint), LongitudeOf(localPoint), paceStart, Heading(localPoint, path[1].Point), 0.0, 1));
		int upper = 1;
		while (num < path[path.Count - 1].Arc)
		{
			double num4 = NextPaceSpeed();
			double arc = path[path.Count - 1].Arc;
			num = ((arc - num <= num4 + 1.4) ? arc : (num + num4));
			LocalPoint localPoint2 = PositionAt(path, ref upper, num);
			double num5 = GeographicDistance(localPoint, localPoint2);
			num2 += num5;
			num3 += num5 / num4;
			list.Add(new TrackFix(num3, localPoint2, LatitudeOf(localPoint2), LongitudeOf(localPoint2), num4, Heading(localPoint, localPoint2), num2, path[upper].Lap));
			localPoint = localPoint2;
		}
		return list;
	}

	private double PaceTarget()
	{
		double t = random.NextDouble();
		if (!measuredLaps)
		{
			return Mix(3.37, 4.13, t);
		}
		double num = Math.Sqrt(Mix(70756.0, 111556.0, t));
		return positionRate * 1000.0 / num;
	}
}
