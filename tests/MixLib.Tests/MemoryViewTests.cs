using System;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tests;

public class MemoryViewTests
{
	[Theory]
	[InlineData(-1)]
	[InlineData(3)]
	public void OutOfViewAccessCannotReachAdjacentStorage(int index)
	{
		var memory = new Memory(0, 9);
		var view = new MemoryView(memory, 0, 2, 3);
		var adjacent = memory[index + 3];
		adjacent.LongValue = 42;
		adjacent.SourceLine = "original";

		Assert.Throws<ArgumentOutOfRangeException>(() => view[index]);
		Assert.Throws<ArgumentOutOfRangeException>(() => view[index] = memory[0]);
		Assert.Throws<ArgumentOutOfRangeException>(() => view.GetStoredWord(index));
		Assert.Throws<ArgumentOutOfRangeException>(() => view.GetRealWord(index));
		Assert.Throws<ArgumentOutOfRangeException>(() => view.ResetRealWord(index));
		Assert.Throws<ArgumentOutOfRangeException>(() => view.ClearRealWordSourceLine(index));

		adjacent.LongValue.Should().Be(42);
		adjacent.SourceLine.Should().Be("original");
	}

	[Theory]
	[InlineData(3)]
	[InlineData(-3)]
	public void OffsetOnlyViewMapsTheEntireSource(int offset)
	{
		var memory = new Memory(-2, 4);
		var view = new MemoryView(memory, offset);
		view.WordCount.Should().Be(memory.WordCount);
		view[-2 - offset].LongValue = -17;
		view[4 - offset].LongValue = 42;
		memory[-2].LongValue.Should().Be(-17);
		memory[4].LongValue.Should().Be(42);
	}

	[Fact]
	public void BulkOperationsStopAtTheLargestLogicalIndex()
	{
		var memory = new Memory(0, 1);
		var view = new MemoryView(memory, int.MaxValue - 1, int.MaxValue, 1 - int.MaxValue);
		memory[1].SourceLine = "last";
		memory[0].LongValue = 42;
		view.ClearSourceLines();
		memory[1].SourceLine.Should().BeNull();
		memory[0].LongValue.Should().Be(42);
		view.Reset();
		memory[0].LongValue.Should().Be(0);
	}

	[Fact]
	public void FailedChangesLeaveBothEndpointsUsable()
	{
		var memory = new Memory(0, 9);
		var view = new MemoryView(memory, 1, 3, 5);
		Assert.Throws<IndexOutOfRangeException>(() => view.MinWordIndex = 4);
		Assert.Throws<IndexOutOfRangeException>(() => view.MaxWordIndex = 0);
		Assert.Throws<IndexOutOfRangeException>(() => view.IndexOffset = int.MaxValue);

		view[1].LongValue = 1;
		view[3] = view[1];
		memory[6].LongValue.Should().Be(1);
		memory[8].LongValue.Should().Be(1);
	}

	[Fact]
	public void ActiveViewFollowsModeWhileFullMemoryRetainsControlWords()
	{
		using var machine = Mix.CreateSynchronous();
		var view = machine.Memory;
		machine.Mode = ModuleBase.RunMode.Control;
		view[-12].LongValue = 42;
		machine.Mode = ModuleBase.RunMode.Normal;
		Assert.Throws<ArgumentOutOfRangeException>(() => view[-12]);
		machine.FullMemory[-12].LongValue.Should().Be(42);
		machine.Mode = ModuleBase.RunMode.Control;
		view[-12].LongValue.Should().Be(42);
	}

	[Fact]
	public void FloatingPointRegisterStorageIsOutsideTheProgramView()
	{
		using var machine = Mix.CreateSynchronous();
		var module = new FloatingPointModule(machine);
		int firstReserved = module.Memory.MaxWordIndex + 1;
		module.FullMemory[firstReserved].LongValue = 42;
		Assert.Throws<ArgumentOutOfRangeException>(() => module.Memory[firstReserved]);
		module.Memory.Reset();
		module.FullMemory[firstReserved].LongValue.Should().Be(42);
	}
}
