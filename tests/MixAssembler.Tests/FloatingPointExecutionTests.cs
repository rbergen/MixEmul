using MixLib.Interrupts;
using MixLib;
using MixLib.Modules;

namespace MixAssembler.Tests;

public class FloatingPointExecutionTests
{
	[Theory]
	[InlineData(ModuleBase.RunMode.Normal, 0)]
	[InlineData(ModuleBase.RunMode.Control, 0)]
	[InlineData(ModuleBase.RunMode.Control, -20)]
	public void ReturnPreservesCallerModeAndAdvancesFromTheCallSite(ModuleBase.RunMode mode, int address)
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		LoadCall(machine, " ENTA 42");
		machine.Mode = mode;
		machine.Memory[address].LongValue = machine.Memory[0].LongValue;
		machine.ProgramCounter = address;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);

		machine.Mode.Should().Be(mode);
		machine.ProgramCounter.Should().Be(address + 1);
		machine.Registers.RA.LongValue.Should().Be(42);
		machine.Registers.RX.LongValue.Should().Be(-17);
	}

	[Fact]
	public void FailedCallRestoresCallerRegistersAndLeavesProgramCounterAtCall()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		LoadCall(machine, " LDA 3999,1");
		machine.Registers.RI1.LongValue = 1;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.RuntimeError);

		machine.ProgramCounter.Should().Be(0);
		machine.Mode.Should().Be(ModuleBase.RunMode.Normal);
		machine.Registers.RX.LongValue.Should().Be(-17);
	}

	private static void LoadCall(Mix machine, string operation)
	{
		var routine = Assembler.Assemble([" ORIG 2", "FLOT ENTX 5", operation, "EXIT NOP", " END 0"]);
		var program = Assembler.Assemble([" FLOT", " END 0"]);
		routine.Findings.ContainsErrors.Should().BeFalse();
		program.Findings.ContainsErrors.Should().BeFalse();
		machine.FloatingPointModule.LoadInstructionInstances(routine.Instances, routine.Symbols).Should().BeTrue();
		machine.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
		machine.Registers.RX.LongValue = -17;
	}

	[Fact]
	public void InterleavedCallsEnterTheirOwnFloatingPointModules()
	{
		using var first = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		using var second = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		// A one-instruction subroutine makes entry and return observable on consecutive ticks.
		var routine = Assembler.Assemble([" ORIG 2", "FLOT NOP", "EXIT NOP", " END 0"]);
		var program = Assembler.Assemble([" FLOT", " END 0"]);

		foreach (var machine in new[] { first, second })
		{
			machine.FloatingPointModule.LoadInstructionInstances(routine.Instances, routine.Symbols).Should().BeTrue();
			machine.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
			machine.Tick();
			machine.Tick();
			machine.Tick();
			machine.Mode.Should().Be(ModuleBase.RunMode.Module);
			machine.FloatingPointModule.ProgramCounter.Should().Be(3);
		}

		first.Tick();
		second.Tick();
		first.ProgramCounter.Should().Be(1);
		second.ProgramCounter.Should().Be(1);
	}

	private static void PauseInsideCall(Mix machine, ModuleBase.RunMode mode = ModuleBase.RunMode.Normal)
	{
		LoadCall(machine, " ENTA 42");
		machine.Mode = mode;
		machine.Registers.RA.LongValue = 31;
		for (int tick = 0; tick < 3; tick++)
			machine.Tick();

		machine.RequestStop(false);
		machine.Mode.Should().Be(ModuleBase.RunMode.Module);
		machine.Registers.RX.LongValue.Should().Be(5);
	}

	[Theory]
	[InlineData("load")]
	[InlineData("module reset")]
	[InlineData("disable")]
	[InlineData("redirect")]
	[InlineData("change mode")]
	public void AbandoningCallRestoresControlCaller(string action)
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		PauseInsideCall(machine, ModuleBase.RunMode.Control);
		var program = Assembler.Assemble([" ENTA 7", " END 0"]);
		switch (action)
		{
			case "load":
				machine.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
				break;
			case "module reset":
				machine.FloatingPointModule.Reset();
				break;
			case "disable":
				machine.SetFloatingPointModuleEnabled(false);
				break;
			case "change mode":
				machine.Mode = ModuleBase.RunMode.Control;
				break;
			case "redirect":
				machine.ProgramCounter = 50;
				break;
		}

		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
		machine.Registers.RX.LongValue.Should().Be(-17);
		machine.Registers.RA.LongValue.Should().Be(31);
		machine.TickCounter.Should().Be(3);
	}

	[Fact]
	public void ModuleReloadDuringCallIsRejectedWithoutAbandoningIt()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		PauseInsideCall(machine);
		var program = Assembler.Assemble(["FLOT ENTA 7", "EXIT NOP", " END 0"]);
		machine.FloatingPointModule.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeFalse();
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.Registers.RA.LongValue.Should().Be(42);
	}

	[Fact]
	public void MachineResetClearsModuleExecutionWithoutRestoringOldRegisters()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		PauseInsideCall(machine);
		machine.Reset();

		machine.Mode.Should().Be(ModuleBase.RunMode.Normal);
		machine.Registers.RA.LongValue.Should().Be(0);
		machine.Registers.RX.LongValue.Should().Be(0);
		machine.FloatingPointModule.Status.Should().Be(ModuleBase.RunStatus.Idle);
		machine.FloatingPointModule.ProgramCounter.Should().Be(0);
		machine.TickCounter.Should().Be(0);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void StopAndRejectedLoadAllowTheSameCallToResume(bool rejectLoad)
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		PauseInsideCall(machine);
		if (rejectLoad)
		{
			var invalid = Assembler.Assemble([" ORIG 4000", " END 0"]);
			machine.LoadInstructionInstances(invalid.Instances, invalid.Symbols).Should().BeFalse();
		}

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.Mode.Should().Be(ModuleBase.RunMode.Normal);
		machine.Registers.RX.LongValue.Should().Be(-17);
		machine.Registers.RA.LongValue.Should().Be(42);
		machine.TickCounter.Should().Be(3);
	}

	[Fact]
	public void ReplacingPausedCallExecutesTheNewInstructionWithCallerRegisters()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		PauseInsideCall(machine, ModuleBase.RunMode.Control);
		var edit = Assembler.AssembleInstruction("INCA 1", 0);
		var replacement = edit.Instance.Should().BeOfType<MixLib.Instruction.MixInstruction.Instance>().Which;
		machine.Memory[0].LongValue = replacement.InstructionWord.LongValue;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);

		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
		machine.ProgramCounter.Should().Be(1);
		machine.Registers.RA.LongValue.Should().Be(32);
		machine.Registers.RX.LongValue.Should().Be(-17);
		machine.TickCounter.Should().Be(4);
	}

	[Fact]
	public void LoadingMainProgramPreservesIndependentModuleEntryPoint()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		machine.FloatingPointModule.ProgramCounter = 7;
		var program = Assembler.Assemble([" NOP", " END 0"]);
		machine.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
		machine.FloatingPointModule.ProgramCounter.Should().Be(7);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void OnlyFullResetDiscardsQueuedInterruptWhenAbandoningCall(bool reset)
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		PauseInsideCall(machine);
		machine.QueueInterrupt(new Interrupt(Interrupt.Types.Timer));
		if (reset)
			machine.Reset();
		else
		{
			var program = Assembler.Assemble([" ENTA 7", " END 0"]);
			machine.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
		}

		machine.Tick();
		machine.Mode.Should().Be(reset ? ModuleBase.RunMode.Normal : ModuleBase.RunMode.Control);
		machine.ProgramCounter.Should().Be(reset ? 1 : -10);
	}
}
