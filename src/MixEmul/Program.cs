using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MixGui;

internal static class Program
{
	private static readonly Lock ReportLock = new();

	[DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
	private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

	[STAThread]
	private static void Main()
	{
		// Give the shell a stable identity across launchers before creating any windows.
		// A shell failure must not prevent the emulator from starting.
		_ = SetCurrentProcessExplicitAppUserModelID("Rbergen.MixEmul");
		Application.EnableVisualStyles();
		Application.ThreadException += (_, e) => HandleException(e.Exception);
		AppDomain.CurrentDomain.UnhandledException += (_, e) => HandleException((Exception)e.ExceptionObject);
		Application.Run(new MixForm());
	}

	private static void HandleException(Exception exception)
	{
		string message = ReportException(exception, "exception.log");
		MessageBox.Show(message, "Unhandled program error", MessageBoxButtons.OK, MessageBoxIcon.Hand);
		Application.Exit();
	}

	internal static string ReportException(Exception exception, string path)
	{
		string summary = $"{exception.GetType().Name}. {Describe(() => exception.Message)}";
		string message = $"MixEmul encountered an unexpected {summary}\n\n";
		try
		{
			path = Path.GetFullPath(path);
			var report = new StringBuilder();
			report.AppendLine($"{DateTimeOffset.UtcNow:O} MixEmul {typeof(Program).Assembly.GetName().Version} thread {Environment.CurrentManagedThreadId}");
			report.AppendLine(Describe(exception.ToString, summary));
			try
			{
				foreach (DictionaryEntry entry in exception.Data)
					report.AppendLine(Describe(() => $"  * {entry.Key} = {entry.Value}"));
			}
			catch (Exception)
			{
				report.AppendLine("[exception data unavailable]");
			}

			lock (ReportLock)
				File.AppendAllText(path, report.AppendLine().ToString());
		}
		catch (Exception error)
		{
			return message + $"MixEmul could not write the error log. {error.GetType().Name}: {Describe(() => error.Message)}\nPlease include these details when reporting the error.";
		}

		return message + $"Please attach the error log when reporting the problem.\n{path}";
	}

	// Custom exceptions and data values can throw from Message or ToString().
	private static string Describe(Func<string> format, string fallback = "[details unavailable]")
	{
		try
		{
			return format() ?? fallback;
		}
		catch (Exception)
		{
			return fallback;
		}
	}
}
