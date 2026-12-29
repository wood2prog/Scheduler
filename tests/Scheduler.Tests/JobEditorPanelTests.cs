using System.Reflection;
using System.Windows.Forms;
using Scheduler.Application;
using Scheduler.Domain;
using Scheduler.Tests.Support;
using Scheduler.UI;

namespace Scheduler.Tests;

/// <summary>
/// What the editor form saves. The form is never shown; its controls are set directly. Dates are
/// relative to the real today because the form uses the system clock.
/// </summary>
public class JobEditorPanelTests
{
    private static readonly DateTime Today = DateTime.Today;

    // WinForms controls need a single-threaded apartment, which xUnit's threads are not.
    private static void OnUiThread(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new Xunit.Sdk.XunitException(failure.ToString());
        }
    }

    private static T Field<T>(JobEditorPanel editor, string name) =>
        (T)typeof(JobEditorPanel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor)!;

    private static void Save(JobEditorPanel editor) =>
        typeof(JobEditorPanel).GetMethod("SaveButton_Click", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(editor, [null, EventArgs.Empty]);

    /// <summary>Opens the job in a new editor, lets <paramref name="edit"/> change the form, saves, and returns what was stored.</summary>
    private static Job EditAndSave(Job job, Action<JobEditorPanel>? edit = null)
    {
        var repository = new InMemoryJobRepository();
        var id = repository.Seed(job).Id;
        OnUiThread(() =>
        {
            var service = new JobService(repository);
            using var editor = new JobEditorPanel(service);
            editor.BeginEdit(service.GetJobs(JobSortOrder.Name).Single());
            edit?.Invoke(editor);
            Save(editor);
        });
        return repository.Get(id);
    }

    // Both end today: with an earlier end, a start wrongly moved to today shows a message box.
    [Theory]
    [InlineData(null)]
    [InlineData(JobPhase.Delivery)]
    public void SavingACompletedJobWithPins_KeepsItsDates(JobPhase? phase)
    {
        var stored = EditAndSave(new Job
        {
            Name = "done", Phase = phase, Completed = true, PinStartToToday = true, PinEndToToday = true,
            StartDate = Today.AddDays(-30), EndDate = Today,
            ConstructionStartDate = phase is null ? null : Today.AddDays(-20),
            DeliveryStartDate = phase is null ? null : Today.AddDays(-12)
        });

        Assert.Equal(Today.AddDays(-30), stored.StartDate);
        Assert.Equal(Today, stored.EndDate);
        Assert.True(stored.PinStartToToday);
    }

    [Fact]
    public void SavingAnOpenPinnedJob_StillMovesItToToday()
    {
        var stored = EditAndSave(new Job
        {
            Name = "open", PinStartToToday = true, PinEndToToday = true,
            StartDate = Today.AddDays(-30), EndDate = Today.AddDays(-10)
        });

        Assert.Equal(Today, stored.StartDate);
        Assert.Equal(Today, stored.EndDate);
    }

    // ---- construction steps --------------------------------------------------------------

    private static Job Floor(int? manufacturing = null, int? finishing = null, int? assembly = null) => new()
    {
        Name = "floor", Phase = JobPhase.Construction, StartDate = Today.AddDays(-30), EndDate = Today,
        ConstructionStartDate = Today.AddDays(-20),
        ManufacturingStartDate = manufacturing is { } m ? Today.AddDays(m) : null,
        FinishingStartDate = finishing is { } f ? Today.AddDays(f) : null,
        AssemblyStartDate = assembly is { } a ? Today.AddDays(a) : null
    };

    private static void ChooseStep(JobEditorPanel editor, ConstructionStep step) =>
        Field<ComboBox>(editor, "_stepComboBox").SelectValue(step);

    private static bool HasEdits(JobEditorPanel editor) =>
        (bool)typeof(JobEditorPanel).GetMethod("HasEdits", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor, null)!;

    [Theory]
    [InlineData(JobPhase.Construction, null, null)]
    [InlineData(JobPhase.Construction, -9, -3)]
    [InlineData(JobPhase.Delivery, -9, -3)]
    [InlineData(JobPhase.Delivery, null, null)]
    public void SavingWithoutEdits_KeepsTheStepDates(JobPhase phase, int? manufacturing, int? assembly)
    {
        var job = Floor(manufacturing, null, assembly);
        job.Phase = phase;
        job.Completed = phase == JobPhase.Delivery;
        job.DeliveryStartDate = job.Completed ? Today.AddDays(-1) : null;
        var before = job.Clone();

        var stored = EditAndSave(job, editor => Assert.False(HasEdits(editor)));

        before.Id = stored.Id;
        Assert.True(stored.HasSameValues(before));
    }

    [Fact]
    public void ChoosingAStep_StampsItAndCountsAsAnEdit()
    {
        var stored = EditAndSave(Floor(-9), editor =>
        {
            ChooseStep(editor, ConstructionStep.FinalAssembly);
            Assert.True(HasEdits(editor));
        });

        Assert.Equal(Today.AddDays(-9), stored.ManufacturingStartDate);
        Assert.Null(stored.FinishingStartDate);
        Assert.Equal(Today, stored.AssemblyStartDate);
    }

    [Fact]
    public void StepDatesCanBeSetAndCleared()
    {
        var stored = EditAndSave(Floor(-9, null, -2), editor =>
        {
            Field<DateTimePicker>(editor, "_finishingStartPicker").Value = Today.AddDays(-5); // also ticks it
            Field<DateTimePicker>(editor, "_assemblyStartPicker").Checked = false;
            Assert.True(HasEdits(editor));
        });

        Assert.Equal(Today.AddDays(-5), stored.FinishingStartDate);
        Assert.Null(stored.AssemblyStartDate);
        Assert.Equal(ConstructionStep.Finishing, JobPhases.GetStep(stored));
    }

    [Fact]
    public void EditingAStepDate_UpdatesTheStepDropdown() => EditAndSave(Floor(-9), editor =>
    {
        Field<DateTimePicker>(editor, "_finishingStartPicker").Value = Today.AddDays(-5);
        Assert.Equal(ConstructionStep.Finishing, Field<ComboBox>(editor, "_stepComboBox").GetSelectedValue<ConstructionStep>());
    });

    [Fact]
    public void GoingBackToDesignInTheEditor_ClearsTheStepDates()
    {
        var stored = EditAndSave(Floor(-9, -5, -2), editor =>
            Field<ComboBox>(editor, "_stageComboBox").SelectValue(JobStage.Design));

        Assert.Equal(JobPhase.Design, stored.Phase);
        Assert.Null(stored.ManufacturingStartDate);
        Assert.Null(stored.FinishingStartDate);
        Assert.Null(stored.AssemblyStartDate);
    }
}
