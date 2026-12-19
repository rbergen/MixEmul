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
		using var machine = Mix.CreateSynchronous();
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
		using var machine = Mix.CreateSynchronous();
		ModuleBase module = floatingPoint ? LoadModule(machine) : machine;
		module.ProgramCounter = module.Memory.MaxWordIndex;
		module.Memory[module.ProgramCounter].LongValue = 0;

		Tick(module);

		module.Status.Should().Be(ModuleBase.RunStatus.RuntimeError);
		module.ProgramCounter.Should().Be(module.Memory.MaxWordIndex);
	}

	[Theory]
	[InlineData(Word.Signs.Positive, Word.Signs.Negative)]
	[InlineData(Word.Signs.Negative, Word.Signs.Positive)]
	public void FloatingPointEntryPreservesEachZeroSign(Word.Signs initial, Word.Signs incoming)
	{
		using var machine = Mix.CreateSynchronous();
		var module = LoadModule(machine);
		var operand = new FullWord(incoming, 0);
		var accumulator = new FullWord(initial, 0);
		machine.Registers.RA.Sign = initial;

		module.PreparePrenorm(operand);
		machine.Registers.RA.Sign.Should().Be(incoming);

		module.PrepareCall("PRENORM", accumulator);
		machine.Registers.RA.Sign.Should().Be(initial);

		module.Memory[1].Sign = incoming;
		module.PrepareCall("PRENORM", accumulator, operand);
		module.Memory[1].Sign.Should().Be(initial);
		machine.Registers.RA.Sign.Should().Be(incoming);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void EntryBreakpointSeesThePreparedAccumulator(bool prenorm)
	{
		using var machine = Mix.CreateSynchronous();
		var module = LoadModule(machine);
		module.BreakpointManager = new BreakpointAtTwo();
		var operand = new FullWord(-42);

		bool stopped = prenorm ? module.PreparePrenorm(operand) : module.PrepareCall("PRENORM", operand);

		stopped.Should().BeTrue();
		module.Status.Should().Be(ModuleBase.RunStatus.BreakpointReached);
		module.ProgramCounter.Should().Be(2);
		machine.Registers.RA.LongValue.Should().Be(-42);
	}

	[Fact]
	public void ModuleResumesFromJumpBreakpointThroughEntireMove()
	{
		using var machine = Mix.CreateSynchronous();
		var module = new FloatingPointModule(machine);
		LoadProgram(module, " JMP 2", "PRENORM MOVE 10(1)");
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
		using var machine = Mix.CreateSynchronous();
		var module = LoadModule(machine);
		module.BreakpointManager = new BreakpointAtTwo();
		module.Tick();
		module.ProgramCounter.Should().Be(2);
		module.Status.Should().Be(ModuleBase.RunStatus.BreakpointReached);
	}

	[Fact]
	public void MissingExitReportsRuntimeError()
	{
		using var machine = Mix.CreateSynchronous();
		var module = new FloatingPointModule(machine);
		module.Tick().Should().BeFalse();
		module.Status.Should().Be(ModuleBase.RunStatus.RuntimeError);
	}

	[Fact]
	public void ReloadWithoutSymbolsDiscardsPreviousAddresses()
	{
		using var machine = Mix.CreateSynchronous();
		var module = LoadModule(machine);
		module.ValidateCall("PRENORM").Should().BeTrue();

		module.LoadInstructionInstances([], null).Should().BeTrue();
		module.Symbols.Should().BeNull();
		module.ValidateCall("PRENORM").Should().BeFalse();
		module.Tick().Should().BeFalse();
		module.Status.Should().Be(ModuleBase.RunStatus.RuntimeError);
	}

	[Fact]
	public void ReloadDropsOptionalOverflowHandlers()
	{
		using var machine = Mix.CreateSynchronous();
		var module = LoadModule(machine);
		LoadProgram(module, "OFLO NOP");
		module.Tick().Should().BeTrue();
		module.Status.Should().Be(ModuleBase.RunStatus.RuntimeError);

		LoadProgram(module, " NOP");
		module.Tick().Should().BeFalse();
		module.Status.Should().Be(ModuleBase.RunStatus.Running);
		module.ProgramCounter.Should().Be(1);
	}

	[Fact]
	public void ModuleResetPreservesLoadedSymbolsAndMachineRegisters()
	{
		using var machine = Mix.CreateSynchronous();
		var module = LoadModule(machine);
		machine.Registers.RA.LongValue = -42;
		module.ProgramCounter = 2;

		module.Reset();

		module.ProgramCounter.Should().Be(0);
		module.ValidateCall("PRENORM").Should().BeTrue();
		machine.Registers.RA.LongValue.Should().Be(-42);
	}

	private static FloatingPointModule LoadModule(Mix machine)
	{
		var module = new FloatingPointModule(machine);
		LoadProgram(module, " JMP 2");
		return module;
	}

	private static void LoadProgram(FloatingPointModule module, string firstLine, string prenorm = "PRENORM NOP")
	{
		var result = Assembler.Assemble([firstLine, "ACC CON 0", prenorm, "EXIT NOP", " END 0"]);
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
