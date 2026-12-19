using System;
using System.Collections.Generic;

namespace BinhaiRun;

public static class Stadium
{
	public const double Latitude = 18.4013081;

	public const double Longitude = 110.0133834;

	public const double CenterX = 323.705440934875;

	public const double CenterY = 327.98166116256;

	public const double LapMeters = 400.0;

	public const double MetersPerPixel = 0.6194262679060649;

	private const double Radians = Math.PI / 180.0;

	private const double ScreenUpBearing = 0.038397243543875255;

	private const double SouthAxisEastOfSouth = Math.PI * 9.0 / 200.0;

	private const double Radius = 38.5;

	private const double HalfStraight = 42.2;

	private const double HalfLap = 205.35131716320706;

	private const double Scale = 0.9739406728082781;

	private const double Corridor = 0.5;

	public static double ScreenX(double east, double north)
	{
		return 323.705440934875 + (east * Math.Cos(0.038397243543875255) - north * Math.Sin(0.038397243543875255)) / 0.6194262679060649;
	}

	public static double ScreenY(double east, double north)
	{
		return 327.98166116256 - (east * Math.Sin(0.038397243543875255) + north * Math.Cos(0.038397243543875255)) / 0.6194262679060649;
	}

	private static LocalPoint At(double arc)
	{
		bool flag = arc >= 205.35131716320706;
		if (flag)
		{
			arc -= 205.35131716320706;
		}
		double num = -38.5;
		double num2 = arc - 42.2;
		if (arc > 84.4)
		{
			double num3 = (arc - 84.4) / 38.5;
			num = -38.5 * Math.Cos(num3);
			num2 = 42.2 + 38.5 * Math.Sin(num3);
		}
		if (flag)
		{
			num = 0.0 - num;
			num2 = 0.0 - num2;
		}
		double num4 = Math.Sin(Math.PI * 9.0 / 200.0);
		double num5 = Math.Cos(Math.PI * 9.0 / 200.0);
		return new LocalPoint(0.9739406728082781 * (num * num5 + num2 * num4), 0.9739406728082781 * (num * num4 - num2 * num5));
	}

	public static RouteTemplate CreateTemplate()
	{
		double num = 84.4 + 38.5 * Math.Acos(-0.35803877199618184);
		double[] array = new double[7] { 41.679388585435, 84.4, 0.0, 205.35131716320706, 289.7513171632071, 410.7026343264141, 452.3820229118491 };
		array[2] = num;
		double[] array2 = array;
		List<LocalPoint> list = new List<LocalPoint>();
		List<double> list2 = new List<double>();
		for (int i = 0; i < array2.Length - 1; i++)
		{
			double num2 = array2[i + 1] - array2[i];
			int num3 = (int)Math.Ceiling(num2 / 6.0);
			for (int j = 0; j < num3; j++)
			{
				double num4 = (array2[i] + num2 * (double)j / (double)num3) % 410.7026343264141;
				list.Add(At(num4));
				double num5 = Math.Abs(num4 - 41.679388585435);
				num5 = Math.Min(Math.Min(num5, 410.7026343264141 - num5), Math.Abs(num4 - num));
				list2.Add(0.5 * Math.Min(1.0, num5 / 10.0));
			}
		}
		return new RouteTemplate(18.4013081, 110.0133834, list, 0.5, list2, 400.0);
	}
}
