using System.Globalization;
using MixAssembler.Instruction;
using MixLib.Instruction;

namespace MixAssembler.Tests;

public class SourceLineTests
{
	[Theory]
	[InlineData("ALF \"A B\"  Say \"Hello\"", "\"A B\"", "Say \"Hello\"", "A B  ")]
	[InlineData("ALF \"   A \"\tMixed Case", "\"   A \"", "Mixed Case", "   A ")]
	[InlineData("ALF \"A B", "\"A B", "", "A B  ")]
	[InlineData("ALF \"", "\"", "", "     ")]
	[InlineData("ALF \"\"", "\"\"", "", "     ")]
	[InlineData("ALF abcdef  trailing", "ABCDEF", "trailing", "ABCDE")]
	public void CharacterConstantPreservesSpacesAndSeparatesComments(string source, string operand, string comment, string expected)
	{
		var result = Assembler.Assemble([$"label\t{source}", " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		var line = (ParsedSourceLine)result.PreInstructions[0];
		line.LocationField.Should().Be("LABEL");
		line.AddressField.Should().Be(operand);
		line.Comment.Should().Be(comment);
		var word = ((LoaderInstruction.Instance)result.Instances[0]).Value;
		for (int i = 0; i < expected.Length; i++)
			((char)word[i]).Should().Be(expected[i]);
	}

	[Fact]
	public void MnemonicsAndSymbolsAreIndependentOfCurrentCulture()
	{
		var original = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
			var result = Assembler.Assemble(["init inc1 1", " end init"]);
			result.Findings.ContainsErrors.Should().BeFalse();
			result.Symbols["INIT"].Should().NotBeNull();
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}
	}

	[Theory]
	[InlineData(" NOP")]
	[InlineData("\tNOP  \t")]
	public void MissingOptionalFieldsAreEmpty(string source)
	{
		var result = Assembler.Assemble([source, " END 0"]);
		result.Findings.ContainsErrors.Should().BeFalse();
		var line = (ParsedSourceLine)result.PreInstructions[0];
		line.LocationField.Should().BeEmpty();
		line.OpField.Should().Be("NOP");
		line.AddressField.Should().BeEmpty();
		line.Comment.Should().BeEmpty();
	}
}
