using System;
using System.Collections;
using System.IO;
using System.Windows.Forms;

namespace MixGui;

internal static class Program
{
	[STAThread]
	private static void Main()
	{
		Application.EnableVisualStyles();
		Application.ThreadException += (_, e) => HandleException(e.Exception);
		AppDomain.CurrentDomain.UnhandledException += (_, e) => HandleException((Exception)e.ExceptionObject);
		Application.Run(new MixForm());
	}

	private static void HandleException(Exception exception)
	{
		string message = ReportException(exception, Path.Combine(Environment.CurrentDirectory, "exception.log"));
		MessageBox.Show(message, "Unhandled program error", MessageBoxButtons.OK, MessageBoxIcon.Hand);
		Application.Exit();
	}

	internal static string ReportException(Exception exception, string path)
	{
		string message = $"MixEmul encountered an unexpected {exception.GetType().Name}. {exception.Message}\n\n";
		try
		{
			using var writer = new StreamWriter(path, append: true);
			writer.WriteLine(exception);
			foreach (DictionaryEntry entry in exception.Data)
				writer.WriteLine($"  * {entry.Key} = {entry.Value}");
			writer.WriteLine();
		}
		catch (Exception error)
		{
			return message + $"MixEmul could not write the error log. {error.GetType().Name}: {error.Message}\nPlease include these details when reporting the error.";
		}

		return message + $"Please attach the error log when reporting the problem.\n{path}";
	}
}
