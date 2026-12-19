namespace MixAssembler.Tests;

public class OperandDiagnosticTests
{
	[Theory]
	[InlineData(" LDA 1,70-MISSING", 5, 7, "MISSING")]
	[InlineData(" LDA 1(70-MISSING)", 5, 7, "MISSING")]
	[InlineData(" CON 1(6-MISSING)", 4, 7, "MISSING")]
	[InlineData(" CON 1H+2", 1, 1, "definition")]
	[InlineData(" LDA 6/MISSING", 2, 7, "MISSING")]
	[InlineData(" LDA 6//MISSING", 3, 7, "MISSING")]
	[InlineData(" LDA 6/0", 2, 1, "division by zero")]
	[InlineData(" LDA 1,6//0", 5, 1, "division by zero")]
	[InlineData(" LDA 1(6/0)", 4, 1, "division by zero")]
	[InlineData(" LDA 1,64", 1, 3, "index value invalid")]
	[InlineData(" LDA 1(64)", 1, 4, "field value invalid")]
	[InlineData(" ORIG 1/0", 2, 1, "division by zero")]
	[InlineData("SIZE EQU 5,1/0", 4, 1, "division by zero")]
	[InlineData(" CON 5,1(63)", 3, 4, "field must be a fieldspec")]
	[InlineData(" LDA =5,1/0=", 5, 1, "division by zero")]
	[InlineData(" LDA ?", 0, 1, "unable to parse address")]
	[InlineData(" LDA 1,", 1, 1, "unable to parse index")]
	[InlineData(" LDA 1()", 1, 2, "unable to parse field")]
	public void ReportsOneErrorAtTheOffendingText(string source, int start, int length, string message)
	{
		var result = Assembler.Assemble([source, " END 0"]);
		result.Instances.Should().BeNull();
		var error = result.Findings.Should().ContainSingle().Which;
		error.LineSection.Should().Be(LineSection.AddressField);
		error.StartCharIndex.Should().Be(start);
		error.Length.Should().Be(length);
		error.Message.Should().Contain(message);
	}

	[Fact]
	public void InteractiveAssemblyKeepsSeparateIndexAndFieldErrors()
	{
		var instruction = Assembler.Assemble("LDA 1,7(63)", 0, out _, null, out var findings);
		instruction.Should().BeNull();
		findings.Should().HaveCount(2);
		findings[0].StartCharIndex.Should().Be(1);
		findings[0].Length.Should().Be(2);
		findings[1].StartCharIndex.Should().Be(3);
		findings[1].Length.Should().Be(4);
	}

	[Fact]
	public void InteractiveAssemblyReportsOnlyTheDivisor()
	{
		var instruction = Assembler.Assemble("LDA 1,6//0", 0, out _, null, out var findings);
		instruction.Should().BeNull();
		var error = findings.Should().ContainSingle().Which;
		error.StartCharIndex.Should().Be(5);
		error.Length.Should().Be(1);
		error.Message.Should().Contain("division by zero");
	}

	[Fact]
	public void ErrorOnEarlierLineDoesNotSuppressLaterFallback()
	{
		var result = Assembler.Assemble([" LDA 1/0", " CON ?", " END 0"]);
		result.Findings.Should().HaveCount(2);
		result.Findings[0].LineNumber.Should().Be(0);
		result.Findings[1].LineNumber.Should().Be(1);
		result.Findings[1].Message.Should().Contain("unable to parse value");
	}
}
