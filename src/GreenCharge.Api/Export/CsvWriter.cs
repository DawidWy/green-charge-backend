using System.Globalization;
using System.Text;

using GreenCharge.Domain.Reservations;

namespace GreenCharge.Api.Export;

/// <summary>RFC 4180 CSV of reservations, times as ISO 8601 UTC.</summary>
public static class CsvWriter
{
    public static string Write(IEnumerable<Reservation> reservations)
    {
        StringBuilder csv = new();
        csv.Append("id,charger_id,charger_name,location,start_utc,end_utc,duration_hours,status\r\n");

        foreach (Reservation r in reservations)
        {
            string[] fields =
            [
                r.Id.ToString(),
                r.ChargerId.ToString(CultureInfo.InvariantCulture),
                r.Charger?.Name ?? string.Empty,
                r.Charger?.Location ?? string.Empty,
                Iso(r.StartUtc),
                Iso(r.EndUtc),
                r.DurationHours.ToString(CultureInfo.InvariantCulture),
                r.Status.ToString(),
            ];

            csv.AppendJoin(',', fields.Select(Quote)).Append("\r\n");
        }

        return csv.ToString();
    }

    private static string Iso(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Quotes fields with separators or quotes; also neutralises spreadsheet formula injection.</summary>
    private static string Quote(string field)
    {
        if (field.Length > 0 && "=+-@\t\r".Contains(field[0], StringComparison.Ordinal))
        {
            field = "'" + field;
        }

        return field.AsSpan().IndexOfAny(",\"\r\n") >= 0
            ? "\"" + field.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : field;
    }
}
