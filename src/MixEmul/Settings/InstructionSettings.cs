using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using MixLib;
using MixLib.IO;
using MixLib.Misc;
using MixLib.Modules;
using MixLib.Modules.Settings;

namespace MixGui.Settings;

internal sealed class InstructionSettings(string directory)
{
	public string PathForSave { get; } = Path.Combine(directory, InstructionConfiguration.FileName);

	public string Read() => Read(out _);

	public string Read(out string source)
	{
		source = PathForSave;
		try
		{
			return ReadFile(source);
		}
		catch (FileNotFoundException)
		{
			source = Path.Combine(AppContext.BaseDirectory, InstructionConfiguration.FileName);
			return ReadFile(source);
		}
	}

	public static string ReadFile(string path) => File.ReadAllText(path, new UTF8Encoding(false, true));

	public void Save(string json)
	{
		InstructionConfiguration.Parse(json);
		FileReplacement.Write(PathForSave, stream => stream.Write(Encoding.UTF8.GetBytes(json)));
	}

	public static bool IsConfigurationError(Exception error)
		=> error is IOException or UnauthorizedAccessException or JsonException or DecoderFallbackException;

	private InstructionSet startup;
	public IReadOnlyList<ModuleDeclaration> Discovered { get; private set; } = [];

	public bool Reload(Mix machine, Action<LogLine> log, bool discover, Func<bool> confirmReset)
	{
		if (this.startup == null || machine.IsExecuting || machine.Mode == ModuleBase.RunMode.Module)
			return false;

		var loader = new ProgramLoader(log);
		var image = loader.PrepareModule(ModuleSettings.FloatingPointProgramFile, this.startup, discover);
		if (image == null || (!machine.Memory.Instructions.HasSameExtensions(image.Instructions) && !confirmReset()))
			return false;
		if (!machine.ReloadExtensions(image.Instructions, image.Program.Instances, image.Program.Symbols))
			return false;

		Discovered = image.Declarations?.Accepted ?? [];
		return true;
	}

	public Mix StartMachine(Action<LogLine> log, bool discover = false)
	{
		this.startup = null;
		Discovered = [];
		if (ModuleSettings.FloatingPointEnabled)
		{
			try
			{
				var instructions = InstructionConfiguration.Parse(Read());
				var loader = new ProgramLoader(log);
				var image = loader.PrepareModule(ModuleSettings.FloatingPointProgramFile, instructions, discover);
				if (image != null)
				{
					var machine = new Mix(image.Instructions);
					if (loader.Load(machine.FloatingPointModule, image.Program, "extension module"))
					{
						this.startup = instructions;
						Discovered = image.Declarations?.Accepted ?? [];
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
		standard.SetFloatingPointModuleEnabled(false);
		return standard;
	}
}
