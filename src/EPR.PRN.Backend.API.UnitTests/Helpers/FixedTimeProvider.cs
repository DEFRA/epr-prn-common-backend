namespace EPR.PRN.Backend.API.UnitTests.Helpers;

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
