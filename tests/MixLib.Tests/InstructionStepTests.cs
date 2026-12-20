using System.Threading.Tasks;
using MixLib.Instruction;
using MixLib.Modules;

namespace MixLib.Tests;

public class InstructionStepTests
{
	[Theory]
	[InlineData(0, 0, 0, 1, 0, 1, ModuleBase.RunStatus.Stepping)] // NOP
	[InlineData(8, 5, 2, 1, -42, 2, ModuleBase.RunStatus.Stepping)] // LDA 2
	[InlineData(39, 0, 0, 0, 0, 1, ModuleBase.RunStatus.Stepping)] // JMP 0
	[InlineData(5, 2, 0, 0, 0, 11, ModuleBase.RunStatus.Idle)] // HLT and drain
	public async Task BothEntryPointsCompleteTheSameStep(byte opcode, byte field, byte address,
		int expectedPC, long expectedA, long expectedTicks, ModuleBase.RunStatus expectedStatus)
	{
		using var synchronous = Mix.CreateSynchronous();
		using var background = new Mix();
		foreach (var machine in new[] { synchronous, background })
		{
			machine.Memory[0][1] = address;
			machine.Memory[0][MixInstruction.FieldSpecByte] = field;
			machine.Memory[0][MixInstruction.OpcodeByte] = opcode;
			machine.Memory[2].LongValue = -42;
		}

		var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		background.StepPerformed += (_, _) => completed.TrySetResult();
		background.StartStep();
		await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));

		synchronous.StepInstruction().Should().Be(expectedStatus);
		foreach (var machine in new[] { synchronous, background })
		{
			machine.Status.Should().Be(expectedStatus);
			machine.ProgramCounter.Should().Be(expectedPC);
			machine.Registers.RA.LongValue.Should().Be(expectedA);
			machine.TickCounter.Should().Be(expectedTicks);
		}
	}

	[Fact]
	public void SynchronousStepsResumeAndRejectWorkerCommands()
	{
		using var machine = Mix.CreateSynchronous();
		Assert.Throws<InvalidOperationException>(machine.StartRun);
		Assert.Throws<InvalidOperationException>(machine.StartStep);
		Assert.Throws<InvalidOperationException>(machine.ContinueRun);

		machine.StepInstruction();
		machine.StepInstruction();
		machine.ProgramCounter.Should().Be(2);

		machine.Dispose();
		Assert.Throws<ObjectDisposedException>(() => machine.StepInstruction());
	}
}
