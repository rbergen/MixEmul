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
		using var machine = Mix.CreateSynchronous();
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
		using var machine = Mix.CreateSynchronous();
		LoadCall(machine, " LDA 3999,1");
		machine.Registers.RI1.LongValue = 1;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.RuntimeError);

		machine.ProgramCounter.Should().Be(0);
		machine.Mode.Should().Be(ModuleBase.RunMode.Normal);
		machine.Registers.RX.LongValue.Should().Be(-17);
	}

	private static void LoadCall(Mix machine, string operation)
	{
		var routine = Assembler.Assemble(["ACC CON 0", "PRENORM NOP", "FLOT ENTX 5", operation, "EXIT NOP", " END 0"]);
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
		using var first = Mix.CreateSynchronous();
		using var second = Mix.CreateSynchronous();
		// A one-instruction subroutine makes entry and return observable on consecutive ticks.
		var routine = Assembler.Assemble(["ACC CON 0", "PRENORM NOP", "FLOT NOP", "EXIT NOP", " END 0"]);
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
}
