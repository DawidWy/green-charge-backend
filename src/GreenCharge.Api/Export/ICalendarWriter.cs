using System.Globalization;
using System.Text;

using GreenCharge.Domain.Reservations;

namespace GreenCharge.Api.Export;

/// <summary>Minimal RFC 5545 calendar: one VEVENT per reservation, times in UTC, CRLF line endings.</summary>
public static class ICalendarWriter
{
    private const string UtcFormat = "yyyyMMdd'T'HHmmss'Z'";
    private const int MaxLineOctets = 75;

    public static string Write(IEnumerable<Reservation> reservations, DateTimeOffset now)
    {
        StringBuilder ics = new();

        Line(ics, "BEGIN:VCALENDAR");
        Line(ics, "VERSION:2.0");
        Line(ics, "PRODID:-//GreenCharge//Reservations//EN");
        Line(ics, "CALSCALE:GREGORIAN");
        Line(ics, "METHOD:PUBLISH");

        foreach (Reservation reservation in reservations)
        {
            string charger = reservation.Charger?.Name ?? $"Charger {reservation.ChargerId}";

            Line(ics, "BEGIN:VEVENT");
            Line(ics, $"UID:{reservation.Id}@greencharge");
            Line(ics, $"DTSTAMP:{Utc(now)}");
            Line(ics, $"DTSTART:{Utc(reservation.StartUtc)}");
            Line(ics, $"DTEND:{Utc(reservation.EndUtc)}");
            Line(ics, $"SUMMARY:{Escape($"EV charging – {charger}")}");

            if (reservation.Charger?.Location is { } location)
            {
                Line(ics, $"LOCATION:{Escape(location)}");
            }

            Line(ics, $"DESCRIPTION:{Escape($"{reservation.DurationHours} h reservation, id {reservation.Id}")}");
            Line(ics, "STATUS:CONFIRMED");
            Line(ics, "END:VEVENT");
        }

        Line(ics, "END:VCALENDAR");

        return ics.ToString();
    }

    private static string Utc(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString(UtcFormat, CultureInfo.InvariantCulture);

    /// <summary>TEXT value escaping (RFC 5545 §3.3.11).</summary>
    private static string Escape(string text) => text
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace(";", @"\;", StringComparison.Ordinal)
        .Replace(",", "\\,", StringComparison.Ordinal)
        .Replace("\r\n", "\\n", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal);

    /// <summary>Appends a content line folded at 75 octets (RFC 5545 §3.1), never splitting a UTF-8 character.</summary>
    private static void Line(StringBuilder ics, string line)
    {
        int octets = 0;
        int limit = MaxLineOctets;

        foreach (Rune rune in line.EnumerateRunes())
        {
            int size = rune.Utf8SequenceLength;
            if (octets + size > limit)
            {
                ics.Append("\r\n ");
                octets = 0;
                limit = MaxLineOctets - 1; // the leading space counts towards the next line
            }

            ics.Append(rune.ToString());
            octets += size;
        }

        ics.Append("\r\n");
    }
}
