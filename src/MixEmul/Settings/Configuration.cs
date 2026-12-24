using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;
using MixGui.Utils;
using MixLib.IO;
using MixLib.Device.Settings;

namespace MixGui.Settings
{
	public class Configuration
	{
		private const string FileName = "config.json";

		internal const int MaximumPreferenceCount = 99_999;
		internal string LoadError { get; private set; }
		public string DeviceFilesDirectory { get; set; }

		public Dictionary<string, Color> Colors { get; set; } = [];
		public Dictionary<int, string> DeviceFilePaths { get; set; } = [];
		public string[] LoaderCards { get; set; }
		public bool DeviceEditorVisible { get; set; }
		public Point DeviceEditorWindowLocation { get; set; }
		public Size DeviceEditorWindowSize { get; set; }
		public Point MainWindowLocation { get; set; }
		public Size MainWindowSize { get; set; }
		public FormWindowState MainWindowState { get; set; }
		public bool TeletypeEchoInput { get; set; } = true;
		public bool TeletypeOnTop { get; set; }
		public bool TeletypeVisible { get; set; }
		public Point TeletypeWindowLocation { get; set; }
		public Size TeletypeWindowSize { get; set; }
		public int DeviceReloadInterval { get; set; } = DeviceSettings.UnsetDeviceReloadInterval;
		public int? ExtensionMemoryWordCount { get; set; }
		public int? TraceMemoryMiB { get; set; }
		internal int TraceLimit => TraceMemoryMiB ?? MixLib.Tracing.TraceRecorder.DefaultLimitMiB;
		public bool DiscoverInstructionComments { get; set; }
		public bool ProfilingEnabled { get; set; }
		public Dictionary<string, int> TickCounts { get; set; } = [];
		public GuiSettings.ProfilingInfoType ShowProfilingInfo { get; set; }
		public bool ColorProfilingCounts { get; set; } = true;
		public bool ShowSourceInline { get; set; } = true;

		internal void Normalize()
		{
			if (TraceMemoryMiB is < MixLib.Tracing.TraceRecorder.MinimumLimitMiB or > MixLib.Tracing.TraceRecorder.MaximumLimitMiB) TraceMemoryMiB = null;
			Colors ??= [];
			TickCounts ??= [];
			DeviceFilePaths ??= [];

			if (DeviceReloadInterval <= 0)
				DeviceReloadInterval = DeviceSettings.UnsetDeviceReloadInterval;
			if (ExtensionMemoryWordCount is < 1 or > MaximumPreferenceCount)
				ExtensionMemoryWordCount = null;
			foreach (var (name, count) in TickCounts)
				if (count is < 1 or > MaximumPreferenceCount)
					TickCounts.Remove(name);

			// A valid directory may be temporarily offline. Keep the configured destination.
			if (!IsValidPath(DeviceFilesDirectory))
				DeviceFilesDirectory = null;
			foreach (var (id, path) in DeviceFilePaths)
				if (!IsValidPath(path) || string.IsNullOrWhiteSpace(Path.GetFileName(path)))
					DeviceFilePaths.Remove(id);

			if (!Enum.IsDefined(MainWindowState))
				MainWindowState = FormWindowState.Normal;
			if (!Enum.IsDefined(ShowProfilingInfo))
				ShowProfilingInfo = GuiSettings.ProfilingInfoType.Execution;
			MainWindowSize = ValidSize(MainWindowSize);
			DeviceEditorWindowSize = ValidSize(DeviceEditorWindowSize);
			TeletypeWindowSize = ValidSize(TeletypeWindowSize);
		}

		private static Size ValidSize(Size size) => size.Width > 0 && size.Height > 0 ? size : Size.Empty;

		private static bool IsValidPath(string path)
		{
			if (string.IsNullOrWhiteSpace(path))
				return false;

			try
			{
				_ = Path.GetFullPath(path);
				return true;
			}
			catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
			{
				return false;
			}
		}

		public static JsonSerializerOptions JsonSerializerOptions { get; } = new()
		{
			Converters = { new ColorJsonConverter() }
		};

		internal Configuration CopyForEditing()
		{
			var copy = (Configuration)MemberwiseClone();
			copy.Colors = new(Colors);
			copy.TickCounts = new(TickCounts);
			copy.DeviceFilePaths = new(DeviceFilePaths);
			copy.LoaderCards = LoaderCards is null ? null : [.. LoaderCards];
			return copy;
		}

		internal static string ResolveDirectory(string workingDirectory, string applicationDirectory)
		{
			// Preserve portable setups and shortcuts that deliberately select a configuration.
			if (File.Exists(Path.Combine(workingDirectory, FileName)) ||
				Path.TrimEndingDirectorySeparator(workingDirectory) == Path.TrimEndingDirectorySeparator(applicationDirectory))
				return workingDirectory;

			try
			{
				using var probe = new FileStream(Path.Combine(workingDirectory, Path.GetRandomFileName()),
					FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
				return workingDirectory;
			}
			catch (Exception error) when (error is IOException or UnauthorizedAccessException)
			{
				// Launchers can supply a read-only working directory unrelated to the installation.
				return applicationDirectory;
			}
		}

		public static Configuration Load(string directory)
		{
			try
			{
				var bytes = File.ReadAllBytes(Path.Combine(directory, FileName));
				using var document = JsonDocument.Parse(bytes);
				var root = document.RootElement;
				var configuration = root.Deserialize<Configuration>(JsonSerializerOptions)
					?? throw new JsonException("Expected a configuration object.");

				// Pre-extension configurations used the name of the original module.
				// An explicit null in the current format means use the default.
				if (!root.TryGetProperty(nameof(ExtensionMemoryWordCount), out _) &&
					root.TryGetProperty("FloatingPointMemoryWordCount", out var legacyCount))
					configuration.ExtensionMemoryWordCount = legacyCount.Deserialize<int?>();
				configuration.Normalize();
				return configuration;
			}
			catch (FileNotFoundException)
			{
				return new();
			}
			catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or FormatException)
			{
				return new() { LoadError = error.Message };
			}
		}

		internal void SaveOnExit(string directory)
		{
			// Only an explicit Preferences save may replace an unreadable configuration.
			if (LoadError == null)
				Save(directory);
		}

		public void Save(string directory)
		{
			Normalize();
			FileReplacement.Write(Path.Combine(directory, FileName),
				stream => JsonSerializer.Serialize(stream, this, JsonSerializerOptions));
			LoadError = null;
		}
	}
}
