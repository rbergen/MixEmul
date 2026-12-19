using System.Threading.Tasks;
using MixGui;
using MixGui.Components;
using MixLib;
using MixLib.Modules;
using Xunit;

namespace MixEmul.Tests;

public class ProgramCounterViewTests
{
	[Fact]
	public Task RefreshAfterControlModePreservesNewNormalAddress() => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		using var main = new MemoryEditor(machine.FullMemory);
		using var counter = new LongValueTextBox();
		using var mode = new ToolStripCycleButton();
		var view = new ProgramCounterView(machine, main, counter, mode);
		machine.Mode = ModuleBase.RunMode.Control;
		machine.ProgramCounter = -12;
		view.RefreshMain();
		Assert.Equal(-12, counter.LongValue);

		machine.Mode = ModuleBase.RunMode.Normal;
		machine.ProgramCounter = 137;
		view.RefreshMain();

		Assert.Equal(137, machine.ProgramCounter);
		Assert.Equal(137, main.MarkedAddress);
		Assert.Equal(137, counter.LongValue);
		Assert.Equal(0, counter.MinValue);
		Assert.Equal(ModuleBase.RunMode.Normal, mode.Value);
	});

	[Fact]
	public Task ModeChangeClampsTheCounterAndMarkerTogether() => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		using var main = new MemoryEditor(machine.FullMemory);
		using var counter = new LongValueTextBox();
		using var mode = new ToolStripCycleButton();
		var view = new ProgramCounterView(machine, main, counter, mode);
		view.RefreshMain();
		mode.Value = ModuleBase.RunMode.Control;
		view.SelectAddress(main, -10);
		Assert.Equal(-10, machine.ProgramCounter);
		mode.Value = ModuleBase.RunMode.Normal;
		Assert.Equal(0, machine.ProgramCounter);
		Assert.Equal(0, main.MarkedAddress);
		Assert.Equal(0, counter.LongValue);
	});

	[Fact]
	public Task ReadOnlyEditorsRejectChangesToBothCounters() => UiThread.Run(() =>
	{
		using var machine = Mix.CreateSynchronous();
		machine.SetFloatingPointModuleEnabled(true);
		var module = machine.FloatingPointModule;
		using var main = new MemoryEditor(machine.FullMemory) { ReadOnly = true };
		using var floating = new MemoryEditor(module.FullMemory) { ReadOnly = true };
		using var counter = new LongValueTextBox();
		using var mode = new ToolStripCycleButton();
		var view = new ProgramCounterView(machine, main, counter, mode);
		machine.ProgramCounter = 12;
		module.ProgramCounter = 5;
		view.SelectAddress(main, 20);
		view.SelectAddress(floating, 30);
		Assert.Equal(12, machine.ProgramCounter);
		Assert.Equal(5, module.ProgramCounter);

		floating.ReadOnly = false;
		view.SelectAddress(floating, 30);
		Assert.Equal(30, module.ProgramCounter);
		Assert.Equal(30, floating.MarkedAddress);
		Assert.Equal(12, machine.ProgramCounter);
	});
}
