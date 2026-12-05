namespace Sentinel.Infrastructure.Identity;

internal static class TimestampExtensions
{
    /// <summary>
    /// Converts a timestamptz value as Npgsql returns it to Dapper (a <see cref="DateTime"/> in UTC)
    /// to the <see cref="DateTimeOffset"/> the rest of the code uses.
    /// </summary>
    public static DateTimeOffset ToDateTimeOffset(this DateTime value) =>
        new(value.Kind == DateTimeKind.Local
            ? value.ToUniversalTime()
            : DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
