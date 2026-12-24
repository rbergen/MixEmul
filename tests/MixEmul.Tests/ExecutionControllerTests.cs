using System;
using System.Threading;
using System.Threading.Tasks;
using MixGui;
using MixLib;
using MixLib.Instruction;
using MixLib.Modules;
using Xunit;

namespace MixEmul.Tests;

public class ExecutionControllerTests
{
	[Fact]
	public void FailedDeviceSaveBlocksRunLoaderStepAndTick()
	{
		using var machine = new Mix();
		int saves = 0;
		var controller = new ExecutionController(machine, () => { saves++; return false; });
		machine.Memory[0].LongValue = 42;
		controller.Run();
		controller.Run(prepareLoader: true);
		controller.Step();
		controller.Tick();
		Assert.Equal(4, saves);
		Assert.False(controller.Busy);
		Assert.False(machine.IsExecuting);
		Assert.Equal(42, machine.Memory[0].LongValue);
		Assert.Equal(0, machine.TickCounter);
	}

	[Theory]
	[InlineData(false, ModuleBase.RunStatus.Idle)]
	[InlineData(true, ModuleBase.RunStatus.InvalidInstruction)]
	public async Task StepRefreshesWithInstructionOutcome(bool invalid, ModuleBase.RunStatus expected)
	{
		using var pending = new SemaphoreSlim(0);
		using var machine = new Mix();
		var controller = new ExecutionController(machine);
		machine.StepPerformed += (_, _) => pending.Release();
		if (invalid)
		{
			machine.Memory[0][MixInstruction.OpcodeByte] = 6;
			machine.Memory[0][MixInstruction.IndexByte] = 7;
		}

		controller.Step();
		Assert.True(await pending.WaitAsync(TimeSpan.FromSeconds(5)), "Timed out waiting for StepPerformed.");
		Assert.True(controller.Busy);
		controller.StepPerformed(() =>
		{
			Assert.Equal(expected, machine.Status);
			machine.NeutralizeStatus();
		});
		Assert.False(controller.Busy);
		Assert.Equal(ModuleBase.RunStatus.Idle, machine.Status);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ImmediateStopAndResumePreserveRecordedBoundaries(bool detached)
	{
		using var pending = new SemaphoreSlim(0);
		using var machine = new Mix { RunDetached = detached };
		machine.Memory[0].LongValue = 39; // JMP 0
		machine.Trace.Enabled = true;
		var controller = new ExecutionController(machine);
		machine.StepPerformed += (_, _) => pending.Release();
		for (int i = 0; i < 20; i++)
		{
			controller.Run();
			controller.Stop();
			Assert.True(await pending.WaitAsync(TimeSpan.FromSeconds(5)));
			controller.StepPerformed(() => { });
			Assert.False(controller.Busy);
			if (machine.Trace.History is { } history)
				Assert.Equal(machine.TickCounter, history.Last);
		}
		controller.Tick();
		Assert.Equal(machine.TickCounter, machine.Trace.History.Last);
	}

	[Fact]
	public async Task StopKeepsControlsLockedUntilPendingRefreshAndAllowsRestart()
	{
		using var pending = new SemaphoreSlim(0);
		using var machine = new Mix { RunDetached = false };
		var controller = new ExecutionController(machine);
		machine.StepPerformed += (_, _) => pending.Release();

		controller.Run();
		Assert.True(await pending.WaitAsync(TimeSpan.FromSeconds(5)), "Timed out waiting for StepPerformed.");
		controller.Stop();
		controller.Step();
		Assert.True(controller.Busy);
		Assert.Equal(ModuleBase.RunStatus.Idle, machine.Status);
		controller.StepPerformed(() => { });
		Assert.False(controller.Busy);

		controller.Step();
		Assert.True(await pending.WaitAsync(TimeSpan.FromSeconds(5)), "Timed out waiting for StepPerformed.");
		controller.StepPerformed(() => { });
		Assert.Equal(2, machine.ProgramCounter);
		Assert.False(controller.Busy);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RunContinuesUntilHaltCompletes(bool detached)
	{
		using var pending = new SemaphoreSlim(0);
		using var machine = new Mix { RunDetached = detached };
		var controller = new ExecutionController(machine);
		machine.StepPerformed += (_, _) => pending.Release();
		machine.Memory[2][MixInstruction.OpcodeByte] = 5;
		machine.Memory[2][MixInstruction.FieldSpecByte] = 2;

		controller.Run();
		int refreshes = 0;
		while (controller.Busy && refreshes < 10)
		{
			Assert.True(await pending.WaitAsync(TimeSpan.FromSeconds(5)), "Timed out waiting for StepPerformed.");
			controller.StepPerformed(() => refreshes++);
		}

		Assert.False(controller.Busy);
		Assert.Equal(detached, refreshes == 1);
		Assert.Equal(ModuleBase.RunStatus.Idle, machine.Status);
		Assert.Equal(13L, machine.TickCounter);
	}
}
