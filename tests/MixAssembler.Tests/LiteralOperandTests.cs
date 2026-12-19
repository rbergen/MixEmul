using MixLib;
using MixLib.Modules;

namespace MixAssembler.Tests;

public class LiteralOperandTests
{
	[Theory]
	[InlineData("=64,2(5:5)=", 66, 66)]
	[InlineData("=64,2(5:5)=(4:4)", 66, 1)]
	[InlineData("=64,2(5:5)=,1(5:5)", 66, 2)]
	[InlineData("=1(4),2(5)=", 2, 2)]
	[InlineData("=1,2=", 2, 2)]
	[InlineData("=66=(4:4)", 66, 1)]
	public void LoadUsesTheEntireLiteralBeforeApplyingInstructionFields(string operand, long literal, long expected)
	{
		var result = Assembler.Assemble([$" LDA {operand}", " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
		machine.Memory[1].LongValue.Should().Be(literal);
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.Registers.RA.LongValue.Should().Be(expected);
	}

	[Fact]
	public void IndexAfterLiteralSelectsTheNextWord()
	{
		var result = Assembler.Assemble([" LDA =3(5)=,1", " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
		machine.Registers.RI1.LongValue = 1;
		machine.Memory[2].LongValue = -42;
		machine.StepInstruction().Should().Be(ModuleBase.RunStatus.Stepping);
		machine.Registers.RA.LongValue.Should().Be(-42);
	}

	[Theory]
	[InlineData("=1(4),2(5)")]
	[InlineData("=1(4),=")]
	[InlineData("=1(4)=,")]
	[InlineData("=1(4)=(5:5),1")]
	public void MalformedLiteralOrSuffixReportsAnAssemblyError(string operand)
	{
		var result = Assembler.Assemble([$" LDA {operand}", " END 0"]);
		result.Findings.ContainsErrors.Should().BeTrue();
		result.Instances.Should().BeNull();
	}
}
