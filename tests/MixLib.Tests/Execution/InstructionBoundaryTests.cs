using System;
using System.Collections;
using System.Threading.Tasks;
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
		using var machine = new Mix { RunDetached = true, BreakpointManager = new Breakpoints() };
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

	private sealed class Breakpoints : IBreakpointManager
	{
		ICollection IBreakpointManager.Breakpoints => new[] { 0, 1 };
		public bool IsBreakpointSet(int address) => address is 0 or 1;
	}
}
