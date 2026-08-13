namespace FlowOS.Modules.Practitioner.Domain.Mastery;

// The idempotency proof for one increment. Outbox delivery is at-least-once, so without a record of
// which occurrences were already counted a redelivered OccurrenceSealed silently inflates a persisted
// counter that nothing can recompute or audit afterwards.
public sealed class CountedOccurrence
{
    public MasteryOccurrenceRef OccurrenceRef { get; private set; }

    public string DisciplineName { get; private set; } = string.Empty;

    public DateTimeOffset CountedAt { get; private set; }

    private CountedOccurrence() { }

    internal CountedOccurrence(MasteryOccurrenceRef occurrenceRef, string disciplineName, DateTimeOffset countedAt)
    {
        OccurrenceRef = occurrenceRef;
        DisciplineName = disciplineName;
        CountedAt = countedAt;
    }
}
