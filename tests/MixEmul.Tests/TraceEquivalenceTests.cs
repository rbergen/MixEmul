using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MixAssembler;
using MixLib;
using MixLib.Device;
using MixLib.Modules;
using MixLib.Settings;
using MixLib.Tracing;
using MixLib.Type;
using Xunit;

namespace MixEmul.Tests;

[Collection("Runtime settings")]
public class TraceEquivalenceTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void PrimeTableSurvivesInspectionAndRepeatedEviction(bool profiling)
	{
		bool original = ExecutionSettings.ProfilingEnabled;
		var folder = Directory.CreateTempSubdirectory("MixTrace-");
		try
		{
			ExecutionSettings.ProfilingEnabled = profiling;
			string[] source = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "samples", "primes.mixal"));
			using var control = Load(source, "control");
			using var recorded = Load(source, "recorded");
			recorded.Trace.LimitMiB = 4;
			recorded.Trace.Enabled = true;
			long oldest = 0;
			int evictions = 0;
			for (int i = 1; i <= 250000; i++)
			{
				control.Tick();
				recorded.Tick();
				if (recorded.IsError || control.IsError) Assert.Fail("Unexpected execution error");
				if (i % 10000 == 0)
				{
					var history = recorded.Trace.History;
					if (history.First > oldest) evictions++;
					oldest = history.First;
					var reader = history.OpenReader();
					reader.Seek(0);
					reader.Seek(reader.Count - 1);
					Assert.Equal(control.ProgramCounter, reader.Current.PC);
					Assert.Equal(control.TickCounter, reader.Current.Ticks);
					CompareRegisters(control.Registers, reader.Registers);
					CompareMemory(control.FullMemory, reader.Main);
				}
				if (control.Status == ModuleBase.RunStatus.Halted) break;
			}
			Assert.True(evictions > 1);
			Assert.Equal(ModuleBase.RunStatus.Halted, control.Status);
			Assert.Equal(control.Status, recorded.Status);
			control.StepInstruction();
			recorded.StepInstruction();
			Assert.Equal(ModuleBase.RunStatus.Idle, recorded.Status);
			Assert.Equal(control.TickCounter, recorded.TickCounter);
			Assert.Equal(control.ProgramCounter, recorded.ProgramCounter);
			Assert.Equal(control.Mode, recorded.Mode);
			CompareRegisters(control.Registers, recorded.Registers);
			CompareMemory(control.FullMemory, recorded.FullMemory);
			Assert.Equal(Messages(control), Messages(recorded));
			byte[] expected = File.ReadAllBytes(Path.Combine(folder.FullName, "control"));
			Assert.NotEmpty(expected);
			Assert.Equal(expected, File.ReadAllBytes(Path.Combine(folder.FullName, "recorded")));
			Assert.Null(recorded.Trace.Error);
		}
		finally
		{
			ExecutionSettings.ProfilingEnabled = original;
			folder.Delete(true);
		}

		Mix Load(string[] source, string file)
		{
			var machine = Mix.CreateSynchronous();
			((FileBasedDevice)machine.Devices[18]).FilePath = Path.Combine(folder.FullName, file);
			var program = Assembler.Assemble(source, machine.Memory.Instructions);
			Assert.True(machine.LoadInstructionInstances(program.Instances, program.Symbols));
			return machine;
		}
	}

	[Fact]
	public void BundledModulePreservesCallerAcrossTraceInspection()
	{
		var source = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "extensions.mixal"));
		var instructions = new ModuleDeclarations(InstructionSet.CreateMain(["FLOT", "FIX", "AND", "OR", "XOR"]),
			source, Assert.Fail).Instructions;
		using var control = Mix.CreateSynchronous(instructions);
		using var recorded = Mix.CreateSynchronous(instructions);
		foreach (var machine in new[] { control, recorded })
		{
			var module = Assembler.Assemble(source, InstructionSet.ExtensionModule);
			Assert.True(machine.ExtensionModule.LoadInstructionInstances(module.Instances, module.Symbols));
			var main = Assembler.Assemble([" ENTA 144", " FLOT", " FSQRT", " FIX", " AND 100", " OR 100", " XOR 100", " END 0"], instructions);
			Assert.True(machine.LoadInstructionInstances(main.Instances, main.Symbols));
			machine.Memory[100].LongValue = 7;
			machine.Registers.RX.Sign = Word.Signs.Negative;
		}
		recorded.Trace.Enabled = true;
		for (int i = 0; i < 1000 && control.ProgramCounter < 7; i++)
		{
			control.Tick();
			recorded.Tick();
			Assert.False(recorded.IsError);
			Assert.Equal(control.Status, recorded.Status);
			Assert.Equal(control.Mode, recorded.Mode);
			Assert.Equal(control.ProgramCounter, recorded.ProgramCounter);
			Assert.Equal(control.ExtensionModule.ProgramCounter, recorded.ExtensionModule.ProgramCounter);
			Assert.Equal(control.TickCounter, recorded.TickCounter);
			var view = recorded.Trace.History.OpenReader();
			view.Seek(0);
			view.Seek(view.Count - 1);
			CompareRegisters(control.Registers, view.Registers);
			CompareRegisters(control.Registers, recorded.Registers);
			CompareMemory(control.ExtensionModule.FullMemory, view.Module);
		}
		Assert.Equal(7, recorded.ProgramCounter);
		Assert.Equal(0, recorded.Registers.RA.LongValue);
		Assert.Equal(Word.Signs.Negative, recorded.Registers.RX.Sign);
		var reader = recorded.Trace.History.OpenReader();
		Assert.Equal(6, Enumerable.Range(0, reader.Count).Count(i => reader[i].Kind == TraceEvent.ModuleReturn));
	}

	private static void CompareRegisters(Registers expected, Registers actual)
	{
		for (int i = 0; i <= Registers.MaxOffset; i++)
			Assert.Equal(TraceWord.Read(expected[i]), TraceWord.Read(actual[i]));
		Assert.Equal(TraceWord.Read(expected.RJ), TraceWord.Read(actual.RJ));
		Assert.Equal(expected.CompareIndicator, actual.CompareIndicator);
		Assert.Equal(expected.OverflowIndicator, actual.OverflowIndicator);
	}

	private static void CompareMemory(IMemory expected, IMemory actual)
	{
		static IEnumerable<(int, TraceWord, long, long, string)> Cells(IMemory memory) =>
			((Memory)memory).Cast<MemoryFullWord>().Select(w =>
				(w.Index, TraceWord.Read(w), w.ProfilingTickCount, w.ProfilingExecutionCount, w.SourceLine));
		Assert.Equal(Cells(expected), Cells(actual));
	}

	private static IEnumerable<string> Messages(Mix machine)
	{
		while (machine.GetLogLine() is { } line)
			yield return $"{line.ModuleName} {line.Severity} {line.Address} {line.Title} {line.Message}";
	}
}
