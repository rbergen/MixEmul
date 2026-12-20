using System;
using System.IO;
using MixAssembler;
using MixAssembler.Finding;
using MixLib;
using MixLib.Misc;
using MixLib.Modules;

namespace MixGui;

internal sealed class ProgramLoader(Action<LogLine> log, InstructionSet instructions = null)
{
	public AssemblyResult AssembleFile(string path) => AssembleFile(path, instructions ?? InstructionSet.Instance);

	private AssemblyResult AssembleFile(string path, InstructionSet instructions)
	{
		string[] lines;
		try
		{
			lines = File.ReadAllLines(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			log(new LogLine("Assembler", Severity.Error, "Read failed", $"Failed to read {path}: {ex.Message}"));
			return null;
		}

		return Assembler.Assemble(lines, instructions);
	}

	public bool Load(ModuleBase module, AssemblyResult result, string name)
	{
		if (result.Instances != null && module.LoadInstructionInstances(result.Instances, result.Symbols))
			return true;

		log(new LogLine("Assembler", Severity.Error, "Load failed", $"Failed to load {name}"));
		return false;
	}

	public void LoadControl(ModuleBase module, string path)
	{
		path = ResolveModulePath(path);
		if (File.Exists(path) && LoadModule(module, path, "control program"))
			module.FullMemory.ClearSourceLines();
	}

	public void LoadFloatingPoint(ModuleBase module, string path)
		=> LoadModule(module, ResolveModulePath(path), "floating point program");

	private static string ResolveModulePath(string path)
		=> string.IsNullOrEmpty(path) || Path.IsPathRooted(path) || File.Exists(path)
			? path
			: Path.Combine(AppContext.BaseDirectory, path);

	private bool LoadModule(ModuleBase module, string path, string name)
	{
		var result = AssembleFile(path, module.Memory.Instructions);
		if (result == null)
			return false;

		if (result.Instances != null)
			return Load(module, result, name);

		log(new LogLine("Assembler", Severity.Error, "Parse failed", $"Failed to assemble {name}"));
		foreach (var finding in result.Findings)
		{
			string message = finding.LineNumber == AssemblyFinding.NoNumber
				? finding.Message
				: $"Line {finding.LineNumber + 1}: {finding.Message}";
			log(new LogLine("Assembler", finding.Severity, "Parse error", message));
		}

		return false;
	}
}
