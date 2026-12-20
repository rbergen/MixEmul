using MixAssembler;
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

	[Theory]
	[InlineData(ModuleBase.RunMode.Normal, 0)]
	[InlineData(ModuleBase.RunMode.Control, -20)]
	public void FloatingPointTicksAndInterruptsStayWithTheCaller(ModuleBase.RunMode mode, int address)
	{
		bool original = ExecutionSettings.ProfilingEnabled;
		try
		{
			ExecutionSettings.ProfilingEnabled = true;
			using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
			var routine = Assembler.Assemble([" ORIG 2", "FLOT MUL 0", "EXIT NOP", " END 0"]);
			var module = machine.FloatingPointModule;
			module.LoadInstructionInstances(routine.Instances, routine.Symbols).Should().BeTrue();
			machine.LoadInstruction("FLOT");
			machine.Mode = mode;
			var caller = machine.Memory[address];
			caller.LongValue = machine.Memory[0].LongValue;
			machine.ProgramCounter = address;

			machine.Tick();
			machine.Tick();
			machine.Tick();
			machine.Mode.Should().Be(ModuleBase.RunMode.Module);
			caller.ProfilingExecutionCount.Should().Be(0);
			machine.QueueInterrupt(new Interrupt(Interrupt.Types.Timer));
			machine.Tick();

			machine.Mode.Should().Be(mode);
			machine.ProgramCounter.Should().Be(address + 1);
			machine.TickCounter.Should().Be(3);
			caller.ProfilingTickCount.Should().Be(3);
			caller.ProfilingExecutionCount.Should().Be(1);
			module.Memory[2].ProfilingTickCount.Should().Be(10);
			module.Memory[2].ProfilingExecutionCount.Should().Be(1);

			machine.Tick();
			machine.ProgramCounter.Should().Be(mode == ModuleBase.RunMode.Normal ? -10 : address + 2);
			machine.ResetProfilingCounts();
			caller.ProfilingExecutionCount.Should().Be(0);
			module.Memory[2].ProfilingTickCount.Should().Be(0);
		}
		finally
		{
			ExecutionSettings.ProfilingEnabled = original;
		}
	}

	private sealed class Breakpoints(params int[] addresses) : IBreakpointManager
	{
		ICollection IBreakpointManager.Breakpoints => addresses;
		public bool IsBreakpointSet(int address) => Array.IndexOf(addresses, address) >= 0;
	}
}
