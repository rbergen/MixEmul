
namespace MixLib.Misc
{
	public class LogLine(string moduleName, Severity severity, int address, string title, string message)
	{
		// Negative addresses, including -1, are valid in control mode.
		public const int NoAddress = int.MinValue;
		public int Address => address;
		public string Message => message;
		public Severity Severity => severity;
		public string Title => title;
		public string ModuleName => moduleName;

		public LogLine(string moduleName, Severity severity, string title, string message)
				: this(moduleName, severity, NoAddress, title, message) { }
	}
}
