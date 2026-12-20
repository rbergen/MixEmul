using System;
using MixGui.Components;
using MixLib;
using MixLib.Modules;

namespace MixGui;

internal sealed class ProgramCounterView
{
	private readonly Mix machine;
	private readonly MemoryEditor main;
	private readonly LongValueTextBox counter;
	private readonly ToolStripCycleButton mode;
	private bool refreshing;

	public event Action CallerRestored;

	public ProgramCounterView(Mix machine, MemoryEditor main, LongValueTextBox counter, ToolStripCycleButton mode)
	{
		this.machine = machine;
		this.main = main;
		this.counter = counter;
		this.mode = mode;

		var control = mode.AddStep(ModuleBase.RunMode.Control);
		var normal = mode.AddStep(ModuleBase.RunMode.Normal, control);
		mode.AddStep(ModuleBase.RunMode.Module, normal);
		control.NextStep = normal;

		counter.ValueChanged += (_, args) => SelectAddress(main, (int)args.NewValue);
		mode.ValueChanged += (_, _) =>
		{
			if (refreshing || !mode.Enabled)
				return;

			bool inModule = machine.Mode == ModuleBase.RunMode.Module;
			machine.Mode = (ModuleBase.RunMode)mode.Value;
			RefreshAfterEdit(inModule);
		};
	}

	public void SelectAddress(MemoryEditor editor, int address)
	{
		if (refreshing || editor.ReadOnly)
			return;

		if (editor == main)
		{
			bool inModule = machine.Mode == ModuleBase.RunMode.Module;
			machine.ProgramCounter = address;
			RefreshAfterEdit(inModule);
		}
		else if (machine.FloatingPointModule is { } module)
		{
			module.ProgramCounter = address;
			UpdateMarker(editor, module.ProgramCounter);
		}
	}

	private void RefreshAfterEdit(bool inModule)
	{
		RefreshMain();
		if (inModule && machine.Mode != ModuleBase.RunMode.Module)
			CallerRestored?.Invoke();
	}

	public void RefreshMain()
	{
		// Changing the bounds can raise ValueChanged before the new PC is displayed.
		refreshing = true;
		try
		{
			counter.MinValue = machine.Memory.MinWordIndex;
			counter.MaxValue = machine.Memory.MaxWordIndex;
			counter.LongValue = machine.ProgramCounter;
			mode.Value = machine.Mode;
			UpdateMarker(main, machine.ProgramCounter, machine.IsError);
		}
		finally
		{
			refreshing = false;
		}
	}

	public void UpdateMarker(MemoryEditor editor, int address, bool forceVisible = false)
	{
		bool follow = forceVisible || editor.IsAddressVisible(editor.MarkedAddress);
		editor.MarkedAddress = address;
		if (follow)
			editor.MakeAddressVisible(address, machine.Status == ModuleBase.RunStatus.Idle);
	}
}
