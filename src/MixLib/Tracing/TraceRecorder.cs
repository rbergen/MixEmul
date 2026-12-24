using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using MixLib.Device;
using MixLib.Misc;
using MixLib.Modules;
using MixLib.Settings;
using MixLib.Type;

namespace MixLib.Tracing;

/// <summary>Single writer on the current execution thread. Read only at a stopped-machine handoff.</summary>
public sealed class TraceRecorder
{
	private readonly Mix machine;
	private readonly HashSet<TraceAddress> dirty = [];
	private readonly List<DeviceAction> actions = [];
	private readonly List<LogLine> messages = [];
	private ImmutableArray<DeviceIndicator> indicators;
	private bool deviceAdvanced;
	private long advance;
	private int writer;
	private bool loader;
	private bool complete;
	private TraceAddress? started;
	private TraceAddress? executing;
	private long? occurrence;
	private long? caller;
	private TraceWord? callingInstruction;
	private TraceWord? instruction;
	private TraceWord? operand;
	private string mnemonic;
	private TraceEntry last;
	private bool enabled;
	private Memory module;
	public const int MinimumLimitMiB = 4;
	public const int DefaultLimitMiB = 64;
	public const int MaximumLimitMiB = 1024;
	private int limit = DefaultLimitMiB;
	private long operation;

	internal TraceRecorder(Mix machine) => this.machine = machine;
	public TraceHistory History { get; private set; }
	public string Error { get; private set; }
	public SymbolCollection Symbols { private get; set; }
	public int LimitMiB
	{
		get => this.limit;
		set
		{
			if (value is < MinimumLimitMiB or > MaximumLimitMiB) throw new ArgumentOutOfRangeException(nameof(value));
			if (value == this.limit) return;
			this.limit = value;
			Seal();
		}
	}

	public bool Enabled
	{
		get => this.enabled;
		set
		{
			if (value == this.enabled) return;
			this.enabled = value;
			this.machine.ActiveTrace = value ? this : null;
			if (!value) Seal();
			else Error = null;
		}
	}

	public void Clear()
	{
		Seal();
		History = null;
		this.last = null;
		Error = null;
	}

	public void Seal(bool programChanged = false)
	{
		if (History == null) return;
		History.DifferentProgram |= programChanged;
		History.Sealed = true;
		Detach();
	}

	private void Detach()
	{
		this.writer = 0;
		ObserveRegisters(false);
		((Memory)this.machine.FullMemory).TraceChange = null;
		if (this.module != null) this.module.TraceChange = null;
		this.module = null;
		foreach (MixDevice device in this.machine.Devices)
			device.Recorder = null;
		this.dirty.Clear();
		this.actions.Clear();
		this.messages.Clear();
	}

	internal void Edited()
	{
		if (this.writer == 0 && History != null) History.Sealed = true;
	}

	private void RegisterEdited(Word _) => Edited();

	private void ObserveRegisters(bool observe)
	{
		for (int i = 0; i < Registers.RegisterCount; i++)
		{
			var register = i == Registers.MaxOffset + 1 ? this.machine.Registers.RJ : this.machine.Registers[i];
			if (observe) register.WordValueChanged += RegisterEdited;
			else register.WordValueChanged -= RegisterEdited;
		}
		this.machine.Registers.Edited = observe ? Edited : null;
	}

	internal bool Writing => this.writer == Environment.CurrentManagedThreadId;
	internal void Dirty(bool extension, int address)
	{
		if (Writing) this.dirty.Add(new(extension, address));
		else if (History != null) History.Sealed = true;
	}

	public bool Changed => History != null && (History.Sealed || this.last == null ||
		this.last.PC != this.machine.ProgramCounter || this.last.Mode != this.machine.Mode ||
		this.last.ModulePC != this.machine.ExtensionModule?.ProgramCounter ||
		this.last.Ticks != this.machine.TickCounter || this.last.Profiling != ExecutionSettings.ProfilingEnabled ||
		!this.last.Registers.Matches(this.machine.Registers));

	internal void Begin(bool loader = false)
	{
		var previous = History;
		try
		{
			this.loader = loader;
			this.complete = false;
			this.started = null;
			bool restart = History == null || Changed;
			if (restart || this.last.StepBoundary)
			{
				this.instruction = null;
				this.executing = null;
				this.occurrence = null;
				this.mnemonic = null;
			}
			if (restart)
			{
				Clear();
				this.advance = 0;
				this.caller = null;
				this.callingInstruction = null;
				this.operand = null;
				this.indicators = default;
				History = new TraceHistory(this.machine, this.limit, Symbols);
				ObserveRegisters(true);
				((Memory)this.machine.FullMemory).TraceChange = index => Dirty(false, index);
				this.module = this.machine.ExtensionModule?.FullMemory as Memory;
				if (this.module != null) this.module.TraceChange = index => Dirty(true, index);
				foreach (MixDevice device in this.machine.Devices)
					device.Recorder = this;
				this.writer = Environment.CurrentManagedThreadId;
				Capture(TraceEvent.Initial, this.machine.InstructionInProgress
					? "Recording started during an instruction" : "Start of recording", true);
			}
			this.writer = Environment.CurrentManagedThreadId;
			this.advance++;
		}
		catch (Exception error)
		{
			Fail(error);
			History ??= previous;
		}
	}

	internal void Start(bool module, int pc, IWord word, string name)
	{
		this.occurrence = History.Last + 1;
		this.executing = this.started = new(module, pc);
		this.instruction = TraceWord.Read(word);
		this.mnemonic = name;
	}

	internal void Complete(string name)
	{
		this.complete = true;
		this.mnemonic = name;
	}
	internal void Message(LogLine message)
	{
		if (Writing) this.messages.Add(message);
	}

	internal void Enter(string name, IWord value)
	{
		this.caller = this.occurrence;
		this.callingInstruction = this.instruction;
		this.operand = value == null ? null : TraceWord.Read(value);
		Event(TraceEvent.ModuleEntry, "Enter " + name);
	}

	internal void DeviceAdvanced() => this.deviceAdvanced = true;

	internal long NextOperation() => ++this.operation;
	internal int? Origin => this.loader ? null : this.machine.ProgramCounter;

	internal void Device(DeviceAction action)
	{
		if (!Writing) return;
		this.actions.Add(action);
		Event(TraceEvent.Device, $"{action.Unit} {action.Description}");
	}

	internal void Event(TraceEvent kind, string description)
	{
		if (!Writing) return;
		try { Capture(kind, description, false); }
		catch (Exception error) { Fail(error); }
	}

	internal void End()
	{
		if (!Writing) return;
		try
		{
			var kind = this.machine.IsError ? TraceEvent.Fault :
				this.loader ? TraceEvent.Loader :
				this.last.Mode == ModuleBase.RunMode.Module && this.machine.Mode != ModuleBase.RunMode.Module ? TraceEvent.ModuleReturn :
				this.machine.Mode == ModuleBase.RunMode.Module ? TraceEvent.ModuleInstruction : TraceEvent.Tick;
			string description = kind switch
			{
				TraceEvent.ModuleReturn => "Return to MIX",
				TraceEvent.Loader => "GO",
				TraceEvent.Fault => this.machine.Status.ToString(),
				_ => this.mnemonic ?? this.machine.Status.ToString()
			};
			Capture(kind, description, true);
			if (this.machine.Mode != ModuleBase.RunMode.Module)
			{
				this.operand = null;
				this.caller = null;
				this.callingInstruction = null;
			}
			this.writer = 0;
		}
		catch (Exception error) { Fail(error); }
	}

	internal void Fail(Exception error)
	{
		Enabled = false;
		if (History?.Last < 0) History = null;
		Error = "Trace stopped. " + error.Message;
	}

	private ImmutableArray<TraceChange> CaptureChanges()
	{
		if (this.dirty.Count == 0) return [];
		var changes = ImmutableArray.CreateBuilder<TraceChange>(this.dirty.Count);
		foreach (var location in this.dirty)
		{
			var memory = location.Module ? this.module : this.machine.FullMemory;
			var word = memory.GetStoredWord(location.Address);
			TraceCell? old = History.Current.TryGetValue(location, out var previous) ? previous : null;
			TraceCell? next = word == null ? null : TraceCell.Read(word);
			if (old == next) continue;
			changes.Add(new(location, old, next));
			if (next.HasValue) History.Current[location] = next.Value;
			else History.Current.Remove(location);
		}
		return changes.DrainToImmutable();
	}

	private void Capture(TraceEvent kind, string description, bool end)
	{
		var changes = CaptureChanges();
		bool refreshDevices = this.indicators.IsDefault || this.actions.Count != 0 || this.deviceAdvanced;
		if (refreshDevices)
			this.indicators = this.machine.Devices.Cast<MixDevice>()
				.Select(d => new DeviceIndicator(d.ShortName, d.RecordedStatus, d.Busy)).ToImmutableArray();

		var entry = new TraceEntry(History.Last + 1, this.advance, this.machine.TickCounter,
			this.machine.TimerPhase, this.machine.ProgramCounter, this.machine.ExtensionModule?.ProgramCounter,
			this.machine.Mode, this.machine.Status, TraceRegisters.Capture(this.machine.Registers),
			ExecutionSettings.ProfilingEnabled, kind, description, end,
			end && (kind is TraceEvent.Initial or TraceEvent.Fault ||
				this.complete && this.machine.Status != ModuleBase.RunStatus.Halted ||
				this.last?.Status == ModuleBase.RunStatus.Halted && this.machine.Status == ModuleBase.RunStatus.Idle),
			this.started, this.instruction, this.operand, changes, this.indicators,
			[.. this.actions], [.. this.messages])
		{
			UpdatedDevices = refreshDevices,
			// Keep the transition even if the preceding entry is later trimmed.
			PCChanged = this.last != null && this.last.PC != this.machine.ProgramCounter,
			ModulePCChanged = this.last != null && this.last.ModulePC != this.machine.ExtensionModule?.ProgramCounter,
			Executing = this.executing,
			Occurrence = this.occurrence,
			Caller = this.caller,
			CallingInstruction = this.callingInstruction
		};
		History.Append(entry);
		this.last = entry;
		this.deviceAdvanced = false;
		this.started = null;
		this.dirty.Clear();
		this.actions.Clear();
		this.messages.Clear();
	}
}
