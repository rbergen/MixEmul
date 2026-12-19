using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MixAssembler;
using MixAssembler.Finding;
using MixGui.Components;
using MixGui.Settings;
using MixGui.Utils;
using MixLib;
using MixLib.Device;
using MixLib.Device.Settings;
using MixLib.Instruction;
using MixLib.Misc;
using MixLib.Modules;
using MixLib.Modules.Settings;
using MixLib.Settings;
using MixLib.Type;

namespace MixGui
{
	public partial class MixForm : Form
	{
		private const int MainMemoryEditorIndex = 0;
		private const int FloatingPointMemoryEditorIndex = 1;

		private AboutForm aboutForm;
		private readonly Configuration configuration;
		private readonly string defaultDirectory = Environment.CurrentDirectory;
		private readonly Mix mix;
		private OpenFileDialog openProgramFileDialog;
		private PreferencesForm preferencesForm;
		private bool readOnly;
		private bool running;
		private bool updating;
		private SourceAndFindingsForm sourceAndFindingsForm;
		private SteppingState steppingState;
		private readonly TeletypeForm teletype;
		private readonly LongValueTextBox pcBox;
		private MemoryEditor floatingPointMemoryEditor;
		private readonly DeviceEditorForm deviceEditor;
		private SearchDialog searchDialog;
		private SearchParameters searchOptions;

		public MixForm()
		{
			this.configuration = Configuration.Load(this.defaultDirectory);
			ExecutionSettings.ProfilingEnabled = this.configuration.ProfilingEnabled;
			GuiSettings.Colors = this.configuration.Colors;
			GuiSettings.ShowProfilingInfo = this.configuration.ShowProfilingInfo;
			GuiSettings.ColorProfilingCounts = this.configuration.ColorProfilingCounts;
			GuiSettings.ShowSourceInline = this.configuration.ShowSourceInline;
			DeviceSettings.DefaultDeviceFilesDirectory = this.defaultDirectory;

			if (this.configuration.FloatingPointMemoryWordCount != null)
				ModuleSettings.FloatingPointMemoryWordCount = this.configuration.FloatingPointMemoryWordCount.Value;

			InitializeComponent();

			this.mix = new Mix();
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

			SetPCBoxBounds();
			this.pcBox.Name = "mPCBox";
			this.pcBox.Size = new Size(40, 25);
			this.pcBox.TabIndex = 1;
			this.pcBox.Text = "0";
			this.pcBox.ValueChanged += PcChanged;
			this.controlToolStrip.Items.Insert(1, new LongValueToolStripTextBox(this.pcBox));

			this.registersEditor.Registers = this.mix.Registers;

			this.mainMemoryEditor.ToolTip = this.toolTip;
			this.mainMemoryEditor.Memory = this.mix.FullMemory;
			this.mainMemoryEditor.MarkedAddress = this.mix.ProgramCounter;
			this.mainMemoryEditor.IndexedAddressCalculatorCallback = CalculateIndexedAddress;

			this.profilingEnabledMenuItem.Checked = ExecutionSettings.ProfilingEnabled;
			this.profilingShowTickCountsMenuItem.Enabled = ExecutionSettings.ProfilingEnabled;
			this.profilingShowTickCountsMenuItem.Checked = GuiSettings.ShowProfilingInfo == GuiSettings.ProfilingInfoType.Tick;
			this.profilingResetCountsMenuItem.Enabled = ExecutionSettings.ProfilingEnabled;

			this.showSourceInlineMenuItem.Checked = GuiSettings.ShowSourceInline;

			this.symbolListView.MemoryMinIndex = this.mix.FullMemory.MinWordIndex;
			this.symbolListView.MemoryMaxIndex = this.mix.FullMemory.MaxWordIndex;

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

			CardDeckExporter.LoaderCards = this.configuration.LoaderCards;
			UpdateDeviceConfig();

			this.deviceEditor = new DeviceEditorForm(this.mix.Devices);
			this.deviceEditor.VisibleChanged += DeviceEditor_VisibleChanged;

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
			ApplyFloatingPointSettings();

			this.openProgramFileDialog = null;
			this.sourceAndFindingsForm = null;
			this.readOnly = false;
			this.running = false;
			this.steppingState = SteppingState.Idle;

			var symbols = new SymbolCollection();
			this.symbolListView.Symbols = symbols;
			this.mainMemoryEditor.Symbols = symbols;

			var controlStep = this.modeCycleButton.AddStep(ModuleBase.RunMode.Control);
			var normalStep = this.modeCycleButton.AddStep(ModuleBase.RunMode.Normal, controlStep);
			this.modeCycleButton.AddStep(ModuleBase.RunMode.Module, normalStep);
			controlStep.NextStep = normalStep;

			this.modeCycleButton.Value = this.mix.Mode;
			this.modeCycleButton.ValueChanged += ModeCycleButton_ValueChanged;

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

		private MemoryEditor ActiveMemoryEditor
			=> this.memoryTabControl.SelectedTab == this.floatingPointMemoryTab ? this.floatingPointMemoryEditor : this.mainMemoryEditor;

		private IEnumerable<MemoryEditor> MemoryEditors
		{
			get
			{
				yield return this.mainMemoryEditor;
				if (this.floatingPointMemoryEditor != null)
					yield return this.floatingPointMemoryEditor;
			}
		}

		private void FindNext() => ActiveMemoryEditor.FindMatch(this.searchOptions);

		private int CalculateIndexedAddress(int address, int index) => InstructionHelpers.GetValidIndexedAddress(this.mix, address, index, false);

		private void SetPCBoxBounds()
		{
			this.pcBox.MinValue = this.mix.Memory.MinWordIndex;
			this.pcBox.MaxValue = this.mix.Memory.MaxWordIndex;
		}

		private void ApplyFloatingPointSettings()
		{
			this.mix.SetFloatingPointModuleEnabled(ModuleSettings.FloatingPointEnabled);

			if (this.mix.FloatingPointModule == null)
			{
				this.floatingPointMemoryEditor?.Dispose();
				this.floatingPointMemoryEditor = null;
				this.memoryTabControl.TabPages.Remove(this.floatingPointMemoryTab);
				return;
			}

			if (!this.memoryTabControl.TabPages.Contains(this.floatingPointMemoryTab))
				this.memoryTabControl.TabPages.Add(this.floatingPointMemoryTab);

			LoadModuleProgram(this.mix.FloatingPointModule, ResolveModulePath(ModuleSettings.FloatingPointProgramFile), "floating point");
		}

		private static string ResolveModulePath(string fileName)
		{
			if (string.IsNullOrEmpty(fileName) || Path.IsPathRooted(fileName) || File.Exists(fileName))
				return fileName;

			return Path.Combine(AppContext.BaseDirectory, fileName);
		}

		private void LoadControlProgram()
		{
			string controlProgramFileName = ResolveModulePath(ModuleSettings.ControlProgramFile);

			if (string.IsNullOrEmpty(controlProgramFileName) || !File.Exists(controlProgramFileName))
				return;

			LoadModuleProgram(this.mix, controlProgramFileName, "control");
			this.mix.FullMemory.ClearSourceLines();
		}

		private void LoadModuleProgram(ModuleBase module, string fileName, string programName)
		{
			try
			{
				var result = Assembler.Assemble(File.ReadAllLines(fileName));
				if (result.Instances != null)
				{
					if (!module.LoadInstructionInstances(result.Instances, result.Symbols))
						this.logListView.AddLogLine(new LogLine("Assembler", Severity.Error, "Load failed", $"Failed to load {programName} program"));
				}
				else
				{
					this.logListView.AddLogLine(new LogLine("Assembler", Severity.Error, "Parse failed", $"Error(s) occurred while assembling {programName} program"));
					foreach (AssemblyFinding finding in result.Findings)
						this.logListView.AddLogLine(new LogLine("Assembler", finding.Severity, "Parse error", finding.LineNumber == int.MinValue ? finding.Message : $"Line {finding.LineNumber}: {finding.Message}"));
					this.logListView.AddLogLine(new LogLine("Assembler", Severity.Error, "Load failed", $"Failed to assemble {programName} program"));

				}
			}
			catch (Exception ex)
			{
				this.logListView.AddLogLine(new LogLine("Assembler", Severity.Error, "Load failed", $"Failed to read {programName} program: {ex.Message}"));
			}
		}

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
				this.components?.Dispose();
				this.mix?.Dispose();
				this.teletype?.Dispose();
			}

			base.Dispose(disposing);
		}

		private static void HandleException(Exception exception)
		{
			Exception handlingException = null;
			var path = Path.Combine(Environment.CurrentDirectory, "exception.log");

			try
			{
				var writer = new StreamWriter(path, true);
				writer.WriteLine("Unhandled exception " + exception.GetType().FullName + ": " + exception.Message);
				writer.WriteLine("  Stack trace: " + exception.StackTrace);

				if (exception.InnerException != null)
					writer.WriteLine("  Inner exception: " + exception.InnerException);

				if (exception.Data.Count > 0)
				{
					writer.WriteLine("  Exception data:");

					foreach (DictionaryEntry entry in exception.Data)
						writer.WriteLine(string.Concat(new object[] { "  * ", entry.Key, " = ", entry.Value }));
				}

				writer.WriteLine();
				writer.Close();
			}
			catch (Exception ex)
			{
				handlingException = ex;
			}

			var text = string.Concat(new object[] { "I'm sorry, MixEmul seems to have encountered a fatal problem.\nAn unhandled error of type ", exception.GetType().Name, " occured, with message: ", exception.Message, '\n' });

			if (handlingException == null)
				text = text + "A detailed error log has been written to the following location: " + path + ".\nPlease attach this file when reporting the error.";

			else
			{
				string str3 = text;
				text = str3 + "Additionally, an error of type " + handlingException.GetType().Name + " occured while logging the error, with message: " + handlingException.Message + "\nPlease include this information when reporting this error.";
			}

			MessageBox.Show(text, "Unhandled program error", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			Application.Exit();
		}

		private void ImplementPCChange(int address)
		{
			if (this.mainMemoryEditor.IsAddressVisible(this.mix.ProgramCounter))
				this.mainMemoryEditor.MakeAddressVisible(address, this.mix.Status == ModuleBase.RunStatus.Idle);

			this.mix.ProgramCounter = address;
			this.mainMemoryEditor.MarkedAddress = this.mix.ProgramCounter;
			this.pcBox.LongValue = this.mix.ProgramCounter;
		}

		private void LoadProgram(string filePath)
		{
			if (filePath == null)
				return;

			var result = Assembler.Assemble(File.ReadAllLines(filePath));
			this.sourceAndFindingsForm ??= new SourceAndFindingsForm
			{
				SeverityImageList = this.severityImageList
			};

			this.sourceAndFindingsForm.SetInstructionsAndFindings(result.PreInstructions, result.Instances, result.Findings);
			if (this.sourceAndFindingsForm.ShowDialog(this) != DialogResult.OK || result.Instances == null)
				return;

			if (this.mix.LoadInstructionInstances(result.Instances, result.Symbols))
			{
				this.symbolListView.Symbols = result.Symbols;
				this.mainMemoryEditor.Symbols = result.Symbols;
			}
			else
				this.logListView.AddLogLine(new LogLine("Assembler", Severity.Error, "Load failed", $"Failed to load {filePath}"));

			RefreshMachineView();
		}

		[STAThread]
		private static void Main()
		{
			Application.EnableVisualStyles();
			Application.ThreadException += MixForm.Application_ThreadException;
			AppDomain.CurrentDomain.UnhandledException += MixForm.CurrentDomain_UnhandledException;
			var mixForm = new MixForm();
			Application.Run(mixForm);
		}

		private void SwitchRunningState()
		{
			if (this.steppingState == SteppingState.Idle)
			{
				SetSteppingState(SteppingState.Stepping);
				this.running = true;
				this.mix.StartRun();
				UpdateStatusIndicator();
			}
			else
			{
				this.running = false;
				this.mix.RequestStop();
			}
		}

		private void PcChanged(LongValueTextBox source, LongValueTextBox.ValueChangedEventArgs args)
		{
			if (!this.updating)
				ImplementPCChange((int)args.NewValue);
		}

		private void SetSteppingState(SteppingState state)
		{
			if (this.steppingState != state)
			{
				this.steppingState = state;

				if (this.steppingState == SteppingState.Idle)
				{
					ReadOnly = false;
					this.runToolStripButton.Text = "R&un";
					this.runToolStripMenuItem.Text = "R&un";
				}
				else
				{
					ReadOnly = true;
					this.runToolStripButton.Text = "St&op";
					this.runToolStripMenuItem.Text = "St&op";
				}
			}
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
				ModuleBase.RunStatus.RuntimeError => "Runtime error occured",
				ModuleBase.RunStatus.BreakpointReached => "Breakpoint reached",
				_ => this.mix.Status.ToString()
			};

		// Preserve the emulator refresh behavior for existing MixForm callers.
		public new void Update() => RefreshMachineView();

		private void RefreshMachineView()
		{
			this.updating = true;
			var pcVisible = this.mainMemoryEditor.IsAddressVisible((int)this.pcBox.LongValue);
			SetPCBoxBounds();
			this.pcBox.LongValue = this.mix.ProgramCounter;
			this.mainMemoryEditor.MarkedAddress = this.mix.ProgramCounter;

			if (this.floatingPointMemoryEditor != null)
			{
				var floatPcVisible = this.floatingPointMemoryEditor.IsAddressVisible(this.floatingPointMemoryEditor.MarkedAddress);
				this.floatingPointMemoryEditor.MarkedAddress = this.mix.FloatingPointModule.ProgramCounter;

				if (floatPcVisible)
					this.floatingPointMemoryEditor.MakeAddressVisible(this.floatingPointMemoryEditor.MarkedAddress);
			}

			this.ticksToolStripTextBox.Text = this.mix.TickCounter.ToString();

			UpdateStatusIndicator();

			if (this.mix.Status == ModuleBase.RunStatus.InvalidInstruction || this.mix.Status == ModuleBase.RunStatus.RuntimeError)
				pcVisible = true;

			if (pcVisible)
				this.mainMemoryEditor.MakeAddressVisible(this.mix.ProgramCounter, this.mix.Status == ModuleBase.RunStatus.Idle);

			this.mix.NeutralizeStatus();

			this.modeCycleButton.Value = this.mix.Mode;

			this.registersEditor.Update();
			this.mainMemoryEditor.Update();
			this.floatingPointMemoryEditor?.Update();
			this.devicesControl.Update();
			base.Update();
			this.updating = false;
		}

		private void UpdateDeviceConfig()
		{
			DeviceSettings.DeviceFilesDirectory = this.configuration.DeviceFilesDirectory;
			DeviceSettings.TickCounts = this.configuration.TickCounts;
			DeviceSettings.DeviceReloadInterval = this.configuration.DeviceReloadInterval;
			this.mix.Devices.UpdateSettings();

			foreach (var device in this.mix.Devices.OfType<FileBasedDevice>())
			{
				device.FilePath = this.configuration.DeviceFilePaths.TryGetValue(device.Id, out var path) ? path : null;
			}
		}

		public void UpdateLayout()
		{
			GuiSettings.Colors = this.configuration.Colors;
			this.pcBox.UpdateLayout();
			this.teletype.UpdateLayout();
			this.registersEditor.UpdateLayout();

			foreach (MemoryEditor editor in MemoryEditors)
				editor.UpdateLayout();

			this.devicesControl.UpdateLayout();
			this.sourceAndFindingsForm?.UpdateLayout();
			this.preferencesForm?.UpdateLayout();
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

				foreach (MemoryEditor editor in MemoryEditors)
					editor.ReadOnly = this.readOnly;

				this.mainMemoryEditor.ReadOnly = this.readOnly;
				this.openProgramToolStripMenuItem.Enabled = !this.readOnly;
				this.preferencesToolStripMenuItem.Enabled = !this.readOnly;
			}
		}

		private enum SteppingState
		{
			Idle,
			Stepping
		}

		private void ImplementFloatingPointPCChange(int address)
		{
			if (this.floatingPointMemoryEditor != null && this.floatingPointMemoryEditor.IsAddressVisible(this.mix.FloatingPointModule.ProgramCounter))
				this.floatingPointMemoryEditor.MakeAddressVisible(address, this.mix.Status == ModuleBase.RunStatus.Idle);

			this.mix.FloatingPointModule.ProgramCounter = address;

			this.floatingPointMemoryEditor?.MarkedAddress = this.mix.FloatingPointModule.ProgramCounter;
		}

	}
}
