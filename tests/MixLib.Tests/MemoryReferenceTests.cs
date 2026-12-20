using System;
using System.Linq;
using MixLib.Type;

namespace MixLib.Tests;

public class MemoryReferenceTests
{
	[Fact]
	public void EarlierReferenceSeesLaterWritesAndCanClearThem()
	{
		var memory = new Memory(0, 9);
		var word = memory[3];
		int hash = word.GetHashCode();

		memory[3].LongValue = 42;
		memory[3].SourceLine = "CON 42";
		memory[3].IncreaseProfilingTickCount(5);

		word.LongValue.Should().Be(42);
		word.SourceLine.Should().Be("CON 42");
		word.ProfilingTickCount.Should().Be(5);
		word.LongValue = 0;
		word.SourceLine = null;
		memory.HasContents(3).Should().BeFalse();
		word.GetHashCode().Should().Be(hash);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ReferencesFollowAddressAcrossReset(bool resetAll)
	{
		var memory = new Memory(0, 9);
		var view = new MemoryView(memory, 0, 2, 3);
		var before = view[0];
		before.LongValue = 42;
		var after = memory[3];
		memory[2].LongValue = 7;

		if (resetAll)
			memory.Reset();
		else
			view.Reset();

		before.LongValue.Should().Be(0);
		after.LongValue.Should().Be(0);
		after.Sign = Word.Signs.Negative;
		before.Sign.Should().Be(Word.Signs.Negative);
		memory[3].Sign.Should().Be(Word.Signs.Negative);
		memory[2].LongValue.Should().Be(resetAll ? 0 : 7);
	}

	[Fact]
	public void DirectStorageChangesAreVisibleToExistingAndNewReferences()
	{
		var memory = new Memory(0, 9);
		memory.GetRealWord(3).LongValue = 17;
		var reference = memory[3];
		reference.LongValue.Should().Be(17);

		memory.ResetRealWord(3);
		reference.LongValue.Should().Be(0);
		memory.GetRealWord(3).LongValue = 42;
		reference.LongValue.Should().Be(42);
	}

	[Theory]
	[InlineData(-2)]
	[InlineData(2)]
	public void DirectStorageAccessRespectsMemoryBounds(int address)
	{
		var memory = new Memory(-1, 1);
		Assert.Throws<ArgumentOutOfRangeException>(() => memory.GetRealWord(address));
		Assert.Throws<ArgumentOutOfRangeException>(() => memory.GetStoredWord(address));
		Assert.Throws<ArgumentOutOfRangeException>(() => memory.ResetRealWord(address));
		Assert.Throws<ArgumentOutOfRangeException>(() => memory.ClearRealWordSourceLine(address));
		memory.Cast<MemoryFullWord>().Should().BeEmpty();
	}

	[Fact]
	public void EnumerationKeepsItsAddressSetAcrossStorageChanges()
	{
		var memory = new Memory(0, 9);
		memory[1].LongValue = 42;
		var words = memory.GetEnumerator();
		memory.Reset();
		memory[2].LongValue = 7;

		words.MoveNext().Should().BeTrue();
		((MemoryFullWord)words.Current).Index.Should().Be(1);
		words.MoveNext().Should().BeFalse();
	}

	[Fact]
	public void ClearingAByteWithNullMatchesStoredWordBehavior()
	{
		var memory = new Memory(0, 9);
		var word = memory[3];
		word[4] = null;
		memory.GetStoredWord(3).Should().BeNull();
		word[4] = 42;
		word[4] = null;
		word.LongValue.Should().Be(0);
	}

	[Fact]
	public void ReadsAndDefaultWritesKeepStorageSparse()
	{
		var memory = new Memory(0, 9);
		var word = memory[3];
		word.LongValue.Should().Be(0);
		word.Magnitude = [1, 0, 0, 0, 0, 0];
		word.SourceLine = null;
		word.Sign = Word.Signs.Positive;
		memory.Cast<MemoryFullWord>().Should().BeEmpty();

		word.Magnitude = [1, 2];
		memory[3].LongValue.Should().Be(66);
	}
}
