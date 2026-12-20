using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixAssembler.Symbol;
using MixLib.Type;
using MixGui;
using MixGui.Components;
using MixLib.Misc;
using Xunit;

namespace MixEmul.Tests;

public class ErrorReportTests
{
	[Fact]
	public Task ControlAddressMinusOneRemainsSelectableInTheLog() => UiThread.Run(() =>
	{
		using var view = new LogListView();
		var list = view.Controls.OfType<ListView>().Single();
		_ = list.Handle;
		view.AddLogLine(new LogLine("Mix", Severity.Info, "Reset", ""));
		view.AddLogLine(new LogLine("Mix", Severity.Error, -1, "Runtime error", "Failure"));
		Assert.Empty(list.Items[1].SubItems[2].Text);
		Assert.Equal((-1).ToString("D4"), list.Items[0].SubItems[2].Text);
		list.Items[0].Selected = true;
		Assert.Equal(-1, view.SelectedAddress);
		Assert.Equal("Mix", view.SelectedModule);
		list.Items[0].Selected = false;
		Assert.Equal(LogLine.NoAddress, view.SelectedAddress);
	});

	[Fact]
	public Task SelectingASymbolKeepsNegativeZeroFromItsModel() => UiThread.Run(() =>
	{
		using var view = new SymbolListView();
		var symbol = new ValueSymbol("ZERO");
		symbol.SetValue(Word.Signs.Negative, 0);
		view.AddSymbol(symbol);
		var list = view.Controls.OfType<ListView>().Single();
		_ = list.Handle;
		list.Items[0].Selected = true;
		Assert.Equal(0, view.SelectedValue);
		var input = (LongValueTextBox)Assert.Single(view.Controls.Find("mSymbolValueTextBox", true));
		Assert.Equal(Word.Signs.Negative, input.Sign);
	});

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

	private sealed class BrokenException : Exception
	{
		public override string Message => throw new InvalidOperationException();
		public override string ToString() => throw new InvalidOperationException();
	}

	[Fact]
	public void BrokenFormattingDoesNotHideTheExceptionOrOtherData()
	{
		string path = Path.GetTempFileName();
		try
		{
			var error = new BrokenException();
			error.Data["broken"] = new BrokenException();
			error.Data["address"] = 42;
			string message = Program.ReportException(error, path);
			Assert.Contains(nameof(BrokenException), message);
			Assert.Contains(path, message);
			string report = File.ReadAllText(path);
			Assert.Contains(nameof(BrokenException), report);
			Assert.Contains("address = 42", report);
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
