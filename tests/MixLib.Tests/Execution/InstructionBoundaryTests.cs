using System;
using System.Collections;
using System.Threading.Tasks;
using MixLib.Interrupts;
using MixLib.Misc;
using MixLib.Modules;
using MixLib.Settings;

namespace MixLib.Tests.Execution;

[CollectionDefinition("Execution profiling", DisableParallelization = true)]
public class ExecutionProfilingCollection { }

[Collection("Execution profiling")]
public class InstructionBoundaryTests
{
	[Theory]
	[InlineData("SLA 1", 2, 1)]
	[InlineData("MOVE 100(2)", 5, 1)]
	[InlineData("JMP 0", 1, 0)]
	public async Task ResumeFromBreakpointStopsOnlyAfterInstructionCompletes(string instruction, int ticks, int nextAddress)
	{
		using var machine = new Mix { RunDetached = true, BreakpointManager = new Breakpoints(0, 1) };
		machine.LoadInstruction(instruction);
		machine.Registers.RI1.LongValue = 200;
		var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		machine.StepPerformed += (_, _) => stopped.TrySetResult();

		machine.StartRun();
		await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));

		machine.Status.Should().Be(ModuleBase.RunStatus.BreakpointReached);
		machine.TickCounter.Should().Be(ticks);
		machine.ProgramCounter.Should().Be(nextAddress);
	}

	[Theory]
	[InlineData("MOVE 100(2)", 5)]
	[InlineData("SLA 1", 2)]
	[InlineData("JMP 0", 1)]
	[InlineData("HLT", 10)]
	[InlineData("INT 0", 2)]
	public void ProfilingCountsOneExecutionAcrossAllTicks(string instruction, int ticks)
	{
		bool original = ExecutionSettings.ProfilingEnabled;
		try
		{
			ExecutionSettings.ProfilingEnabled = true;
			using var machine = Mix.CreateSynchronous();
			machine.LoadInstruction(instruction);
			machine.Registers.RI1.LongValue = 200;
			var word = machine.Memory[0];
			machine.StepInstruction();
			word.ProfilingTickCount.Should().Be(ticks);
			word.ProfilingExecutionCount.Should().Be(1);
		}
		finally
		{
			ExecutionSettings.ProfilingEnabled = original;
		}
	}

	[Theory]
	[InlineData(-11)]
	[InlineData(-36)]
	public async Task RunStopsBeforeExecutingTheInterruptVector(int vector)
	{
		using var machine = new Mix { RunDetached = true, BreakpointManager = new Breakpoints(vector, vector + 1) };
		machine.LoadInstruction("NOP");
		machine.Tick();
		machine.QueueInterrupt(vector == -11 ? new Interrupt(Interrupt.Types.Timer) : new Interrupt(16));
		var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		machine.StepPerformed += (_, _) => stopped.TrySetResult();

		machine.StartRun();
		await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));

		machine.Status.Should().Be(ModuleBase.RunStatus.BreakpointReached);
		machine.ProgramCounter.Should().Be(vector);
		machine.TickCounter.Should().Be(1);

		stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		machine.StartRun();
		await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
		machine.Status.Should().Be(ModuleBase.RunStatus.BreakpointReached);
		machine.ProgramCounter.Should().Be(vector + 1);
		machine.TickCounter.Should().Be(2);
	}

	private sealed class Breakpoints(params int[] addresses) : IBreakpointManager
	{
		ICollection IBreakpointManager.Breakpoints => addresses;
		public bool IsBreakpointSet(int address) => Array.IndexOf(addresses, address) >= 0;
	}
}
