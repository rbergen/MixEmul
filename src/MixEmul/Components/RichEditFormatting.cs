using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MixGui.Settings;

namespace MixGui.Components;

// RichEdit's Text Object Model colors ranges independently of the user's selection.
internal sealed class RichEditFormatting : IDisposable
{
	private const int EM_GETOLEINTERFACE = 0x043C;
	private const int TomSuspend = -9999995;
	private const int TomResume = -9999994;
	private readonly dynamic document;
	private readonly dynamic range;

	public RichEditFormatting(RichTextBox editor)
	{
		SendMessageW(editor.Handle, EM_GETOLEINTERFACE, 0, out var ole);
		if (ole == 0)
			throw new InvalidOperationException("RichEdit did not supply a text document.");
		try
		{
			this.document = Marshal.GetUniqueObjectForIUnknown(ole);
		}
		finally
		{
			Marshal.Release(ole);
		}
		try
		{
			this.range = this.document.Range(0, 0);
			this.document.Undo(TomSuspend);
		}
		catch
		{
			ReleaseObjects();
			throw;
		}
	}

	public void Set(int start, int length, string key, bool mark = false)
	{
		if (length == 0)
			return;
		this.range.SetRange(start, start + length);
		dynamic font = this.range.Font;
		try
		{
			const int TomWave = 8;
			font.Underline = mark ? TomWave : 0;
			font.ForeColor = ColorTranslator.ToOle(GuiSettings.GetColor(key));
		}
		finally
		{
			Marshal.ReleaseComObject(font);
		}
	}

	public void Dispose()
	{
		try
		{
			this.document.Undo(TomResume);
		}
		finally
		{
			ReleaseObjects();
		}
	}

	private void ReleaseObjects()
	{
		try
		{
			if (this.range is not null)
				Marshal.ReleaseComObject(this.range);
		}
		finally
		{
			Marshal.ReleaseComObject(this.document);
		}
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SendMessageW(nint window, int message, nint wParam, out nint lParam);
}
