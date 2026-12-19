using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tests.Execution;

public class ConversionInstructionTests
{
	[Theory]
	[InlineData("0000000000", 0, false)]
	[InlineData("1073741823", 1073741823, false)]
	[InlineData("1073741824", 0, true)]
	[InlineData("9999999999", 336323583, true)]
	public void NumUsesEachByteModuloTenAndKeepsTheLowThirtyBits(string digits, long expected, bool overflow)
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("NUM");
		var a = machine.Registers.RA;
		var x = machine.Registers.RX;
		a.Sign = x.Sign = Word.Signs.Negative;
		for (int i = 0; i < 5; i++)
		{
			a[i] = 10 + (digits[i] - '0');
			x[i] = 40 + (digits[i + 5] - '0');
		}
		long originalX = x.LongValue;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		a.MagnitudeLongValue.Should().Be(expected);
		a.Sign.Should().Be(Word.Signs.Negative);
		x.LongValue.Should().Be(originalX);
		machine.Registers.OverflowIndicator.Should().Be(overflow);
	}

	[Theory]
	[InlineData(0, "0000000000")]
	[InlineData(42, "0000000042")]
	[InlineData(1073741823, "1073741823")]
	public void CharWritesTenDigitsWithoutChangingSigns(long magnitude, string digits)
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("CHAR");
		var a = machine.Registers.RA;
		var x = machine.Registers.RX;
		a.Sign = Word.Signs.Negative;
		a.MagnitudeLongValue = magnitude;
		x.LongValue = 123;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		for (int i = 0; i < 5; i++)
		{
			((int)a[i]).Should().Be(30 + digits[i] - '0');
			((int)x[i]).Should().Be(30 + digits[i + 5] - '0');
		}
		a.Sign.Should().Be(Word.Signs.Negative);
		x.Sign.Should().Be(Word.Signs.Positive);
	}
}
