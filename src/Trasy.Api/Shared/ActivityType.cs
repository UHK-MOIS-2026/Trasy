namespace Trasy.Api.Shared;

public enum ActivityType
{
    Hiking,
    Cycling,
}

public static class ActivitySpeeds
{
    /// <summary>Average moving speed used to estimate duration when the routing provider doesn't supply one.</summary>
    public static double MetersPerSecond(ActivityType activity) => activity switch
    {
        ActivityType.Hiking => 4.5 / 3.6,
        ActivityType.Cycling => 15.0 / 3.6,
        _ => throw new ArgumentOutOfRangeException(nameof(activity), activity, null),
    };

    public static double EstimateDurationSeconds(ActivityType activity, double distanceMeters) =>
        distanceMeters / MetersPerSecond(activity);
}
