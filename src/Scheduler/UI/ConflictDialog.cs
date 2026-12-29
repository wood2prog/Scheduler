using Scheduler.Application;
using Scheduler.Domain;

namespace Scheduler.UI;

/// <summary>Saves or deletes a job, asking the user what to do when it was changed outside this window meanwhile.</summary>
internal static class ConflictDialog
{
    public enum Outcome
    {
        /// <summary>The write went through (perhaps over a newer version, if the user chose that).</summary>
        Done,

        /// <summary>Nothing was written; the user wants the newer stored version instead.</summary>
        LoadNewer,

        /// <summary>Nothing was written; the user wants to go back.</summary>
        Cancelled,

        /// <summary>Nothing was written; the job is no longer stored. The user has not been told.</summary>
        Missing
    }

    /// <param name="write">The save or delete. Run again, against the newer version, if the user insists.</param>
    /// <param name="consequence">What insisting does, e.g. "Saving yours replaces that change."</param>
    public static Outcome Run(IWin32Window owner, Job job, Func<SaveResult> write, string consequence, string insist)
    {
        while (true)
        {
            var result = write();
            if (result.Status != SaveStatus.Conflict)
            {
                return result.Status == SaveStatus.Saved ? Outcome.Done : Outcome.Missing;
            }

            var insistButton = new TaskDialogButton(insist);
            var loadButton = new TaskDialogButton("Load the newer version");
            var choice = Ask(owner, $"\"{result.Current!.Name}\" was changed outside this window",
                "The schedule has a newer version of this job than the one you are looking at. " + consequence,
                loadButton, insistButton, TaskDialogButton.Cancel);
            if (choice != insistButton)
            {
                return choice == loadButton ? Outcome.LoadNewer : Outcome.Cancelled;
            }

            job.Stored = result.Current;
        }
    }

    /// <summary>Shows a warning. Enter does the harmless thing: Cancel, if there is one.</summary>
    public static TaskDialogButton Ask(IWin32Window owner, string heading, string text, params TaskDialogButton[] buttons)
    {
        var page = new TaskDialogPage
        {
            Caption = "Scheduler",
            Heading = heading,
            Text = text,
            Icon = TaskDialogIcon.Warning,
            DefaultButton = buttons.Contains(TaskDialogButton.Cancel) ? TaskDialogButton.Cancel : buttons[0],
            AllowCancel = buttons.Contains(TaskDialogButton.Cancel)
        };
        foreach (var button in buttons)
        {
            page.Buttons.Add(button);
        }

        return TaskDialog.ShowDialog(owner, page);
    }
}
