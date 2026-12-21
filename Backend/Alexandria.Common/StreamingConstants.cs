namespace Alexandria.Common;

public static class StreamingConstants
{
    public const int FinishPositionToleranceSeconds = 2;
    public const int AbandonedSessionThresholdSeconds = 10;

    // How far a client's clock may run ahead of the server's before its times are not believed.
    public const int ClientClockToleranceMinutes = 5;
}
