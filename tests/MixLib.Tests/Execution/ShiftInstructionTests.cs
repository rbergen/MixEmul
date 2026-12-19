using MixAssembler;
using MixLib.Instruction;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tests.Execution;

public class ShiftInstructionTests
{
	[Theory]
	[InlineData(0, 5, true, false)]   // SLA
	[InlineData(1, 5, false, false)]  // SRA
	[InlineData(2, 10, true, false)]  // SLAX
	[InlineData(3, 10, false, false)] // SRAX
	[InlineData(4, 10, true, true)]   // SLC
	[InlineData(5, 10, false, true)]  // SRC
	[InlineData(6, 60, true, false)]  // SLB
	[InlineData(7, 60, false, false)] // SRB
	public void ShiftPreservesSignsAndMovesOnlyMagnitudeBits(byte field, int width, bool left, bool circular)
	{
		using var machine = Mix.CreateSynchronous();
		var a = machine.Registers.RA;
		var x = machine.Registers.RX;
		const string aBits = "101011000101111001101001000011";
		const string xBits = "011010101101001011100001010101";
		string input = width == 5 ? aBits : aBits + xBits;
		int bitsPerUnit = input.Length / width;

		for (int count = 0; count <= 2 * width + 1; count++)
		{
			a.LongValue = -Convert.ToInt64(aBits, 2);
			x.LongValue = Convert.ToInt64(xBits, 2);
			machine.ProgramCounter = 0;
			var instruction = machine.Memory[0];
			instruction[0] = count / 64;
			instruction[1] = count % 64;
			instruction[MixInstruction.FieldSpecByte] = field;
			instruction[MixInstruction.OpcodeByte] = 6;
			machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);

			int distance = (circular ? count % width : Math.Min(count, width)) * bitsPerUnit;
			string padding = circular ? input : new string('0', input.Length);
			string expected = left
				? (input + padding).Substring(distance, input.Length)
				: (padding + input).Substring(input.Length - distance, input.Length);
			a.MagnitudeLongValue.Should().Be(Convert.ToInt64(expected[..30], 2), "shift count is {0}", count);
			x.MagnitudeLongValue.Should().Be(Convert.ToInt64(width == 5 ? xBits : expected[30..], 2), "shift count is {0}", count);
			a.Sign.Should().Be(Word.Signs.Negative);
			x.Sign.Should().Be(Word.Signs.Positive);
		}
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[InlineData(7)]
	public void InvalidRegisterIndexStopsBeforeExecution(int field)
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RA.LongValue = -12;
		machine.Registers.RX.LongValue = 34;
		var word = machine.Memory[0];
		word[MixInstruction.OpcodeByte] = 6;
		word[MixInstruction.FieldSpecByte] = field;
		word[MixInstruction.IndexByte] = 7;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.InvalidInstruction);
		machine.ProgramCounter.Should().Be(0);
		machine.Registers.RA.LongValue.Should().Be(-12);
		machine.Registers.RX.LongValue.Should().Be(34);
	}

	[Fact]
	public void AssemblerRejectsAnInvalidShiftIndex()
	{
		var result = Assembler.Assemble([" SLA 1,7", " END 0"]);
		result.Findings.ContainsErrors.Should().BeTrue();
	}

	[Fact]
	public void HighestValidIndexContributesToTheShiftCount()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("SLA 1,6");
		machine.Registers.RI6.LongValue = 1;
		machine.Registers.RA.LongValue = 1;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.Registers.RA.LongValue.Should().Be(4096);
	}

	[Fact]
	public void NegativeIndexedCountReportsAnErrorBeforeChangingRegisters()
	{
		using var machine = Mix.CreateSynchronous();
		machine.Registers.RA.LongValue = -12;
		machine.Registers.RX.LongValue = 34;
		machine.Registers.RI1.LongValue = -1;
		machine.Memory[0][MixInstruction.IndexByte] = 1;
		machine.Memory[0][MixInstruction.OpcodeByte] = 6;

		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.RuntimeError);
		machine.Registers.RA.LongValue.Should().Be(-12);
		machine.Registers.RX.LongValue.Should().Be(34);
	}
}
