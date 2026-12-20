using MixLib.Type;
using System.Collections;
using MixAssembler;
using MixLib.Instruction;
using MixLib.Misc;
using MixLib.Modules;

namespace MixLib.Tests.Execution;

public class ModuleExecutionTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UnknownEncodingLeavesProgramCounterAtFault(bool floatingPoint)
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		ModuleBase module = floatingPoint ? LoadModule(machine) : machine;
		module.Memory[0][MixInstruction.OpcodeByte] = 6;
		module.Memory[0][MixInstruction.FieldSpecByte] = 8;

		Tick(module);

		module.Status.Should().Be(ModuleBase.RunStatus.InvalidInstruction);
		module.ProgramCounter.Should().Be(0);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AdvancingPastLastWordReportsOverflow(bool floatingPoint)
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		ModuleBase module = floatingPoint ? LoadModule(machine) : machine;
		module.ProgramCounter = module.Memory.MaxWordIndex;
		module.Memory[module.ProgramCounter].LongValue = 0;

		Tick(module);

		module.Status.Should().Be(ModuleBase.RunStatus.RuntimeError);
		module.ProgramCounter.Should().Be(module.Memory.MaxWordIndex);
	}

	[Theory]
	[InlineData(Word.Signs.Positive)]
	[InlineData(Word.Signs.Negative)]
	public void EntryBreakpointSeesSignedAccumulator(Word.Signs sign)
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		var module = machine.FloatingPointModule;
		LoadProgram(module, " NOP");
		module.BreakpointManager = new BreakpointAtTwo();
		machine.LoadInstruction("FLOT");
		machine.Registers.RA.Sign = sign;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.BreakpointReached);
		module.ProgramCounter.Should().Be(2);
		machine.Registers.RA.Sign.Should().Be(sign);
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.Registers.RA.Sign.Should().Be(sign);
	}

	[Fact]
	public void ModuleResumesFromJumpBreakpointThroughEntireMove()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		var module = new FloatingPointModule(machine);
		LoadProgram(module, " JMP 2", "FLOT MOVE 10(1)");
		module.Registers.RI1.LongValue = 11;
		module.BreakpointManager = new BreakpointAtTwo();
		module.Tick();
		module.Status.Should().Be(ModuleBase.RunStatus.BreakpointReached);

		module.Tick();
		module.Status.Should().Be(ModuleBase.RunStatus.Running);
		module.Tick();
		module.Status.Should().Be(ModuleBase.RunStatus.Running);
		module.Tick();
		module.ProgramCounter.Should().Be(3);
		module.Registers.RI1.LongValue.Should().Be(12);
	}

	[Fact]
	public void ModuleStopsAtBreakpointAfterJump()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		var module = LoadModule(machine);
		module.BreakpointManager = new BreakpointAtTwo();
		module.Tick();
		module.ProgramCounter.Should().Be(2);
		module.Status.Should().Be(ModuleBase.RunStatus.BreakpointReached);
	}

	[Fact]
	public void MissingExitReportsRuntimeError()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		var module = new FloatingPointModule(machine);
		module.Tick();
		module.Status.Should().Be(ModuleBase.RunStatus.RuntimeError);
	}

	[Fact]
	public void ReloadWithoutSymbolsPreservesEntriesUntilCleared()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		var module = LoadModule(machine);
		module.LoadInstructionInstances([], null).Should().BeFalse();
		module.Symbols["FLOT"].Should().NotBeNull();
		module.ClearProgram();
		module.Symbols["FLOT"].Should().BeNull();
		module.Tick();
		module.Status.Should().Be(ModuleBase.RunStatus.RuntimeError);
	}

	[Fact]
	public void ModuleTreatsFormerExceptionLabelsAsOrdinaryCode()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		var module = LoadModule(machine);
		LoadProgram(module, "OFLO NOP");
		module.Tick();
		module.Status.Should().Be(ModuleBase.RunStatus.Running);
		module.ProgramCounter.Should().Be(1);
	}

	[Fact]
	public void ModuleResetPreservesLoadedSymbolsAndMachineRegisters()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain(["FLOT"]));
		var module = LoadModule(machine);
		machine.Registers.RA.LongValue = -42;
		module.ProgramCounter = 2;

		module.Reset();

		module.ProgramCounter.Should().Be(0);
		module.Symbols["FLOT"].Should().NotBeNull();
		machine.Registers.RA.LongValue.Should().Be(-42);
	}

	private static FloatingPointModule LoadModule(Mix machine)
	{
		var module = new FloatingPointModule(machine);
		LoadProgram(module, " JMP 2");
		return module;
	}

	private static void LoadProgram(FloatingPointModule module, string firstLine, string entry = "FLOT NOP")
	{
		var result = Assembler.Assemble([firstLine, "ACC CON 0", entry, "EXIT NOP", " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		module.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
	}

	private static void Tick(ModuleBase module)
	{
		if (module is Mix machine)
			machine.Tick();
		else
			((FloatingPointModule)module).Tick();
	}

	private sealed class BreakpointAtTwo : IBreakpointManager
	{
		public ICollection Breakpoints => new[] { 2 };
		public bool IsBreakpointSet(int address) => address == 2;
	}
}
