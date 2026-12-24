using System;
using System.IO;
using MixLib;
using MixLib.Modules;
using MixLib.Type;

namespace MixAssembler.Tests;

public class SquareRootTests
{
	private const int RadixPower = 1 << 24;

	private static Mix Load()
	{
		var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Programs", "extensions.mixal"));
		var declarations = new ModuleDeclarations(InstructionSet.CreateMain([]), lines, message => throw new Exception(message));
		var machine = Mix.CreateSynchronous(declarations.Instructions);
		var module = machine.ExtensionModule;
		var program = Assembler.Assemble(lines, module.Memory.Instructions);
		module.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
		var main = Assembler.Assemble([" FSQRT", " END 0"], declarations.Instructions);
		machine.LoadInstructionInstances(main.Instances, main.Symbols).Should().BeTrue();
		return machine;
	}

	private static void Run(Mix machine, int input, Word.Signs sign, bool overflow)
	{
		machine.ProgramCounter = 0;
		machine.ResetTickCounter();
		var registers = machine.Registers;
		registers.RA.MagnitudeLongValue = input;
		registers.RA.Sign = sign;
		registers.RX.LongValue = -17;
		registers.RI1.LongValue = -21;
		registers.CompareIndicator = Registers.CompValues.Greater;
		registers.OverflowIndicator = overflow;
		for (int step = 0; step < 500 && machine.ProgramCounter == 0; step++)
			machine.Tick();

		machine.ProgramCounter.Should().Be(1, "input {0} should terminate", input);
		machine.TickCounter.Should().Be(20);
		registers.RX.LongValue.Should().Be(-17);
		registers.RI1.LongValue.Should().Be(-21);
		registers.CompareIndicator.Should().Be(Registers.CompValues.Greater);
		registers.RA.Sign.Should().Be(sign);
	}

	[Fact]
	public void RoundsToNearestAcrossAllExponentsAndUnnormalizedFractions()
	{
		using var machine = Load();
		var random = new Random(144);
		for (int exponent = 0; exponent < 64; exponent++)
		{
			int[] fractions = [1, 63, 64, 4095, 4096, 262143, 262144, 262145, 262146,
				1048574, 1048575, 1048576, RadixPower - 2, RadixPower - 1, random.Next(1, RadixPower)];
			foreach (int fraction in fractions)
			{
				int input = exponent * RadixPower + fraction;
				Run(machine, input, Word.Signs.Positive, exponent % 2 == 0);
				machine.Registers.OverflowIndicator.Should().BeFalse();
				long result = machine.Registers.RA.LongValue;
				long g = result % RadixPower;
				g.Should().BeInRange(RadixPower / 64, RadixPower - 1);

				// Compare the input to the squared rounding boundaries. All products
				// fit in 50 significant bits, and scaling by powers of two is exact.
				double value = Math.ScaleB(fraction, 6 * (exponent - 36));
				double unit = Math.ScaleB(1, 6 * ((int)(result / RadixPower) - 36));
				double low = (g - 0.5) * unit, high = (g + 0.5) * unit;
				value.Should().BeGreaterThan(low * low).And.BeLessThan(high * high,
					"input {0} produced {1}", input, result);
			}
		}
	}

	[Fact]
	public void SignedZeroIsCanonicalAndNegativeNonzeroIsReturnedWithOverflow()
	{
		using var machine = Load();
		foreach (var sign in Enum.GetValues<Word.Signs>())
		foreach (int exponent in new[] { 0, 33, 63 })
		{
			Run(machine, exponent * RadixPower, sign, true);
			machine.Registers.RA.MagnitudeLongValue.Should().Be(0);
			machine.Registers.OverflowIndicator.Should().BeFalse();
		}
		foreach (int input in new[] { 1, 554434560, (1 << 30) - 1 })
		{
			Run(machine, input, Word.Signs.Negative, false);
			machine.Registers.RA.LongValue.Should().Be(-input);
			machine.Registers.OverflowIndicator.Should().BeTrue();
		}
	}
}
