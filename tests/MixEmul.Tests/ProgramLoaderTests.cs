using System;
using System.Collections.Generic;
using System.IO;
using MixGui;
using MixLib;
using MixLib.Misc;
using Xunit;

namespace MixEmul.Tests;

public sealed class ProgramLoaderTests : IDisposable
{
	private readonly string path = Path.GetTempFileName();
	private readonly List<LogLine> log = [];
	private readonly ProgramLoader loader;

	public ProgramLoaderTests() => loader = new ProgramLoader(log.Add);

	public void Dispose() => File.Delete(path);

	[Fact]
	public void InvalidControlSourcePreservesAnnotationsAndReportsEditorLineNumber()
	{
		using var machine = Mix.CreateSynchronous();
		machine.FullMemory[17].SourceLine = " CON 42";
		File.WriteAllLines(path, ["* comment", " BADOP 1", " END 0"]);

		loader.LoadControl(machine, path);

		Assert.Equal(" CON 42", machine.FullMemory[17].SourceLine);
		Assert.Contains(log, line => line.Message.StartsWith("Line 2:", StringComparison.Ordinal));
	}

	[Fact]
	public void RejectedLayoutPreservesExistingProgram()
	{
		using var machine = Mix.CreateSynchronous();
		machine.FullMemory[17].SourceLine = " CON 42";
		File.WriteAllLines(path, [" ORIG 3999", " CON 1", " CON 2", " END 0"]);

		loader.LoadControl(machine, path);

		Assert.Equal(" CON 42", machine.FullMemory[17].SourceLine);
		Assert.Equal("Load failed", Assert.Single(log).Title);
	}

	[Fact]
	public void SuccessfulControlLoadClearsSourceButKeepsData()
	{
		using var machine = Mix.CreateSynchronous();
		File.WriteAllLines(path, [" ORIG 17", " CON 42", " END 17"]);

		loader.LoadControl(machine, path);

		Assert.Empty(log);
		Assert.Equal(42, machine.FullMemory[17].LongValue);
		Assert.Null(machine.FullMemory[17].SourceLine);
	}

	[Fact]
	public void OnlyModuleLoadingRecognizesNand()
	{
		using var machine = Mix.CreateSynchronous(InstructionSet.CreateMain([]));
		var module = new MixLib.Modules.FloatingPointModule(machine);
		File.WriteAllLines(path, [" [NAND] 1", "EXIT HLT 0", " END 0"]);

		Assert.True(loader.AssembleSource(loader.ReadSource(path)).Findings.ContainsErrors);
		var image = loader.PrepareModule(path, machine.Memory.Instructions, discover: false);
		Assert.True(loader.Load(module, image.Program, "module"));
		Assert.Empty(log);
		Assert.Equal("[NAND] 1", module.Memory.Instructions.Decode(module.Memory[0]).ToString());
	}

	[Fact]
	public void MissingInteractiveFileIsReportedWithoutThrowing()
	{
		Assert.Null(loader.ReadSource(Path.Combine(path, "missing.mixal")));
		Assert.Equal("Read failed", Assert.Single(log).Title);
	}
}
