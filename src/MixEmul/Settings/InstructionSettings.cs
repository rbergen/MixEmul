using System;
using System.IO;
using System.Text;
using System.Text.Json;
using MixLib;
using MixLib.IO;
using MixLib.Misc;
using MixLib.Modules.Settings;

namespace MixGui.Settings;

internal sealed class InstructionSettings(string directory)
{
	public string PathForSave { get; } = Path.Combine(directory, InstructionConfiguration.FileName);

	public string Read()
	{
		try
		{
			return ReadFile(PathForSave);
		}
		catch (FileNotFoundException)
		{
			return ReadFile(Path.Combine(AppContext.BaseDirectory, InstructionConfiguration.FileName));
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

	public Mix StartMachine(Action<LogLine> log)
	{
		if (ModuleSettings.FloatingPointEnabled)
		{
			try
			{
				var instructions = InstructionConfiguration.Parse(Read());
				var machine = new Mix(instructions);
				var loader = new ProgramLoader(log, instructions);
				if (loader.LoadFloatingPoint(machine.FloatingPointModule, ModuleSettings.FloatingPointProgramFile))
					return machine;

				while (machine.GetLogLine() is { } line)
					log(line);
				machine.Dispose();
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
