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

	private static void LoadProgram(FloatingPointModule module, string firstLine)
	{
		var result = Assembler.Assemble([firstLine, "ACC CON 0", "PRENORM NOP", "EXIT NOP", " END 0"]);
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
