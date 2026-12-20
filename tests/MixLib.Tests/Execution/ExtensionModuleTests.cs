using MixAssembler;
using MixLib.Instruction;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tests.Execution;

public class ExtensionModuleTests
{
	private const int Mask = (1 << 30) - 1;

	[Fact]
	public void OmittingFaddKeepsTheIntegerFallbackThroughAssemblyAndExecution()
	{
		var instructions = InstructionSet.CreateMain(["FIX"]);
		using var machine = Mix.CreateSynchronous(instructions);
		Assembler.Assemble([" FADD 10", " END 0"], instructions).Findings.ContainsErrors.Should().BeTrue();
		machine.LoadInstruction("ADD 10(6)");
		machine.Registers.RA.LongValue = 7;
		machine.Memory[10].LongValue = 35;

		var word = machine.Memory[0];
		word.Instructions.Decode(word).Instruction.Mnemonic.Should().Be("ADD");
		InstructionSet.Instance.Decode(word).Instruction.Mnemonic.Should().Be("FADD");
		machine.StepInstruction();
		machine.Registers.RA.LongValue.Should().Be(42);
		machine.ProgramCounter.Should().Be(1);
		machine.TickCounter.Should().Be(2);
	}

	[Theory]
	[InlineData("INT 0")]
	[InlineData("OUT 10(18)")]
	[InlineData("JBUS 10(18)")]
	[InlineData("FADD 17")]
	[InlineData("FLOT 0")]
	public void ModuleDoesNotExposeMainOnlyMnemonics(string source)
	{
		Assembler.AssembleInstruction(source, 0).Instance.Should().NotBeNull();
		Assembler.AssembleInstruction(source, 0, null, InstructionSet.ExtensionModule).Instance.Should().BeNull();
	}

	[Theory]
	[InlineData("[NAND] 0,7")]
	[InlineData("[NAND] 1(0:5)")]
	[InlineData("[NAND] 1(63)")]
	public void RejectsInvalidOperands(string source)
		=> Assembler.AssembleInstruction(source, 0, null, InstructionSet.ExtensionModule).Instance.Should().BeNull();

	[Fact]
	public void ModuleEncodingRoundTripsWithoutChangingTheMainMachine()
	{
		const string source = "[NAND] 100,2";
		var set = InstructionSet.ExtensionModule;
		var result = Assembler.AssembleInstruction(source, 0, null, set);
		var instruction = result.Instance.Should().BeOfType<MixInstruction.Instance>().Which;
		var word = instruction.InstructionWord;
		word.MagnitudeLongValue.Should().Be((100L << 18) + (2 << 12) + (63 << 6) + 5);
		set.Decode(word).ToString().Should().Be(source);
		instruction.MixInstruction.TickCount.Should().Be(1);
		Assembler.AssembleInstruction(source, 0).Instance.Should().BeNull();
		InstructionSet.Instance.Decode(word).Should().BeNull();

		using var machine = Mix.CreateSynchronous();
		machine.Memory[0].CopyValueFrom(word);
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.InvalidInstruction);
	}

	[Theory]
	[InlineData(0, 0, Mask)]
	[InlineData(Mask, Mask, 0)]
	[InlineData(10, 12, Mask - 8)]
	[InlineData(1 << 29, Mask, (1 << 29) - 1)]
	public void NandUsesIndexedMagnitudeAndPreservesSignAndIndicators(int left, int right, int expected)
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain([]));
		var module = Load(machine, "[NAND] 10,2");
		var registers = machine.Registers;
		registers.RI2.LongValue = 2;
		registers.RA.LongValue = left;
		registers.RA.Sign = Word.Signs.Negative;
		registers.OverflowIndicator = true;
		registers.CompareIndicator = Registers.CompValues.Greater;
		module.Memory[12].LongValue = -right;

		module.Tick();

		registers.RA.MagnitudeLongValue.Should().Be(expected);
		registers.RA.Sign.Should().Be(Word.Signs.Negative);
		registers.OverflowIndicator.Should().BeTrue();
		registers.CompareIndicator.Should().Be(Registers.CompValues.Greater);
		module.ProgramCounter.Should().Be(1);
		module.Memory[12].LongValue.Should().Be(-right);
		machine.TickCounter.Should().Be(0);
	}

	[Fact]
	public void InvalidModuleAddressLeavesAccumulatorUnchanged()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain([]));
		var module = Load(machine, "[NAND] -1");
		module.Registers.RA.LongValue = 17;
		module.Tick();
		module.Status.Should().Be(ModuleBase.RunStatus.RuntimeError);
		module.ProgramCounter.Should().Be(0);
		module.Registers.RA.LongValue.Should().Be(17);
	}

	[Fact]
	public void InstructionSearchUsesTheSameDecoderAsExecution()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain([]));
		var module = Load(machine, "[NAND] 1");
		machine.Memory[0] = module.Memory[0];
		var options = new SearchParameters { SearchFields = FieldTypes.Instruction, SearchText = "NAND" };
		module.Memory.FindMatch(options).WordIndex.Should().Be(0);
		machine.Memory.FindMatch(options).Should().BeNull();
	}

	private static FloatingPointModule Load(Mix machine, string operation)
	{
		var module = new FloatingPointModule(machine);
		var program = Assembler.Assemble([" " + operation, "EXIT HLT 0", " END 0"], module.Memory.Instructions);
		program.Findings.ContainsErrors.Should().BeFalse();
		module.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
		return module;
	}
}
