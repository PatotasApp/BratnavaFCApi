namespace BratnavaFC.Domain.Dtos.Payments;

public sealed class CreateEventChargeDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Amount { get; set; }
    public DateOnly? DueDate { get; set; }
    public bool ExcludeChildren { get; set; }
    public EventChargeAttendeeDto[] Attendees { get; set; } = [];
}

public sealed class EventChargeAttendeeDto
{
    public Guid PlayerId { get; set; }
    public bool IncludePlayer { get; set; }
    public Guid[] GuestIds { get; set; } = [];
    public int AdditionalAdults { get; set; }
    public int AdditionalChildren { get; set; }
}
