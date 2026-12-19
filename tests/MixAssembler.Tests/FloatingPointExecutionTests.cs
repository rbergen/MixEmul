using MixLib;
using MixLib.Modules;

namespace MixAssembler.Tests;

public class FloatingPointExecutionTests
{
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
