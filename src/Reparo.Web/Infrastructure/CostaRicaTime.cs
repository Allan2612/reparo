using System.Globalization;

namespace Reparo.Web.Infrastructure;

/// <summary>
/// Display helpers for Costa Rica time. A fixed UTC−6 zone (the country has no daylight saving time),
/// so it works the same on any server, with or without ICU time zone data.
/// </summary>
public static class CostaRicaTime
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("es-CR");
    public static readonly TimeSpan Offset = TimeSpan.FromHours(-6);

    public static DateTime ToCostaRica(this DateTime utc) => DateTime.SpecifyKind(utc + Offset, DateTimeKind.Unspecified);

    public static string Short(this DateTime utc) => utc.ToCostaRica().ToString("d MMM yyyy, h:mm tt", Culture);

    public static string Day(this DateTime utc) => utc.ToCostaRica().ToString("d MMM yyyy", Culture);

    public static string Short(this DateTime? utc) => utc?.Short() ?? "—";

    public static string Colones(this decimal amount) => "₡" + amount.ToString("N2", Culture);
}
