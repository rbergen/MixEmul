using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MixGui.Components;
using MixGui.Settings;
using MixLib;
using MixLib.Instruction;
using MixLib.Misc;
using MixLib.Modules;
using MixLib.Modules.Settings;
using MixLib.Type;

namespace MixGui
{
	public partial class MixForm : Form
	{
		private const int MainMemoryEditorIndex = 0;
		private const int ExtensionMemoryEditorIndex = 1;

		private AboutForm aboutForm;
		private Configuration configuration;
		private readonly string defaultDirectory;
		private readonly Mix mix;
		private readonly InstructionSettings instructionSettings;
		private ProgramLoader programLoader;
		private bool readOnly;
		private readonly ExecutionController execution;
		private readonly ProgramCounterView programCounterView;
		private SourceAndFindingsForm sourceAndFindingsForm;
		private readonly TeletypeForm teletype;
		private readonly LongValueTextBox pcBox;
		private MemoryEditor extensionMemoryEditor;
		private readonly DeviceEditorForm deviceEditor;
		private SearchDialog searchDialog;
		private SearchParameters searchOptions;

		public MixForm() : this(Configuration.ResolveDirectory(Environment.CurrentDirectory, AppContext.BaseDirectory)) { }

		internal MixForm(string defaultDirectory)
		{
			this.defaultDirectory = defaultDirectory;
			this.configuration = Configuration.Load(this.defaultDirectory);
			RuntimeSettings.Initialize(this.configuration, this.defaultDirectory);

			InitializeComponent();

			if (this.configuration.LoadError is string error)
				this.logListView.AddLogLine(new LogLine("Configuration", Severity.Warning, "Using default settings",
					$"Could not read config.json. Automatic saving is disabled until Preferences are saved. {error}"));

			this.instructionSettings = new InstructionSettings(this.defaultDirectory);
			this.mix = this.instructionSettings.StartMachine(this.logListView.AddLogLine, this.configuration.DiscoverInstructionComments);
			this.programLoader = new ProgramLoader(this.logListView.AddLogLine, this.mix.Memory.Instructions);
			RuntimeSettings.ApplyDevicePaths(this.configuration, this.mix.Devices);
			this.execution = new ExecutionController(this.mix, () => this.deviceEditor.SavePendingChanges());
			this.mix.StepPerformed += Mix_StepPerformed;
			this.mix.LogLineAdded += Mix_LogLineAdded;

			this.pcBox = new LongValueTextBox
			{
				BackColor = Color.White,
				BorderStyle = BorderStyle.FixedSingle,
				ForeColor = Color.Black,
				LongValue = this.mix.ProgramCounter,
				ClearZero = false
			};

			this.pcBox.Name = "mPCBox";
			this.pcBox.Size = new Size(40, 25);
			this.pcBox.TabIndex = 1;
			this.pcBox.Text = "0";
			this.controlToolStrip.Items.Insert(1, new LongValueToolStripTextBox(this.pcBox));

			this.registersEditor.Registers = this.mix.Registers;

			this.mainMemoryEditor.ToolTip = this.toolTip;
			this.mainMemoryEditor.Memory = this.mix.FullMemory;
			this.mainMemoryEditor.MarkedAddress = this.mix.ProgramCounter;
			this.mainMemoryEditor.IndexedAddressCalculatorCallback = CalculateIndexedAddress;

			this.profilingEnabledMenuItem.Checked = this.configuration.ProfilingEnabled;
			this.profilingShowTickCountsMenuItem.Checked = this.configuration.ShowProfilingInfo == GuiSettings.ProfilingInfoType.Tick;
			UpdateProfilingControls();

			this.showSourceInlineMenuItem.Checked = this.configuration.ShowSourceInline;

			var layoutStructure = new DevicesControl.LayoutStructure(DevicesControl.Orientations.Horizontal, 8, 4);
			layoutStructure[8] = DevicesControl.Breaks.Sequence;
			layoutStructure[16] = DevicesControl.Breaks.Section;
			layoutStructure[18] = DevicesControl.Breaks.Sequence;

			this.devicesControl.ToolTip = this.toolTip;
			this.devicesControl.Structure = layoutStructure;
			this.devicesControl.Devices = this.mix.Devices;
			this.devicesControl.DeviceDoubleClick += DevicesControl_DeviceDoubleClick;

			this.teletype = new TeletypeForm(this.mix.Devices.Teletype);
			this.teletype.VisibleChanged += Teletype_VisibleChanged;

			if (this.configuration.TeletypeWindowLocation != Point.Empty)
			{
				this.teletype.StartPosition = FormStartPosition.Manual;
				this.teletype.Location = this.configuration.TeletypeWindowLocation;
			}

			if (this.configuration.TeletypeWindowSize != Size.Empty)
				this.teletype.Size = this.configuration.TeletypeWindowSize;

			this.teletype.TopMost = this.configuration.TeletypeOnTop;
			this.teletype.EchoInput = this.configuration.TeletypeEchoInput;

			this.teletype.AddOutputText("*** MIX TELETYPE INITIALIZED ***");

			if (this.configuration.TeletypeVisible)
				this.teletype.Show();

			this.deviceEditor = new DeviceEditorForm(this.mix.Devices, this.logListView.AddLogLine);
			this.deviceEditor.VisibleChanged += DeviceEditor_VisibleChanged;
			this.deviceEditor.ObserveChanges(() =>
			{
				if (this.execution.Busy) return;
				this.mix.Trace.Seal();
				if (this.inspection != null) this.toolStripStatusLabel.Text = "Live device file changed";
			});

			if (this.configuration.DeviceEditorWindowLocation != Point.Empty)
			{
				this.deviceEditor.StartPosition = FormStartPosition.Manual;
				this.deviceEditor.Location = this.configuration.DeviceEditorWindowLocation;
			}

			if (this.configuration.DeviceEditorWindowSize != Size.Empty)
				this.deviceEditor.Size = this.configuration.DeviceEditorWindowSize;

			if (this.configuration.DeviceEditorVisible)
				this.deviceEditor.Show();

			this.mix.Devices.Teletype.InputRequired += Mix_InputRequired;
			this.mix.BreakpointManager = this.mainMemoryEditor;

			LoadControlProgram();
			if (this.mix.ExtensionModule == null)
			{
				this.memoryTabControl.TabPages.Remove(this.extensionMemoryTab);
				this.extensionMemoryTab.Dispose();
			}

			this.sourceAndFindingsForm = null;
			this.readOnly = false;

			SetMainSymbols([]);
			InitializeTrace();

			this.programCounterView = new ProgramCounterView(this.mix, this.mainMemoryEditor, this.pcBox, this.modeCycleButton);
			this.programCounterView.CallerRestored += RefreshMachineView;

			RefreshMachineView();

			if (this.configuration.MainWindowLocation != Point.Empty)
			{
				StartPosition = FormStartPosition.Manual;
				Location = this.configuration.MainWindowLocation;
			}
			else
				StartPosition = FormStartPosition.CenterScreen;

			if (this.configuration.MainWindowSize != Size.Empty)
				Size = this.configuration.MainWindowSize;

			WindowState = this.configuration.MainWindowState;
			SizeChanged += This_SizeChanged;
			LocationChanged += This_LocationChanged;
		}

		protected override void OnShown(EventArgs e)
		{
			// Explorer can keep a generic taskbar icon after a slow startup. Reassigning
			// the same icon alone is a no-op, so restore it after the window is visible.
			var applicationIcon = Icon;
			Icon = null;
			Icon = applicationIcon;
			base.OnShown(e);
		}

		private MemoryEditor ActiveMemoryEditor
			=> this.memoryTabControl.SelectedTab == this.extensionMemoryTab ? this.extensionMemoryEditor : this.mainMemoryEditor;

		private IEnumerable<MemoryEditor> MemoryEditors
		{
			get
			{
				yield return this.mainMemoryEditor;
				if (this.extensionMemoryEditor != null)
					yield return this.extensionMemoryEditor;
			}
		}

		private void FindNext() => (this.inspection?.ActiveEditor ?? ActiveMemoryEditor).FindMatch(this.searchOptions);

		private int CalculateIndexedAddress(int address, int index) => InstructionHelpers.GetValidIndexedAddress(this.mix, address, index, false);

		private void LoadControlProgram()
			=> this.programLoader.LoadControl(this.mix, ModuleSettings.ControlProgramFile);

		private bool DisableTeletypeOnTop()
		{
			if (this.teletype != null && this.teletype.Visible && this.teletype.TopMost)
			{
				this.teletype.TopMost = false;
				return true;
			}

			return false;
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				this.inspection?.Dispose();
				this.inspection = null;
				this.components?.Dispose();
				this.mix?.Dispose();
				this.teletype?.Dispose();
				this.deviceEditor?.Dispose();
				this.sourceAndFindingsForm?.Dispose();
			}

			base.Dispose(disposing);
		}

		private void EnterProgram(bool open)
		{
			this.sourceAndFindingsForm ??= new SourceAndFindingsForm
			{
				SeverityImageList = this.severityImageList
			};

			if (open)
			{
				if (!this.sourceAndFindingsForm.OpenSource(this, this.programLoader))
					return;
			}
			else
				this.sourceAndFindingsForm.StartProgram(this.programLoader);

			if (this.sourceAndFindingsForm.ShowDialog(this) != DialogResult.OK || this.sourceAndFindingsForm.Result is not { Instances: not null } result)
				return;

			if (this.programLoader.Load(this.mix, result, this.sourceAndFindingsForm.SourcePath ?? "entered program"))
				SetMainSymbols(result.Symbols);

			RefreshMachineView();
		}

		private void SetMainSymbols(SymbolCollection symbols)
		{
			this.mix.Trace.Symbols = symbols;
			this.mainMemoryEditor.Symbols = symbols;
			this.memoryTabControl.SelectedIndex = MainMemoryEditorIndex;
			RefreshSymbols();
		}

		private void RefreshSymbols()
		{
			var editor = ActiveMemoryEditor;
			this.symbolListView.MemoryMinIndex = editor.Memory.MinWordIndex;
			this.symbolListView.MemoryMaxIndex = editor.Memory.MaxWordIndex;
			this.symbolListView.Symbols = editor.Symbols ??= [];
		}

		private void UpdateProfilingControls()
		{
			this.profilingEnabledMenuItem.Enabled = !ReadOnly;
			this.profilingShowTickCountsMenuItem.Enabled = this.configuration.ProfilingEnabled;
			this.profilingResetCountsMenuItem.Enabled = !ReadOnly && this.configuration.ProfilingEnabled;
		}

		private void UpdateExecutionControls()
		{
			ReadOnly = this.execution.Busy;
			UpdateTraceCommands();
			this.deviceEditor.Enabled = !this.execution.Busy;
			string caption = this.execution.Busy ? "St&op" : "R&un";
			this.runToolStripButton.Text = caption;
			this.runToolStripMenuItem.Text = caption;
		}

		private void SwitchTeletypeVisibility()
		{
			if (this.teletype.Visible)
				this.teletype.Hide();

			else
				this.teletype.Show();
		}

		private void UpdateStatusIndicator()
			=> this.toolStripStatusLabel.Text = this.mix.Status switch
			{
				ModuleBase.RunStatus.InvalidInstruction => "Encountered invalid instruction",
				ModuleBase.RunStatus.RuntimeError => "Runtime error occurred",
				ModuleBase.RunStatus.BreakpointReached => "Breakpoint reached",
				_ => this.mix.Status.ToString()
			};

		// Preserve the emulator refresh behavior for existing MixForm callers.
		public new void Update() => RefreshMachineView();

		private void RefreshMachineView()
		{
			if (this.inspection != null) return;
			UpdateTraceCommands();
			this.programCounterView.RefreshMain();
			if (this.extensionMemoryEditor != null)
				this.programCounterView.UpdateMarker(this.extensionMemoryEditor, this.mix.ExtensionModule.ProgramCounter);

			this.ticksToolStripTextBox.Text = this.mix.TickCounter.ToString();
			UpdateStatusIndicator();
			if (this.mix.Trace.Error is string error)
				this.toolStripStatusLabel.Text += " · " + error;
			this.mix.NeutralizeStatus();

			this.registersEditor.Update();
			this.mainMemoryEditor.Update();
			this.extensionMemoryEditor?.Update();
			this.devicesControl.Update();
			base.Update();
		}

		public void UpdateLayout()
		{
			this.pcBox.UpdateLayout();
			this.teletype.UpdateLayout();
			this.registersEditor.UpdateLayout();

			foreach (MemoryEditor editor in MemoryEditors)
				editor.UpdateLayout();

			this.devicesControl.UpdateLayout();
			this.sourceAndFindingsForm?.UpdateLayout();
			this.deviceEditor.UpdateLayout();
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool ReadOnly
		{
			get => this.readOnly;
			set
			{
				if (this.readOnly == value)
					return;

				this.readOnly = value;
				this.pcBox.ReadOnly = this.readOnly;
				this.modeCycleButton.Enabled = !this.readOnly;
				this.resetTicksToolStripButton.Enabled = !this.readOnly;
				this.stepToolStripButton.Enabled = !this.readOnly;
				this.stepToolStripMenuItem.Enabled = !ReadOnly;
				this.tickToolStripButton.Enabled = !this.readOnly;
				this.tickToolStripMenuItem.Enabled = !this.readOnly;
				this.goToolStripButton.Enabled = !this.readOnly;
				this.goToolStripMenuItem.Enabled = !this.readOnly;
				this.resetToolStripButton.Enabled = !this.readOnly;
				this.resetToolStripMenuItem.Enabled = !this.readOnly;
				this.registersEditor.ReadOnly = this.readOnly;
				this.symbolListView.ReadOnly = this.readOnly;
				UpdateProfilingControls();

				foreach (MemoryEditor editor in MemoryEditors)
					editor.ReadOnly = this.readOnly;

				this.newProgramToolStripMenuItem.Enabled = !this.readOnly;
				this.openProgramToolStripMenuItem.Enabled = !this.readOnly;
				this.preferencesToolStripMenuItem.Enabled = !this.readOnly;
			}
		}
	}
}
