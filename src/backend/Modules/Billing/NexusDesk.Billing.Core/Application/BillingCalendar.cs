namespace NexusDesk.Billing.Core.Application;

/// <summary>
/// "Today" for invoices: the calendar date in Germany (NexusDesk's target market), not in UTC – an invoice issued
/// at 00:30 on 1 January in Berlin belongs to the new year and gets the new year's number.
/// Needs the time zone database (tzdata) on the server; the Docker image includes it.
/// </summary>
public static class BillingCalendar
{
    private static readonly TimeZoneInfo Germany = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static DateOnly Today(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), Germany).DateTime);
    }
}
