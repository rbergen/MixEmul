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
	private Inspection inspection;

	private void InitializeTrace()
	{
		this.mix.Trace.LimitMiB = this.configuration.TraceMemoryMiB;
		var tools = (ToolStripMenuItem)this.mainMenuStrip.Items["mToolsToolStripMenuItem"];
		tools.DropDownItems.AddRange(new ToolStripItem[] { new ToolStripSeparator(), this.enableTrace, this.inspectTrace, this.clearTrace });
		this.statusStrip.Items.Add(this.recording);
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
		this.recording.Text = trace.Error ?? (trace.Enabled
			? idle ? trace.History == null ? " | Trace armed" : $" | Trace {trace.History.First}–{trace.History.Last}"
				: " | Recording trace"
			: trace.History == null ? "" : " | Trace stopped");
	}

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

	private sealed partial class Inspection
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
		private readonly ToolStripControlHost banner = new(new Label()
		{
			AutoSize = true, BackColor = SystemColors.Highlight, ForeColor = SystemColors.HighlightText,
			Padding = new Padding(5, 3, 5, 3)
		}) { Name = "traceBanner", Overflow = ToolStripItemOverflow.Never };
		private readonly bool devicesVisible;
		private readonly bool teletypeVisible;
		private readonly string liveStatus;
		private readonly string liveMode;
		private readonly Control focus;
		private readonly string liveTitle;
		private readonly int splitPosition;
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
			this.splitPosition = form.splitContainer.SplitterDistance;
			this.registers = new RegistersEditor(this.reader.Registers) { ReadOnly = true, Name = "traceRegisters" };
			this.main = AddMemory("Main", this.reader.Main, history.MainSymbols, form.mainMemoryEditor);
			if (this.reader.Module != null)
				this.module = AddMemory("Extensions", this.reader.Module, history.ModuleSymbols, form.extensionMemoryEditor);
			this.tabs.SelectedIndex = form.memoryTabControl.SelectedIndex;
			this.tabs.SelectedIndexChanged += (_, _) => BindSymbols();
			this.symbols.AddressSelected += (_, args) => ActiveEditor.MakeAddressVisible(args.SelectedAddress);
		}

		private MemoryEditor AddMemory(string title, MixLib.Memory memory, IReadOnlyDictionary<string, long> labels, MemoryEditor live)
		{
			var page = new TabPage(title);
			this.tabs.TabPages.Add(page);
			var editor = new MemoryEditor
			{
				Name = "trace" + title, Dock = DockStyle.Fill, ToolTip = this.traceTips,
				IndexedAddressCalculatorCallback = (address, index) => this.reader.Registers.GetIndexedAddress(address, index),
				RecordedProfiling = this.reader.Current.Profiling, AddressMenu = this.addressMenu, Memory = memory, Symbols = []
			};
			foreach (var pair in labels)
			{
				var symbol = new ValueSymbol(pair.Key);
				symbol.SetValue(pair.Value);
				editor.Symbols.Add(symbol);
			}
			page.Controls.Add(editor);
			editor.UseTraceView(live);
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
			f.deviceEditorButton.Text = "I/O &details";
			f.Text = "MixEmul — Inspecting trace (read-only)";
			f.recording.Text = this.history.DifferentProgram ? " | Earlier program" :
				f.mix.Trace.Changed ? " | Live MIX has changed" : "";
			Render();
		}

		internal void Close()
		{
			this.closed = true;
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
			this.tabs.Dispose();
			this.registers.Dispose();
			this.symbols.Dispose();
			this.details.Dispose();
			this.traceTips.Dispose();
			this.addressMenu.Dispose();
			f.memoryTabControl.Visible = f.registersEditor.Visible = f.symbolListView.Visible = f.logListGroup.Visible = true;
			f.devicesControl.RestoreLive();
			f.devicesGroup.Text = "Devices";
			f.deviceEditorButton.Text = "Show E&ditor";
			f.modeCycleButton.Text = this.liveMode;
			f.toolStripStatusLabel.Text = this.liveStatus;
			f.Text = this.liveTitle;
			f.splitContainer.SplitterDistance = this.splitPosition;
			foreach (var item in this.commands) item.Dispose();
			this.navigation.Dispose();
			f.actionsToolStripMenuItem.Available = true;
			foreach (var item in this.hidden) item.Available = true;
			foreach (var pair in this.disabled) pair.Key.Enabled = pair.Value;
			f.ReadOnly = false;
			if (this.devicesVisible) f.deviceEditor.Show();
			if (this.teletypeVisible) f.teletype.Show();
			this.focus?.Focus();
		}
	}
}
