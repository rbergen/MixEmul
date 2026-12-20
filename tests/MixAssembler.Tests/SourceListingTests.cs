using MixAssembler.Instruction;
using Xunit;

namespace MixAssembler.Tests;

public class SourceListingTests
{
	[Theory]
	[InlineData("LOC", "LDA", "1", "NOTE", "LOC       LDA   1           NOTE")]
	[InlineData("LONGSYMBOL", "LONGOP", "LONGSYMBOL+1", "NOTE", "LONGSYMBOL  LONGOP  LONGSYMBOL+1  NOTE")]
	public void FieldsMatchTheListing(string location, string op, string address, string comment, string expected)
	{
		var line = new ParsedSourceLine(0, location, op, address, comment, null, null);
		Assert.Equal(expected, line.Format());
		foreach (var (section, text) in new[] { (LineSection.LocationField, location), (LineSection.OpField, op),
			(LineSection.AddressField, address), (LineSection.CommentField, comment), (LineSection.EntireLine, expected) })
		{
			var (start, length) = line.GetSectionSpan(section);
			Assert.Equal(text, expected.Substring(start, length));
		}
	}

	[Fact]
	public void WholeLineHighlightExcludesPaddingAfterTheOperand()
	{
		var line = new ParsedSourceLine(0, "", "LDA", "1", "", null, null);
		var (start, length) = line.GetSectionSpan(LineSection.EntireLine);
		Assert.Equal(line.Format().TrimEnd(), line.Format().Substring(start, length));
	}
}
