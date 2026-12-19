using System;

namespace BinhaiRun;

public struct LocalPoint
{
	public readonly double East;

	public readonly double North;

	public LocalPoint(double east, double north)
	{
		East = east;
		North = north;
	}

	internal static double Separation(LocalPoint a, LocalPoint b)
	{
		double num = a.East - b.East;
		double num2 = a.North - b.North;
		return Math.Sqrt(num * num + num2 * num2);
	}
}
