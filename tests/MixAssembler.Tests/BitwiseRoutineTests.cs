using System;
using System.IO;
using MixLib;
using MixLib.Modules;
using MixLib.Type;

namespace MixAssembler.Tests;

public class BitwiseRoutineTests
{
	private static void LoadModule(Mix machine, bool arithmetic)
	{
		static string[] Read(string file) => File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Programs", file));
		var lines = Read("floatingpoint.mixal");
		if (arithmetic)
		{
			int marker = Array.IndexOf(lines, "* BITWISE ROUTINES");
			marker.Should().BePositive();
			lines = [.. lines[..marker], .. Read("bitwise-arithmetic.mixal")];
		}

		var module = machine.FloatingPointModule;
		var program = Assembler.Assemble(lines, module.Memory.Instructions);
		program.Findings.ContainsErrors.Should().BeFalse();
		module.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
	}

	[Theory]
	[InlineData("AND", 3)]
	[InlineData("OR", 4)]
	[InlineData("XOR", 5)]
	public void ShippedLabelsDoNotActivateBitwiseInstructions(string name, int field)
	{
		using var machine = Mix.CreateSynchronous();
		LoadModule(machine, false);
		machine.FloatingPointModule.Symbols[name].Should().NotBeNull();
		var instructions = machine.Memory.Instructions;
		instructions[name].Should().BeNull();
		instructions.GetInstruction(5, new FieldSpec(field)).Should().BeNull();
		Assembler.Assemble([$" {name} 100", " END 0"], instructions).Findings.ContainsErrors.Should().BeTrue();
	}

	[Fact]
	public void AddingXorToShippedJsonActivatesOnlyThatBitwiseOperation()
	{
		var path = Path.Combine(AppContext.BaseDirectory, InstructionConfiguration.FileName);
		var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path));
		json["instructions"].AsArray().Add("XOR");
		var set = InstructionConfiguration.Parse(json.ToJsonString());
		using var machine = Mix.CreateSynchronous(set);
		LoadModule(machine, false);
		var program = Assembler.Assemble([" ENNA 10", " XOR =12=", " HLT", " END 0"], set);
		machine.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
		machine.StepInstruction();
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.Registers.RA.LongValue.Should().Be(-6);
		set["AND"].Should().BeNull();
		set["OR"].Should().BeNull();
		set["FIX"].Should().NotBeNull();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SharedImageRunsBitwiseAndFloatingPointCallsInSequence(bool arithmetic)
	{
		var set = InstructionSet.CreateMain(["FADD", "FSUB", "FMUL", "FDIV", "FLOT", "FIX", "FCMP", "AND", "OR", "XOR"]);
		using var machine = Mix.CreateSynchronous(set);
		LoadModule(machine, arithmetic);
		var main = Assembler.Assemble([" AND 100", " FLOT", " STA 101", " FADD 101", " FIX", " OR 100", " XOR 100", " END 0"], set);
		machine.LoadInstructionInstances(main.Instances, main.Symbols).Should().BeTrue();
		machine.Registers.RA.LongValue = -10;
		machine.Memory[100].LongValue = 12;
		for (int i = 0; i < 7; i++)
			machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);

		machine.Registers.RA.LongValue.Should().Be(-16);
		machine.TickCounter.Should().Be(18);
		machine.ProgramCounter.Should().Be(7);
	}

	[Theory]
	[InlineData("AND", false)]
	[InlineData("OR", false)]
	[InlineData("XOR", false)]
	[InlineData("AND", true)]
	[InlineData("OR", true)]
	[InlineData("XOR", true)]
	public void RoutineCombinesMagnitudesAndRetainsAccumulatorSign(string name, bool arithmetic)
	{
		var set = InstructionSet.CreateMain([name]);
		using var machine = Mix.CreateSynchronous(set);
		LoadModule(machine, arithmetic);
		var main = Assembler.Assemble([$" {name} 98,2", " END 0"], set);
		machine.LoadInstructionInstances(main.Instances, main.Symbols).Should().BeTrue();
		var module = machine.FloatingPointModule;
		int exit = (int)module.Symbols["EXIT"].GetValue(0);
		var registers = machine.Registers;
		registers.RI2.LongValue = 2;
		registers.RJ.LongValue = 37;
		registers.CompareIndicator = Registers.CompValues.Greater;
		registers.OverflowIndicator = true;
		var a = machine.Registers.RA;
		var operand = machine.Memory[100];
		long[] values = [0, 1, 10, 12, 1 << 29, a.MaxMagnitude];

		foreach (long left in values)
		foreach (long right in values)
		foreach (var sign in Enum.GetValues<Word.Signs>())
		foreach (var operandSign in Enum.GetValues<Word.Signs>())
		{
			machine.ProgramCounter = 0;
			machine.ResetTickCounter();
			a.MagnitudeLongValue = left;
			a.Sign = sign;
			operand.MagnitudeLongValue = right;
			operand.Sign = operandSign;
			machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
			machine.ProgramCounter.Should().Be(1);
			machine.TickCounter.Should().Be(2);

			module.ProgramCounter.Should().Be(exit);
			registers.RI2.LongValue.Should().Be(2);
			registers.RJ.LongValue.Should().Be(37);
			registers.CompareIndicator.Should().Be(Registers.CompValues.Greater);
			registers.OverflowIndicator.Should().BeTrue();
			operand.Sign.Should().Be(operandSign);
			long expected = name switch
			{
				"AND" => left & right,
				"OR" => left | right,
				"XOR" => left ^ right,
				_ => throw new ArgumentOutOfRangeException(nameof(name))
			};
			a.MagnitudeLongValue.Should().Be(expected);
			a.Sign.Should().Be(sign);
			operand.MagnitudeLongValue.Should().Be(right);
		}
	}
}
