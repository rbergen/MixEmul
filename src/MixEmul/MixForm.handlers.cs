using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixGui.Events;
using MixGui.Settings;
using MixLib.Device;
using MixLib.Instruction;
using MixLib.Misc;
using MixLib.Modules;

namespace MixGui
{
	public partial class MixForm
	{
		private void ExitMenuItem_Click(object sender, EventArgs e)
			=> Close();

		private void RunItem_Click(object sender, EventArgs e)
		{
			if (this.execution.Busy)
				this.execution.Stop();
			else
				StartRun();
		}

		private void StartRun(bool prepareLoader = false)
		{
			this.execution.Run(prepareLoader);
			UpdateExecutionControls();
			UpdateStatusIndicator();
		}

		private void ShowPCButton_Click(object sender, EventArgs e)
			=> this.mainMemoryEditor.MakeAddressVisible(this.mix.ProgramCounter);

		private void TeletypeItem_Click(object sender, EventArgs e)
			=> SwitchTeletypeVisibility();

		private void DevicesControl_DeviceDoubleClick(object sender, DeviceEventArgs e)
		{
			if (e.Device is TeletypeDevice)
			{
				if (!this.teletype.Visible)
					this.teletype.Show();

				this.teletype.BringToFront();
				return;
			}

			this.deviceEditor.ShowDevice(e.Device);
			if (!this.deviceEditor.Visible)
				this.deviceEditor.Show();

			this.deviceEditor.BringToFront();
		}

		private void DeviceEditor_VisibleChanged(object sender, EventArgs e)
		{
			this.deviceEditorButton.Text = this.deviceEditor.Visible ? "Hide E&ditor" : "Show E&ditor";
			this.deviceEditorToolStripMenuItem.Text = this.deviceEditor.Visible ? "Hide &Device Editor" : "Show &Device Editor";
		}

		private void AboutMenuItem_Click(object sender, EventArgs e)
		{
			this.aboutForm ??= new AboutForm();

			var teletypeWasOnTop = DisableTeletypeOnTop();

			this.aboutForm.ShowDialog(this);

			this.teletype.TopMost |= teletypeWasOnTop;
		}

		private void DetachItem_Click(object sender, EventArgs e)
		{
			this.mix.RunDetached = !this.mix.RunDetached;
			this.detachToolStripButton.Text = this.mix.RunDetached ? "Attac&h" : "Detac&h";
			this.detachToolStripMenuItem.Text = this.mix.RunDetached ? "&Attach" : "&Detach";
		}

		private void ListViews_addressSelected(object sender, AddressSelectedEventArgs args)
		{
			if (sender == this.logListView)
				this.memoryTabControl.SelectedIndex = this.mix.FloatingPointModule is { } module && this.logListView.SelectedModule == module.ModuleName
					? FloatingPointMemoryEditorIndex
					: MainMemoryEditorIndex;

			ActiveMemoryEditor.MakeAddressVisible(args.SelectedAddress);
		}

		private void MemoryEditor_addressSelected(object sender, AddressSelectedEventArgs args)
			=> this.programCounterView.SelectAddress((MemoryEditor)sender, args.SelectedAddress);

		private void Mix_InputRequired(object sender, EventArgs e)
		{
			if (InvokeRequired)
			{
				Invoke(new EventHandler(Mix_InputRequired));
				return;
			}

			if (this.shutdownStarted)
				return;

			this.execution.Stop();
			this.teletype.StatusText = "Teletype input required";

			if (!this.teletype.Visible)
				SwitchTeletypeVisibility();

			this.teletype.Activate();
		}

		private void Mix_LogLineAdded(object sender, EventArgs e)
		{
			if (InvokeRequired)
			{
				Invoke(new EventHandler(Mix_LogLineAdded));
				return;
			}

			LogLine line;
			while ((line = this.mix.GetLogLine()) != null)
				this.logListView.AddLogLine(line);
		}

		private void Mix_StepPerformed(object sender, EventArgs e)
		{
			if (InvokeRequired)
			{
				Invoke(new EventHandler(Mix_StepPerformed));
				return;
			}

			if (this.shutdownStarted)
				return;

			this.execution.StepPerformed(RefreshMachineView);
			if (!this.execution.Busy)
				UpdateExecutionControls();
		}

		private void OpenProgramMenuItem_Click(object sender, EventArgs e)
		{
			var teletypeWasOnTop = DisableTeletypeOnTop();

			this.openProgramFileDialog ??= new OpenFileDialog
			{
				AddExtension = false,
				Filter = "MIXAL program (*.mixal)|*.mixal|All files (*.*)|*.*",
				Title = "Select program to open"
			};

			if (this.openProgramFileDialog.ShowDialog(this) == DialogResult.OK)
			{
				this.logListView.AddLogLine(new LogLine("Assembler", Severity.Info, "Parsing source", "File: " + this.openProgramFileDialog.FileName));
				try
				{
					LoadProgram(this.openProgramFileDialog.FileName);
				}
				catch (Exception ex)
				{
					MessageBox.Show(this, "Unable to open program file: " + ex.Message, "Error opening file", MessageBoxButtons.OK, MessageBoxIcon.Hand);
				}
			}

			this.teletype.TopMost |= teletypeWasOnTop;
		}

		private void InstructionSettings_Click(object sender, EventArgs e)
		{
			using var dialog = CreateInstructionSettingsForm();
			dialog.ShowDialog(this);
		}

		private void PreferencesMenuItem_Click(object sender, EventArgs e)
		{
			var pending = this.configuration.CopyForEditing();
			using var dialog = new PreferencesForm(pending, this.mix.Devices, this.defaultDirectory)
			{
				BeforeSave = this.deviceEditor.SavePendingChanges
			};
			var teletypeWasOnTop = DisableTeletypeOnTop();
			try
			{
				if (dialog.ShowDialog(this) != DialogResult.OK)
					return;

				this.configuration = pending;
				RuntimeSettings.UpdatePreferences(pending, this.mix.Devices);
				this.deviceEditor.UpdateSettings();
				UpdateLayout();
			}
			finally
			{
				this.teletype.TopMost |= teletypeWasOnTop;
			}
		}

		private bool CanReloadExtensions => !ReadOnly && !this.execution.Busy &&
			this.mix.FloatingPointModule != null && this.mix.Mode != ModuleBase.RunMode.Module;

		internal InstructionSettingsForm CreateInstructionSettingsForm()
			=> new(this.instructionSettings, this.configuration, CanReloadExtensions ? ReloadExtensions : null, this.severityImageList) { Icon = Icon };

		private bool ReloadExtensions(IWin32Window owner)
		{
			if (!CanReloadExtensions)
				return false;

			var previous = this.mix.Memory.Instructions;
			if (!this.instructionSettings.Reload(this.mix, this.logListView.AddLogLine, this.configuration.DiscoverInstructionComments,
				() => MessageBox.Show(owner, "The instruction set has changed. Reset the machine and clear the main program? You will need to reassemble it.",
					"Reload instruction module", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes))
				return false;

			if (this.mix.Memory.Instructions != previous)
				RefreshAfterReset();

			RefreshModuleEditor();
			RefreshMachineView();
			return true;
		}

		private void ResetItem_Click(object sender, EventArgs e)
		{
			this.mix.Reset();
			if (this.mix.FloatingPointModule is { } module)
			{
				module.ClearProgram();
				this.instructionSettings.Reload(this.mix, this.logListView.AddLogLine, this.configuration.DiscoverInstructionComments, () => true);
			}

			RefreshAfterReset();
			RefreshModuleEditor();
			RefreshMachineView();
		}

		private void RefreshAfterReset()
		{
			this.programLoader = new ProgramLoader(this.logListView.AddLogLine, this.mix.Memory.Instructions);
			SetMainSymbols([]);
			this.mainMemoryEditor.ClearBreakpoints();
			this.mainMemoryEditor.ClearHistory();
			LoadControlProgram();
		}

		private void RefreshModuleEditor()
		{
			if (this.floatingPointMemoryEditor == null)
				return;
			this.floatingPointMemoryEditor.ClearBreakpoints();
			this.floatingPointMemoryEditor.ClearHistory();
			this.floatingPointMemoryEditor.Symbols = this.mix.FloatingPointModule.Symbols;
			RefreshSymbols();
		}

		private void ResetTicksButton_Click(object sender, EventArgs e)
		{
			this.mix.ResetTickCounter();
			this.ticksToolStripTextBox.Text = this.mix.TickCounter.ToString();
		}

		private void StepItem_Click(object sender, EventArgs e)
		{
			this.execution.Step();
			UpdateExecutionControls();
		}

		private void Teletype_VisibleChanged(object sender, EventArgs e)
		{
			this.teletypeToolStripButton.Text = this.teletype.Visible ? "Hide &Teletype" : "Show &Teletype";
			this.teletypeToolStripMenuItem.Text = this.teletype.Visible ? "&Hide Teletype" : "&Show Teletype";
		}

		private void TickItem_Click(object sender, EventArgs e)
		{
			this.execution.Tick();
			RefreshMachineView();
		}

		private bool shutdownStarted;
		private bool shutdownCompleted;

		private async void This_FormClosing(object sender, FormClosingEventArgs e)
		{
			if (this.shutdownCompleted || e.Cancel)
				return;

			e.Cancel = true;
			if (this.shutdownStarted)
				return;

			if (!this.deviceEditor.SavePendingChanges())
				return;

			this.shutdownStarted = true;
			this.deviceEditor.Enabled = false;
			Enabled = false;
			this.configuration.MainWindowState = WindowState;
			this.configuration.DeviceEditorWindowLocation = this.deviceEditor.Location;
			this.configuration.DeviceEditorWindowSize = this.deviceEditor.Size;
			this.configuration.DeviceEditorVisible = this.deviceEditor.Visible;
			this.configuration.TeletypeOnTop = this.teletype.TopMost;
			this.configuration.TeletypeWindowLocation = this.teletype.Location;
			this.configuration.TeletypeWindowSize = this.teletype.Size;
			this.configuration.TeletypeVisible = this.teletype.Visible;
			this.configuration.TeletypeEchoInput = this.teletype.EchoInput;

			try
			{
				this.configuration.SaveOnExit(this.defaultDirectory);
			}
			catch (Exception error)
			{
				MessageBox.Show(this, error.Message, "Unable to save settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			}

			// Keep the UI thread available to service outstanding synchronous device callbacks.
			await Task.Yield();
			await Task.Run(this.mix.Dispose);
			this.shutdownCompleted = true;
			Close();
		}

		private void This_LocationChanged(object sender, EventArgs e)
		{
			if (WindowState == FormWindowState.Normal)
				this.configuration.MainWindowLocation = Location;
		}

		private void This_SizeChanged(object sender, EventArgs e)
		{
			if (WindowState == FormWindowState.Normal)
				this.configuration.MainWindowSize = Size;
		}

		private void This_ResizeBegin(object sender, EventArgs e)
		{
			foreach (MemoryEditor editor in MemoryEditors)
				editor.ResizeInProgress = true;
		}

		private void This_ResizeEnd(object sender, EventArgs e)
		{
			foreach (MemoryEditor editor in MemoryEditors)
				editor.ResizeInProgress = false;
		}

		private void ClearBreakpointsItem_Click(object sender, EventArgs e)
		{
			foreach (MemoryEditor editor in MemoryEditors)
				editor.ClearBreakpoints();
		}

		private void DeviceEditorItem_Click(object sender, EventArgs e)
		{
			if (this.deviceEditor.Visible)
				this.deviceEditor.Hide();

			else
				this.deviceEditor.Show();
		}

		private void GoItem_Click(object sender, EventArgs e)
			=> StartRun(prepareLoader: true);

		private void MemoryTabControl_Selecting(object sender, TabControlCancelEventArgs e)
		{
			if (e.TabPageIndex != FloatingPointMemoryEditorIndex)
				return;

			if (this.floatingPointMemoryEditor != null)
				return;

			this.floatingPointMemoryEditor = new MemoryEditor(this.mix.FloatingPointModule.FullMemory);

			this.floatingPointMemoryTab.SuspendLayout();
			this.floatingPointMemoryTab.Controls.Add(this.floatingPointMemoryEditor);

			this.floatingPointMemoryEditor.ToolTip = this.toolTip;
			this.floatingPointMemoryEditor.Anchor = this.mainMemoryEditor.Anchor;
			this.floatingPointMemoryEditor.MarkedAddress = this.mix.FloatingPointModule.ProgramCounter;
			this.floatingPointMemoryEditor.FirstVisibleAddress = this.floatingPointMemoryEditor.MarkedAddress;
			this.floatingPointMemoryEditor.IndexedAddressCalculatorCallback = (address, index) =>
				InstructionHelpers.GetValidIndexedAddress(this.mix.FloatingPointModule, address, index, false);
			this.floatingPointMemoryEditor.Location = this.mainMemoryEditor.Location;
			this.floatingPointMemoryEditor.Size = this.floatingPointMemoryTab.Size;
			this.floatingPointMemoryEditor.Name = "mFloatingPointMemoryEditor";
			this.floatingPointMemoryEditor.ReadOnly = this.readOnly;
			this.floatingPointMemoryEditor.ResizeInProgress = this.mainMemoryEditor.ResizeInProgress;
			this.floatingPointMemoryEditor.Symbols = this.mix.FloatingPointModule.Symbols;
			this.floatingPointMemoryEditor.TabIndex = 0;
			this.floatingPointMemoryEditor.AddressSelected += MemoryEditor_addressSelected;

			this.floatingPointMemoryTab.ResumeLayout(true);

			this.mix.FloatingPointModule.BreakpointManager = this.floatingPointMemoryEditor;
		}

		private void MemoryTabControl_SelectedIndexChanged(object sender, EventArgs e)
			=> RefreshSymbols();

		private void FindMenuItem_Click(object sender, EventArgs e)
		{
			this.searchDialog ??= new SearchDialog();

			if (this.searchDialog.ShowDialog(this) == DialogResult.OK)
			{
				this.searchOptions = this.searchDialog.SearchParameters;

				FindNext();
			}
		}

		private void FindNextMenuItem_Click(object sender, EventArgs e)
		{
			if (this.searchOptions == null)
			{
				FindMenuItem_Click(sender, e);
				return;
			}

			FindNext();
		}

		private void ProfilingEnabledMenuItem_CheckedChanged(object sender, EventArgs e)
		{
			this.configuration.ProfilingEnabled = this.profilingEnabledMenuItem.Checked;
			UpdateProfilingControls();
			UpdateMemoryDisplay();
		}

		private void ProfilingShowTickCountsMenuItem_CheckedChanged(object sender, EventArgs e)
		{
			this.configuration.ShowProfilingInfo = this.profilingShowTickCountsMenuItem.Checked
				? GuiSettings.ProfilingInfoType.Tick
				: GuiSettings.ProfilingInfoType.Execution;
			UpdateMemoryDisplay();
		}

		private void ShowSourceInlineMenuItem_CheckedChanged(object sender, EventArgs e)
		{
			this.configuration.ShowSourceInline = this.showSourceInlineMenuItem.Checked;
			UpdateMemoryDisplay();
		}

		private void UpdateMemoryDisplay()
		{
			RuntimeSettings.ApplyDisplayOptions(this.configuration);
			foreach (MemoryEditor editor in MemoryEditors)
				editor.UpdateLayout();
		}

		private void ProfilingResetCountsMenuItem_Click(object sender, EventArgs e)
		{
			this.mix.ResetProfilingCounts();
			foreach (MemoryEditor editor in MemoryEditors)
				editor.Update();
		}
	}
}
