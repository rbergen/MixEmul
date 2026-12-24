
namespace MixLib.Modules.Settings
{
	public static class ModuleSettings
	{
		public const int ExtensionMemoryWordCountDefault = 320;
		public const bool ExtensionModuleEnabledDefault = true;
		public const string ExtensionProgramFileDefault = "extensions.mixal";
		public const string ControlProgramFileDefault = "control.mixal";

		private static bool? extensionModuleEnabled;
		private static string extensionProgramFile;
		private static string controlProgramFile;
		private static int? extensionMemoryWordCount;

		public static bool ExtensionModuleEnabled
		{
			get => extensionModuleEnabled ?? ExtensionModuleEnabledDefault;
			set => extensionModuleEnabled = value;
		}

		public static bool ExtensionModuleEnabledDefined
		{
			get => extensionModuleEnabled != null;
			set
			{
				if (!value)
					extensionModuleEnabled = null;

				else
					extensionModuleEnabled ??= ExtensionModuleEnabledDefault;
			}
		}

		public static string ExtensionProgramFile
		{
			get => extensionProgramFile ?? ExtensionProgramFileDefault;
			set => extensionProgramFile = value;
		}

		public static string ControlProgramFile
		{
			get => controlProgramFile ?? ControlProgramFileDefault;
			set => controlProgramFile = value;
		}

		public static int ExtensionMemoryWordCount
		{
			get => extensionMemoryWordCount ?? ExtensionMemoryWordCountDefault;
			set => extensionMemoryWordCount = value;
		}

		public static bool ExtensionMemoryWordCountDefined
		{
			get => extensionMemoryWordCount != null;
			set
			{
				if (!value)
					extensionMemoryWordCount = null;

				else
					extensionMemoryWordCount ??= ExtensionMemoryWordCountDefault;
			}
		}
	}
}
