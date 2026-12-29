namespace Scheduler.Domain;

public enum JobPhase
{
    // Placeholder for a job that might happen: no bar on the timeline, but it can carry a
    // delivery target date.
    Prospect,
    Design,
    Construction,
    Delivery
}

public sealed class Job
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public bool Completed { get; set; }
    public bool PinStartToToday { get; set; }
    public bool PinEndToToday { get; set; }

    // Null for jobs that don't use phases (drawn as a single bar). When set, StartDate is the
    // start of Design, EndDate is the end of Delivery, and Completed means the job is finished.
    public JobPhase? Phase { get; set; }

    // Seam between Design and Construction.
    public DateTime? ConstructionStartDate { get; set; }

    // When each step inside Construction began. ConstructionStartDate is when it was released. The
    // current step is the latest one with a date; a step that was skipped has none.
    public DateTime? ManufacturingStartDate { get; set; }
    public DateTime? FinishingStartDate { get; set; }
    public DateTime? AssemblyStartDate { get; set; }

    // Seam between Construction and Delivery.
    public DateTime? DeliveryStartDate { get; set; }

    public DateTime? DeliveryTargetDate { get; set; }

    /// <summary>
    /// The job exactly as it was read from storage, before pinned or running dates were moved to
    /// today. Saving compares it with what is stored by then, to notice a change made elsewhere
    /// in the meantime. Null for a job that was never loaded. Not stored itself.
    /// </summary>
    public Job? Stored { get; set; }

    /// <summary>Whether every stored field is equal. Dates compare by day and time only.</summary>
    public bool HasSameValues(Job other) =>
        Id == other.Id
        && Name == other.Name
        && StartDate == other.StartDate
        && EndDate == other.EndDate
        && Completed == other.Completed
        && PinStartToToday == other.PinStartToToday
        && PinEndToToday == other.PinEndToToday
        && Phase == other.Phase
        && ConstructionStartDate == other.ConstructionStartDate
        && ManufacturingStartDate == other.ManufacturingStartDate
        && FinishingStartDate == other.FinishingStartDate
        && AssemblyStartDate == other.AssemblyStartDate
        && DeliveryStartDate == other.DeliveryStartDate
        && DeliveryTargetDate == other.DeliveryTargetDate;

    /// <summary>An independent copy. Every field is a value type or string, so a shallow copy is complete, including fields added later (<see cref="Stored"/> is shared, and never modified).</summary>
    public Job Clone() => (Job)MemberwiseClone();
}
