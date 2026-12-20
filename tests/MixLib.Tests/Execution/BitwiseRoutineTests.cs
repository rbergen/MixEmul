using System;
using MixAssembler;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tests.Execution;

public class BitwiseRoutineTests
{
	// Exercise all three entries in one image. VALUE stands in for the proposed [V] input slot.
	private const string Source = """
		AND     [NAND]  VALUE
		        STA     BITTMP
		        [NAND]  BITTMP
		        JMP     EXIT
		OR      STA     ORIGA
		        [NAND]  ORIGA
		        STA     BITTMP
		        LDA     VALUE(1:5)
		        [NAND]  VALUE
		        [NAND]  BITTMP
		        STA     ORIGA(1:5)
		        LDA     ORIGA
		        JMP     EXIT
		XOR     STA     ORIGA
		        [NAND]  VALUE
		        STA     BOTH
		        [NAND]  ORIGA
		        STA     BITTMP
		        LDA     VALUE(1:5)
		        [NAND]  BOTH
		        [NAND]  BITTMP
		        STA     ORIGA(1:5)
		        LDA     ORIGA
		        JMP     EXIT
		ORIGA   CON     0
		BOTH    CON     0
		BITTMP  CON     0
		VALUE   CON     0
		EXIT    HLT     0
		        END     AND
		""";

	[Theory]
	[InlineData("AND", 4)]
	[InlineData("OR", 9)]
	[InlineData("XOR", 11)]
	public void RoutineCombinesMagnitudesAndRetainsAccumulatorSign(string name, int steps)
	{
		using var machine = Mix.CreateSynchronous();
		var module = new FloatingPointModule(machine);
		var program = Assembler.Assemble(Source.ReplaceLineEndings().Split(Environment.NewLine), module.Memory.Instructions);
		program.Findings.ContainsErrors.Should().BeFalse();
		module.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
		int Address(string symbol) => (int)program.Symbols[symbol].GetValue(0);
		var a = machine.Registers.RA;
		var operand = module.Memory[Address("VALUE")];
		long[] values = [0, 1, 10, 12, 1 << 29, a.MaxMagnitude];

		foreach (long left in values)
		foreach (long right in values)
		foreach (var sign in Enum.GetValues<Word.Signs>())
		{
			module.ProgramCounter = Address(name);
			a.MagnitudeLongValue = left;
			a.Sign = sign;
			operand.MagnitudeLongValue = right;
			operand.Sign = Word.Signs.Negative;
			for (int step = 0; step < steps; step++)
				module.Tick();

			module.ProgramCounter.Should().Be(Address("EXIT"));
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
		machine.TickCounter.Should().Be(0);
	}
}
