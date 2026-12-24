using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MixAssembler;
using MixLib.Tracing;
using MixLib.Type;

namespace MixLib.Tests.Execution;

public class TraceTests
{
	[Fact]
	public void ReplacingTheModuleAtTheSamePcStartsANewTraceOnTheNextTick()
	{
		using var machine = Mix.CreateSynchronous();
		machine.SetExtensionModuleEnabled(true);
		machine.LoadInstruction("JMP 0");
		machine.Trace.Enabled = true;
		machine.Tick();
		var previous = machine.Trace.History;
		machine.SetExtensionModuleEnabled(true);
		machine.Trace.Changed.Should().BeFalse();
		machine.SetExtensionModuleEnabled(false);
		machine.SetExtensionModuleEnabled(true);
		machine.Trace.History.Should().BeSameAs(previous);
		previous.DifferentProgram.Should().BeTrue();
		machine.Tick();
		machine.Trace.History.Should().NotBeSameAs(previous);
	}

	[Fact]
	public async Task DetachedRunPublishesTheFinalHalt()
	{
		using var machine = new Mix { RunDetached = true };
		machine.LoadInstruction("HLT");
		machine.Trace.Enabled = true;
		var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		machine.StepPerformed += (_, _) => stopped.TrySetResult();
		machine.StartRun();
		await stopped.Task.WaitAsync(System.TimeSpan.FromSeconds(5));
		var view = machine.Trace.History.OpenReader();
		view.Current.Ticks.Should().Be(machine.TickCounter);
		view.Current.PC.Should().Be(machine.ProgramCounter);
		view.Count.Should().Be(12); // Initial state, ten HLT ticks, then the pending I/O check.
		view[10].Status.Should().Be(Modules.ModuleBase.RunStatus.Halted);
		view.Current.Status.Should().Be(Modules.ModuleBase.RunStatus.Idle);
		view.Current.StepBoundary.Should().BeTrue();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void CardReaderTransfersAreRecordedInOrder(bool loader)
	{
		string input = Path.GetTempFileName();
		string output = Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			File.WriteAllText(input, "HELLO".PadRight(80));
			((MixLib.Device.FileBasedDevice)machine.Devices[16]).FilePath = input;
			((MixLib.Device.FileBasedDevice)machine.Devices[18]).FilePath = output;
			machine.Trace.Enabled = true;
			if (loader)
				machine.PrepareLoader();
			else
			{
				machine.LoadInstruction("IN 200(16)");
				machine.Memory[53].LongValue = (100 << 18) + (18 << 6) + 37; // OUT 100(18)
				machine.Memory[100].Load("WORLD");
				for (int i = 0; i < 160; i++) machine.Tick();
			}
			var view = machine.Trace.History.OpenReader();
			var transfers = Enumerable.Range(0, view.Count).Select(i => view[i])
				.Where(e => e.Actions.Any(a => a.Address.HasValue)).ToArray();
			var reads = transfers.Where(e => e.Actions[0].Unit == 16).ToArray();
			reads.Length.Should().Be(16);
			reads[0].Actions[0].Characters.Should().Be("HELLO");
			reads[0].Actions[0].Address.Should().Be(loader ? 0 : 200);
			if (loader)
				view.Current.Kind.Should().Be(TraceEvent.Loader);
			else
			{
				transfers.Length.Should().Be(40);
				Enumerable.Range(0, view.Count).Should().Contain(i =>
					view[i].Actions.IsEmpty && view[i].Devices[16].Status.Contains("1 of 100 ticks"));
				transfers.GroupBy(e => e.Advance).Should().Contain(g => g.Count() == 2);
				transfers.First(e => e.Actions[0].Unit == 18).Actions[0].Characters.Should().Be("WORLD");
			}
		}
		finally
		{
			File.Delete(input);
			File.Delete(output);
		}
	}

	[Fact]
	public void InspectMoveAtEachTickWithoutChangingLiveMemory()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("MOVE 101(2)");
		machine.Registers.RI1.LongValue = 100;
		machine.Memory[100].Sign = Word.Signs.Negative;
		machine.Memory[101].LongValue = 42;
		machine.Memory[102].LongValue = 73;
		machine.Trace.Enabled.Should().BeFalse();
		machine.Trace.Enabled = true;
		machine.StepInstruction();
		var view = machine.Trace.History.OpenReader();
		view.Count.Should().Be(6);
		foreach (int position in new[] { 0, 1, 2, 4, 3, 5, 0 })
		{
			view.Seek(position);
			if (position > 0) view.Current.Occurrence.Should().Be(1);
			view.Main[100].LongValue.Should().Be(position < 2 ? 0 : 42);
			view.Main[100].Sign.Should().Be(position < 2 ? Word.Signs.Negative : Word.Signs.Positive);
			view.Main[101].LongValue.Should().Be(position < 4 ? 42 : 73);
			view.Registers.RI1.LongValue.Should().Be(position < 3 ? 100 : position < 5 ? 101 : 102);
			view.Current.Ticks.Should().Be(position);
			machine.Memory[101].LongValue.Should().Be(73);
			machine.Registers.RI1.LongValue.Should().Be(102);
			machine.TickCounter.Should().Be(5);
		}
	}

	[Fact]
	public void RecordedIOIsIndependentOfLaterFileAndBufferContents()
	{
		string path = System.IO.Path.GetTempFileName();
		try
		{
			using var machine = Mix.CreateSynchronous();
			((MixLib.Device.FileBasedDevice)machine.Devices[18]).FilePath = path;
			machine.Memory[100].Load("HELLO");
			machine.LoadInstruction("OUT 100(18)");
			machine.Trace.Enabled = true;
			machine.StepInstruction();
			for (int i = 0; machine.Devices[18].Busy && i < 5000; i++) machine.Tick();
			machine.Devices[18].Busy.Should().BeFalse();
			System.IO.File.ReadAllText(path).Should().Contain("HELLO");
			machine.Memory[100].LongValue = 0;
			System.IO.File.WriteAllText(path, "EXTERNAL");
			var view = machine.Trace.History.OpenReader();
			var actions = Enumerable.Range(0, view.Count).SelectMany(i => view[i].Actions).ToList();
			actions.Count(a => a.Address != null).Should().Be(24);
			actions.Single(a => a.Address == 100).Characters.Should().Be("HELLO");
			actions.Last().Description.Should().Be("Finished");
			view.Seek(0);
			view.Seek(view.Count - 1);
			System.IO.File.ReadAllText(path).Should().Be("EXTERNAL");
			machine.Memory[100].LongValue.Should().Be(0);
		}
		finally { System.IO.File.Delete(path); }
	}

	[Fact]
	public void UnrecordedTransferNeverInheritsAnEarlierOutputAddress()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("OUT 100(19)");
		machine.Memory[1].LongValue = (200 << 18) + (19 << 6) + 37;
		machine.Trace.Enabled = true;
		machine.Tick();
		machine.Tick();
		var first = machine.Trace.History.OpenReader();
		var wait = Enumerable.Range(0, first.Count).SelectMany(i => first[i].Actions)
			.Single(a => a.Description == "Transfer waiting");
		Assert.Equal(1, wait.Origin);
		Assert.Equal(0, wait.Operation);

		machine.Trace.Enabled = false;
		machine.Devices[19].Reset();
		machine.StepInstruction();
		machine.Trace.Enabled = true;
		for (int i = 0; machine.Devices[19].Busy && i < 500; i++) machine.Tick();
		var view = machine.Trace.History.OpenReader();
		var transfer = Enumerable.Range(0, view.Count).SelectMany(i => view[i].Actions).Single(a => a.Address == 200);
		Assert.Null(transfer.Origin);
		Assert.Equal(0, transfer.Operation);
	}

	[Fact]
	public void InterruptDispatchAndReturnPreserveControlMemory()
	{
		using var machine = Mix.CreateSynchronous();
		machine.FullMemory[-11].LongValue = 9 * 64 + 5;
		machine.Registers.RA.LongValue = 71;
		machine.Trace.Enabled = true;
		machine.QueueInterrupt(new MixLib.Interrupts.Interrupt(MixLib.Interrupts.Interrupt.Types.Timer));
		machine.StepInstruction();
		var view = machine.Trace.History.OpenReader();
		var events = Enumerable.Range(0, view.Count).Where(i => view[i].Kind == TraceEvent.Interrupt).ToArray();
		events.Length.Should().Be(2);
		view.Seek(events[0]);
		view.Current.PC.Should().Be(-11);
		view.Main[-9].LongValue.Should().Be(71);
		view.Seek(0);
		view.Main[-9].LongValue.Should().Be(0);
		machine.FullMemory[-9].LongValue.Should().Be(71);
	}

	[Fact]
	public void FaultKeepsTheCompletedPrefixAndDiagnostic()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("MOVE 101(2)");
		machine.Registers.RI1.LongValue = 3999;
		machine.Memory[101].LongValue = 42;
		machine.Trace.Enabled = true;
		machine.StepInstruction();
		var view = machine.Trace.History.OpenReader();
		view.Current.Kind.Should().Be(TraceEvent.Fault);
		view.Current.Messages.Should().NotBeEmpty();
		view.Main[3999].LongValue.Should().Be(42);
		view.Seek(0);
		view.Main[3999].LongValue.Should().Be(0);
		machine.Memory[3999].LongValue.Should().Be(42);
	}

	[Fact]
	public void EditKeepsRecordingUntilNextAdvance()
	{
		using var machine = Mix.CreateSynchronous();
		machine.Trace.Enabled = true;
		machine.Tick();
		var trace = machine.Trace.History;
		machine.Tick();
		machine.Trace.History.Should().BeSameAs(trace);
		machine.Memory[200].LongValue = 7;
		machine.Trace.Changed.Should().BeTrue();
		trace.OpenReader().Main[200].LongValue.Should().Be(0);
		machine.Tick();
		machine.Trace.History.Should().NotBeSameAs(trace);
		machine.Trace.History.OpenReader().Main[200].LongValue.Should().Be(7);
	}

	[Fact]
	public void ReconstructAcrossCheckpointsAgainstUnrecordedExecution()
	{
		using var live = Mix.CreateSynchronous();
		using var traced = Mix.CreateSynchronous();
		foreach (var machine in new[] { live, traced })
		{
			machine.LoadInstruction("INCA 1");
			machine.Memory[1].LongValue = (100 << 18) + (5 << 6) + 24; // STA 100
			machine.Memory[2].LongValue = 39; // JMP 0
		}
		traced.Trace.Enabled = true;
		var expected = new (int PC, long A, long Word, long Timer, long Ticks, long Executions)[5001];
		for (int i = 0; i < expected.Length; i++)
		{
			if (i > 0)
			{
				live.Tick();
				traced.Tick();
			}
			expected[i] = (live.ProgramCounter, live.Registers.RA.LongValue, live.Memory[100].LongValue,
				live.FullMemory[-10].LongValue, live.Memory[1].ProfilingTickCount, live.Memory[1].ProfilingExecutionCount);
		}
		var view = traced.Trace.History.OpenReader();
		view.Count.Should().Be(expected.Length);
		foreach (int i in Enumerable.Range(0, expected.Length).Reverse().Append(4999).Append(5))
		{
			view.Seek(i);
			Assert.Equal(expected[i], (view.Current.PC, view.Registers.RA.LongValue, view.Main[100].LongValue,
				view.Main[-10].LongValue, view.Main[1].ProfilingTickCount, view.Main[1].ProfilingExecutionCount));
		}
	}

	[Fact]
	public void OversizedCheckpointStopsOnlyTheRecorder()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("ENTA 42");
		machine.Memory[0].SourceLine = new string('A', 2 << 20);
		machine.Trace.LimitMiB = 4;
		machine.Trace.Enabled = true;
		machine.Tick();
		machine.Registers.RA.LongValue.Should().Be(42);
		machine.Trace.Enabled.Should().BeFalse();
		machine.Trace.Error.Should().Contain("checkpoint");
		machine.Trace.History.Should().BeNull();
	}

	[Fact]
	public void FailedRestartPreservesEarlierHistory()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("JMP 0");
		machine.Trace.LimitMiB = 4;
		machine.Trace.Enabled = true;
		machine.Tick();
		var previous = machine.Trace.History;
		machine.Memory[0].SourceLine = new string('A', 2 << 20);
		machine.Tick();
		machine.Trace.History.Should().BeSameAs(previous);
		previous.OpenReader().Current.Ticks.Should().Be(1);
		machine.TickCounter.Should().Be(2);
		machine.Trace.Enabled.Should().BeFalse();
	}

	[Fact]
	public void EvictionRetainsAReadableCheckpoint()
	{
		using var machine = Mix.CreateSynchronous();
		machine.LoadInstruction("JMP 0");
		machine.Trace.LimitMiB = 4;
		machine.Trace.Enabled = true;
		for (int i = 0; i < 16000; i++) machine.Tick();
		var history = machine.Trace.History;
		history.Truncated.Should().BeTrue();
		history.EstimatedBytes.Should().BeLessThanOrEqualTo(4 << 20);
		var reader = history.OpenReader();
		reader.Seek(0);
		reader.Current.Ticks.Should().Be(history.First);
		Assert.Equal((0, 0), reader.TickRange(history.First));
		Assert.Throws<System.ArgumentOutOfRangeException>(() => reader.TickRange(history.First - 1));
		reader.Seek(reader.Count - 1);
		reader.Current.Ticks.Should().Be(16000);
		reader.Current.StepBoundary.Should().BeTrue();
	}

	[Fact]
	public void DistinguishesModuleInstructionsAtSameClockTime()
	{
		using var machine = Mix.CreateSynchronous();
		machine.SetExtensionModuleEnabled(true);
		var module = machine.ExtensionModule;
		var program = Assembler.Assemble(["FADD EQU *", "FSUB EQU *", "FMUL EQU *", "FDIV EQU *",
			"FIX EQU *", "FCMP EQU *", "FLOT ENTA 42", " JMP EXIT", "EXIT HLT 0", " END 0"], module.Memory.Instructions);
		module.LoadInstructionInstances(program.Instances, program.Symbols).Should().BeTrue();
		machine.LoadInstruction("FLOT");
		machine.Trace.Enabled = true;
		machine.StepInstruction();
		var view = machine.Trace.History.OpenReader();
		view.Current.Kind.Should().Be(TraceEvent.ModuleReturn);
		view.Registers.RA.LongValue.Should().Be(42);
		var entry = Enumerable.Range(0, view.Count).Single(i => view[i].Kind == TraceEvent.ModuleEntry);
		view[entry].Ticks.Should().Be(view.Current.Ticks);
		Assert.Equal((entry, view.Count - 1), view.TickRange(view.Current.Ticks));
		view.Current.Caller.Should().Be(view[entry].Occurrence);
		view.Current.CallingInstruction.Should().Be(view[entry].Instruction);
		view.Seek(entry);
		view.Registers.RA.LongValue.Should().Be(0);
		machine.Registers.RA.LongValue.Should().Be(42);
	}
}
