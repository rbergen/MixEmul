using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MixLib.Type;

namespace MixLib.Tracing;

public sealed class TraceHistory
{
	internal const int BlockLength = 2048;

	internal sealed record Block(long First, Dictionary<TraceAddress, TraceCell> Baseline)
	{
		internal readonly List<TraceEntry> Entries = [];
		internal long CheckpointBytes { get; } = 256L + Baseline.Count * 96L;
		internal long Bytes => CheckpointBytes + EntryBytes;
		internal long EntryBytes;
	}

	private readonly Queue<Block> blocks = new();
	private readonly long budget;
	private Block tail;
	private volatile TraceEntry latest;
	private volatile bool trimmed;
	private long workingBytes;
	private int peakCells;
	internal readonly Dictionary<TraceAddress, TraceCell> Current = [];
	internal InstructionSet Instructions { get; }
	internal int ModuleMax { get; }
	public long First => this.blocks.Peek().First;
	public long LatestTick => this.latest?.Ticks ?? 0;
	public long Last { get; private set; } = -1;
	public long EstimatedBytes { get; private set; }
	public bool Truncated => this.trimmed;
	public bool Sealed { get; internal set; }
	public bool DifferentProgram { get; internal set; }
	public ImmutableDictionary<string, (Word.Signs Sign, long Magnitude)> MainSymbols { get; }
	public ImmutableDictionary<string, (Word.Signs Sign, long Magnitude)> ModuleSymbols { get; }

	internal TraceHistory(Mix mix, int limit, SymbolCollection symbols)
	{
		this.budget = (long)limit << 20;
		Instructions = mix.FullMemory.Instructions;
		ModuleMax = mix.ExtensionModule?.FullMemory.MaxWordIndex ?? -1;
		MainSymbols = Symbols(symbols);
		ModuleSymbols = Symbols(mix.ExtensionModule?.Symbols);
		Capture((Memory)mix.FullMemory, false);
		if (mix.ExtensionModule != null)
			Capture((Memory)mix.ExtensionModule.FullMemory, true);
		this.peakCells = Current.Count;
		this.workingBytes = EstimatedBytes = Current.Sum(x => 256L + 2L * (x.Value.Source?.Length ?? 0)) +
			MainSymbols.Keys.Concat(ModuleSymbols.Keys).Sum(k => 160L + k.Length * 2L);

		void Capture(Memory memory, bool module)
		{
			foreach (MemoryFullWord word in memory)
				Current.Add(new(module, word.Index), TraceCell.Read(word));
		}

		static ImmutableDictionary<string, (Word.Signs Sign, long Magnitude)> Symbols(SymbolCollection source) =>
			(source ?? []).Where(s => s is IValueSymbol).ToImmutableDictionary(s => s.Name, s => (s.GetSign(0), s.GetMagnitude(0)));
	}

	internal void Append(TraceEntry entry)
	{
		// Charge for the working dictionary even after cells are removed, as it retains capacity.
		long growth = 256L * Math.Max(0, Current.Count - this.peakCells);
		long bytes = entry.Cost;
		long available = this.budget - this.workingBytes - growth;
		if (this.tail == null || this.tail.Entries.Count >= BlockLength ||
			this.tail.EntryBytes + bytes > this.budget / 3 || this.tail.Bytes + bytes > available)
		{
			var next = new Block(entry.Sequence, new(Current));
			if (next.Bytes + bytes > available)
				throw new InvalidOperationException("Increase the trace memory limit to hold a checkpoint.");
			this.blocks.Enqueue(next);
			this.tail = next;
			EstimatedBytes += next.Bytes;
		}
		this.tail.Entries.Add(entry);
		this.tail.EntryBytes += bytes;
		this.peakCells = Math.Max(this.peakCells, Current.Count);
		this.workingBytes += growth;
		EstimatedBytes += growth;
		EstimatedBytes += bytes;
		Last = entry.Sequence;
		while (EstimatedBytes > this.budget && this.blocks.Count > 1)
		{
			EstimatedBytes -= this.blocks.Dequeue().Bytes;
			this.trimmed = true;
		}
		this.latest = entry;
	}

	// Only obtain a reader at a handoff, when the recording is not being extended.
	public TraceReader OpenReader() => new(this, this.blocks.ToArray());
}

public sealed class TraceReader
{
	private readonly TraceHistory.Block[] blocks;
	private readonly int[] offsets;
	private int position = -1;
	public Memory Main { get; }
	public Memory Module { get; }
	public Registers Registers { get; } = new();
	public int Count { get; }
	public int Position => this.position;
	public TraceEntry Current => this[position];

	internal TraceReader(TraceHistory history, TraceHistory.Block[] blocks)
	{
		this.blocks = blocks;
		this.offsets = blocks.Select(b => checked((int)(b.First - history.First))).ToArray();
		Count = checked((int)(history.Last - history.First + 1));
		Main = new Memory(Mix.MemoryMinIndex, Mix.MemoryMaxIndex) { Instructions = history.Instructions };
		if (history.ModuleMax >= 0)
			Module = new Memory(0, history.ModuleMax) { Instructions = InstructionSet.ExtensionModule };
		Seek(Count - 1);
	}

	private int BlockIndex(int index)
	{
		if ((uint)index >= Count)
			throw new ArgumentOutOfRangeException(nameof(index));
		int result = Array.BinarySearch(this.offsets, index);
		return result >= 0 ? result : ~result - 1;
	}

	public TraceEntry this[int index]
	{
		get
		{
			int block = BlockIndex(index);
			return this.blocks[block].Entries[index - this.offsets[block]];
		}
	}

	/// <summary>Inclusive positions for one clock reading, including module and device observations.</summary>
	public (int First, int Last) TickRange(long tick)
	{
		int first = Boundary(false);
		if (first == Count || this[first].Ticks != tick)
			throw new ArgumentOutOfRangeException(nameof(tick));
		return (first, Boundary(true) - 1);

		int Boundary(bool after)
		{
			int low = 0, high = Count;
			while (low < high)
			{
				int mid = low + (high - low) / 2;
				long value = this[mid].Ticks;
				if (value < tick || after && value == tick) low = mid + 1;
				else high = mid;
			}
			return low;
		}
	}

	public void Seek(int target)
	{
		int block = BlockIndex(target);
		if (this.position < 0 || Math.Abs(target - this.position) > TraceHistory.BlockLength)
		{
			Main.Reset();
			Module?.Reset();
			foreach (var pair in this.blocks[block].Baseline)
				Write(pair.Key, pair.Value);
			this.position = this.offsets[block];
		}
		while (this.position < target)
			foreach (var change in this[++this.position].Changes)
				Write(change.Location, change.After);
		while (this.position > target)
			foreach (var change in this[this.position--].Changes)
				Write(change.Location, change.Before);
		Current.Registers.CopyTo(Registers);
	}

	private void Write(TraceAddress location, TraceCell? cell)
	{
		var memory = location.Module ? Module : Main;
		if (cell is not { } value)
		{
			memory.ResetRealWord(location.Address);
			return;
		}
		var word = memory.GetRealWord(location.Address);
		value.Value.CopyTo(word);
		word.SourceLine = value.Source;
		word.SetRecordedCounts(value.Ticks, value.Executions);
	}
}
