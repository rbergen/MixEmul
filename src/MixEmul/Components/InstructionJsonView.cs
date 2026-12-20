using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using MixAssembler;
using MixAssembler.Finding;
using MixGui.Settings;
using MixLib;
using MixLib.Misc;

namespace MixGui.Components;

internal sealed class InstructionJsonView : RichTextBox
{
	private sealed class Error(int line, int column, int length, string message)
		: AssemblyFinding(Severity.Error, line, LineSection.EntireLine, column, length)
	{
		public override string Message => message;
	}

	private readonly record struct Span(int Line, int Column, int Length);
	private int prefixLength;

	public InstructionJsonView()
	{
		Name = "jsonSource";
		ReadOnly = true;
		DetectUrls = false;
		WordWrap = false;
		HideSelection = false;
		BorderStyle = BorderStyle.FixedSingle;
		Font = GuiSettings.GetFont(GuiSettings.FixedWidth);
		BackColor = GuiSettings.GetColor(GuiSettings.EditorBackground);
		Dock = DockStyle.Fill;
	}

	public AssemblyFindingCollection ShowSource(string json)
	{
		string[] lines = json.ReplaceLineEndings("\n").Split('\n');
		int width = lines.Length.ToString().Length;
		this.prefixLength = width + 3;
		var text = new StringBuilder();
		for (int i = 0; i < lines.Length; i++)
		{
			if (i > 0)
				text.Append('\n');
			text.Append((i + 1).ToString().PadLeft(width)).Append(" │ ").Append(lines[i]);
		}

		Text = text.ToString();
		SelectAll();
		SelectionFont = Font;
		SelectionColor = GuiSettings.GetColor(GuiSettings.RenderedText);
		for (int i = 0; i < lines.Length; i++)
		{
			int start = GetFirstCharIndexFromLine(i);
			ColorRange(start, width, GuiSettings.LineNumberText);
			ColorRange(start + width, 3, GuiSettings.LineNumberSeparator);
		}

		var entries = new List<Span>();
		var findings = new AssemblyFindingCollection();
		try
		{
			ColorTokens(Encoding.UTF8.GetBytes(string.Join("\n", lines)), entries);
			InstructionConfiguration.ValidateEntries(json, (index, message) =>
			{
				var span = entries[index];
				findings.Add(new Error(span.Line, span.Column, span.Length, message));
			});
		}
		catch (JsonException error)
		{
			int line = Math.Clamp((int)(error.LineNumber ?? 0), 0, lines.Length - 1);
			var bytes = Encoding.UTF8.GetBytes(lines[line]);
			int column = Encoding.UTF8.GetCharCount(bytes, 0, Math.Min(bytes.Length, (int)(error.BytePositionInLine ?? 0)));
			int start = Math.Clamp(column, 0, Math.Max(0, lines[line].Length - 1));
			findings.Add(new Error(line, start, 1, error.Message.Split(" Path: ", StringSplitOptions.None)[0]));
		}

		using var underline = new Font(Font, FontStyle.Underline);
		foreach (var finding in findings)
		{
			SelectFinding(finding);
			SelectionColor = GuiSettings.GetColor(GuiSettings.ErrorText);
			SelectionFont = underline;
		}
		Select(0, 0);
		ScrollToCaret();
		return findings;
	}

	public void Mark(AssemblyFinding finding)
	{
		if (finding == null)
			return;
		SelectFinding(finding);
		ScrollToCaret();
	}

	private void SelectFinding(AssemblyFinding finding)
	{
		int start = GetFirstCharIndexFromLine(finding.LineNumber) + this.prefixLength + finding.StartCharIndex;
		if (start >= TextLength)
			start = Math.Max(0, TextLength - 1);
		Select(start, Math.Min(finding.Length, TextLength - start));
	}

	private void ColorRange(int start, int length, string key)
	{
		Select(start, length);
		SelectionColor = GuiSettings.GetColor(key);
	}

	private void ColorTokens(byte[] bytes, List<Span> entries)
	{
		// JSON offsets count UTF-8 bytes. RichEdit counts UTF-16 characters.
		var reader = new Utf8JsonReader(bytes);
		int line = 0, column = 0, position = 0;
		bool mnemonic = false;
		while (reader.Read())
		{
			int start = (int)reader.TokenStartIndex;
			var gap = bytes.AsSpan(position, start - position);
			int newline = gap.LastIndexOf((byte)'\n');
			if (newline >= 0)
			{
				line += gap.Count((byte)'\n');
				column = 0;
				gap = gap[(newline + 1)..];
			}
			column += Encoding.UTF8.GetCharCount(gap);
			position = start;

			bool quoted = reader.TokenType is JsonTokenType.PropertyName or JsonTokenType.String;
			int length = quoted ? reader.ValueSpan.Length + 2 : (int)reader.BytesConsumed - start;
			var span = new Span(line, column, Encoding.UTF8.GetCharCount(bytes, start, length));
			if (reader.CurrentDepth == 2 && reader.TokenType is not (JsonTokenType.EndObject or JsonTokenType.EndArray))
				entries.Add(span);
			if (mnemonic && reader.TokenType == JsonTokenType.String && entries.Count > 0)
				entries[^1] = span;
			mnemonic = reader.CurrentDepth == 3 && reader.TokenType == JsonTokenType.PropertyName && reader.ValueTextEquals("mnemonic");

			string color = reader.TokenType switch
			{
				JsonTokenType.PropertyName => GuiSettings.OpFieldText,
				JsonTokenType.String => GuiSettings.CommentFieldText,
				JsonTokenType.Number => GuiSettings.AddressFieldText,
				_ => null
			};
			if (color != null)
				ColorRange(GetFirstCharIndexFromLine(line) + this.prefixLength + column, span.Length, color);
		}
	}
}
