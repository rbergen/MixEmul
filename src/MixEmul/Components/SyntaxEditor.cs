using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MixAssembler;
using MixAssembler.Finding;
using MixLib.Misc;
using MixGui.Settings;

namespace MixGui.Components;

internal enum SourceLanguage { Mixal, Json }

internal sealed partial class SyntaxEditor : RichTextBox
{
	private readonly SourceLanguage language;
	private readonly record struct LineState(string Text, bool IsComment, bool ColonFollows, bool Marked = false);
	private LineState[] previous = [];
	private bool pending;
	private bool formatting;
	private readonly Timer validation = new() { Interval = 500 };
	internal event Action CheckDraft;

	public SyntaxEditor(SourceLanguage language)
	{
		this.language = language;
		this.validation.Tick += (_, _) =>
		{
			this.validation.Stop();
			if (Visible)
				CheckDraft?.Invoke();
		};
		HideSelection = false;
		DetectUrls = false;
		RichTextShortcutsEnabled = false;
		MaxLength = int.MaxValue;
		ScrollBars = RichTextBoxScrollBars.Both;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
			this.validation.Dispose();
		base.Dispose(disposing);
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
		this.validation.Stop();
		if (Visible && IsHandleCreated)
		{
			this.previous = [];
			Highlight();
		}
	}

	protected override void OnTextChanged(EventArgs e)
	{
		// Native RichEdit reports character formatting as a change as well.
		if (this.formatting)
			return;
		base.OnTextChanged(e);
		if (!Visible || !IsHandleCreated)
			return;
		this.validation.Stop();
		this.validation.Start();
		if (this.pending)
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

	internal void MarkErrors(AssemblyFindingCollection findings, Func<AssemblyFinding, int> fieldStart)
	{
		using var colors = new TextColors(this);
		foreach (var finding in findings)
		{
			int line = finding.LineNumber;
			if (finding.Severity != Severity.Error || line < 0 || line >= this.previous.Length || finding.Length <= 0)
				continue;
			int start = GetFirstCharIndexFromLine(line);
			int length = this.previous[line].Text.Length;
			int column = Math.Clamp((fieldStart?.Invoke(finding) ?? 0) + Math.Max(0, finding.StartCharIndex), 0, length);
			if (start >= 0 && column < length)
			{
				colors.Set(start + column, Math.Min(finding.Length, length - column), GuiSettings.ErrorText, mark: true);
				// Changes elsewhere may resolve the error, e.g. by defining a missing symbol.
				this.previous[line] = this.previous[line] with { Marked = true };
			}
		}
	}

	private void Highlight()
	{
		string text = Text;
		string[] lines = text.Split('\n');
		var current = new LineState[lines.Length];
		bool afterEnd = false;
		int offset = 0;
		using var colors = new TextColors(this);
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

		private readonly SyntaxEditor editor;

		public TextColors(SyntaxEditor editor)
		{
			this.editor = editor;
			SendMessageW(editor.Handle, EM_GETOLEINTERFACE, 0, out var ole);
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
			editor.formatting = true;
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
				Marshal.ReleaseComObject(this.range);
			}
			finally
			{
				this.editor.formatting = false;
			}
		}

		[DllImport("user32.dll", ExactSpelling = true)]
		private static extern nint SendMessageW(nint window, int message, nint wParam, out nint lParam);
	}
}
