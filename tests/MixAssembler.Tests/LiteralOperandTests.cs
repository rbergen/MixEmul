using System.Linq;
using MixAssembler.Instruction;
using MixAssembler.Symbol;
using MixLib.Instruction;
using MixLib.Type;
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

	[Fact]
	public void GeneratedWordsFollowTheFinalOriginAndPrecedeEnd()
	{
		var result = Assembler.Assemble([
			" ORIG 10", " LDA =*=", " LDX TEMP", " JMP TARGET",
			" ORIG 80", "TARGET HLT", " END 10", "* trailing comment"]);

		result.Findings.ContainsErrors.Should().BeFalse();
		result.Symbols.Count.Should().Be(2);
		result.Symbols["TARGET"].GetValue(0).Should().Be(80);
		var instructions = result.Instances.OfType<MixInstruction.Instance>().ToArray();
		int literal = (int)instructions[0].AddressValue;
		int temporary = (int)instructions[1].AddressValue;
		new[] { literal, temporary }.Should().BeEquivalentTo(new[] { 81, 82 });
		result.Symbols["TEMP"].GetValue(0).Should().Be(temporary);
		instructions[2].AddressValue.Should().Be(80);
		result.PreInstructions[^2].Should().BeOfType<ParsedSourceLine>().Which.LineNumber.Should().Be(6);
		result.PreInstructions[^1].Should().BeOfType<ParsedSourceLine>().Which.IsCommentLine.Should().BeTrue();

		using var machine = Mix.CreateSynchronous();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
		machine.Memory[literal].LongValue.Should().Be(10);
		machine.Memory[temporary].LongValue.Should().Be(0);
	}

	[Fact]
	public void LiteralAllocationRespectsAnExistingSymbolTable()
	{
		var original = new ParsingStatus();
		var first = LiteralConstantSymbol.ParseValue("=7=", 0, original);
		var next = new ParsingStatus(original.Symbols);
		var second = LiteralConstantSymbol.ParseValue("=7=", 0, next);

		next.Symbols.Count.Should().Be(2);
		next.Symbols["=7=0"].Should().BeSameAs(first);
		next.Symbols["=7=1"].Should().BeSameAs(second);
	}

	[Fact]
	public void RepeatedLiteralsHaveDistinctAddressesAndPreserveSignedZero()
	{
		var source = Enumerable.Repeat(" LDA =-0=", 12).Append(" LDX =0=").Append(" END 0").ToArray();
		var result = Assembler.Assemble(source);
		result.Findings.ContainsErrors.Should().BeFalse();
		result.Symbols.Count.Should().Be(0);
		var addresses = result.Instances.OfType<MixInstruction.Instance>().Select(i => (int)i.AddressValue).ToArray();
		addresses.Should().BeEquivalentTo(Enumerable.Range(13, 13));

		using var machine = Mix.CreateSynchronous();
		machine.LoadInstructionInstances(result.Instances, result.Symbols).Should().BeTrue();
		foreach (int address in addresses[..^1])
			machine.Memory[address].Sign.Should().Be(Word.Signs.Negative);
		machine.Memory[addresses[^1]].Sign.Should().Be(Word.Signs.Positive);
	}
}
