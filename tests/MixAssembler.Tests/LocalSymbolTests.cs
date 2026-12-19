using System.Linq;
using MixLib.Instruction;
using MixLib.Type;

namespace MixAssembler.Tests;

public class LocalSymbolTests
{
	[Fact]
	public void ForwardReferencesShareOneDefinitionAndPreserveNegativeZero()
	{
		var result = Assembler.Assemble([" ENTA 2F", " ENTX 2F", "2H EQU -0", "2H EQU 5", " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		var instructions = result.Instances.OfType<MixInstruction.Instance>().ToArray();
		instructions.Should().HaveCount(2);
		foreach (var instruction in instructions)
		{
			instruction.AddressMagnitude.Should().Be(0);
			instruction.AddressSign.Should().Be(Word.Signs.Negative);
		}
	}

	[Fact]
	public void DefinitionInAnExpressionIsReportedAsAnError()
	{
		var result = Assembler.Assemble([" CON 1H+2", " END 0"]);
		result.Findings.ContainsErrors.Should().BeTrue();
		result.Instances.Should().BeNull();
	}

	[Fact]
	public void RepeatedLabelsResolveInSourceOrderAcrossOrigins()
	{
		var result = Assembler.Assemble([
			" ORIG 300", "1H NOP", " JMP 1F",
			" ORIG 100", "1H NOP", " JMP 1B", " JMP 1F",
			" ORIG 200", "1H NOP", " JMP 1B", " END 300"]);

		result.Findings.ContainsErrors.Should().BeFalse();
		result.Instances.OfType<MixInstruction.Instance>()
			.Where(i => i.MixInstruction.Mnemonic == "JMP")
			.Select(i => i.AddressValue).Should().Equal(100, 100, 200, 200);
	}

	[Theory]
	[InlineData(" ORIG -1", "1H NOP", " JMP 1B", -1)]
	[InlineData(" ORIG -20", " JMP 1F", "1H NOP", -19)]
	[InlineData(" ORIG 42", "1H JMP 1B", " NOP", 42)]
	[InlineData(" ORIG 10", "1H EQU -7", " JMP 1B", -7)]
	[InlineData(" ORIG 10", " JMP 1F", "1H EQU -7", -7)]
	public void ReferenceUsesTheSignedDefinition(string origin, string first, string second, int expected)
	{
		var result = Assembler.Assemble([origin, first, second, " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		result.Instances.OfType<MixInstruction.Instance>()
			.Single(i => i.MixInstruction.Mnemonic == "JMP").AddressValue.Should().Be(expected);
	}

	[Theory]
	[InlineData(" JMP 1B", "1H NOP")]
	[InlineData("1H NOP", " JMP 1F")]
	public void MissingDefinitionInRequestedDirectionReportsError(string first, string second)
	{
		var result = Assembler.Assemble([first, second, " END 0"]);
		result.Findings.ContainsErrors.Should().BeTrue();
		result.Instances.Should().BeNull();
	}
}
