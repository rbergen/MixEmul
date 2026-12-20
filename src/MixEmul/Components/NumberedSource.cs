using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MixGui.Settings;
using MixAssembler.Finding;

namespace MixGui.Components;

internal sealed class NumberedSource : Panel
{
	private readonly LineNumbers numbers = new();
	internal RichTextBox Input { get; }

	public static NumberedSource CreateDraft(string name, SourceLanguage language)
		=> new(new SyntaxEditor(language) { Name = name }) { Visible = false };

	public NumberedSource(RichTextBox input)
	{
		Dock = DockStyle.Fill;
		BorderStyle = BorderStyle.FixedSingle;
		Input = input;
		input.WordWrap = false;
		input.Dock = DockStyle.Fill;
		input.BorderStyle = BorderStyle.None;
		input.VScroll += (_, _) => this.numbers.Invalidate();
		Controls.AddRange([Input, this.numbers]);
		Input.TextChanged += (_, _) => UpdateNumbers();
		Input.HandleCreated += (_, _) => UpdateNumbers();
		Input.FontChanged += (_, _) => UpdateNumbers();
		Input.SizeChanged += (_, _) => this.numbers.Invalidate();
		ApplySettings();
	}

	public void ResetDraft(string text)
	{
		Input.Text = text;
		Input.ClearUndo();
		Input.Select(0, 0);
	}

	public void BindFindings(AssemblyFindingListView findings, Func<AssemblyFindingCollection> validate,
		Func<AssemblyFinding, int> fieldStart = null)
	{
		var editor = (SyntaxEditor)Input;
		editor.CheckDraft += () =>
		{
			var issues = validate();
			findings.ShowFindings(issues, selectFirst: false);
			editor.MarkErrors(issues, fieldStart);
		};
		findings.FindingClicked += finding =>
		{
			if (Visible)
			{
				Input.Focus();
				SelectFinding(finding, fieldStart?.Invoke(finding) ?? 0);
			}
		};
	}

	public void SelectFinding(AssemblyFinding finding, int fieldStart = 0)
	{
		if (FindingSpan(Input, finding, fieldStart) is not { } span)
			return;
		Input.Select(span.Start, span.Length);
		Input.ScrollToCaret();
	}

	// Findings belong to the last parse. An edit may have shortened or removed the line.
	internal static (int Start, int Length)? FindingSpan(RichTextBox input, AssemblyFinding finding, int fieldStart)
	{
		if (finding is not { LineNumber: >= 0 })
			return null;
		int row = input.GetFirstCharIndexFromLine(finding.LineNumber);
		if (row < 0)
			return null;
		int next = input.GetFirstCharIndexFromLine(finding.LineNumber + 1);
		int length = Math.Max(0, (next < 0 ? input.TextLength : next - 1) - row);
		int column = Math.Clamp(fieldStart + Math.Max(0, finding.StartCharIndex), 0, length);
		return (row + column, Math.Clamp(finding.Length, 0, length - column));
	}

	public void ApplySettings()
	{
		Font = GuiSettings.GetFont(GuiSettings.FixedWidth);
		BackColor = Input.BackColor = GuiSettings.GetColor(GuiSettings.EditorBackground);
		this.numbers.ForeColor = GuiSettings.GetColor(GuiSettings.LineNumberText);
		this.numbers.Invalidate();
	}

	private void UpdateNumbers()
	{
		if (!Input.IsHandleCreated)
			return;

		int count = (int)SendMessageW(Input.Handle, EM_GETLINECOUNT, 0, 0);
		this.numbers.Width = TextRenderer.MeasureText(count + "   ", Input.Font, Size.Empty,
			TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
		this.numbers.Invalidate();
	}

	private sealed class LineNumbers : Control
	{
		public LineNumbers()
		{
			Name = "lineNumbers";
			Dock = DockStyle.Left;
			DoubleBuffered = true;
			TabStop = false;
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			var input = ((NumberedSource)Parent).Input;
			int first = (int)SendMessageW(input.Handle, EM_GETFIRSTVISIBLELINE, 0, 0);
			int count = (int)SendMessageW(input.Handle, EM_GETLINECOUNT, 0, 0);
			const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Right;
			int height = TextRenderer.MeasureText(e.Graphics, "0", Font, Size.Empty, flags).Height;
			int bottom = input.ClientSize.Height;
			using var pen = new Pen(GuiSettings.GetColor(GuiSettings.LineNumberSeparator));
			e.Graphics.DrawLine(pen, Width - 5, 0, Width - 5, bottom);
			e.Graphics.SetClip(new Rectangle(0, 0, Width, bottom));
			for (int line = first; line < count; line++)
			{
				// RichEdit can scroll by partial lines and uses its own font metrics.
				int start = input.GetFirstCharIndexFromLine(line);
				if (start < 0)
					break;
				int y = input.GetPositionFromCharIndex(start).Y;
				if (y >= bottom)
					break;
				TextRenderer.DrawText(e.Graphics, (line + 1).ToString(), Font,
					new Rectangle(0, y, Width - 10, height), ForeColor, flags);
			}
		}
	}

	private const int EM_GETLINECOUNT = 0x00BA;
	private const int EM_GETFIRSTVISIBLELINE = 0x00CE;

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SendMessageW(nint window, int message, nint wParam, nint lParam);
}
