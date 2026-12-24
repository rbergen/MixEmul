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

internal sealed class InstructionJsonView : SourcePreview
{
	private sealed class Error(int line, int column, int length, string message)
		: AssemblyFinding(Severity.Error, line, LineSection.EntireLine, column, length)
	{
		public override string Message => message;
	}

	private readonly record struct Span(int Line, int Column, int Length);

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

	public AssemblyFindingCollection ShowSource(string json, out InstructionSet instructions)
	{
		Text = json.ReplaceLineEndings("\n");
		SelectAll();
		SelectionFont = Font;
		SelectionColor = GuiSettings.GetColor(GuiSettings.RenderedText);

		var findings = ValidateDraft(json, out instructions, ColorRange);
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

	internal static AssemblyFindingCollection ValidateDraft(string json, out InstructionSet instructions, Action<int, int, string> color = null)
	{
		string normalized = json.ReplaceLineEndings("\n");
		var entries = new List<Span>();
		var findings = new AssemblyFindingCollection();
		try
		{
			ReadTokens(Encoding.UTF8.GetBytes(normalized), entries, color);
			instructions = InstructionConfiguration.Validate(json, (index, finding) =>
			{
				var span = entries[index];
				findings.Add(new Error(span.Line, span.Column, span.Length, finding.Message));
			});
		}
		catch (JsonException error)
		{
			instructions = null;
			var lines = normalized.Split('\n');
			int line = Math.Clamp((int)(error.LineNumber ?? 0), 0, lines.Length - 1);
			var bytes = Encoding.UTF8.GetBytes(lines[line]);
			int column = Encoding.UTF8.GetCharCount(bytes, 0, Math.Min(bytes.Length, (int)(error.BytePositionInLine ?? 0)));
			int start = Math.Clamp(column, 0, Math.Max(0, lines[line].Length - 1));
			findings.Add(new Error(line, start, 1, error.Message.Split(" Path: ", StringSplitOptions.None)[0]));
		}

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
		int start = GetFirstCharIndexFromLine(finding.LineNumber) + finding.StartCharIndex;
		if (start >= TextLength)
			start = Math.Max(0, TextLength - 1);
		Select(start, Math.Min(finding.Length, TextLength - start));
	}

	private void ColorRange(int start, int length, string key)
	{
		Select(start, length);
		SelectionColor = GuiSettings.GetColor(key);
	}

	private static void ReadTokens(byte[] bytes, List<Span> entries, Action<int, int, string> applyColor)
	{
		// JSON offsets count UTF-8 bytes. RichEdit counts UTF-16 characters.
		var reader = new Utf8JsonReader(bytes);
		int line = 0, column = 0, position = 0, offset = 0;
		bool mnemonic = false;
		while (reader.Read())
		{
			int start = (int)reader.TokenStartIndex;
			var gap = bytes.AsSpan(position, start - position);
			offset += Encoding.UTF8.GetCharCount(gap);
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
				applyColor?.Invoke(offset, span.Length, color);
		}
	}
}
