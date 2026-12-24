using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui;
using MixGui.Components;
using MixGui.Settings;
using MixLib.Device.Settings;
using MixLib.Instruction;
using MixLib.Modules.Settings;
using Xunit;

namespace MixEmul.Tests;

[Collection("Runtime settings")]
public class MixFormLifecycleTests
{
	// This includes creating, scaling and disposing multiple complete sets of editors.
	// Individual asynchronous UI operations still use the shorter UiThread.WaitFor deadline.
	private static Task WithForm(Action<MixForm> check, string instructions = null) => UiThread.Run(() =>
	{
		string original = DeviceSettings.DefaultDeviceFilesDirectory;
		string originalModule = ModuleSettings.ExtensionProgramFile;
		var directory = Directory.CreateTempSubdirectory("MixFormTests-");
		try
		{
			ModuleSettings.ExtensionProgramFile = Path.Combine(directory.FullName, "routine.mixal");
			File.WriteAllLines(ModuleSettings.ExtensionProgramFile, [" CON 7", "FADD NOP", "FSUB NOP", "FMUL NOP",
				"FDIV NOP", "FCMP NOP", "FIX NOP", "FLOT NOP", "EXIT NOP", " END 0"]);
			if (instructions != null)
				File.WriteAllText(Path.Combine(directory.FullName, MixLib.InstructionConfiguration.FileName), instructions);
			using var form = new MixForm(directory.FullName);
			_ = form.Handle;
			check(form);
		}
		finally
		{
			ModuleSettings.ExtensionProgramFile = originalModule;
			RuntimeSettings.Initialize(new Configuration(), original);
			directory.Delete(true);
		}
	}, timeoutSeconds: 30);

	private static T Find<T>(Control parent, string name) where T : Control
		=> Assert.IsAssignableFrom<T>(Assert.Single(parent.Controls.Find(name, true)));

	[System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SendMessageW(nint window, int message, int key, nint flags);

	[Fact]
	public Task TraceCanDisplayDataWordsWithInvalidInstructionIndexes() => WithForm(form =>
	{
		form.Opacity = 0;
		form.Show();
		var tabs = Find<TabControl>(form, "mMemoryTabControl");
		var main = tabs.TabPages[0].Controls.OfType<MemoryEditor>().Single();
		// ALF HELLO. The third byte is 13, which is not an index register.
		const int hello = (8 << 24) | (5 << 18) | (13 << 12) | (13 << 6) | 16;
		main.Memory[100].LongValue = hello;
		var tools = (ToolStripMenuItem)Find<MenuStrip>(form, "mMainMenuStrip").Items["mToolsToolStripMenuItem"];
		tools.DropDownItems["enableTrace"].PerformClick();
		Find<ToolStrip>(form, "mControlToolStrip").Items["mTickToolStripButton"].PerformClick();
		var toggle = Find<StatusStrip>(form, "mStatusStrip").Items["traceMode"];
		toggle.PerformClick();
		var recorded = Find<MemoryEditor>(form, "traceMain");
		recorded.FirstVisibleAddress = 98;
		Assert.True(recorded.IsAddressVisible(100));
		Assert.Equal(hello, recorded.Memory[100].LongValue);
		foreach (var editor in new[] { recorded, Find<MemoryEditor>(form, "traceExtensions") })
		{
			var resolve = editor.IndexedAddressCalculatorCallback;
			Assert.Equal(int.MinValue, resolve(0, 13));
			Assert.Equal(int.MinValue, resolve(editor.Memory.MaxWordIndex + 1, 0));
			Assert.Equal(0, resolve(0, 6));
		}
		toggle.PerformClick();
		Assert.Equal(hello, main.Memory[100].LongValue);
	});

	[Fact]
	public Task TraceInspectionIsReadOnlyAndReturnsToTheSameLiveMachine() => WithForm(form =>
	{
		form.Opacity = 0;
		form.Show();
		var menu = Find<MenuStrip>(form, "mMainMenuStrip");
		var tools = (ToolStripMenuItem)menu.Items["mToolsToolStripMenuItem"];
		var strip = Find<ToolStrip>(form, "mControlToolStrip");
		var memory = Find<TabControl>(form, "mMemoryTabControl").TabPages[0].Controls.OfType<MemoryEditor>().Single();
		var live = Find<RegistersEditor>(form, "mRegistersEditor").Registers;
		memory.Memory[0].LongValue = (42 << 18) + (2 << 6) + 48; // ENTA 42
		var status = Find<StatusStrip>(form, "mStatusStrip");
		var toggle = status.Items["traceMode"];
		Assert.False(toggle.Available);
		tools.DropDownItems["enableTrace"].PerformClick();
		Assert.Equal("Tick 0", status.Items["traceStatus"].Text);
		Assert.False(toggle.Enabled);
		strip.Items["mTickToolStripButton"].PerformClick();
		Assert.Equal(42, live.RA.LongValue);
		for (int pass = 0; pass < 2; pass++)
		{
			Assert.Equal("Inspect", toggle.Text);
			toggle.PerformClick();
			var recorded = Find<RegistersEditor>(form, "traceRegisters");
			Assert.Equal("Emulate", toggle.Text);
			Assert.False(strip.Items["BreakpointBack"].Enabled);
			Assert.False(strip.Items["BreakpointNext"].Enabled);
			Assert.False(strip.Items["TickNext"].Enabled);
			Assert.False(strip.Items["StepNext"].Enabled);
			Assert.True(recorded.ReadOnly);
			var historicalMemory = Find<MemoryEditor>(form, "traceMain");
			Assert.True(historicalMemory.ReadOnly);
			var breakpoint = (CheckBox)historicalMemory.Controls.Find("mBreakPointBox", true).First();
			breakpoint.Checked = true;
			Assert.True(strip.Items["BreakpointBack"].Enabled);
			Assert.False(strip.Items["BreakpointNext"].Enabled);
			Assert.Equal(42, recorded.Registers.RA.LongValue);
			Assert.False(strip.Items["mRunToolStripButton"].Enabled);
			strip.Items["TickBack"].PerformClick();
			Assert.Equal(0, recorded.Registers.RA.LongValue);
			Assert.Equal(42, live.RA.LongValue);
			strip.Items["StepNext"].PerformClick();
			Assert.Equal(42, recorded.Registers.RA.LongValue);
			Assert.False(Find<Button>(form, "mDeviceEditorButton").Visible);
			var tick = ((LongValueToolStripTextBox)strip.Items["traceTickHost"]).LongValueTextBox;
			tick.Text = "0";
			Assert.Equal("Tick 0", status.Items["traceStatus"].Text);
			Assert.Equal("Start of recording", status.Items["mToolStripStatusLabel"].Text);
			Assert.False(strip.Items["TickBack"].Enabled);
			Assert.False(strip.Items["BreakpointBack"].Enabled);
			Assert.False(strip.Items["BreakpointNext"].Enabled);
			tick.Text = "999";
			Assert.Equal(1, tick.LongValue);
			Assert.Equal("Tick 1", status.Items["traceStatus"].Text);
			Assert.True(Find<ListView>(form, "traceTransfers").Visible);
			breakpoint.Checked = false;
			Assert.False(strip.Items["BreakpointBack"].Enabled);
			CheckScrolling(Find<ListView>(form, "traceTransfers"));
			toggle.PerformClick();
			CheckScrolling(Find<ListView>(Find<LogListView>(form, "mLogListView"), "mListView"));
			Assert.True(strip.Items["mRunToolStripButton"].Enabled);
			Assert.False(form.ReadOnly);
			Assert.Equal(42, live.RA.LongValue);
		}
	});

	[Fact]
	public Task TraceEventsShareTicksAndFollowVisibleProgramCounter() => WithForm(form =>
	{
		form.Opacity = 0;
		form.Show();
		var strip = Find<ToolStrip>(form, "mControlToolStrip");
		var status = Find<StatusStrip>(form, "mStatusStrip");
		var main = Find<TabControl>(form, "mMemoryTabControl").TabPages[0].Controls.OfType<MemoryEditor>().Single();
		main.Memory[1].LongValue = (6 << 6) + 5; // FLOT
		main.Memory[2].LongValue = (200 << 18) + 39; // JMP 200
		strip.Items["mTickToolStripButton"].PerformClick();
		var menu = Find<MenuStrip>(form, "mMainMenuStrip");
		((ToolStripMenuItem)menu.Items["mToolsToolStripMenuItem"]).DropDownItems["enableTrace"].PerformClick();
		strip.Items["mStepToolStripButton"].PerformClick();
		UiThread.WaitFor(() => !form.ReadOnly);
		strip.Items["mTickToolStripButton"].PerformClick();
		status.Items["traceMode"].PerformClick();

		var pc = ((LongValueToolStripTextBox)strip.Items["tracePCHost"]).LongValueTextBox;
		var tick = ((LongValueToolStripTextBox)strip.Items["traceTickHost"]).LongValueTextBox;
		var memory = Find<MemoryEditor>(form, "traceMain");
		Assert.Equal(200, pc.LongValue);
		Assert.Equal("PC changed", status.Items["mToolStripStatusLabel"].Text);
		Assert.True(pc.ReadOnly);
		Assert.Equal(((ToolStripTextBox)strip.Items["mTicksToolStripTextBox"]).TextBox.BackColor, pc.BackColor);
		Assert.True(memory.IsAddressVisible(200));
		strip.Items["StateBack"].PerformClick();
		Assert.Equal(2, pc.LongValue);
		Assert.Equal("Return to MIX · PC changed", status.Items["mToolStripStatusLabel"].Text);
		Assert.True(memory.IsAddressVisible(2));
		var last = status.Items["traceStatus"].Text;
		Assert.Equal("Tick 4 (3/3)", last);
		long clock = tick.LongValue;
		strip.Items["StateBack"].PerformClick();
		Assert.Equal(clock, tick.LongValue);
		Assert.Equal("Tick 4 (2/3)", status.Items["traceStatus"].Text);
		Assert.Equal("Module PC changed", status.Items["mToolStripStatusLabel"].Text);
		strip.Items["StateNext"].PerformClick();
		Assert.Equal(last, status.Items["traceStatus"].Text);
		Assert.Equal("Return to MIX · PC changed", status.Items["mToolStripStatusLabel"].Text);

		const int WM_CHAR = 0x102;
		tick.Focus();
		tick.SelectAll();
		SendMessageW(tick.Handle, WM_CHAR, '0', 0);
		Assert.Equal("0", tick.Text);
		Assert.Equal(clock, tick.LongValue);
		Assert.Equal(GuiSettings.GetColor(GuiSettings.EditingText), tick.ForeColor);
		SendMessageW(tick.Handle, WM_CHAR, 13, 0);
		Assert.Equal(1, tick.LongValue);
		Assert.Equal("1", tick.Text);
		Assert.False(strip.Items["StateBack"].Enabled);
		tick.SelectAll();
		SendMessageW(tick.Handle, WM_CHAR, '9', 0);
		SendMessageW(tick.Handle, WM_CHAR, '9', 0);
		Assert.Equal("99", tick.Text);
		Assert.Equal(1, tick.LongValue);
		pc.Focus();
		Assert.Equal(tick.MaxValue, tick.LongValue);
		Assert.Equal(200, pc.LongValue);
		Assert.Equal(main.FirstVisibleAddress, memory.FirstVisibleAddress);
		memory.FirstVisibleAddress = 500;
		strip.Items["TickBack"].PerformClick();
		Assert.Equal(500, memory.FirstVisibleAddress);
		status.Items["traceMode"].PerformClick();
	});

	private static void SearchTrace(MixForm form, Action<TraceSearchDialog> configure, bool cancel = false)
	{
		var menu = Find<MenuStrip>(form, "mMainMenuStrip");
		var trace = ((ToolStripMenuItem)menu.Items["traceNavigation"]).DropDownItems;
		Exception error = null;
		form.BeginInvoke(() =>
		{
			var dialog = Application.OpenForms.OfType<TraceSearchDialog>().Single();
			try
			{
				configure(dialog);
				if (!cancel) Assert.True(((Button)dialog.AcceptButton).Enabled);
			}
			catch (Exception exception) { error = exception; }
			(cancel || error != null ? dialog.CancelButton : dialog.AcceptButton).PerformClick();
		});
		trace["traceFind"].PerformClick();
		Assert.Null(error);
	}

	[Fact]
	public Task TraceFindKeepsTheLastConfirmedSearchSeparateFromNavigation() => WithForm(form =>
	{
		form.Opacity = 0;
		form.Show();
		var menu = Find<MenuStrip>(form, "mMainMenuStrip");
		var strip = Find<ToolStrip>(form, "mControlToolStrip");
		var status = Find<StatusStrip>(form, "mStatusStrip");
		var main = Find<TabControl>(form, "mMemoryTabControl").TabPages[0].Controls.OfType<MemoryEditor>().Single();
		main.Memory[0].LongValue = (42 << 18) + (2 << 6) + 48; // ENTA 42
		main.Memory[1].LongValue = (100 << 18) + (5 << 6) + 24; // STA 100
		((ToolStripMenuItem)menu.Items["mToolsToolStripMenuItem"]).DropDownItems["enableTrace"].PerformClick();
		for (int i = 0; i < 4; i++) strip.Items["mTickToolStripButton"].PerformClick();
		status.Items["traceMode"].PerformClick();
		var trace = ((ToolStripMenuItem)menu.Items["traceNavigation"]).DropDownItems;
		Assert.False(trace["tracePrevious"].Enabled);
		Assert.Empty(trace.OfType<ToolStripControlHost>());
		SearchTrace(form, dialog =>
		{
			var address = Find<LongValueTextBox>(dialog, "traceAddress");
			var memory = Find<ComboBox>(dialog, "traceMemory");
			Assert.Same(memory.Parent, Assert.IsType<GroupBox>(address.Parent));
			Assert.Equal(-3999, address.MinValue);
			Assert.Equal(3999, address.MaxValue);
			address.Focus();
			address.SelectAll();
			address.SelectedText = "-4000";
			Assert.Equal(GuiSettings.GetColor(GuiSettings.EditingText), address.ForeColor);
			PressEnterInAddress();
			Assert.Equal(-3999, address.LongValue);
			Assert.Equal("-3999", address.Text);
			memory.Focus();
			memory.SelectedIndex = 1;
			Assert.Equal(0, address.MinValue);
			Assert.Equal(0, address.LongValue);
			address.Focus();
			address.SelectAll();
			address.SelectedText = "9999";
			PressEnterInAddress();
			Assert.Equal(address.MaxValue, address.LongValue);
			memory.SelectedIndex = 0;
			address.Focus();
			address.SelectAll();
			address.SelectedText = "100";
			PressEnterInAddress();
			Assert.Equal(100, dialog.Criteria.Location.Address);

			void PressEnterInAddress()
			{
				const int WM_KEYDOWN = 0x100;
				var enter = Message.Create(address.Handle, WM_KEYDOWN, (int)Keys.Enter, 0);
				Assert.True(address.PreProcessMessage(ref enter));
				Assert.Equal(DialogResult.None, dialog.DialogResult);
				Assert.True(address.Focused);
				Assert.Equal(GuiSettings.GetColor(GuiSettings.RenderedText), address.ForeColor);
			}
		});
		Assert.Equal("Tick 3", status.Items["traceStatus"].Text);
		SearchTrace(form, dialog =>
		{
			Find<RadioButton>(dialog, "findRegister").Checked = true;
			Assert.False(Find<LongValueTextBox>(dialog, "traceAddress").Visible);
			string[] names = ["rA", "rI1", "rI2", "rI3", "rI4", "rI5", "rI6", "rX", "rJ", "CI", "OV"];
			for (int i = 0; i < names.Length; i++)
			{
				var option = Find<RadioButton>(dialog, "trace" + names[i]);
				Assert.True(option.Visible);
				Assert.IsType<GroupBox>(option.Parent);
				option.PerformClick();
				Assert.Equal(i, dialog.Criteria.Register);
			}
		}, cancel: true);
		trace["traceFirst"].PerformClick();
		trace["traceNext"].PerformClick();
		Assert.Equal("Tick 3", status.Items["traceStatus"].Text);
		SearchTrace(form, dialog =>
		{
			Find<RadioButton>(dialog, "findRegister").Checked = true;
			Find<RadioButton>(dialog, "findExecution").Checked = true;
			Find<LongValueTextBox>(dialog, "traceAddress").Text = "1";
			Find<RadioButton>(dialog, "traceBackwards").Checked = true;
		});
		Assert.Equal("Tick 1", status.Items["traceStatus"].Text);
		trace["traceFirst"].PerformClick();
		SearchTrace(form, dialog =>
		{
			Find<RadioButton>(dialog, "findRegister").Checked = true;
			Find<RadioButton>(dialog, "traceForwards").Checked = true;
		});
		Assert.Equal("Tick 1", status.Items["traceStatus"].Text);
		status.Items["traceMode"].PerformClick();
	});

	[Fact]
	public Task StateArrowsVisitEveryStateRegardlessOfTraceSearch() => WithForm(form =>
	{
		form.Opacity = 0;
		form.Show();
		var strip = Find<ToolStrip>(form, "mControlToolStrip");
		var status = Find<StatusStrip>(form, "mStatusStrip");
		var menu = Find<MenuStrip>(form, "mMainMenuStrip");
		var main = Find<TabControl>(form, "mMemoryTabControl").TabPages[0].Controls.OfType<MemoryEditor>().Single();
		main.Memory[0].LongValue = (100 << 18) + (18 << 6) + 37; // OUT 100(18)
		((ToolStripMenuItem)menu.Items["mToolsToolStripMenuItem"]).DropDownItems["enableTrace"].PerformClick();
		for (int i = 0; i < 3; i++) strip.Items["mTickToolStripButton"].PerformClick();
		status.Items["traceMode"].PerformClick();

		var trace = ((ToolStripMenuItem)menu.Items["traceNavigation"]).DropDownItems;
		Assert.Contains(strip.Items.OfType<ToolStripLabel>(), label => label.Text == "State:");
		Assert.Equal("Previous State", strip.Items["StateBack"].ToolTipText);
		string[] states = ["Tick 0", "Tick 1 (1/2)", "Tick 1 (2/2)", "Tick 2", "Tick 3"];
		foreach (int selection in new[] { 0, 3 }) // All events and I/O only
		{
			SearchTrace(form, dialog =>
			{
				Find<RadioButton>(dialog, "findEvent").Checked = true;
				Find<ListBox>(dialog, "traceFilter").SelectedIndex = selection;
			});
			CheckPosition(1);
			trace["traceLast"].PerformClick();
			CheckPosition(states.Length - 1);
			for (int i = states.Length - 2; i >= 0; i--)
			{
				strip.Items["StateBack"].PerformClick();
				CheckPosition(i);
			}
			for (int i = 1; i < states.Length; i++)
			{
				strip.Items["StateNext"].PerformClick();
				CheckPosition(i);
			}
		}

		trace["tracePrevious"].PerformClick();
		CheckPosition(1);
		strip.Items["StateNext"].PerformClick();
		CheckPosition(2);
		SearchTrace(form, dialog =>
		{
			Find<RadioButton>(dialog, "findInputOutput").Checked = true;
			Find<ListBox>(dialog, "traceUnit").SelectedIndex = 19;
		});
		CheckPosition(1);
		status.Items["traceMode"].PerformClick();

		void CheckPosition(int index)
		{
			Assert.Equal(states[index], status.Items["traceStatus"].Text);
			Assert.Equal(index > 0, strip.Items["StateBack"].Enabled);
			Assert.Equal(index < states.Length - 1, strip.Items["StateNext"].Enabled);
		}
	});

	[Theory]
	[InlineData(1f)]
	[InlineData(1.5f)]
	public Task InspectKeepsHistoricalSymbolsAndSurvivesResize(float scale) => WithForm(form =>
	{
		form.Opacity = 0;
		form.Show();
		if (scale != 1) form.Scale(new System.Drawing.SizeF(scale, scale));
		var menu = Find<MenuStrip>(form, "mMainMenuStrip");
		var strip = Find<ToolStrip>(form, "mControlToolStrip");
		var toggle = Find<StatusStrip>(form, "mStatusStrip").Items["traceMode"];
		var symbols = Find<SymbolListView>(form, "mSymbolListView");
		var zero = new MixAssembler.Symbol.ValueSymbol("ZERO");
		zero.SetValue(MixLib.Type.Word.Signs.Negative, 0);
		symbols.AddSymbol(zero);
		((ToolStripMenuItem)menu.Items["mToolsToolStripMenuItem"]).DropDownItems["enableTrace"].PerformClick();
		strip.Items["mTickToolStripButton"].PerformClick();
		symbols.AddSymbol(new MixAssembler.Symbol.ValueSymbol("LATER"));

		toggle.PerformClick();
		form.Size = form.MinimumSize;
		Application.DoEvents();
		Assert.True(toggle.Visible);
		var old = Find<SymbolListView>(form, "traceSymbols");
		Assert.Equal(MixLib.Type.Word.Signs.Negative, old.Symbols["ZERO"].GetSign(0));
		Assert.Null(old.Symbols["LATER"]);
		Assert.False(menu.Items.Find("mOpenProgramToolStripMenuItem", true).Single().Enabled);
		var historical = Find<MemoryEditor>(form, "traceMain");
		form.Width += 160;
		form.Height += 100;
		Application.DoEvents();
		Assert.True(historical.Width > 0);
		Assert.True(Find<ListView>(form, "traceTransfers").Visible);
		toggle.PerformClick();
		Assert.True(historical.IsDisposed);
		Assert.True(old.IsDisposed);
		Assert.True(symbols.Visible);

		strip.Items["mTickToolStripButton"].PerformClick();
		toggle.PerformClick();
		Assert.NotNull(Find<SymbolListView>(form, "traceSymbols").Symbols["LATER"]);
		toggle.PerformClick();
	});

	private static void CheckScrolling(ListView list)
	{
		for (int i = 0; i < 30; i++) list.Items.Add(i.ToString());
		list.EnsureVisible(list.Items.Count - 1);
		Assert.True(list.TopItem.Index > 0);
		Assert.False(Assert.Single(list.Controls.OfType<VScrollBar>()).Visible);
		list.Items.Clear();
		Assert.True(Assert.Single(list.Controls.OfType<VScrollBar>()).Visible);
	}

	[Fact]
	public Task MainWindowSuppliesMixEmulIconToWindows() => WithForm(form =>
	{
		const int WM_GETICON = 0x007F, IconBig = 1, IconSmall = 0;
		var icon = form.Icon;
		form.Opacity = 0;
		form.Show();
		Application.DoEvents();
		Assert.Same(icon, form.Icon);
		Assert.True(form.ShowIcon && form.ShowInTaskbar);
		Assert.Equal(form.Icon.Handle, SendMessageW(form.Handle, WM_GETICON, IconBig, 0));
		Assert.NotEqual(0, SendMessageW(form.Handle, WM_GETICON, IconSmall, 0));
	});

	[Fact]
	public Task FileMenuOffersSeparateNewAndOpenShortcuts() => WithForm(form =>
	{
		var menu = Find<MenuStrip>(form, "mMainMenuStrip");
		var file = Assert.IsType<ToolStripMenuItem>(menu.Items["mFileToolStripMenuItem"]);
		var create = Assert.IsType<ToolStripMenuItem>(file.DropDownItems[0]);
		var open = Assert.IsType<ToolStripMenuItem>(file.DropDownItems[1]);
		Assert.Equal("&New...", create.Text);
		Assert.Equal(Keys.Control | Keys.N, create.ShortcutKeys);
		Assert.Equal("&Open...", open.Text);
		Assert.Equal(Keys.Control | Keys.O, open.ShortcutKeys);
	});

	[Theory]
	[InlineData("""{"instructions":["FIX"]}""", 2)]
	[InlineData("""{"instructions":["FIX","ADD"]}""", 1)]
	public Task ResetPreservesStartupSelectionAfterJsonChanges(string json, int tabCount) => WithForm(form =>
	{
		var tabs = Find<TabControl>(form, "mMemoryTabControl");
		var main = tabs.TabPages[0].Controls.OfType<MemoryEditor>().Single();
		var instructions = main.Memory.Instructions;
		Assert.Equal(tabCount, tabs.TabCount);
		Assert.Equal(tabCount == 2, instructions["FIX"] != null);
		Assert.Null(instructions["FLOT"]);
		Assert.NotNull(instructions["ADD"]);
		var settings = new InstructionSettings(Path.GetDirectoryName(ModuleSettings.ExtensionProgramFile));
		settings.Save("""{"instructions":["FLOT"]}""");
		Find<ToolStrip>(form, "mControlToolStrip").Items["mResetToolStripButton"].PerformClick();
		Assert.Same(instructions, main.Memory.Instructions);
		Assert.Equal(tabCount, tabs.TabCount);
	}, json);

	[Fact]
	public Task ResetKeepsSymbolEditingConnectedToMainMemory() => WithForm(form =>
	{
		var symbols = Find<SymbolListView>(form, "mSymbolListView");
		var main = Find<TabControl>(form, "mMemoryTabControl").TabPages[0].Controls.OfType<MemoryEditor>().Single();
		var previous = main.Symbols;
		Find<ToolStrip>(form, "mControlToolStrip").Items["mResetToolStripButton"].PerformClick();
		Assert.NotNull(main.Symbols);
		Assert.NotSame(previous, main.Symbols);
		Assert.Same(main.Symbols, symbols.Symbols);
	});

	[Fact]
	public Task BusyStateGuardsSymbolsAndProfilingUntilEditingResumes() => WithForm(form =>
	{
		var symbols = Find<SymbolListView>(form, "mSymbolListView");
		var menu = Find<MenuStrip>(form, "mMainMenuStrip");
		var profiling = menu.Items.Find("mProfilingEnabledMenuItem", true).Single();
		var reset = menu.Items.Find("mProfilingResetCountsMenuItem", true).Single();
		profiling.PerformClick();
		Assert.True(reset.Enabled);
		form.ReadOnly = true;
		Assert.False(Find<Control>(symbols, "mSymbolNameTextBox").Enabled);
		Assert.False(profiling.Enabled);
		Assert.False(reset.Enabled);
		form.ReadOnly = false;
		Assert.True(Find<Control>(symbols, "mSymbolNameTextBox").Enabled);
		Assert.True(profiling.Enabled);
		Assert.True(reset.Enabled);
		profiling.PerformClick();
		form.ReadOnly = true;
		form.ReadOnly = false;
		Assert.False(reset.Enabled);
	});

	[Fact]
	public Task ExtensionEditorUsesModuleAddressBounds() => WithForm(form =>
	{
		var tabs = Find<TabControl>(form, "mMemoryTabControl");
		_ = tabs.Handle;
		tabs.SelectedIndex = 1;
		Assert.Equal("Extensions", tabs.SelectedTab.Text);
		var editor = Find<MemoryEditor>(tabs, "mExtensionMemoryEditor");
		var symbols = Find<SymbolListView>(form, "mSymbolListView");
		Assert.Same(editor.Symbols, symbols.Symbols);
		Assert.Equal(editor.Memory.MinWordIndex, symbols.MemoryMinIndex);
		Assert.Equal(editor.Memory.MaxWordIndex, symbols.MemoryMaxIndex);
		int limit = ModuleSettings.ExtensionMemoryWordCount;
		Assert.Equal(limit - 1, editor.IndexedAddressCalculatorCallback(limit - 1, 0));
		Assert.Equal(InstructionHelpers.InvalidAddress, editor.IndexedAddressCalculatorCallback(limit, 0));
	});

	[Fact]
	public Task ResetFromExtensionTabReturnsToSharedMainSymbols() => WithForm(form =>
	{
		var tabs = Find<TabControl>(form, "mMemoryTabControl");
		_ = tabs.Handle;
		tabs.SelectedIndex = 1;
		Find<ToolStrip>(form, "mControlToolStrip").Items["mResetToolStripButton"].PerformClick();
		Assert.Equal(0, tabs.SelectedIndex);
		var main = tabs.SelectedTab.Controls.OfType<MemoryEditor>().Single();
		var symbols = Find<SymbolListView>(form, "mSymbolListView");
		Assert.Same(main.Symbols, symbols.Symbols);
		Assert.Equal(main.Memory.MinWordIndex, symbols.MemoryMinIndex);
		Assert.Equal(main.Memory.MaxWordIndex, symbols.MemoryMaxIndex);
	});

	[Fact]
	public Task SteppingKeepsEditorsLockedUntilTheWorkerCallback() => WithForm(form =>
	{
		var controls = Find<ToolStrip>(form, "mControlToolStrip");
		var step = controls.Items["mStepToolStripButton"];
		var tabs = Find<TabControl>(form, "mMemoryTabControl");
		_ = tabs.Handle;
		step.PerformClick();
		bool locked = form.ReadOnly && !step.Enabled;
		tabs.SelectedIndex = 1;
		var editor = Find<MemoryEditor>(tabs, "mExtensionMemoryEditor");
		bool newEditorLocked = editor.ReadOnly;
		var timeout = Stopwatch.StartNew();
		while (form.ReadOnly && timeout.Elapsed < TimeSpan.FromSeconds(3))
			Application.DoEvents();

		Assert.True(locked);
		Assert.True(newEditorLocked);
		Assert.False(form.ReadOnly);
		Assert.False(editor.ReadOnly);
		Assert.True(step.Enabled);
	});

	[Fact]
	public Task CommentSwitchControlsDiscoveryAtReset() => WithForm(form =>
	{
		string path = ModuleSettings.ExtensionProgramFile;
		var lines = File.ReadAllLines(path);
		File.WriteAllLines(path, ["* @INSTRUCTION XOR", "XOR EQU 1", .. lines]);
		var tools = (ToolStripMenuItem)Find<MenuStrip>(form, "mMainMenuStrip").Items["mToolsToolStripMenuItem"];
		Assert.DoesNotContain(tools.DropDownItems.OfType<ToolStripMenuItem>(), item => item.Text.Contains("Discover") || item.Text.Contains("Reload"));
		using var dialog = form.CreateInstructionSettingsForm();
		var discovery = Find<CheckBox>(dialog, "discoverInstructions");
		var memory = Find<TabControl>(form, "mMemoryTabControl").TabPages[0].Controls.OfType<MemoryEditor>().Single().Memory;
		var reset = Find<ToolStrip>(form, "mControlToolStrip").Items["mResetToolStripButton"];
		Assert.False(discovery.Checked);
		Assert.Null(memory.Instructions["XOR"]);
		discovery.Checked = true;
		reset.PerformClick();
		Assert.NotNull(memory.Instructions["XOR"]);
		using var reopened = form.CreateInstructionSettingsForm();
		var persisted = Find<CheckBox>(reopened, "discoverInstructions");
		Assert.True(persisted.Checked);
		persisted.Checked = false;
		reset.PerformClick();
		Assert.Null(memory.Instructions["XOR"]);
	});

	[Fact]
	public Task FailedModuleReloadOnResetLeavesNoStaleSymbols() => WithForm(form =>
	{
		var tabs = Find<TabControl>(form, "mMemoryTabControl");
		_ = tabs.Handle;
		tabs.SelectedIndex = 1;
		var editor = Find<MemoryEditor>(tabs, "mExtensionMemoryEditor");
		Assert.NotNull(editor.Symbols["FLOT"]);
		Assert.Equal(7, editor.Memory[0].LongValue);
		var main = tabs.TabPages[0].Controls.OfType<MemoryEditor>().Single().Memory;
		var original = File.ReadAllLines(ModuleSettings.ExtensionProgramFile);
		File.WriteAllLines(ModuleSettings.ExtensionProgramFile, [" BADOP", " END 0"]);
		Find<ToolStrip>(form, "mControlToolStrip").Items["mResetToolStripButton"].PerformClick();
		tabs.SelectedIndex = 1;

		Assert.Equal(0, editor.Memory[0].LongValue);
		Assert.Null(editor.Symbols?["FLOT"]);
		Assert.Null(main.Instructions["FLOT"]);
		Assert.NotNull(main.Instructions["ADD"]);
		using var dialog = form.CreateInstructionSettingsForm();
		Assert.Equal("No module loaded", Find<TextBox>(dialog, "modulePath").Text);
		Assert.Same(editor.Symbols, Find<SymbolListView>(form, "mSymbolListView").Symbols);

		File.WriteAllLines(ModuleSettings.ExtensionProgramFile, original);
		Find<ToolStrip>(form, "mControlToolStrip").Items["mResetToolStripButton"].PerformClick();
		Assert.NotNull(main.Instructions["FLOT"]);
		Assert.NotNull(editor.Symbols["FLOT"]);
	});
}
