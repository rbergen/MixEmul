using MixAssembler;
using MixLib.Interrupts;
using MixLib.Modules;

namespace MixLib.Tests.Execution;

public class InterruptTimingTests
{
	[Fact]
	public void InterruptReturnUsesTheAddressMagnitudeInNormalMemory()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("INT 0");
		machine.FullMemory[-12].LongValue = machine.Memory[0].LongValue;
		machine.StepInstruction();
		machine.Registers.SaveToMemory(machine.FullMemory, -9, -123);

		machine.StepInstruction();

		machine.Mode.Should().Be(ModuleBase.RunMode.Normal);
		machine.ProgramCounter.Should().Be(123);
	}

	[Fact]
	public void InterruptQueuedAfterLoadPrecedesTheFirstInstruction()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("ENTA 42");
		machine.QueueInterrupt(new Interrupt(Interrupt.Types.Timer));

		machine.StepInstruction();

		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
		machine.ProgramCounter.Should().Be(-10);
		machine.Registers.RA.LongValue.Should().Be(0);
		machine.TickCounter.Should().Be(1);
	}

	[Fact]
	public void PendingInterruptWaitsForEveryWordOfMove()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("MOVE 100(2)");
		machine.Registers.RI1.LongValue = 200;
		machine.Memory[101].LongValue = 42;
		machine.Tick();
		machine.QueueInterrupt(new Interrupt(Interrupt.Types.Timer));

		machine.StepInstruction();
		machine.Mode.Should().Be(ModuleBase.RunMode.Normal);
		machine.ProgramCounter.Should().Be(1);
		machine.Memory[201].LongValue.Should().Be(42);
		machine.Registers.RI1.LongValue.Should().Be(202);

		machine.Tick();
		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
	}

	[Fact]
	public void TimerInterruptOccursOnlyWhenCountdownReachesZero()
	{
		using var machine = Mix.CreateSynchronous();
		var timer = machine.FullMemory[-10];
		timer.LongValue = 2;

		for (int tick = 0; tick < 999; tick++)
			machine.Tick();
		timer.LongValue.Should().Be(2);
		machine.Tick();
		timer.LongValue.Should().Be(1);

		for (int tick = 0; tick < 1000; tick++)
			machine.Tick();
		machine.Mode.Should().Be(ModuleBase.RunMode.Normal);
		timer.LongValue.Should().Be(0);
		machine.ProgramCounter.Should().Be(2000);

		machine.Tick();
		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
		machine.ProgramCounter.Should().Be(-10); // NOP at the timer vector (-11).
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void NonpositiveClockStillDecrementsWithoutInterrupting(int initial)
	{
		using var machine = Mix.CreateSynchronous();
		machine.FullMemory[-10].LongValue = initial;
		for (int tick = 0; tick < 1001; tick++)
			machine.Tick();

		machine.FullMemory[-10].LongValue.Should().Be(initial - 1);
		machine.Mode.Should().Be(ModuleBase.RunMode.Normal);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ReturnDefersInterruptsForExactlyOneNormalInstruction(bool queuedInControlMode)
	{
		using var machine = Mix.CreateSynchronous();
		var result = Assembler.Assemble([" INT 0", " LDA 100", " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
		machine.FullMemory[-12].LongValue = machine.Memory[0].LongValue;
		machine.Memory[100].LongValue = 42;

		machine.StepInstruction();
		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
		if (queuedInControlMode)
			machine.QueueInterrupt(new Interrupt(Interrupt.Types.Timer));
		machine.StepInstruction();
		machine.Mode.Should().Be(ModuleBase.RunMode.Normal);

		machine.Tick();
		machine.ProgramCounter.Should().Be(1);
		machine.Tick();
		machine.Registers.RA.LongValue.Should().Be(42);
		machine.ProgramCounter.Should().Be(2);

		if (!queuedInControlMode)
			machine.QueueInterrupt(new Interrupt(Interrupt.Types.Timer));
		machine.Tick();
		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
		machine.ProgramCounter.Should().Be(-10);
	}

	[Fact]
	public void ResettingDisplayedTicksDoesNotPostponeTimerInterrupt()
	{
		using var machine = Mix.CreateSynchronous();
		machine.FullMemory[-10].LongValue = 1;
		for (int tick = 0; tick < 999; tick++)
			machine.Tick();

		machine.ResetTickCounter();
		machine.Tick();
		machine.TickCounter.Should().Be(1);
		machine.FullMemory[-10].LongValue.Should().Be(0);
		machine.Tick();
		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
	}

	[Fact]
	public void MachineResetRestartsTheTimerInterval()
	{
		using var machine = Mix.CreateSynchronous();
		machine.Tick();
		machine.Reset();
		machine.FullMemory[-10].LongValue = 1;
		for (int tick = 0; tick < 999; tick++)
			machine.Tick();
		machine.FullMemory[-10].LongValue.Should().Be(1);
		machine.Tick();
		machine.FullMemory[-10].LongValue.Should().Be(0);
	}

	[Fact]
	public void RedirectingProgramCounterAbandonsPartialInstructionBeforeInterruptDispatch()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("MUL 10");
		machine.Tick();
		machine.ProgramCounter = 50;
		machine.QueueInterrupt(new Interrupt(Interrupt.Types.Timer));
		machine.Tick();

		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
		machine.ProgramCounter.Should().Be(-10);
	}

	[Fact]
	public void TimerInterruptWaitsForTheLastTickOfMultiply()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("MUL 10");
		machine.Tick();
		machine.QueueInterrupt(new Interrupt(Interrupt.Types.Timer));
		machine.StepInstruction();
		machine.TickCounter.Should().Be(10);
		machine.ProgramCounter.Should().Be(1);
		machine.Tick();
		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
	}
}
