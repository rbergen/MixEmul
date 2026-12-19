using System.Linq;
using MixLib.Type;

namespace MixLib.Tests;

public class MemorySearchTests
{
	private static SearchParameters SearchFor(string value, int? start = null, bool wrap = false)
		=> new()
		{
			SearchFields = FieldTypes.Value,
			SearchText = value,
			SearchFromWordIndex = start,
			WrapSearch = wrap
		};

	[Fact]
	public void SearchStopsAtLastAddressEvenWhenAllWordsAreAllocated()
	{
		var memory = new Memory(-1, 0);
		memory[-1].LongValue = 1;
		memory[0].LongValue = 2;

		memory.FindMatch(SearchFor("0")).Should().BeNull();
	}

	[Fact]
	public void SearchWrapsToFirstEmptyWordWithoutAllocatingIt()
	{
		var memory = new Memory(-1, 0);
		memory[0].LongValue = 2;

		memory.FindMatch(SearchFor("0", 0, wrap: true)).WordIndex.Should().Be(-1);
		memory.Cast<MemoryFullWord>().Should().ContainSingle();
	}

	[Fact]
	public void ViewStartsAtItsOwnLowerBoundAndReturnsLogicalAddresses()
	{
		var memory = new Memory(0, 10);
		var view = new MemoryView(memory, 1, 4, 5);
		memory[0].LongValue = 42;
		memory[7].LongValue = 42;
		var options = SearchFor("42");

		view.FindMatch(options).WordIndex.Should().Be(2);
		options.SearchFromWordIndex.Should().BeNull();
	}

	[Fact]
	public void WrappedSearchResetsCaretAtViewBoundary()
	{
		var memory = new Memory(0, 10);
		var view = new MemoryView(memory, 1, 4, 5);
		memory[6].LongValue = 42;
		memory[10].LongValue = 42;
		var options = SearchFor("42", 3, wrap: true);
		options.SearchFromField = FieldTypes.Value;
		options.SearchFromFieldIndex = 2;

		view.FindMatch(options).WordIndex.Should().Be(1);
		options.SearchFromFieldIndex.Should().Be(2);
	}
}
