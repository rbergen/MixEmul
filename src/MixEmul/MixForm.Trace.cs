using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MixAssembler.Symbol;
using MixGui.Components;
using MixLib.Tracing;
using MixLib.Type;

namespace MixGui;

public partial class MixForm
{
	private readonly ToolStripMenuItem enableTrace = new("&Enable tracing") { Name = "enableTrace" };
	private readonly ToolStripMenuItem inspectTrace = new("&Inspect trace") { Name = "inspectTrace" };
	private readonly ToolStripMenuItem clearTrace = new("&Clear trace") { Name = "clearTrace" };
	private readonly ToolStripStatusLabel recording = new() { Name = "traceStatus" };
	private readonly ToolStripButton traceMode = new("Inspect") { Name = "traceMode", DisplayStyle = ToolStripItemDisplayStyle.Text };
	private Timer traceTimer;
	private Inspection inspection;

	private static Bitmap HistoryIcon()
	{
		var icon = new Bitmap(16, 16);
		using var graphics = Graphics.FromImage(icon);
		graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
		using var pen = new Pen(Color.SteelBlue, 1.8f);
		graphics.DrawArc(pen, 2, 2, 12, 12, 160, 330);
		graphics.DrawLines(pen, new Point[] { new(1, 2), new(2, 6), new(6, 5) });
		graphics.DrawLines(pen, new Point[] { new(8, 4), new(8, 8), new(11, 10) });
		return icon;
	}

	private void InitializeTrace()
	{
		this.mix.Trace.LimitMiB = this.configuration.TraceLimit;
		this.symbolListView.SymbolsEdited += (_, _) => this.mix.Trace.Seal();
		this.traceTimer = new Timer(this.components) { Interval = 125 };
		this.traceTimer.Tick += (_, _) => ShowLatestTick();
		var tools = (ToolStripMenuItem)this.mainMenuStrip.Items["mToolsToolStripMenuItem"];
		tools.DropDownItems.AddRange(new ToolStripItem[] { new ToolStripSeparator(), this.enableTrace, this.inspectTrace, this.clearTrace });
		this.toolStripStatusLabel.Spring = true;
		this.toolStripStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
		this.recording.BorderSides = ToolStripStatusLabelBorderSides.Left;
		this.recording.Padding = new Padding(6, 0, 4, 0);
		this.recording.Image = HistoryIcon();
		this.recording.Disposed += (_, _) => this.recording.Image?.Dispose();
		this.recording.AccessibleName = "Trace";
		this.statusStrip.Items.Add(this.recording);
		this.traceMode.AutoSize = false;
		this.traceMode.Size = new Size(68, 20);
		this.traceMode.Margin = new Padding(2, 1, 0, 1);
		this.traceMode.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics,
			new Rectangle(Point.Empty, this.traceMode.Size), SystemColors.ControlDark, ButtonBorderStyle.Solid);
		this.statusStrip.Items.Add(this.traceMode);
		this.traceMode.Click += (_, _) =>
		{
			if (this.inspection == null) InspectTrace();
			else LeaveTrace();
		};
		this.enableTrace.Click += (_, _) =>
		{
			if (this.execution.Busy || this.inspection != null) return;
			this.mix.Trace.Enabled = !this.mix.Trace.Enabled;
			UpdateTraceCommands();
		};
		this.inspectTrace.Click += (_, _) => InspectTrace();
		this.clearTrace.Click += (_, _) =>
		{
			if (this.execution.Busy || this.inspection != null) return;
			this.mix.Trace.Clear();
			UpdateTraceCommands();
		};
	}

	private void UpdateTraceCommands()
	{
		if (this.inspection != null) return;
		var trace = this.mix.Trace;
		bool idle = !this.execution.Busy && !this.shutdownStarted;
		this.enableTrace.Enabled = idle;
		this.enableTrace.Checked = trace.Enabled;
		this.inspectTrace.Enabled = this.clearTrace.Enabled = idle && trace.History != null;
		this.recording.Available = this.traceMode.Available = trace.Enabled;
		this.traceMode.Text = "Inspect";
		this.traceMode.Enabled = this.inspectTrace.Enabled;
		this.traceTimer.Enabled = trace.Enabled && this.execution.Busy && !this.shutdownStarted;
		if (idle) ShowLatestTick();
	}

	private void ShowLatestTick()
	{
		var history = this.mix.Trace.History;
		ShowTraceTick(history?.LatestTick ?? 0, history?.Truncated == true);
	}

	private void ShowTraceTick(long tick, bool trimmed, string position = "")
		=> this.recording.Text = $"Tick {tick}{position}" + (trimmed ? " · trimmed" : "");

	private void InspectTrace()
	{
		if (this.inspection != null || this.execution.Busy || this.shutdownStarted ||
			this.mix.Trace.History is not { } history || !Validate()) return;
		this.inspection = new Inspection(this, history);
		this.inspection.Open();
	}

	private void LeaveTrace()
	{
		if (this.inspection == null) return;
		this.inspection.Close();
		this.inspection = null;
		UpdateTraceCommands();
	}

	private sealed partial class Inspection : IDisposable
	{
		private readonly MixForm form;
		private readonly TraceHistory history;
		private readonly TraceReader reader;
		private readonly TabControl tabs = new() { Name = "traceTabs" };
		private readonly MemoryEditor main;
		private readonly MemoryEditor module;
		private readonly SymbolListView symbols = new() { Name = "traceSymbols" };
		private readonly RegistersEditor registers;
		private readonly Dictionary<ToolStripItem, bool> disabled = [];
		private readonly List<ToolStripItem> hidden = [];
		private readonly List<ToolStripItem> commands = [];
		private readonly ToolStripMenuItem navigation = new("&Trace") { Name = "traceNavigation" };
		private readonly bool devicesVisible;
		private readonly bool teletypeVisible;
		private readonly string liveStatus;
		private readonly string liveMode;
		private readonly Control focus;
		private readonly string liveTitle;
		private readonly ToolTip traceTips = new();
		private readonly ContextMenuStrip addressMenu = new();
		internal MemoryEditor ActiveEditor => this.tabs.SelectedIndex == 1 ? this.module : this.main;

		internal Inspection(MixForm form, TraceHistory history)
		{
			this.form = form;
			this.history = history;
			this.reader = history.OpenReader();
			this.devicesVisible = form.deviceEditor.Visible;
			this.teletypeVisible = form.teletype.Visible;
			this.liveStatus = form.toolStripStatusLabel.Text;
			this.liveMode = form.modeCycleButton.Text;
			this.focus = form.ActiveControl;
			this.liveTitle = form.Text;
			this.registers = new RegistersEditor(this.reader.Registers) { ReadOnly = true, Name = "traceRegisters" };
			this.main = AddMemory("Main", this.reader.Main, history.MainSymbols, form.mainMemoryEditor);
			if (this.reader.Module != null)
				this.module = AddMemory("Extensions", this.reader.Module, history.ModuleSymbols, form.extensionMemoryEditor);
			this.tabs.SelectedIndex = form.memoryTabControl.SelectedIndex;
			this.tabs.SelectedIndexChanged += (_, _) => BindSymbols();
			this.symbols.AddressSelected += (_, args) => ActiveEditor.MakeAddressVisible(args.SelectedAddress);
		}

		private int ResolveAddress(MixLib.Memory memory, int address, int index)
		{
			// Every word can be displayed as an instruction, including arbitrary data.
			if (index is < 0 or > (int)MixLib.Registers.Offset.rI6) return int.MinValue;
			int result = this.reader.Registers.GetIndexedAddress(address, index);
			return result >= memory.MinWordIndex && result <= memory.MaxWordIndex ? result : int.MinValue;
		}

		private MemoryEditor AddMemory(string title, MixLib.Memory memory, IReadOnlyDictionary<string, (Word.Signs Sign, long Magnitude)> labels, MemoryEditor live)
		{
			var page = new TabPage(title);
			this.tabs.TabPages.Add(page);
			var editor = new MemoryEditor
			{
				Name = "trace" + title, Dock = DockStyle.Fill, ToolTip = this.traceTips,
				IndexedAddressCalculatorCallback = (address, index) => ResolveAddress(memory, address, index),
				RecordedProfiling = this.reader.Current.Profiling, AddressMenu = this.addressMenu, Memory = memory, Symbols = []
			};
			foreach (var pair in labels)
			{
				var symbol = new ValueSymbol(pair.Key);
				symbol.SetValue(pair.Value.Sign, pair.Value.Magnitude);
				editor.Symbols.Add(symbol);
			}
			page.Controls.Add(editor);
			editor.UseTraceView(live);
			editor.MarkedAddress = memory == this.reader.Main ? this.reader.Current.PC : this.reader.Current.ModulePC.Value;
			if (this.history.DifferentProgram) editor.ClearBreakpoints();
			editor.AddressSelected += (_, args) => SelectAddress(args.SelectedAddress);
			return editor;
		}

		private void BindSymbols()
		{
			this.symbols.MemoryMinIndex = ActiveEditor.Memory.MinWordIndex;
			this.symbols.MemoryMaxIndex = ActiveEditor.Memory.MaxWordIndex;
			this.symbols.Symbols = ActiveEditor.Symbols;
			this.symbols.ReadOnly = true;
		}

		private static void Cover(Control live, Control historical)
		{
			live.Visible = false;
			historical.Bounds = live.Bounds;
			historical.Anchor = live.Anchor;
			live.Parent.Controls.Add(historical);
			historical.BringToFront();
		}

		private void Disable(ToolStripItem item)
		{
			this.disabled.TryAdd(item, item.Enabled);
			item.Enabled = false;
		}

		internal void Open()
		{
			var f = this.form;
			// DeviceEditorForm.Hide saves pending edits. Inspection must leave them pending.
			f.deviceEditor.Visible = false;
			f.teletype.Hide();
			f.ReadOnly = true;
			foreach (ToolStripItem item in f.controlToolStrip.Items)
			{
				if (item.Available) this.hidden.Add(item);
				item.Available = false;
				Disable(item);
			}
			var tools = (ToolStripMenuItem)f.mainMenuStrip.Items["mToolsToolStripMenuItem"];
			foreach (ToolStripItem item in tools.DropDownItems) Disable(item);
			foreach (ToolStripItem item in f.actionsToolStripMenuItem.DropDownItems) Disable(item);
			Disable(f.teletypeToolStripMenuItem);
			Disable(f.deviceEditorToolStripMenuItem);
			Disable(f.showSourceInlineMenuItem);
			f.actionsToolStripMenuItem.Available = false;
			f.mainMenuStrip.Items.Insert(2, this.navigation);
			Cover(f.memoryTabControl, this.tabs);
			Cover(f.registersEditor, this.registers);
			Cover(f.symbolListView, this.symbols);
			BindSymbols();
			SetupDetails();
			BuildCommands();
			f.controlToolStrip.Items.AddRange(this.commands.ToArray());
			f.deviceEditorButton.Visible = false;
			f.Text = "MixEmul — Inspecting trace (read-only)";
			f.traceMode.Available = f.recording.Available = true;
			f.traceMode.Text = "Emulate";
			f.traceMode.Enabled = true;
			if (this.history.DifferentProgram) f.Text += " — Earlier program";
			else if (f.mix.Trace.Changed) f.Text += " — Live MIX has changed";
			Render();
		}

		internal void Close()
		{
			var f = this.form;
			if (!this.history.DifferentProgram)
			{
				f.mainMemoryEditor.CopyBreakpoints(this.main);
				if (this.module != null && (f.extensionMemoryEditor != null || this.module.Breakpoints.Count != 0))
				{
					if (f.extensionMemoryEditor == null)
					{
						f.memoryTabControl.SelectedIndex = 1;
						f.memoryTabControl.SelectedIndex = 0;
					}
					f.extensionMemoryEditor.CopyBreakpoints(this.module);
				}
			}
			Dispose();
			f.logListView.Visible = true;
			f.logListGroup.Text = "Messages";
			f.memoryTabControl.Visible = f.registersEditor.Visible = f.symbolListView.Visible = f.logListGroup.Visible = true;
			f.devicesControl.RestoreLive();
			f.devicesGroup.Text = "Devices";
			f.deviceEditorButton.Visible = true;
			f.modeCycleButton.Text = this.liveMode;
			f.toolStripStatusLabel.Text = this.liveStatus;
			f.Text = this.liveTitle;
			f.actionsToolStripMenuItem.Available = true;
			foreach (var item in this.hidden) item.Available = true;
			foreach (var pair in this.disabled) pair.Key.Enabled = pair.Value;
			f.ReadOnly = false;
			if (this.devicesVisible) f.deviceEditor.Show();
			if (this.teletypeVisible) f.teletype.Show();
			this.focus?.Focus();
		}

		public void Dispose()
		{
			this.closed = true;
			this.tabs.Dispose();
			this.registers.Dispose();
			this.symbols.Dispose();
			this.transfers.Dispose();
			this.traceTips.Dispose();
			this.addressMenu.Dispose();
			foreach (var item in this.commands) item.Dispose();
			this.navigation.Dispose();
		}
	}
}
