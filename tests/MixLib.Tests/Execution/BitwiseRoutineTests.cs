using System;
using MixAssembler;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tests.Execution;

public class BitwiseRoutineTests
{
	// Exercise all three entries in one image.
	private const string Source = """
		AND     [NAND]  [V]
		        STA     BITTMP
		        [NAND]  BITTMP
		        JMP     EXIT
		OR      STA     ORIGA
		        [NAND]  ORIGA
		        STA     BITTMP
		        LDA     [V](1:5)
		        [NAND]  [V]
		        [NAND]  BITTMP
		        STA     ORIGA(1:5)
		        LDA     ORIGA
		        JMP     EXIT
		XOR     STA     ORIGA
		        [NAND]  [V]
		        STA     BOTH
		        [NAND]  ORIGA
		        STA     BITTMP
		        LDA     [V](1:5)
		        [NAND]  BOTH
		        [NAND]  BITTMP
		        STA     ORIGA(1:5)
		        LDA     ORIGA
		        JMP     EXIT
		ORIGA   CON     0
		BOTH    CON     0
		BITTMP  CON     0
		EXIT    HLT     0
		        END     AND
		""";

	[Theory]
	[InlineData("AND")]
	[InlineData("OR")]
	[InlineData("XOR")]
	public void RoutineCombinesMagnitudesAndRetainsAccumulatorSign(string name)
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain([name]));
		machine.SetFloatingPointModuleEnabled(true);
		machine.LoadInstruction($"{name} 100");
		var module = machine.FloatingPointModule;
		var program = Assembler.Assemble(Source.ReplaceLineEndings().Split(Environment.NewLine), module.Memory.Instructions);
		program.Findings.ContainsErrors.Should().BeFalse();
		module.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
		int Address(string symbol) => (int)program.Symbols[symbol].GetValue(0);
		var a = machine.Registers.RA;
		var operand = machine.Memory[100];
		long[] values = [0, 1, 10, 12, 1 << 29, a.MaxMagnitude];

		foreach (long left in values)
		foreach (long right in values)
		foreach (var sign in Enum.GetValues<Word.Signs>())
		{
			machine.ProgramCounter = 0;
			machine.ResetTickCounter();
			a.MagnitudeLongValue = left;
			a.Sign = sign;
			operand.MagnitudeLongValue = right;
			operand.Sign = Word.Signs.Negative;
			machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
			machine.ProgramCounter.Should().Be(1);
			machine.TickCounter.Should().Be(2);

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
	}
}
