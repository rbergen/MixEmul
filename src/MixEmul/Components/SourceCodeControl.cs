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
		private readonly NumberedSource listing;
		private Color locColor;
		private AssemblyFinding markedFinding;
		private Color opColor;
		private readonly RichTextBox sourceBox = new();

		public SourceCodeControl()
		{
			SuspendLayout();

			this.sourceBox.Name = "mSourceBox";
			this.sourceBox.ReadOnly = true;
			this.sourceBox.Size = Size;
			this.sourceBox.TabIndex = 0;
			this.sourceBox.Text = string.Empty;
			this.sourceBox.DetectUrls = false;

			this.listing = new NumberedSource(this.sourceBox);
			Controls.Add(this.listing);
			Name = "SourceCodeControl";
			ResumeLayout(false);

			UpdateLayout();

			this.instructions = [];
			this.findingsColored = false;
		}

		private void AddLine(ParsedSourceLine sourceLine)
		{
			int count = this.instructions.Count;
			if (count != 0)
				this.sourceBox.AppendText(Environment.NewLine);

			var processedLine = new ProcessedSourceLine(sourceLine, this.sourceBox.TextLength);
			this.instructions.Add(processedLine);

			this.sourceBox.AppendText(sourceLine.Format());
			ApplySyntaxColoring(processedLine);
		}

		internal int SourceColumn(AssemblyFinding finding)
			=> finding.LineNumber >= 0 && finding.LineNumber < this.instructions.Count
				? this.instructions[finding.LineNumber].SourceLine.GetSourceStart(finding.LineSection)
				: 0;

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
			this.listing.ApplySettings();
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
					return;

				var parsedLines = new SortedList<int, ParsedSourceLine>();

				foreach (PreInstruction instruction in value)
				{
					if (instruction is ParsedSourceLine parsedLine)
					{
						parsedLines.Add(parsedLine.LineNumber, parsedLine);
					}
				}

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
