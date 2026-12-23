using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using MixLib;
using MixLib.Misc;
using MixLib.Modules;
using MixLib.Modules.Settings;

namespace MixGui.Settings;

internal sealed class InstructionSettings(string directory)
{
	public string PathForSave { get; } = Path.Combine(directory, InstructionConfiguration.FileName);

	public string Read() => Read(path => File.ReadAllText(path, new UTF8Encoding(false, true)));

	internal SourceDocument OpenDocument() => Read(path => new SourceDocument(path));

	private T Read<T>(Func<string, T> read)
	{
		try
		{
			return read(PathForSave);
		}
		catch (FileNotFoundException)
		{
			return read(Path.Combine(AppContext.BaseDirectory, InstructionConfiguration.FileName));
		}
	}

	internal void Save(SourceDocument destination, string json)
	{
		InstructionConfiguration.Parse(json);
		destination.Save(PathForSave, json);
	}

	public void Save(string json)
		=> Save(OpenDocument(), json);

	public static bool IsConfigurationError(Exception error)
		=> error is IOException or UnauthorizedAccessException or JsonException or DecoderFallbackException;

	private InstructionSet startup;
	public ModuleDeclarations Declarations { get; private set; }
	public IReadOnlyList<ModuleDeclaration> Discovered => Declarations?.Accepted ?? [];

	public string ModulePath { get; private set; }
	public bool CommentsProcessed => Declarations != null;

	private void RecordModule(ProgramLoader.ModuleImage image)
	{
		ModulePath = image?.SourcePath;
		Declarations = image?.Declarations;
	}

	public void ResetMachine(Mix machine, Action<LogLine> log, bool discover)
	{
		machine.Reset();
		if (machine.ExtensionModule != null && !Reload(machine, log, discover, () => true))
		{
			machine.ClearExtensions();
			RecordModule(null);
		}
	}

	public bool Reload(Mix machine, Action<LogLine> log, bool discover, Func<bool> confirmChange)
	{
		if (this.startup == null || machine.IsExecuting || machine.Mode == ModuleBase.RunMode.Module)
			return false;

		var loader = new ProgramLoader(log);
		var image = loader.PrepareModule(ModuleSettings.ExtensionProgramFile, this.startup, discover);
		if (image == null || (!machine.Memory.Instructions.HasSameExtensions(image.Instructions) && !confirmChange()))
			return false;
		if (!machine.ReloadExtensions(image.Instructions, image.Program.Instances, image.Program.Symbols))
			return false;

		RecordModule(image);
		return true;
	}

	public Mix StartMachine(Action<LogLine> log, bool discover = false)
	{
		this.startup = null;
		RecordModule(null);
		if (ModuleSettings.ExtensionModuleEnabled)
		{
			try
			{
				var instructions = InstructionConfiguration.Validate(Read(), (index, finding) =>
					log(new LogLine("Extensions", Severity.Error, InstructionConfiguration.FileName,
						$"Instruction {index + 1}: {finding.Message}")));
				var loader = new ProgramLoader(log);
				var image = instructions == null ? null : loader.PrepareModule(ModuleSettings.ExtensionProgramFile, instructions, discover);
				if (image != null)
				{
					var machine = new Mix(image.Instructions);
					if (loader.Load(machine.ExtensionModule, image.Program, "extension module"))
					{
						this.startup = instructions;
						RecordModule(image);
						return machine;
					}

					while (machine.GetLogLine() is { } line)
						log(line);
					machine.Dispose();
				}
				log(new LogLine("Extensions", Severity.Error, "Module disabled", "The module could not be loaded. Restart after correcting the program or configuration."));
			}
			catch (Exception error) when (IsConfigurationError(error))
			{
				log(new LogLine("Extensions", Severity.Error, "Module disabled", $"Could not load {InstructionConfiguration.FileName}. {error.Message}"));
			}
		}

		var standard = new Mix(InstructionSet.CreateMain([]));
		standard.SetExtensionModuleEnabled(false);
		return standard;
	}
}
