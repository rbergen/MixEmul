using System.Threading.Tasks;
using MixLib.Instruction;
using MixLib.Modules;

namespace MixLib.Tests;

public class ExecutionRunnerTests
{
	[Theory]
	[InlineData(false, 2)]
	[InlineData(true, 1)]
	public async Task RunToHaltRespectsAttachmentAndCallbackContinuation(bool detached, int expectedCallbacks)
	{
		using var machine = new Mix { RunDetached = detached };
		// Start with two NOPs so an attached run pauses before HLT.
		machine.Memory[2][MixInstruction.OpcodeByte] = 5;
		machine.Memory[2][MixInstruction.FieldSpecByte] = 2;
		var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		int callbacks = 0;
		int firstPause = -1;
		machine.StepPerformed += (_, _) =>
		{
			callbacks++;
			if (callbacks == 1)
				firstPause = machine.ProgramCounter;

			if (machine.IsRunning)
				machine.ContinueRun(TimeSpan.FromSeconds(10));
			else
				completed.TrySetResult();
		};

		machine.StartRun();
		await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));

		callbacks.Should().Be(expectedCallbacks);
		firstPause.Should().Be(detached ? 2 : 1);
		machine.Status.Should().Be(ModuleBase.RunStatus.Idle);
		machine.TickCounter.Should().Be(13);
	}

	[Fact]
	public async Task StopBeforeQueuedContinuationAcknowledgesWithoutExecutingAnotherInstruction()
	{
		using var machine = new Mix { RunDetached = false };
		var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		int callbacks = 0;
		machine.StepPerformed += (_, _) =>
		{
			if (++callbacks == 1)
			{
				// The worker cannot consume this request until the callback returns.
				machine.ContinueRun();
				machine.RequestStop(false);
			}
			else
				completed.TrySetResult();
		};

		machine.StartRun();
		await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));

		machine.Status.Should().Be(ModuleBase.RunStatus.Idle);
		machine.ProgramCounter.Should().Be(1);
		machine.TickCounter.Should().Be(1);
	}

	[Fact]
	public async Task StepCallbackCanScheduleTheNextStep()
	{
		using var machine = new Mix();
		var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		machine.StepPerformed += (_, _) =>
		{
			if (machine.ProgramCounter == 1)
				machine.StartStep();
			else
				completed.TrySetResult();
		};

		machine.StartStep();
		await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));

		machine.ProgramCounter.Should().Be(2);
		machine.TickCounter.Should().Be(2);
	}
}
