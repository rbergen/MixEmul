using System;
using System.IO;
using System.Linq;
using MixLib;
using MixLib.Modules;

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
