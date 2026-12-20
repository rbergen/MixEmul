using System;
using System.IO;
using System.Linq;
using MixLib;
using MixLib.Modules;
using MixLib.Type;

namespace MixAssembler.Tests;

public class BundledProgramTests
{
	[Theory]
	[InlineData("99bottles")]
	[InlineData("easter")]
	[InlineData("echo")]
	[InlineData("hello")]
	[InlineData("loader")]
	[InlineData("permutations")]
	[InlineData("primes")]
	[InlineData("control")]
	[InlineData("floatingpoint")]
	public void ProgramAssemblesWithoutErrors(string name) => AssembleProgram(name);

	[Theory]
	[InlineData("hello", null, "MIXAL HELLO WORLD")]
	[InlineData("echo", "TEST 42", "TEST 42")]
	public void TeletypeProgramHaltsAndCompletesOutput(string name, string input, string expected)
	{
		var result = AssembleProgram(name);
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
		var terminal = machine.Devices.Teletype;
		if (input != null)
			terminal.AddInputLine(input);

		RunToHalt(machine, 1000);
		(terminal.GetOutputLine()?.TrimEnd()).Should().Be(expected);
		terminal.GetOutputLine().Should().BeNull();
	}

	[Fact]
	public void EasterPrintsOneDatePerYearFrom1975Through2050()
	{
		var result = AssembleProgram("easter");
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
		RunToHalt(machine, 100_000);

		var terminal = machine.Devices.Teletype;
		for (int year = 1975; year <= 2050; year++)
		{
			string line = terminal.GetOutputLine()?.Trim();
			line.Should().EndWith($" {year}");
			if (year == 1975)
				line.Should().Be("30 MARCH 1975");
			if (year == 2000)
				line.Should().Be("23 APRIL 2000");
			if (year == 2050)
				line.Should().Be("10 APRIL 2050");
		}

		terminal.GetOutputLine().Should().BeNull();
	}

	private const int Two = (33 << 24) + (2 << 18);
	private const int Three = (33 << 24) + (3 << 18);
	private const int Maximum = (1 << 30) - 1;

	[Theory]
	[InlineData("FADD", Three, Two, 554958848, 4)]
	[InlineData("FSUB", Three, Two, 553910272, 4)]
	[InlineData("FMUL", Three, Two, 555220992, 9)]
	[InlineData("FDIV", Three, Two, 554041344, 11)]
	[InlineData("FCMP", Three, Two, Three, 4)]
	[InlineData("FIX", Three, 0, 3, 3)]
	[InlineData("FLOT", 3, 0, Three, 3)]
	[InlineData("FADD", Maximum, Maximum, null, 4)]
	[InlineData("FMUL", 1, 1, null, 9)]
	[InlineData("FDIV", Three, 0, null, 11)]
	[InlineData("FIX", Maximum, 0, null, 3)]
	public void FloatingPointProgramReturnsOnlyDeclaredResults(string operation, int a, int v, int? expected, int ticks)
	{
		using var machine = Mix.CreateSynchronous();
		LoadFloatingPoint(machine, operation);
		var r = machine.Registers;
		r.RA.LongValue = a;
		r.RX.LongValue = -17;
		r.RI4.LongValue = 15;
		r.CompareIndicator = Registers.CompValues.Less;
		machine.Memory[100].LongValue = v;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);

		if (expected.HasValue)
			r.RA.LongValue.Should().Be(expected.Value);
		r.OverflowIndicator.Should().Be(!expected.HasValue);
		r.CompareIndicator.Should().Be(operation == "FCMP" ? Registers.CompValues.Greater : Registers.CompValues.Less);
		r.RX.LongValue.Should().Be(-17);
		r.RI4.LongValue.Should().Be(15);
		machine.Memory[100].LongValue.Should().Be(v);
		machine.ProgramCounter.Should().Be(1);
		machine.TickCounter.Should().Be(ticks);
	}

	[Theory]
	[InlineData("FADD")]
	[InlineData("FSUB")]
	[InlineData("FMUL")]
	[InlineData("FDIV")]
	[InlineData("FLOT")]
	[InlineData("FCMP")]
	[InlineData("FIX")]
	public void IncomingOverflowFaultsExceptForFix(string operation)
	{
		using var machine = Mix.CreateSynchronous();
		LoadFloatingPoint(machine, operation);
		machine.Mode = ModuleBase.RunMode.Control;
		machine.Registers.OverflowIndicator = true;
		machine.Registers.RA.LongValue = Three;
		machine.Memory[100].LongValue = Two;
		bool fix = operation == "FIX";

		machine.StepInstruction().Should().Be(fix ? ModuleBase.RunStatus.Stepping : ModuleBase.RunStatus.RuntimeError);
		machine.Mode.Should().Be(ModuleBase.RunMode.Control);
		machine.Registers.RA.LongValue.Should().Be(fix ? 3 : Three);
		machine.Registers.OverflowIndicator.Should().Be(!fix);
		machine.ProgramCounter.Should().Be(fix ? 1 : 0);
	}

	[Fact]
	public void SubtractionKeepsNegativeZeroThroughBothPreparationCalls()
	{
		using var machine = Mix.CreateSynchronous();
		LoadFloatingPoint(machine, "FSUB");
		machine.Registers.RA.Sign = Word.Signs.Negative;
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.Registers.RA.MagnitudeLongValue.Should().Be(0);
		machine.Registers.RA.Sign.Should().Be(Word.Signs.Negative);
	}

	[Fact]
	public void CustomJsonDefinitionExecutesWithDeclaredInputsAndOutputs()
	{
		var instructions = InstructionConfiguration.Parse("""
			{"instructions":[{"mnemonic":"MAX","opcode":5,"field":8,"ticks":7,
			 "inputs":["A","V"],"outputs":["A"]}]}
			""");
		using var machine = Mix.CreateSynchronous(instructions);
		var module = machine.FloatingPointModule;
		var routine = Assembler.Assemble(["MAX CMPA [V]", " JGE EXIT", " LDA [V]", "EXIT HLT 0", " END 0"], module.Memory.Instructions);
		module.LoadInstructionInstances(routine.Instances, routine.Symbols).Should().BeTrue();
		var main = Assembler.Assemble([" MAX 100", " END 0"], instructions);
		machine.LoadInstructionInstances(main.Instances, main.Symbols).Should().BeTrue();
		machine.Registers.RA.LongValue = 3;
		machine.Memory[100].LongValue = 9;
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.Registers.RA.LongValue.Should().Be(9);
		machine.Registers.CompareIndicator.Should().Be(Registers.CompValues.Equal);
		machine.TickCounter.Should().Be(7);
	}

	[Fact]
	public void SharedPreparationLinksSurviveSuccessiveCalls()
	{
		using var machine = Mix.CreateSynchronous();
		var routine = AssembleProgram("floatingpoint");
		machine.FloatingPointModule.LoadInstructionInstances(routine.Instances, routine.Symbols).Should().BeTrue();
		var main = Assembler.Assemble([" FADD 100", " FMUL 100", " FSUB 100", " FDIV 100", " FIX", " END 0"]);
		machine.LoadInstructionInstances(main.Instances, main.Symbols).Should().BeTrue();
		machine.Registers.RA.LongValue = Three;
		machine.Memory[100].LongValue = Two;
		for (int i = 0; i < 5; i++)
			machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);

		machine.Registers.RA.LongValue.Should().Be(4);
		machine.TickCounter.Should().Be(31);
	}

	private static void LoadFloatingPoint(Mix machine, string operation)
	{
		var routine = AssembleProgram("floatingpoint");
		machine.FloatingPointModule.LoadInstructionInstances(routine.Instances, routine.Symbols).Should().BeTrue();
		var main = Assembler.Assemble([$" {operation} 100", " END 0"]);
		machine.LoadInstructionInstances(main.Instances, main.Symbols).Should().BeTrue();
	}

	private static void RunToHalt(Mix machine, int tickLimit)
	{
		// Bound both execution and the device work that continues after HLT.
		bool halted = false;
		for (int tick = 0; tick < tickLimit; tick++)
		{
			machine.Tick();
			halted |= machine.Status == ModuleBase.RunStatus.Halted;
			if (halted && machine.Status == ModuleBase.RunStatus.Idle)
				break;
		}

		halted.Should().BeTrue();
		machine.Status.Should().Be(ModuleBase.RunStatus.Idle);
	}

	private static AssemblyResult AssembleProgram(string name)
	{
		string path = Path.Combine(AppContext.BaseDirectory, "Programs", name + ".mixal");
		var instructions = name == "floatingpoint" ? InstructionSet.ExtensionModule : InstructionSet.Instance;
		var result = Assembler.Assemble(File.ReadAllLines(path), instructions);
		result.Findings.ContainsErrors.Should().BeFalse("assembly diagnostics were {0}",
			string.Join(Environment.NewLine, result.Findings.Select(f => $"{f.LineNumber + 1}: {f.Message}")));
		result.Instances.Should().NotBeNullOrEmpty();
		return result;
	}
}
