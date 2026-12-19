using System;
using System.IO;
using MixGui;
using Xunit;

namespace MixEmul.Tests;

public class ErrorReportTests
{
	[Fact]
	public void ReportAppendsDetailsAndReleasesFile()
	{
		string path = Path.GetTempFileName();
		try
		{
			File.WriteAllText(path, "previous report\n");
			var error = new InvalidOperationException("outer", new IOException("inner"));
			error.Data["address"] = 42;

			Assert.Contains(path, Program.ReportException(error, path));

			using var reader = new StreamReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None));
			string log = reader.ReadToEnd();
			Assert.StartsWith("previous report", log);
			Assert.Contains("outer", log);
			Assert.Contains("inner", log);
			Assert.Contains("address = 42", log);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void FailedWriteStillReportsOriginalError()
	{
		string message = Program.ReportException(new Exception("original error"), Path.GetTempPath());
		Assert.Contains("original error", message);
		Assert.Contains("could not write", message);
	}
}
