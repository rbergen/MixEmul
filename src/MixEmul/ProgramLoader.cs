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
	public AssemblyResult AssembleSource(string[] lines) => Assembler.Assemble(lines, instructions ?? InstructionSet.Instance);

	private AssemblyResult AssembleFile(string path, InstructionSet instructions)
		=> ReadSource(path) is { } lines ? Assembler.Assemble(lines, instructions) : null;

	public SourceDocument ReadProgram(string path)
	{
		log(new LogLine("Assembler", Severity.Info, "Parsing source", "File: " + path));
		return Read(path, file => new SourceDocument(file));
	}

	public string[] ReadSource(string path) => Read(path, File.ReadAllLines);

	private T Read<T>(string path, Func<string, T> read) where T : class
	{
		try
		{
			return read(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			log(new LogLine("Assembler", Severity.Error, "Read failed", $"Failed to read {path}: {ex.Message}"));
			return null;
		}
	}

	public sealed record ModuleImage(string SourcePath, InstructionSet Instructions, ModuleDeclarations Declarations, AssemblyResult Program);

	public ModuleImage PrepareModule(string path, InstructionSet startup, bool discover)
	{
		path = ResolveModulePath(path);
		var lines = ReadSource(path);
		if (lines == null)
			return null;

		ModuleDeclarations declarations = null;
		if (discover)
		{
			try
			{
				declarations = new ModuleDeclarations(startup, lines,
					message => log(new LogLine("Extensions", Severity.Warning, "Declaration ignored", message)));
			}
			catch (FormatException error)
			{
				log(new LogLine("Extensions", Severity.Error, "Invalid declaration", error.Message));
				return null;
			}
		}

		var program = Assembler.Assemble(lines, InstructionSet.ExtensionModule);
		if (program.Instances != null)
			return new ModuleImage(Path.GetFullPath(path), declarations?.Instructions ?? startup, declarations, program);

		ReportFailure(program, "extension module");
		return null;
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
		if (!File.Exists(path))
			return;

		var result = AssembleFile(path, module.Memory.Instructions);
		if (result == null)
			return;
		if (result.Instances == null)
			ReportFailure(result, "control program");
		else if (Load(module, result, "control program"))
			module.FullMemory.ClearSourceLines();
	}

	private static string ResolveModulePath(string path)
		=> string.IsNullOrEmpty(path) || Path.IsPathRooted(path) || File.Exists(path)
			? path
			: Path.Combine(AppContext.BaseDirectory, path);

	private void ReportFailure(AssemblyResult result, string name)
	{
		log(new LogLine("Assembler", Severity.Error, "Parse failed", $"Failed to assemble {name}"));
		foreach (var finding in result.Findings)
		{
			string message = finding.LineNumber == AssemblyFinding.NoNumber
				? finding.Message
				: $"Line {finding.LineNumber + 1}: {finding.Message}";
			log(new LogLine("Assembler", finding.Severity, "Parse error", message));
		}
	}
}
