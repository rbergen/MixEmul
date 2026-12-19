using MixAssembler;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tests.Execution;

public class AddressTransferTests
{
	[Theory]
	[InlineData("ENTA 0", 0, Word.Signs.Positive)]
	[InlineData("ENTA -0", 0, Word.Signs.Negative)]
	[InlineData("ENNA 0", 0, Word.Signs.Negative)]
	[InlineData("ENNA -0", 0, Word.Signs.Positive)]
	[InlineData("ENTA -5,1", 5, Word.Signs.Negative)]
	[InlineData("ENNA -5,1", 5, Word.Signs.Positive)]
	[InlineData("ENTA 5,1", -5, Word.Signs.Positive)]
	[InlineData("ENNA 5,1", -5, Word.Signs.Negative)]
	public void ZeroUsesTheInstructionSignBeforeNegation(string instruction, int index, Word.Signs expectedSign)
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RA.LongValue = 123;
		machine.Registers.RI1.LongValue = index;
		Execute(machine, instruction);

		machine.Registers.RA.MagnitudeLongValue.Should().Be(0);
		machine.Registers.RA.Sign.Should().Be(expectedSign);
	}

	[Theory]
	[InlineData("ENT1 -3,1", 2)]
	[InlineData("ENN1 -3,1", -2)]
	[InlineData("INC1 -3,1", 7)]
	[InlineData("DEC1 -3,1", 3)]
	public void IndexingUsesTheOriginalDestinationValue(string instruction, int expected)
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RI1.LongValue = 5;
		Execute(machine, instruction);

		machine.Registers.RI1.LongValue.Should().Be(expected);
	}

	private static void Execute(Mix machine, string instruction)
	{
		var result = Assembler.Assemble([$" {instruction}", " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.ProgramCounter.Should().Be(1);
	}
}
