using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MixAssembler;
using MixAssembler.Finding;
using MixAssembler.Instruction;
using MixGui.Settings;
using MixLib.Misc;

namespace MixGui.Components
{
	public class SourceCodeControl : UserControl
	{
		private const string LineNumberSeparator = " │ ";
		private static Color FindingColor(Severity severity) => GuiSettings.GetColor(severity switch
		{
			Severity.Debug => GuiSettings.DebugText,
			Severity.Info => GuiSettings.InfoText,
			Severity.Warning => GuiSettings.WarningText,
			_ => GuiSettings.ErrorText
		});

		private Color addressColor;
		private Color commentColor;
		private bool findingsColored;
		private readonly List<ProcessedSourceLine> instructions;
		private Color lineNumberColor;
		private int lineNumberLength;
		private Color lineNumberSeparatorColor;
		private Color locColor;
		private AssemblyFinding markedFinding;
		private Color opColor;
		private readonly RichTextBox sourceBox = new();

		public SourceCodeControl()
		{
			SuspendLayout();

			this.sourceBox.Anchor = AnchorStyles.Right | AnchorStyles.Left | AnchorStyles.Bottom | AnchorStyles.Top;
			this.sourceBox.BorderStyle = BorderStyle.FixedSingle;
			this.sourceBox.Location = new Point(0, 0);
			this.sourceBox.Name = "mSourceBox";
			this.sourceBox.ReadOnly = true;
			this.sourceBox.Size = Size;
			this.sourceBox.TabIndex = 0;
			this.sourceBox.Text = string.Empty;
			this.sourceBox.DetectUrls = false;

			Controls.Add(this.sourceBox);
			Name = "SourceCodeControl";
			ResumeLayout(false);

			UpdateLayout();

			this.instructions = [];
			this.lineNumberLength = 0;
			this.findingsColored = false;
		}

		private void AddLine(ParsedSourceLine sourceLine)
		{
			int count = this.instructions.Count;
			if (this.sourceBox.TextLength != 0)
				this.sourceBox.AppendText(Environment.NewLine);

			var lineNumberText = (count + 1).ToString();
			this.sourceBox.AppendText(lineNumberText.PadLeft(this.lineNumberLength) + LineNumberSeparator);

			var processedLine = new ProcessedSourceLine(sourceLine, this.sourceBox.TextLength);
			this.instructions.Add(processedLine);

			this.sourceBox.AppendText(sourceLine.Format());
			ApplySyntaxColoring(processedLine);
		}

		private void ApplyFindingColoring(AssemblyFinding finding, MarkOperation mark)
		{
			if (finding == null || finding.LineNumber < 0 || finding.LineNumber >= this.instructions.Count)
				return;

			ProcessedSourceLine processedLine = this.instructions[finding.LineNumber];
			var (start, length) = processedLine.SourceLine.GetSectionSpan(finding.LineSection);
			if (finding.Length > 0 && finding.LineSection != LineSection.EntireLine)
			{
				int offset = Math.Clamp(finding.StartCharIndex, 0, length);
				start += offset;
				length = Math.Min(finding.Length, length - offset);
			}

			this.sourceBox.Select(processedLine.LineTextIndex + start, length);

			if (length != 0)
			{
				if (mark == MarkOperation.Mark)
				{
					using var underline = new Font(this.sourceBox.Font, FontStyle.Underline);
					this.sourceBox.SelectionFont = underline;
					this.sourceBox.Focus();
					this.sourceBox.ScrollToCaret();
				}
				else if (mark == MarkOperation.Unmark)
				{
					this.sourceBox.SelectionFont = this.sourceBox.Font;
				}

				this.sourceBox.SelectionColor = FindingColor(finding.Severity);
				this.sourceBox.SelectionLength = 0;
			}
		}

		private void ApplyFindingColoring(AssemblyFindingCollection findings, Severity severity)
		{
			foreach (AssemblyFinding finding in findings)
			{
				if (finding.Severity == severity)
					ApplyFindingColoring(finding, MarkOperation.None);
			}
		}

		private void ApplySyntaxColoring(ProcessedSourceLine processedLine)
		{
			this.sourceBox.SelectionStart = (processedLine.LineTextIndex - LineNumberSeparator.Length) - this.lineNumberLength;
			this.sourceBox.SelectionLength = this.lineNumberLength;
			this.sourceBox.SelectionColor = this.lineNumberColor;
			this.sourceBox.SelectionStart += this.lineNumberLength;
			this.sourceBox.SelectionLength = LineNumberSeparator.Length;
			this.sourceBox.SelectionColor = this.lineNumberSeparatorColor;

			ColorSection(LineSection.LocationField, this.locColor);
			ColorSection(LineSection.OpField, this.opColor);
			ColorSection(LineSection.AddressField, this.addressColor);
			ColorSection(LineSection.CommentField, this.commentColor);

			void ColorSection(LineSection section, Color color)
			{
				var (start, length) = processedLine.SourceLine.GetSectionSpan(section);
				if (length == 0)
					return;

				this.sourceBox.Select(processedLine.LineTextIndex + start, length);
				this.sourceBox.SelectionColor = color;
			}
		}

		public void UpdateLayout()
		{
			this.sourceBox.Font = GuiSettings.GetFont(GuiSettings.FixedWidth);
			this.sourceBox.BackColor = GuiSettings.GetColor(GuiSettings.EditorBackground);
			this.lineNumberColor = GuiSettings.GetColor(GuiSettings.LineNumberText);
			this.lineNumberSeparatorColor = GuiSettings.GetColor(GuiSettings.LineNumberSeparator);
			this.locColor = GuiSettings.GetColor(GuiSettings.LocationFieldText);
			this.opColor = GuiSettings.GetColor(GuiSettings.OpFieldText);
			this.addressColor = GuiSettings.GetColor(GuiSettings.AddressFieldText);
			this.commentColor = GuiSettings.GetColor(GuiSettings.CommentFieldText);
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public AssemblyFindingCollection Findings
		{
			set
			{
				ApplyFindingColoring(this.markedFinding, MarkOperation.Unmark);
				this.markedFinding = null;

				if (this.findingsColored)
				{
					foreach (ProcessedSourceLine line in this.instructions)
						ApplySyntaxColoring(line);
				}

				if (value.ContainsErrors)
					ApplyFindingColoring(value, Severity.Error);

				else if (value.ContainsWarnings)
					ApplyFindingColoring(value, Severity.Warning);

				else if (value.ContainsInfos)
					ApplyFindingColoring(value, Severity.Info);

				else if (value.ContainsDebugs)
					ApplyFindingColoring(value, Severity.Debug);

				this.findingsColored = true;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public PreInstruction[] Instructions
		{
			set
			{
				this.markedFinding = null;
				this.sourceBox.Text = string.Empty;
				this.instructions.Clear();
				this.findingsColored = false;

				if (value == null)
				{
					this.lineNumberLength = 0;
					return;
				}

				var parsedLines = new SortedList<int, ParsedSourceLine>();

				foreach (PreInstruction instruction in value)
				{
					if (instruction is ParsedSourceLine parsedLine)
					{
						parsedLines.Add(parsedLine.LineNumber, parsedLine);
					}
				}

				int lastLine = parsedLines.Count == 0 ? 0 : parsedLines.Keys[^1] + 1;
				this.lineNumberLength = lastLine.ToString().Length;
				foreach (ParsedSourceLine parsedLine in parsedLines.Values)
				{
					while (parsedLine.LineNumber > this.instructions.Count)
					{
						AddLine(new ParsedSourceLine(this.instructions.Count, string.Empty));
					}

					AddLine(parsedLine);
				}

				this.sourceBox.SelectionStart = 0;
				this.sourceBox.SelectionLength = 0;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public AssemblyFinding MarkedFinding
		{
			get => this.markedFinding;
			set
			{
				ApplyFindingColoring(this.markedFinding, MarkOperation.Unmark);

				this.markedFinding = value;

				ApplyFindingColoring(this.markedFinding, MarkOperation.Mark);
			}
		}

		private enum MarkOperation
		{
			Unmark,
			None,
			Mark
		}

		private sealed record ProcessedSourceLine(ParsedSourceLine SourceLine, int LineTextIndex);
	}
}
