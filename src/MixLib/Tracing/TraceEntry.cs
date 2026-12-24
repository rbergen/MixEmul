using System;
using System.Collections.Immutable;
using System.Linq;
using MixLib.Misc;
using MixLib.Modules;
using MixLib.Type;

namespace MixLib.Tracing;

// A trace is a display record, never a resumable execution context.
public readonly record struct TraceWord(int Bits)
{
	public static TraceWord Read(IWord word) => new((int)word.MagnitudeLongValue |
		(word.Sign == Word.Signs.Negative ? 1 << 30 : 0));

	internal void CopyTo(Word word)
	{
		word.MagnitudeLongValue = Bits & 0x3fffffff;
		word.Sign = Bits >> 30 == 0 ? Word.Signs.Positive : Word.Signs.Negative;
	}

	public override string ToString() => (Bits >> 30 == 0 ? "+" : "-") + (Bits & 0x3fffffff);
}

public readonly record struct TraceAddress(bool Module, int Address)
{
	public override string ToString() => (Module ? "Extensions " : "Main ") + Address;
}

public readonly record struct TraceCell(TraceWord Value, string Source, long Ticks, long Executions)
{
	internal static TraceCell Read(MemoryFullWord word) =>
		new(TraceWord.Read(word), word.SourceLine, word.ProfilingTickCount, word.ProfilingExecutionCount);
}

public readonly record struct TraceChange(TraceAddress Location, TraceCell? Before, TraceCell? After)
{
	public bool ValueChanged => Before.GetValueOrDefault().Value != After.GetValueOrDefault().Value;
}

public sealed record DeviceAction(int Unit, string Description, int? Address = null,
	int Position = 0, int Length = 0, string Bytes = null, string Characters = null, bool Failed = false,
	long Operation = 0, int? Origin = null);

public readonly record struct DeviceIndicator(string Name, string Status, bool Busy);

public sealed record TraceRegisters(ImmutableArray<TraceWord> Words, Registers.CompValues Comparison, bool Overflow)
{
	internal static TraceRegisters Capture(Registers registers)
	{
		var words = ImmutableArray.CreateBuilder<TraceWord>(Registers.RegisterCount);
		for (int i = 0; i <= Registers.MaxOffset; i++)
			words.Add(TraceWord.Read(registers[i]));
		words.Add(TraceWord.Read(registers.RJ));
		return new(words.MoveToImmutable(), registers.CompareIndicator, registers.OverflowIndicator);
	}

	internal bool Matches(Registers registers)
	{
		for (int i = 0; i <= Registers.MaxOffset; i++)
			if (Words[i] != TraceWord.Read(registers[i]))
				return false;
		return Words[^1] == TraceWord.Read(registers.RJ) && Comparison == registers.CompareIndicator
			&& Overflow == registers.OverflowIndicator;
	}

	internal void CopyTo(Registers registers)
	{
		for (int i = 0; i <= Registers.MaxOffset; i++)
			Words[i].CopyTo(registers[i]);
		Words[^1].CopyTo(registers.RJ);
		registers.CompareIndicator = Comparison;
		registers.OverflowIndicator = Overflow;
	}
}

public enum TraceEvent { Initial, Tick, Loader, Interrupt, Device, ModuleEntry, ModuleReturn, ModuleInstruction, Fault }

public sealed record TraceEntry(long Sequence, long Advance, long Ticks, int TimerPhase, int PC, int? ModulePC,
	ModuleBase.RunMode Mode, ModuleBase.RunStatus Status, TraceRegisters Registers, bool Profiling,
	TraceEvent Kind, string Description, bool EndOfTick, bool StepBoundary, TraceAddress? Started,
	TraceWord? Instruction, TraceWord? Operand, ImmutableArray<TraceChange> Changes,
	ImmutableArray<DeviceIndicator> Devices, ImmutableArray<DeviceAction> Actions, ImmutableArray<LogLine> Messages)
{
	internal bool UpdatedDevices { get; init; }
	public bool PCChanged { get; init; }
	public bool ModulePCChanged { get; init; }
	public TraceAddress? Executing { get; init; }
	public long? Occurrence { get; init; }
	public long? Caller { get; init; }
	public TraceWord? CallingInstruction { get; init; }
	public bool IsEvent => Kind != TraceEvent.Tick || !Messages.IsEmpty || !Actions.IsEmpty;
	internal long Cost => 576L + 128L * Changes.Length
		+ (UpdatedDevices ? 128L * Devices.Length : 0) + 2L * (Description?.Length ?? 0)
		+ Actions.Sum(a => 256L + 2L * (a.Description.Length + (a.Bytes?.Length ?? 0) + (a.Characters?.Length ?? 0)))
		+ Messages.Sum(m => 128L + 2L * ((m.Title?.Length ?? 0) + (m.Message?.Length ?? 0)));
}
