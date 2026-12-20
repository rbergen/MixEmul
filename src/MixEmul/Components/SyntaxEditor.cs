using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MixAssembler;
using MixGui.Settings;

namespace MixGui.Components;

internal enum SourceLanguage { Mixal, Json }

internal sealed partial class SyntaxEditor : RichTextBox
{
	private readonly SourceLanguage language;
	private readonly record struct LineState(string Text, bool IsComment, bool ColonFollows);
	private LineState[] previous = [];
	private bool pending;

	public SyntaxEditor(SourceLanguage language)
	{
		this.language = language;
		HideSelection = false;
		DetectUrls = false;
		RichTextShortcutsEnabled = false;
		MaxLength = int.MaxValue;
		ScrollBars = RichTextBoxScrollBars.Both;
	}

	protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
	{
		if (keyData is not (Keys.Control | Keys.V) and not (Keys.Shift | Keys.Insert))
			return base.ProcessCmdKey(ref msg, keyData);

		Paste(DataFormats.GetFormat(DataFormats.UnicodeText));
		return true;
	}

	protected override void WndProc(ref Message m)
	{
		const int WM_PASTE = 0x0302;
		if (m.Msg == WM_PASTE)
			Paste(DataFormats.GetFormat(DataFormats.UnicodeText));
		else
			base.WndProc(ref m);
	}

	protected override void OnVisibleChanged(EventArgs e)
	{
		base.OnVisibleChanged(e);
		if (Visible && IsHandleCreated)
		{
			this.previous = [];
			Highlight();
		}
	}

	protected override void OnTextChanged(EventArgs e)
	{
		base.OnTextChanged(e);
		if (this.pending || !Visible || !IsHandleCreated)
			return;

		// Let RichEdit finish the current input or undo operation before formatting.
		this.pending = true;
		BeginInvoke(() =>
		{
			this.pending = false;
			if (Visible && IsHandleCreated)
				Highlight();
		});
	}

	private void Highlight()
	{
		string text = Text;
		string[] lines = text.Split('\n');
		var current = new LineState[lines.Length];
		bool afterEnd = false;
		int offset = 0;
		using var colors = new TextColors(Handle);
		for (int i = 0; i < lines.Length; i++)
		{
			string line = lines[i];
			bool colonFollows = this.language == SourceLanguage.Json && line.AsSpan().TrimEnd().EndsWith("\"")
				&& text.AsSpan(offset + line.Length).TrimStart().StartsWith(":");
			current[i] = new LineState(line, afterEnd, colonFollows);
			bool changed = i >= this.previous.Length || current[i] != this.previous[i];
			if (this.language == SourceLanguage.Json)
			{
				if (changed)
					HighlightJson(colors, line, offset, colonFollows);
			}
			else if (afterEnd)
			{
				if (changed)
					colors.Set(offset, line.Length, GuiSettings.CommentFieldText);
			}
			else
			{
				var fields = Parser.ScanFields(line);
				afterEnd = line.AsSpan(fields.Operation).Equals("END", StringComparison.OrdinalIgnoreCase);
				if (changed)
				{
					colors.Set(offset, line.Length, GuiSettings.RenderedText);
					SetField(fields.Location, GuiSettings.LocationFieldText);
					SetField(fields.Operation, GuiSettings.OpFieldText);
					SetField(fields.Address, GuiSettings.AddressFieldText);
					SetField(fields.Comment, GuiSettings.CommentFieldText);
				}
			}
			offset += line.Length + 1;
		}
		this.previous = current;

		void SetField(Range field, string key)
			=> colors.Set(offset + field.Start.Value, field.End.Value - field.Start.Value, key);
	}

	private static void HighlightJson(TextColors colors, string line, int offset, bool colonFollows)
	{
		colors.Set(offset, line.Length, GuiSettings.RenderedText);
		foreach (var token in JsonTokens().EnumerateMatches(line))
		{
			string key = GuiSettings.AddressFieldText;
			if (line[token.Index] == '"')
			{
				var rest = line.AsSpan(token.Index + token.Length).TrimStart();
				bool property = rest.StartsWith(":") || (rest.IsEmpty && colonFollows);
				key = property ? GuiSettings.OpFieldText : GuiSettings.CommentFieldText;
			}
			colors.Set(offset + token.Index, token.Length, key);
		}
	}

	// An unfinished string or invalid token must not stop highlighting the rest of the draft.
	[GeneratedRegex(@"""(?:\\.|[^""\\])*""?|-?[0-9]+(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?")]
	private static partial Regex JsonTokens();

	// RichEdit's Text Object Model colors ranges independently of the user's selection.
	private sealed class TextColors : IDisposable
	{
		private const int EM_GETOLEINTERFACE = 0x043C;
		private const int TomSuspend = -9999995;
		private const int TomResume = -9999994;
		private readonly dynamic document;
		private readonly dynamic range;

		public TextColors(nint handle)
		{
			SendMessageW(handle, EM_GETOLEINTERFACE, 0, out var ole);
			try
			{
				this.document = Marshal.GetObjectForIUnknown(ole);
			}
			finally
			{
				Marshal.Release(ole);
			}
			this.range = this.document.Range(0, 0);
			this.document.Undo(TomSuspend);
		}

		public void Set(int start, int length, string key)
		{
			if (length == 0)
				return;
			this.range.SetRange(start, start + length);
			dynamic font = this.range.Font;
			try
			{
				font.ForeColor = ColorTranslator.ToOle(GuiSettings.GetColor(key));
			}
			finally
			{
				Marshal.ReleaseComObject(font);
			}
		}

		public void Dispose()
		{
			this.document.Undo(TomResume);
			Marshal.ReleaseComObject(this.range);
		}

		[DllImport("user32.dll", ExactSpelling = true)]
		private static extern nint SendMessageW(nint window, int message, nint wParam, out nint lParam);
	}
}
