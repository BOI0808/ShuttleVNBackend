using ShuttleVNBackend.Application.DTOs.Bookings;
using ShuttleVNBackend.Core.Entities.Bookings;
using ShuttleVNBackend.Core.Entities.Bookings.Enums;
using ShuttleVNBackend.Core.Entities.Courts;
using ShuttleVNBackend.Core.Entities.Users;

namespace ShuttleVNBackend.Application.Tests.DTOs.Bookings;

public class PublicBookingLookupDtoTests
{
    [Fact]
    public void FromEntity_MapsPublicFieldsAndLatestInvoiceStatusWithoutCustomerPii()
    {
        var booking = new Booking
        {
            BookingId = Guid.NewGuid(),
            BookingCode = "DS-12345",
            CustomerId = Guid.NewGuid(),
            Customer = new Customer
            {
                CustomerId = Guid.NewGuid(),
                FullName = "Nguyen Van A",
                Phone = "0901234567",
                Email = "guest@example.com"
            },
            CourtId = 1,
            Court = new BadmintonCourt { CourtId = 1, Name = "Court A" },
            Date = new DateOnly(2026, 12, 5),
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(9, 0),
            Status = BookingStatus.Confirmed,
            TotalCost = 150000m,
            Invoices =
            [
                new Invoice { IssuedAt = new DateTime(2026, 12, 4, 8, 0, 0, DateTimeKind.Utc), Status = InvoiceStatus.Cancelled },
                new Invoice { IssuedAt = new DateTime(2026, 12, 4, 9, 0, 0, DateTimeKind.Utc), Status = InvoiceStatus.Paid }
            ]
        };

        var dto = PublicBookingLookupDto.FromEntity(booking);

        Assert.Equal("DS-12345", dto.BookingCode);
        Assert.Equal("Court A", dto.CourtName);
        Assert.Equal(new DateOnly(2026, 12, 5), dto.Date);
        Assert.Equal(new TimeOnly(8, 0), dto.StartTime);
        Assert.Equal(new TimeOnly(9, 0), dto.EndTime);
        Assert.Equal(BookingStatus.Confirmed, dto.Status);
        Assert.Equal(150000m, dto.TotalCost);
        Assert.Equal(InvoiceStatus.Paid, dto.PaymentStatus);

        var propertyNames = typeof(PublicBookingLookupDto).GetProperties().Select(p => p.Name).ToHashSet();
        Assert.DoesNotContain("CustomerId", propertyNames);
        Assert.DoesNotContain("CustomerName", propertyNames);
        Assert.DoesNotContain("CustomerPhone", propertyNames);
        Assert.DoesNotContain("CustomerEmail", propertyNames);
    }
}

