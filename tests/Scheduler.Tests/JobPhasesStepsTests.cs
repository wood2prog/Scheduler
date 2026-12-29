using Scheduler.Application;
using Scheduler.Domain;
using Scheduler.Tests.Support;
using static Scheduler.Tests.Support.TestJobs;

namespace Scheduler.Tests;

/// <summary>The steps inside Construction.</summary>
public class JobPhasesStepsTests
{
    private static readonly DateTime Today = Day(10);

    private static Job Floor(int? manufacturing = null, int? finishing = null, int? assembly = null) =>
        Make(phase: JobPhase.Construction, start: 0, constructionStart: 2,
            manufacturing: manufacturing, finishing: finishing, assembly: assembly);

    private static void AssertSteps(Job job, int? manufacturing, int? finishing, int? assembly)
    {
        Assert.Equal(manufacturing is { } m ? Day(m) : null, job.ManufacturingStartDate);
        Assert.Equal(finishing is { } f ? Day(f) : null, job.FinishingStartDate);
        Assert.Equal(assembly is { } a ? Day(a) : null, job.AssemblyStartDate);
    }

    private static (ConstructionStep?, int, int)[] Segments(Job job)
    {
        var construction = JobPhases.GetSegments(job, Today).Single(s => s.Phase == JobPhase.Construction);
        return JobPhases.GetStepSegments(job, construction)
            .Select(s => (s.Step, (s.Start - Origin).Days, (s.EndExclusive - Origin).Days)).ToArray();
    }

    // ---- changing step -------------------------------------------------------------------

    [Theory]
    [InlineData(JobStage.Design)]
    [InlineData(JobStage.Prospect)]
    [InlineData(JobStage.NoPhases)]
    public void EnteringConstruction_IsReleased_EvenWithOldStepDates(JobStage from)
    {
        var job = Make(phase: from switch
        {
            JobStage.Design => JobPhase.Design,
            JobStage.Prospect => JobPhase.Prospect,
            _ => null
        }, manufacturing: 1, finishing: 2, assembly: 3);

        JobPhases.ChangeStage(job, JobStage.Construction, Today);

        Assert.Equal(ConstructionStep.Released, JobPhases.GetStep(job));
        Assert.Equal(Today, job.ConstructionStartDate);
        AssertSteps(job, null, null, null);
    }

    [Fact]
    public void Forward_StampsEachStep()
    {
        var job = Floor();

        JobPhases.ChangeStep(job, ConstructionStep.Manufacturing, Day(4));
        AssertSteps(job, 4, null, null);
        JobPhases.ChangeStep(job, ConstructionStep.Finishing, Day(6));
        AssertSteps(job, 4, 6, null);
        JobPhases.ChangeStep(job, ConstructionStep.FinalAssembly, Day(8));
        AssertSteps(job, 4, 6, 8);

        Assert.Equal(ConstructionStep.FinalAssembly, JobPhases.GetStep(job));
        Assert.Equal(JobPhase.Construction, job.Phase);
        Assert.Equal(Day(2), job.ConstructionStartDate);
    }

    [Fact]
    public void Skipping_LeavesTheSkippedStepsEmpty()
    {
        var job = Floor();

        JobPhases.ChangeStep(job, ConstructionStep.FinalAssembly, Today);

        AssertSteps(job, null, null, 10);
        Assert.Equal(ConstructionStep.FinalAssembly, JobPhases.GetStep(job));
    }

    [Theory]
    [InlineData(ConstructionStep.Finishing, 4, 6)]
    [InlineData(ConstructionStep.Manufacturing, 4, null)]
    [InlineData(ConstructionStep.Released, null, null)]
    public void Back_ClearsTheLaterSteps_AndKeepsTheStepsOwnDate(ConstructionStep to, int? manufacturing, int? finishing)
    {
        var job = Floor(4, 6, 8);

        JobPhases.ChangeStep(job, to, Today);

        AssertSteps(job, manufacturing, finishing, null);
        Assert.Equal(to, JobPhases.GetStep(job));
    }

    [Fact]
    public void BackToAStepThatWasSkipped_StampsIt()
    {
        var job = Floor(assembly: 8);

        JobPhases.ChangeStep(job, ConstructionStep.Finishing, Today);

        AssertSteps(job, null, 10, null);
    }

    [Fact]
    public void SameStep_ChangesNothing()
    {
        var job = Floor(4);
        var before = Clone(job);

        JobPhases.ChangeStep(job, ConstructionStep.Manufacturing, Today);

        Assert.True(job.HasSameValues(before));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(JobPhase.Design)]
    [InlineData(JobPhase.Delivery)]
    public void OutsideConstruction_TheStepCannotBeChanged(JobPhase? phase)
    {
        var job = Make(phase: phase);

        JobPhases.ChangeStep(job, ConstructionStep.Finishing, Today);

        AssertSteps(job, null, null, null);
    }

    [Fact]
    public void AStepIsNeverStampedBeforeTheStart()
    {
        var job = Make(phase: JobPhase.Construction, start: 20, constructionStart: 20);

        JobPhases.ChangeStep(job, ConstructionStep.Manufacturing, Today);

        AssertSteps(job, 20, null, null);
    }

    // ---- steps and stages ----------------------------------------------------------------

    [Fact]
    public void ToDeliveryAndFinished_KeepsTheStepDates_AndBackToConstructionResumesTheStep()
    {
        var job = Floor(4, null, 8);

        JobPhases.ChangeStage(job, JobStage.Delivery, Today);
        AssertSteps(job, 4, null, 8);
        JobPhases.ChangeStage(job, JobStage.Finished, Today);
        AssertSteps(job, 4, null, 8);
        JobPhases.ChangeStage(job, JobStage.Construction, Today);
        AssertSteps(job, 4, null, 8);
        Assert.Equal(ConstructionStep.FinalAssembly, JobPhases.GetStep(job));
    }

    [Theory]
    [InlineData(JobStage.Design)]
    [InlineData(JobStage.Prospect)]
    [InlineData(JobStage.NoPhases)]
    public void LeavingConstructionBackwards_ClearsTheStepDates(JobStage to)
    {
        foreach (var from in new[] { JobPhase.Construction, JobPhase.Delivery })
        {
            var job = Floor(4, 6, 8);
            job.Phase = from;

            JobPhases.ChangeStage(job, to, Today);

            AssertSteps(job, null, null, null);
        }
    }

    // ---- drawing -------------------------------------------------------------------------

    [Fact]
    public void Segments_SplitConstructionByStep()
    {
        Assert.Equal(
            [(ConstructionStep.Released, 2, 4), (ConstructionStep.Manufacturing, 4, 6),
             (ConstructionStep.Finishing, 6, 8), (ConstructionStep.FinalAssembly, 8, 11)],
            Segments(Floor(4, 6, 8)));
        Assert.Equal([(ConstructionStep.Released, 2, 11)], Segments(Floor()));
        Assert.Equal([(ConstructionStep.Released, 2, 8), (ConstructionStep.FinalAssembly, 8, 11)], Segments(Floor(assembly: 8)));
    }

    [Fact]
    public void Segments_PastConstruction_HaveNoStepIfNoneWasRecorded()
    {
        var job = Make(phase: JobPhase.Delivery, completed: true, end: 9, constructionStart: 2, deliveryStart: 7);
        Assert.Equal([(null, 2, 7)], Segments(job));

        job.FinishingStartDate = Day(5);
        Assert.Equal([(ConstructionStep.Released, 2, 5), (ConstructionStep.Finishing, 5, 7)], Segments(job));
    }

    [Theory]
    [InlineData(8, 4, null)] // finishing before manufacturing
    [InlineData(-5, -3, 1)] // all before construction
    [InlineData(5, 30, 40)] // in the future
    [InlineData(40, 30, 5)]
    public void Segments_WithDatesOutOfOrder_StillCoverConstructionExactly(int? manufacturing, int? finishing, int? assembly)
    {
        var segments = Segments(Floor(manufacturing, finishing, assembly));

        Assert.Equal(2, segments[0].Item2);
        Assert.Equal(11, segments[^1].Item3);
        Assert.All(segments, s => Assert.True(s.Item3 > s.Item2));
        Assert.All(segments.Zip(segments.Skip(1)), pair => Assert.Equal(pair.First.Item3, pair.Second.Item2));
    }

    [Fact]
    public void DatesOutOfOrder_TheLatestStepWithADateIsCurrent()
    {
        var job = Floor(8, 4);

        Assert.Equal(ConstructionStep.Finishing, JobPhases.GetStep(job));
        Assert.Equal((ConstructionStep.Finishing, 8, 11), Segments(job)[^1]);
    }

    [Fact]
    public void Steps_DoNotChangeThePhaseLengths()
    {
        var plain = Make(phase: JobPhase.Delivery, constructionStart: 2, deliveryStart: 7);
        var stepped = Make(phase: JobPhase.Delivery, constructionStart: 2, deliveryStart: 7, manufacturing: 3, assembly: 6);

        Assert.Equal(JobPhases.GetSegments(plain, Today), JobPhases.GetSegments(stepped, Today));
        Assert.Equal(5, JobPhases.GetCompletedPhaseDays(stepped, JobPhase.Construction, Today));
    }
}
