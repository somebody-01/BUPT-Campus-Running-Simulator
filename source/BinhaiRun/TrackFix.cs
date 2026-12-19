namespace BinhaiRun;

public sealed class TrackFix
{
	public readonly double Seconds;

	public readonly double Latitude;

	public readonly double Longitude;

	public readonly double SpeedMps;

	public readonly double HeadingDegrees;

	public readonly double DistanceMeters;

	public readonly double East;

	public readonly double North;

	public readonly int Lap;

	internal TrackFix(double seconds, LocalPoint local, double lat, double lon, double speed, double heading, double distance, int lap)
	{
		Seconds = seconds;
		East = local.East;
		North = local.North;
		Latitude = lat;
		Longitude = lon;
		SpeedMps = speed;
		HeadingDegrees = heading;
		DistanceMeters = distance;
		Lap = lap;
	}
}
