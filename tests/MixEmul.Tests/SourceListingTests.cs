using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixAssembler;
using MixAssembler.Finding;
using MixAssembler.Instruction;
using MixGui.Components;
using Xunit;

namespace MixEmul.Tests;

public class SourceListingTests
{
	[Fact]
	public Task ListingMatchesTheAssembledAnnotationAndHandlesMissingLines() => UiThread.Run(() =>
	{
		var result = Assembler.Assemble(["START LDA 42 NOTE", " END START"]);
		var annotation = result.Instances[0].SourceLine;
		using var view = new SourceCodeControl { Instructions = result.PreInstructions };
		var box = Assert.IsAssignableFrom<RichTextBox>(view.Controls.Find("mSourceBox", true).Single());
		Assert.Equal(annotation, box.Lines[0]);
		view.Instructions = [new ParsedSourceLine(10, "* COMMENT")];
		Assert.True(string.IsNullOrWhiteSpace(box.Lines[0]));
		Assert.Equal("* COMMENT", box.Lines[10]);
		view.MarkedFinding = new AssemblyInfo("note", 10, LineSection.CommentField, 2, 7);
		Assert.Equal(box.Text.IndexOf("COMMENT", System.StringComparison.Ordinal), box.SelectionStart);
	});
}
