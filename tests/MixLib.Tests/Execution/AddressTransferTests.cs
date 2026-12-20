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

	[Theory]
	[InlineData("ENT1 -4095,2", -1)]
	[InlineData("ENN1 4095,2", 1)]
	[InlineData("INC1 -4095,2", -1)]
	[InlineData("DEC1 4095,2", 1)]
	[InlineData("ENT1 4095,2", 1)]
	[InlineData("ENN1 -4095,2", -1)]
	[InlineData("INC1 4095,2", 3)]
	[InlineData("DEC1 -4095,2", -3)]
	public void IndexOverflowLeavesTheDestinationIntact(string instruction, int index)
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction(instruction);
		machine.Registers.RI1.LongValue = -2;
		machine.Registers.RI2.LongValue = index;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.RuntimeError);

		machine.ProgramCounter.Should().Be(0);
		machine.Registers.RI1.LongValue.Should().Be(-2);
		machine.Registers.OverflowIndicator.Should().BeFalse();
	}

	[Theory]
	[InlineData("ENT1 4094,2", Registers.Offset.rI1, 4095)]
	[InlineData("ENN1 4094,2", Registers.Offset.rI1, -4095)]
	[InlineData("ENTA 4095,2", Registers.Offset.rA, 4096)]
	[InlineData("ENNX 4095,2", Registers.Offset.rX, -4096)]
	public void AddressRangeDependsOnDestinationWidth(string instruction, Registers.Offset destination, int expected)
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RI2.LongValue = 1;
		Execute(machine, instruction);
		machine.Registers[destination].LongValue.Should().Be(expected);
	}

	private static void Execute(Mix machine, string instruction)
	{
		machine.LoadInstruction(instruction);
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.ProgramCounter.Should().Be(1);
	}
}
