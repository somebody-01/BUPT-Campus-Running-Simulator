namespace TrackSystem;

internal sealed class ProbeResult
{
	public readonly bool Passed;

	public readonly string Message;

	public ProbeResult(bool passed, string message)
	{
		Passed = passed;
		Message = message;
	}
}
