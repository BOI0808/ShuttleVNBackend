using ShuttleVNBackend.Core.Entities.Bookings;
using ShuttleVNBackend.Core.Entities.Bookings.Enums;

namespace ShuttleVNBackend.Application.DTOs.Bookings;

public sealed record PublicBookingLookupDto(
    string BookingCode,
    string CourtName,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    BookingStatus Status,
    decimal TotalCost,
    InvoiceStatus? PaymentStatus)
{
    public static PublicBookingLookupDto FromEntity(Booking booking)
    {
        var latestInvoice = booking.Invoices
            .OrderByDescending(i => i.IssuedAt)
            .FirstOrDefault();

        return new PublicBookingLookupDto(
            booking.BookingCode,
            booking.Court.Name ?? string.Empty,
            booking.Date,
            booking.StartTime,
            booking.EndTime,
            booking.Status,
            booking.TotalCost,
            latestInvoice?.Status);
    }
}

