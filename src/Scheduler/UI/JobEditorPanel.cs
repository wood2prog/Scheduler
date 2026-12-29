using Scheduler.Application;
using Scheduler.Domain;

namespace Scheduler.UI;

/// <summary>
/// The add/edit form for one job: name, dates, phase and pins, with Save/Cancel/Delete. It saves
/// through <see cref="JobService"/> itself and raises <see cref="JobsChanged"/> so the owner can
/// refresh whatever shows the jobs.
/// </summary>
internal sealed class JobEditorPanel : TableLayoutPanel
{
    private readonly JobService _jobService;

    private readonly TextBox _nameTextBox;
    private readonly MonthCalendar _startCalendar;
    private readonly MonthCalendar _endCalendar;
    private readonly CheckBox _pinStartCheckBox;
    private readonly CheckBox _pinEndCheckBox;
    private readonly CheckBox _completedCheckBox;
    private readonly Button _saveButton;
    private readonly Button _cancelButton;
    private readonly Button _deleteButton;
    private readonly ComboBox _stageComboBox;
    private readonly Control _endCalendarContainer;
    private readonly TableLayoutPanel _phaseDatesPanel;
    private readonly DateTimePicker _constructionStartPicker;
    private readonly DateTimePicker _deliveryStartPicker;
    private readonly DateTimePicker _finishedPicker;
    private readonly DateTimePicker _deliveryTargetPicker;
    private readonly TableLayoutPanel _stepsPanel;
    private readonly Label _stepLabel;
    private readonly ComboBox _stepComboBox;
    private readonly DateTimePicker _manufacturingStartPicker;
    private readonly DateTimePicker _finishingStartPicker;
    private readonly DateTimePicker _assemblyStartPicker;

    // The job being edited (null when adding). All form fields work on _draft, a copy, so that
    // changing the phase can restamp dates and the form simply reloads from it. Saving stores the
    // draft, updating the job being edited or adding a new one.
    private Job? _editingJob;
    private Job _draft = new();
    private bool _loading;

    // What the form held right after loading a job, to tell whether the user has edited it since.
    private Job _unedited = new();
    private string _uneditedName = "";

    /// <summary>Raised after a job was added, updated or deleted.</summary>
    public event Action? JobsChanged;

    public JobEditorPanel(JobService jobService)
    {
        _jobService = jobService;

        Dock = DockStyle.Top;
        AutoSize = true;
        ColumnCount = 1;
        RowCount = 2;

        _nameTextBox = new TextBox { Width = 150, PlaceholderText = "Job name" };
        _startCalendar = new MonthCalendar { MaxSelectionCount = 1 };
        _endCalendar = new MonthCalendar { MaxSelectionCount = 1 };
        _pinStartCheckBox = new CheckBox { Text = "Pin start to today", AutoSize = true };
        _pinStartCheckBox.CheckedChanged += (_, _) => UpdateDateControls();
        _pinEndCheckBox = new CheckBox { Text = "Pin end to today", AutoSize = true };
        _pinEndCheckBox.CheckedChanged += (_, _) => UpdateDateControls();
        _completedCheckBox = new CheckBox { Text = "Completed", AutoSize = true };
        _completedCheckBox.CheckedChanged += (_, _) => UpdateDateControls();

        _stageComboBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 140,
            Margin = new Padding(3, 0, 3, 8)
        };
        _stageComboBox.SetOptions(
            new ComboOption<JobStage>("No phases", JobStage.NoPhases),
            new ComboOption<JobStage>("Prospect", JobStage.Prospect),
            new ComboOption<JobStage>("Design", JobStage.Design),
            new ComboOption<JobStage>("Construction", JobStage.Construction),
            new ComboOption<JobStage>("Delivery", JobStage.Delivery),
            new ComboOption<JobStage>("Finished", JobStage.Finished));
        _stageComboBox.SelectedIndexChanged += StageComboBox_SelectedIndexChanged;

        _constructionStartPicker = CreateDatePicker();
        _deliveryStartPicker = CreateDatePicker();
        _finishedPicker = CreateDatePicker();
        _deliveryTargetPicker = CreateDatePicker();
        _deliveryTargetPicker.ShowCheckBox = true;

        // Stands in for the End calendar while a job uses phases.
        _phaseDatesPanel = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Margin = new Padding(0, 0, 15, 0),
            Visible = false
        };
        var phaseDatesTitle = new Label { Text = "Phase dates", AutoSize = true, Margin = new Padding(3, 0, 3, 3) };
        _phaseDatesPanel.Controls.Add(phaseDatesTitle, 0, 0);
        _phaseDatesPanel.SetColumnSpan(phaseDatesTitle, 2);
        AddRow(_phaseDatesPanel, 1, new Label { Text = "Construction starts" }, _constructionStartPicker);
        AddRow(_phaseDatesPanel, 2, new Label { Text = "Delivery starts" }, _deliveryStartPicker);
        AddRow(_phaseDatesPanel, 3, new Label { Text = "Finished on" }, _finishedPicker);
        AddRow(_phaseDatesPanel, 4, new Label { Text = "Delivery target" }, _deliveryTargetPicker);

        _stepLabel = new Label { Text = "Step" };
        _stepComboBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 110,
            Margin = new Padding(3, 3, 3, 6)
        };
        _stepComboBox.SetOptions(Enum.GetValues<ConstructionStep>()
            .Select(step => new ComboOption<ConstructionStep>(StepNames.Of(step), step)).ToArray());
        _stepComboBox.SelectedIndexChanged += StepComboBox_SelectedIndexChanged;
        _manufacturingStartPicker = CreateStepDatePicker();
        _finishingStartPicker = CreateStepDatePicker();
        _assemblyStartPicker = CreateStepDatePicker();

        // Shown from Construction on. An unticked date means the step was skipped or not reached.
        _stepsPanel = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Margin = new Padding(15, 0, 0, 0),
            Visible = false
        };
        var stepsTitle = new Label { Text = "Construction steps", AutoSize = true, Margin = new Padding(3, 0, 3, 3) };
        _stepsPanel.Controls.Add(stepsTitle, 0, 0);
        _stepsPanel.SetColumnSpan(stepsTitle, 2);
        AddRow(_stepsPanel, 1, _stepLabel, _stepComboBox);
        AddRow(_stepsPanel, 2, new Label { Text = "Manufacturing starts" }, _manufacturingStartPicker);
        AddRow(_stepsPanel, 3, new Label { Text = "Finishing starts" }, _finishingStartPicker);
        AddRow(_stepsPanel, 4, new Label { Text = "Final assembly starts" }, _assemblyStartPicker);

        _saveButton = new Button { Text = "Add Job", AutoSize = true };
        _saveButton.Click += SaveButton_Click;

        _cancelButton = new Button { Text = "Cancel", AutoSize = true, Enabled = false };
        _cancelButton.Click += (_, _) => EndEdit();

        _deleteButton = new Button { Text = "Delete Job", AutoSize = true, Enabled = false };
        _deleteButton.Click += DeleteButton_Click;

        var namePanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new Padding(8)
        };
        namePanel.Controls.Add(new Label { Text = "Name:", AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        namePanel.Controls.Add(_nameTextBox);
        namePanel.Controls.Add(_saveButton);
        namePanel.Controls.Add(_cancelButton);
        namePanel.Controls.Add(_deleteButton);

        var datePanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new Padding(8, 0, 8, 8)
        };
        datePanel.Controls.Add(BuildLabeledCalendar("Start", _startCalendar));
        _endCalendarContainer = BuildLabeledCalendar("End", _endCalendar);
        datePanel.Controls.Add(_endCalendarContainer);
        datePanel.Controls.Add(_phaseDatesPanel);
        var optionsPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            Margin = new Padding(0)
        };
        optionsPanel.Controls.Add(new Label { Text = "Phase", AutoSize = true, Margin = new Padding(3, 0, 3, 3) });
        optionsPanel.Controls.Add(_stageComboBox);
        optionsPanel.Controls.Add(_pinStartCheckBox);
        optionsPanel.Controls.Add(_pinEndCheckBox);
        optionsPanel.Controls.Add(_completedCheckBox);
        datePanel.Controls.Add(optionsPanel);
        datePanel.Controls.Add(_stepsPanel);

        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(namePanel, 0, 0);
        Controls.Add(datePanel, 0, 1);

        ResetDraft();
    }

    /// <summary>Id of the job open in the editor, or null when adding a new one.</summary>
    public int? EditingJobId => _editingJob?.Id;

    /// <summary>Loads a copy of the job into the form for editing.</summary>
    public void BeginEdit(Job job)
    {
        _editingJob = job;
        _draft = job.Clone();
        LoadDraftIntoControls();
        _unedited = _draft.Clone();
        ReadControlsInto(_unedited);
        _uneditedName = _nameTextBox.Text;
        _saveButton.Text = "Save";
        _cancelButton.Enabled = true;
        _deleteButton.Enabled = true;
    }

    // The name is also compared as typed, since reading it trims a space the user may be about to
    // type past.
    private bool HasEdits()
    {
        var current = _draft.Clone();
        ReadControlsInto(current);
        return !current.HasSameValues(_unedited) || _nameTextBox.Text != _uneditedName;
    }

    /// <summary>
    /// Call after the jobs were reloaded: if the open job was changed or deleted outside the app,
    /// shows that, unless the user has edits in progress (or is adding a job). Those are left
    /// alone, and saving them reports the conflict.
    /// </summary>
    public void ShowOutsideChanges()
    {
        if (_editingJob is not { Stored: { } stored } || HasEdits())
        {
            return;
        }

        if (_jobService.GetLoadedJob(_editingJob.Id) is not { } job)
        {
            EndEdit();
        }
        else if (!job.Stored!.HasSameValues(stored))
        {
            BeginEdit(job);
        }
    }

    // Leaves the user's version for the stored one.
    private void LoadNewerVersion(int id)
    {
        EndEdit();
        JobsChanged?.Invoke();
        if (_jobService.GetLoadedJob(id) is { } job)
        {
            BeginEdit(job);
        }
    }

    private void EndEdit()
    {
        _editingJob = null;
        ResetDraft();
        _saveButton.Text = "Add Job";
        _cancelButton.Enabled = false;
        _deleteButton.Enabled = false;
    }

    private static Control BuildLabeledCalendar(string label, MonthCalendar calendar)
    {
        var container = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            Margin = new Padding(0, 0, 15, 0)
        };
        container.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 0, 3, 3) });
        container.Controls.Add(calendar);
        return container;
    }

    private static DateTimePicker CreateDatePicker() =>
        new() { Format = DateTimePickerFormat.Short, Width = 110, Margin = new Padding(3, 3, 3, 6) };

    private DateTimePicker CreateStepDatePicker()
    {
        var picker = CreateDatePicker();
        picker.ShowCheckBox = true;
        picker.ValueChanged += StepDatePicker_ValueChanged;
        return picker;
    }

    private static void AddRow(TableLayoutPanel panel, int row, Label label, Control control)
    {
        label.AutoSize = true;
        label.Margin = new Padding(3, 7, 3, 3);
        panel.Controls.Add(label, 0, row);
        panel.Controls.Add(control, 1, row);
    }

    private void SaveButton_Click(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_nameTextBox.Text))
        {
            MessageBox.Show(FindForm(), "Enter a job name.", "Scheduler", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        ReadControlsInto(_draft);

        // Phased jobs get no ordering checks: their dates can be edited freely.
        if (_draft.Phase is null && _draft.EndDate.Date < _draft.StartDate.Date)
        {
            MessageBox.Show(FindForm(), "End date must be on or after the start date.", "Scheduler", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (_editingJob is null)
        {
            _jobService.AddJob(_draft);
        }
        else if (!TrySaveEdits())
        {
            return;
        }

        EndEdit();
        JobsChanged?.Invoke();
    }

    // False when the user chose to go on editing, or to load the newer version instead (done here).
    private bool TrySaveEdits()
    {
        switch (ConflictDialog.Run(FindForm()!, _draft, () => _jobService.UpdateJob(_draft),
            "Saving yours replaces that change.", "Save mine anyway"))
        {
            case ConflictDialog.Outcome.Done:
                return true;
            case ConflictDialog.Outcome.LoadNewer:
                LoadNewerVersion(_draft.Id);
                return false;
            case ConflictDialog.Outcome.Cancelled:
                return false;
        }

        var addButton = new TaskDialogButton("Add it back");
        var discardButton = new TaskDialogButton("Discard my changes");
        var choice = ConflictDialog.Ask(FindForm()!, $"\"{_draft.Name}\" is no longer in the schedule",
            "The job was deleted outside this window. You can add your version back as a new job.",
            addButton, discardButton, TaskDialogButton.Cancel);
        if (choice == addButton)
        {
            _jobService.AddJob(_draft);
        }

        return choice != TaskDialogButton.Cancel;
    }

    private void DeleteButton_Click(object? sender, EventArgs e)
    {
        if (_editingJob is not { } job)
        {
            return;
        }

        var confirm = MessageBox.Show(FindForm(), $"Delete job \"{job.Name}\"?", "Scheduler",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        switch (ConflictDialog.Run(FindForm()!, job, () => _jobService.DeleteJob(job),
            "Deleting removes the newer version too.", "Delete it anyway"))
        {
            case ConflictDialog.Outcome.LoadNewer:
                LoadNewerVersion(job.Id);
                return;
            case ConflictDialog.Outcome.Cancelled:
                return;
        }

        // Deleted, or already gone.
        EndEdit();
        JobsChanged?.Invoke();
    }

    // New jobs start as Prospects: placeholders that only become scheduled work later.
    private void ResetDraft()
    {
        var today = DateTime.Today;
        _draft = new Job { Phase = JobPhase.Prospect, StartDate = today, EndDate = today };
        LoadDraftIntoControls();
    }

    private void StageComboBox_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_loading)
        {
            return;
        }

        ReadControlsInto(_draft);
        _jobService.ChangeStage(_draft, _stageComboBox.GetSelectedValue<JobStage>());
        LoadDraftIntoControls();
    }

    private void StepComboBox_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_loading)
        {
            return;
        }

        ReadControlsInto(_draft);
        _jobService.ChangeStep(_draft, _stepComboBox.GetSelectedValue<ConstructionStep>());
        LoadDraftIntoControls();
    }

    // The step follows from the dates, so the dropdown is kept in step with them.
    private void StepDatePicker_ValueChanged(object? sender, EventArgs e)
    {
        if (_loading)
        {
            return;
        }

        var current = _draft.Clone();
        ReadControlsInto(current);
        _loading = true;
        _stepComboBox.SelectValue(JobPhases.GetStep(current));
        _loading = false;
    }

    private void LoadDraftIntoControls()
    {
        _loading = true;
        var today = DateTime.Today;

        _nameTextBox.Text = _draft.Name;
        _startCalendar.SetDate(_draft.StartDate);
        _endCalendar.SetDate(_draft.EndDate);
        _pinStartCheckBox.Checked = _draft.PinStartToToday;
        _pinEndCheckBox.Checked = _draft.PinEndToToday;
        _completedCheckBox.Checked = _draft.Completed;
        _stageComboBox.SelectValue(JobPhases.GetStage(_draft));

        _constructionStartPicker.Value = (_draft.ConstructionStartDate ?? today).Date;
        _deliveryStartPicker.Value = (_draft.DeliveryStartDate ?? today).Date;
        _finishedPicker.Value = (_draft.Phase is not null && _draft.Completed ? _draft.EndDate : today).Date;
        LoadOptionalDate(_deliveryTargetPicker, _draft.DeliveryTargetDate);

        _stepComboBox.SelectValue(JobPhases.GetStep(_draft));
        LoadOptionalDate(_manufacturingStartPicker, _draft.ManufacturingStartDate);
        LoadOptionalDate(_finishingStartPicker, _draft.FinishingStartDate);
        LoadOptionalDate(_assemblyStartPicker, _draft.AssemblyStartDate);

        _loading = false;
        UpdateDateControls();
    }

    private static void LoadOptionalDate(DateTimePicker picker, DateTime? date)
    {
        picker.Value = (date ?? DateTime.Today).Date;
        picker.Checked = date is not null;
    }

    private static DateTime? ReadOptionalDate(DateTimePicker picker) => picker.Checked ? picker.Value.Date : null;

    // Copies what the user has entered into the draft (or a copy of it). Phase and Completed of a phased job are only
    // changed through the Phase dropdown, never read from here.
    private void ReadControlsInto(Job draft)
    {
        draft.Name = _nameTextBox.Text.Trim();
        draft.PinStartToToday = _pinStartCheckBox.Checked;
        draft.PinEndToToday = _pinEndCheckBox.Checked;

        if (draft.Phase is null)
        {
            draft.StartDate = _startCalendar.SelectionStart.Date;
            draft.EndDate = _endCalendar.SelectionStart.Date;
            draft.Completed = _completedCheckBox.Checked;
            return;
        }

        var fields = StageFields.For(JobPhases.GetStage(draft), draft.Completed);
        if (fields.HasStartDate)
        {
            draft.StartDate = _startCalendar.SelectionStart.Date;
        }

        if (fields.HasConstructionStart)
        {
            draft.ConstructionStartDate = _constructionStartPicker.Value.Date;
        }

        if (fields.HasStepDates)
        {
            draft.ManufacturingStartDate = ReadOptionalDate(_manufacturingStartPicker);
            draft.FinishingStartDate = ReadOptionalDate(_finishingStartPicker);
            draft.AssemblyStartDate = ReadOptionalDate(_assemblyStartPicker);
        }

        if (fields.HasDeliveryStart)
        {
            draft.DeliveryStartDate = _deliveryStartPicker.Value.Date;
        }

        if (fields.HasFinishedDate)
        {
            draft.EndDate = _finishedPicker.Value.Date;
        }

        draft.DeliveryTargetDate = ReadOptionalDate(_deliveryTargetPicker);
    }

    // A pinned date follows today, so its calendar is snapped to today and locked. Once an
    // unphased job is completed the pins stop applying: the dates it has at that point are kept,
    // and the pin checkboxes are disabled (their state is preserved in case the job is reopened).
    // Phased jobs have no end pin (they run to today by themselves) and their start can only be
    // pinned while still in Prospect or Design; the phase date pickers enable as phases are reached.
    private void UpdateDateControls()
    {
        // While a job is being loaded the controls are a mix of two jobs, and a pin could move the
        // start of a completed job to today. It runs again once everything is loaded.
        if (_loading)
        {
            return;
        }

        var fields = StageFields.For(_stageComboBox.GetSelectedValue<JobStage>(), _completedCheckBox.Checked);

        _completedCheckBox.Visible = !fields.UsesPhases;
        _pinEndCheckBox.Visible = !fields.UsesPhases;
        _endCalendarContainer.Visible = !fields.UsesPhases;
        _phaseDatesPanel.Visible = fields.UsesPhases;
        _stepsPanel.Visible = fields.HasStepDates;
        _stepLabel.Visible = fields.HasStep;
        _stepComboBox.Visible = fields.HasStep;

        _pinStartCheckBox.Enabled = fields.CanPinStart;
        _pinEndCheckBox.Enabled = fields.CanPinEnd;

        var pinStart = _pinStartCheckBox.Checked && _pinStartCheckBox.Enabled;
        var pinEnd = _pinEndCheckBox.Checked && _pinEndCheckBox.Enabled;
        var today = DateTime.Today;

        if (pinStart)
        {
            _startCalendar.SetDate(today);
        }

        if (pinEnd)
        {
            _endCalendar.SetDate(today);
        }

        // A Prospect has no start yet; it is set when the job moves into Design.
        _startCalendar.Enabled = !pinStart && fields.HasStartDate;
        _endCalendar.Enabled = !pinEnd;

        _constructionStartPicker.Enabled = fields.HasConstructionStart;
        _deliveryStartPicker.Enabled = fields.HasDeliveryStart;
        _finishedPicker.Enabled = fields.HasFinishedDate;
    }
}
