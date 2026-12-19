using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tests.Execution;

public class ArithmeticInstructionTests
{
	private const long MaxWord = (1L << 30) - 1;

	[Theory]
	[InlineData(0, -17, 5, 3, 2)]
	[InlineData(1, -3, -2, -536870913, 1)]
	[InlineData(-1, 3, 2, -536870913, -1)]
	[InlineData(-1, 3, -2, 536870913, -1)]
	[InlineData(1, MaxWord, 2, MaxWord, 1)]
	public void DivideUsesTheSignOfAForTheEntireDividend(long high, long low, long divisor, long quotient, long remainder)
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RA.LongValue = high;
		machine.Registers.RX.LongValue = low;
		Execute(machine, "DIV", divisor);

		machine.Registers.OverflowIndicator.Should().BeFalse();
		machine.Registers.RA.LongValue.Should().Be(quotient);
		machine.Registers.RX.LongValue.Should().Be(remainder);
	}

	[Theory]
	[InlineData(MaxWord - 1, MaxWord, MaxWord, MaxWord - 1)]
	[InlineData(1 - MaxWord, -MaxWord, MaxWord, 1 - MaxWord)]
	[InlineData(MaxWord - 1, -MaxWord, -MaxWord, MaxWord - 1)]
	public void DivideKeepsTheLastBitOfANearlySixtyBitDividend(long high, long divisor, long quotient, long remainder)
	{
		using var machine = Mix.CreateSynchronous();
		// The dividend magnitude is exactly one below the first overflowing quotient.
		machine.Registers.RA.LongValue = high;
		machine.Registers.RX.LongValue = MaxWord;
		Execute(machine, "DIV", divisor);

		machine.Registers.OverflowIndicator.Should().BeFalse();
		machine.Registers.RA.LongValue.Should().Be(quotient);
		machine.Registers.RX.LongValue.Should().Be(remainder);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(3)]
	public void DivideSignalsOverflowWhenQuotientCannotFit(long divisor)
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RA.LongValue = 3;
		Execute(machine, "DIV", divisor);
		machine.Registers.OverflowIndicator.Should().BeTrue();
	}

	[Fact]
	public void MultiplySplitsTheFullProductAcrossBothRegisters()
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RA.LongValue = -MaxWord;
		Execute(machine, "MUL", MaxWord);
		machine.Registers.RA.LongValue.Should().Be(-(MaxWord - 1));
		machine.Registers.RX.LongValue.Should().Be(-1);
	}

	[Theory]
	[InlineData("MUL")]
	[InlineData("DIV")]
	public void NegativeZeroRetainsItsSignInBothRegisters(string operation)
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RA.Sign = Word.Signs.Negative;
		Execute(machine, operation, 7);
		machine.Registers.RA.Sign.Should().Be(Word.Signs.Negative);
		machine.Registers.RX.Sign.Should().Be(Word.Signs.Negative);
		machine.Registers.RA.MagnitudeLongValue.Should().Be(0);
		machine.Registers.RX.MagnitudeLongValue.Should().Be(0);
	}

	[Theory]
	[InlineData("ADD", 100)]
	[InlineData("SUB", -100)]
	[InlineData("INCA", 0)]
	[InlineData("DECA", 0)]
	public void ExactCancellationKeepsTheAccumulatorSign(string operation, long operand)
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RA.LongValue = operation == "DECA" ? 100 : -100;
		var originalSign = machine.Registers.RA.Sign;
		Execute(machine, operation, operand);

		machine.Registers.RA.MagnitudeLongValue.Should().Be(0);
		machine.Registers.RA.Sign.Should().Be(originalSign);
		machine.Registers.OverflowIndicator.Should().BeFalse();
	}

	[Theory]
	[InlineData("ADD", MaxWord, 1, Word.Signs.Positive)]
	[InlineData("SUB", -MaxWord, 1, Word.Signs.Negative)]
	public void WrappedZeroUsesTheSignOfTheUntruncatedResult(string operation, long initial, long operand, Word.Signs sign)
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RA.LongValue = initial;
		Execute(machine, operation, operand);
		machine.Registers.RA.Sign.Should().Be(sign);
		machine.Registers.RA.MagnitudeLongValue.Should().Be(0);
		machine.Registers.OverflowIndicator.Should().BeTrue();
	}

	[Fact]
	public void IndexOverflowStopsAtTheFailingInstruction()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("INC1 1");
		machine.Registers.RI1.LongValue = machine.Registers.RI1.MaxMagnitude;
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.RuntimeError);
		machine.ProgramCounter.Should().Be(0);
		machine.Registers.OverflowIndicator.Should().BeFalse();
	}

	private static void Execute(Mix machine, string operation, long operand)
	{
		machine.LoadInstruction($"{operation} 100");
		machine.Memory[100].LongValue = operand;
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.ProgramCounter.Should().Be(1);
	}
}
