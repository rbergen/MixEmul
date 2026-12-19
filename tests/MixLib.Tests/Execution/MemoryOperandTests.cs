using MixAssembler;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tests.Execution;

public class MemoryOperandTests
{
	[Theory]
	[InlineData("LDA")]
	[InlineData("LDXN")]
	[InlineData("STA")]
	[InlineData("STJ")]
	[InlineData("STZ")]
	[InlineData("CMPA")]
	[InlineData("ADD")]
	public void InvalidIndexedAddressStopsAtTheFaultingInstruction(string mnemonic)
	{
		using var machine = Mix.CreateSynchronous();
		Load(machine, $"{mnemonic} 3999,1");
		machine.Registers.RI1.LongValue = 1;
		machine.Registers.RA.LongValue = 123;
		machine.Memory[3999].LongValue = -456;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.RuntimeError);
		machine.ProgramCounter.Should().Be(0);
		machine.Registers.RA.LongValue.Should().Be(123);
		machine.Memory[3999].LongValue.Should().Be(-456);
	}

	[Theory]
	[InlineData("STJ 100(0:5)", 0, 0, 0, 1, 2, Word.Signs.Positive)]
	[InlineData("STJ 100(2:4)", 63, 0, 1, 2, 63, Word.Signs.Negative)]
	[InlineData("STJ 100(3:3)", 63, 63, 2, 63, 63, Word.Signs.Negative)]
	[InlineData("STZ 100(0:0)", 63, 63, 63, 63, 63, Word.Signs.Positive)]
	[InlineData("STZ 100(2:4)", 63, 0, 0, 0, 63, Word.Signs.Negative)]
	public void StoresPreserveBytesOutsideTheField(string instruction, int b1, int b2, int b3, int b4, int b5, Word.Signs sign)
	{
		using var machine = Mix.CreateSynchronous();
		Load(machine, instruction);
		machine.Registers.RJ.LongValue = 66;
		var word = machine.Memory[100];
		word.LongValue = -1073741823;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		word.Sign.Should().Be(sign);
		int[] expected = [b1, b2, b3, b4, b5];
		for (int i = 0; i < expected.Length; i++)
			((int)word[i]).Should().Be(expected[i]);
	}

	private static void Load(Mix machine, string instruction)
	{
		var result = Assembler.Assemble([$" {instruction}", " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
	}
}
