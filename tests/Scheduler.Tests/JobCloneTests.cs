using Scheduler.Domain;

namespace Scheduler.Tests;

public class JobCloneTests
{
    [Fact]
    public void Clone_CopiesEveryProperty_AndIsIndependent()
    {
        var job = new Job
        {
            Id = 7,
            Name = "x",
            StartDate = new DateTime(2026, 1, 1),
            EndDate = new DateTime(2026, 2, 1),
            Completed = true,
            PinStartToToday = true,
            PinEndToToday = true,
            Phase = JobPhase.Delivery,
            ConstructionStartDate = new DateTime(2026, 1, 10),
            ManufacturingStartDate = new DateTime(2026, 1, 12),
            FinishingStartDate = new DateTime(2026, 1, 14),
            AssemblyStartDate = new DateTime(2026, 1, 16),
            DeliveryStartDate = new DateTime(2026, 1, 20),
            DeliveryTargetDate = new DateTime(2026, 1, 30),
            Stored = new Job()
        };

        var clone = job.Clone();

        foreach (var property in typeof(Job).GetProperties())
        {
            Assert.Equal(property.GetValue(job), property.GetValue(clone));
            Assert.NotEqual(property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null,
                property.GetValue(clone)); // the fixture above sets every property to a non-default value
        }

        clone.Name = "changed";
        Assert.Equal("x", job.Name);
    }

    [Fact]
    public void HasSameValues_NoticesAChangeInEveryStoredProperty()
    {
        foreach (var property in typeof(Job).GetProperties().Where(p => p.Name != nameof(Job.Stored)))
        {
            var changed = new Job();
            Assert.True(changed.HasSameValues(new Job()));

            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            property.SetValue(changed,
                type == typeof(int) ? 5
                : type == typeof(string) ? "x"
                : type == typeof(bool) ? true
                : type == typeof(DateTime) ? new DateTime(2026, 1, 1)
                : type == typeof(JobPhase) ? JobPhase.Design
                : throw new NotSupportedException($"Add a sample {type} value to this test."));

            Assert.False(changed.HasSameValues(new Job()), $"{property.Name} is not compared");
        }
    }

    [Fact]
    public void HasSameValues_IgnoresStored() =>
        Assert.True(new Job { Stored = new Job { Name = "x" } }.HasSameValues(new Job()));
}
