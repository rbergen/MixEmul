using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MixLib.Type;

namespace MixGui.Components
{
	public class RegistersEditor : UserControl
	{
		private readonly Button compareButton = new();
		private readonly CheckBox overflowBox = new();
		private readonly List<WordValueEditor> editors = [];
		private bool readOnly;
		private MixLib.Registers registers;

		private static (string Name, Register Word)[] Rows(MixLib.Registers registers) =>
		[
			("rA", registers.RA), ("rX", registers.RX),
			("rI1", registers.RI1), ("rI2", registers.RI2), ("rI3", registers.RI3),
			("rI4", registers.RI4), ("rI5", registers.RI5), ("rI6", registers.RI6),
			("rJ", registers.RJ)
		];

		public RegistersEditor(MixLib.Registers registers = null)
		{
			this.registers = registers ?? new MixLib.Registers();
			SuspendLayout();

			foreach (var (name, word) in Rows(this.registers))
				AddRegisterRow(name, word);

			var accumulator = this.editors[0];
			var lastIndex = this.editors[^2];
			var jump = this.editors[^1];
			this.overflowBox.Name = "mOverflowBox";
			this.overflowBox.Size = new Size(16, 21);
			this.overflowBox.Location = new Point(accumulator.Right - this.overflowBox.Width, lastIndex.Top);
			this.overflowBox.TabIndex = 19;
			this.overflowBox.FlatStyle = FlatStyle.Flat;
			this.overflowBox.CheckedChanged += OverflowBox_CheckedChanged;

			this.compareButton.Name = "mCompareButton";
			this.compareButton.FlatStyle = FlatStyle.Flat;
			this.compareButton.Size = new Size(18, 21);
			this.compareButton.Location = new Point(accumulator.Right - this.compareButton.Width, jump.Top);
			this.compareButton.TabIndex = 21;
			this.compareButton.Click += CompareButton_Click;

			int labelLeft = Math.Min(this.compareButton.Left, this.overflowBox.Left) - 58;
			Controls.Add(CreateLabel("mOverflowLabel", "Overflow:", labelLeft, lastIndex.Top, 58, 18));
			Controls.Add(CreateLabel("mCompareLabel", "Compare:", labelLeft, jump.Top, 58, 20));
			Controls.Add(this.overflowBox);
			Controls.Add(this.compareButton);
			Name = "RegistersEditor";
			Size = new Size(accumulator.Right, jump.Bottom);
			RefreshIndicators();
			ResumeLayout(false);
		}

		private void AddRegisterRow(string name, Register word)
		{
			int row = this.editors.Count;
			int top = row * 24;
			string prefix = "m" + name.Replace("I", string.Empty);
			Controls.Add(CreateLabel(prefix + "Label", name + ":", 0, top, 24, row * 2));
			bool includeSign = !ReferenceEquals(word, this.registers.RJ);
			var editor = new WordValueEditor(word, includeSign)
			{
				Name = prefix + "Editor",
				Location = new Point(includeSign ? 24 : 41, top),
				TabIndex = row * 2 + 1,
				TextBoxWidth = word.ByteCount == FullWord.ByteCount ? 80 : 40
			};
			editor.NavigationKeyDown += This_KeyDown;
			this.editors.Add(editor);
			Controls.Add(editor);
		}

		private static Label CreateLabel(string name, string text, int left, int top, int width, int tabIndex)
			=> new()
			{
				Name = name,
				Text = text,
				Location = new Point(left, top),
				Size = new Size(width, 21),
				TabIndex = tabIndex,
				TextAlign = ContentAlignment.MiddleLeft
			};

		private void RefreshIndicators()
		{
			this.compareButton.Text = this.registers.CompareIndicator.ToChar().ToString();
			this.overflowBox.Checked = this.registers.OverflowIndicator;
		}

		private void OverflowBox_CheckedChanged(object sender, EventArgs e)
			=> this.registers.OverflowIndicator = this.overflowBox.Checked;

		private void This_KeyDown(object sender, KeyEventArgs e)
		{
			FieldTypes? editorField = null;
			int? index = null;

			if (e is FieldKeyEventArgs args)
			{
				editorField = args.Field;
				index = args.Index;
			}

			var editorIndex = this.editors.IndexOf((WordValueEditor)sender);

			if (e.KeyCode == Keys.Down && editorIndex < this.editors.Count - 1)
				this.editors[editorIndex + 1].Focus(editorField, index);

			else if (e.KeyCode == Keys.Up && editorIndex > 0)
				this.editors[editorIndex - 1].Focus(editorField, index);
		}

		private void CompareButton_Click(object sender, EventArgs e)
		{
			var compValue = this.registers.CompareIndicator.Next();
			this.registers.CompareIndicator = compValue;
			this.compareButton.Text = compValue.ToChar().ToString();
		}

		public new void Update()
		{
			foreach (WordValueEditor editor in this.editors)
				editor.Update();

			RefreshIndicators();
			base.Update();
		}

		public void UpdateLayout()
		{
			foreach (WordValueEditor editor in this.editors)
				editor.UpdateLayout();
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool ReadOnly
		{
			get => this.readOnly;
			set
			{
				if (this.readOnly != value)
				{
					this.readOnly = value;

					foreach (WordValueEditor editor in this.editors)
						editor.ReadOnly = this.readOnly;

					this.compareButton.Enabled = !this.readOnly;
					this.overflowBox.Enabled = !this.readOnly;
				}
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public MixLib.Registers Registers
		{
			get => this.registers;
			set
			{
				if (value != null && this.registers != value)
				{
					this.registers = value;
					var rows = Rows(value);
					for (int i = 0; i < rows.Length; i++)
						this.editors[i].WordValue = rows[i].Word;
					RefreshIndicators();
				}
			}
		}
	}
}
