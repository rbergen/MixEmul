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

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void WrapRevisitsTheSkippedPrefixOfTheStartingWord(bool offset, bool empty)
	{
		var source = new Memory(0, 10);
		IMemory memory = offset ? new MemoryView(source, 0, 2, 5) : source;
		if (!empty)
			memory[0].LongValue = 1234;
		else
			for (int i = 1; i <= memory.MaxWordIndex; i++)
				memory[i].LongValue = 1;

		var options = SearchFor(empty ? "0" : "12", 0);
		options.SearchFromField = FieldTypes.Value;
		options.SearchFromFieldIndex = 1;
		memory.FindMatch(options).Should().BeNull();
		options.WrapSearch = true;
		memory.FindMatch(options).WordIndex.Should().Be(0);
		options.SearchFromFieldIndex.Should().Be(1);
	}

	[Fact]
	public void WrappedSearchVisitsEarlierAddressesBeforeTheStartingWord()
	{
		var memory = new Memory(-2, 2);
		memory[-2].LongValue = 42;
		memory[1].LongValue = 42;
		var options = SearchFor("42", 1, wrap: true);
		options.SearchFromField = FieldTypes.Chars;
		memory.FindMatch(options).WordIndex.Should().Be(-2);
	}

	[Fact]
	public void SignedZeroCanBeFoundAsDisplayed()
	{
		var memory = new Memory(0, 2);
		memory[1].Sign = Word.Signs.Negative;
		var result = memory.FindMatch(SearchFor("-0"));
		result.WordIndex.Should().Be(1);
		result.FieldIndex.Should().Be(0);
	}
}
