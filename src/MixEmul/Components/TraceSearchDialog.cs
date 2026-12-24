using System;
using System.Drawing;
using System.Windows.Forms;
using MixLib.Tracing;

namespace MixGui.Components;

internal enum TraceSearchKind { Memory, Register, Execution, Event, InputOutput }
internal enum TraceEventFilter { All, Interrupts, Module, InputOutput, Faults, ModeChanges }

internal sealed record TraceSearch(TraceSearchKind Kind, TraceAddress Location, int Register = 0,
	TraceEventFilter Filter = TraceEventFilter.All, int? Unit = null)
{
	internal static readonly string[] Registers = ["rA", "rI1", "rI2", "rI3", "rI4", "rI5", "rI6", "rX", "rJ", "CI", "OV"];
}

internal sealed class TraceSearchDialog : Form
{
	private readonly GroupBox memory = CriteriaGroup("Memory");
	private readonly GroupBox registers = CriteriaGroup("Register or indicator");
	private readonly GroupBox events = CriteriaGroup("Event");
	private readonly GroupBox devices = CriteriaGroup("Device");
	private readonly ComboBox space = new() { Name = "traceMemory", DropDownStyle = ComboBoxStyle.DropDownList };
	private readonly LongValueTextBox address = new() { Name = "traceAddress", ClampOnCommit = true, ClearZero = false };
	private readonly Label range = new() { AutoSize = true, Location = new(12, 104) };
	private readonly ListBox filter = Choices("traceFilter");
	private readonly ListBox unit = Choices("traceUnit");
	private readonly Label explanation = new() { Location = new(254, 172), Size = new(216, 50) };
	private readonly RadioButton backwards = new() { Name = "traceBackwards", Text = "&Backwards", AutoSize = true, Location = new(8, 21) };
	private TraceSearchKind kind;
	private int register;

	internal int Direction => this.backwards.Checked ? -1 : 1;
	internal TraceSearch Criteria => new(this.kind, new(this.space.SelectedIndex == 1, (int)this.address.LongValue),
		this.register, (TraceEventFilter)this.filter.SelectedIndex, this.unit.SelectedIndex == 0 ? null : this.unit.SelectedIndex - 1);

	internal TraceSearchDialog(TraceReader reader, TraceSearch initial, int direction)
	{
		SuspendLayout();
		Text = "Find in trace";
		StartPosition = FormStartPosition.CenterParent;
		ShowInTaskbar = false;
		MinimizeBox = MaximizeBox = false;
		FormBorderStyle = FormBorderStyle.FixedDialog;
		AutoScaleDimensions = new SizeF(7, 15);
		AutoScaleMode = AutoScaleMode.Font;
		ClientSize = new Size(565, 225);

		Controls.Add(CreateTargets(initial.Kind));
		InitializeMemory(reader, initial.Location);
		InitializeRegisters(initial.Register);
		this.filter.Items.AddRange(["All events", "Interrupts", "Module", "I/O", "Faults", "Mode changes"]);
		this.filter.SelectedIndex = (int)initial.Filter;
		this.events.Controls.Add(this.filter);
		this.unit.Items.Add("All units");
		foreach (var device in reader.Current.Devices)
			this.unit.Items.Add($"{this.unit.Items.Count - 1} {device.Name}");
		this.unit.SelectedIndex = (initial.Unit ?? -1) + 1;
		this.devices.Controls.Add(this.unit);
		Controls.AddRange([this.memory, this.registers, this.events, this.devices, this.explanation]);

		var directions = new GroupBox { Text = "Direction", Location = new(14, 164), Size = new(226, 49) };
		directions.Controls.Add(this.backwards);
		directions.Controls.Add(new RadioButton { Name = "traceForwards", Text = "F&orwards", AutoSize = true, Location = new(116, 21), Checked = direction > 0 });
		this.backwards.Checked = direction < 0;
		Controls.Add(directions);

		var find = new Button { Name = "traceFindButton", Text = "&Find", DialogResult = DialogResult.OK };
		var cancel = new Button { Text = "&Cancel", DialogResult = DialogResult.Cancel };
		foreach (var button in new[] { find, cancel })
		{
			button.FlatStyle = FlatStyle.Flat;
			button.Size = new(75, 26);
			button.Location = new(478, button == find ? 29 : 62);
			Controls.Add(button);
		}
		find.Click += (_, _) => ((IPendingEdit)this.address).CommitEdit();
		AcceptButton = find;
		CancelButton = cancel;
		ShowCriteria(initial.Kind);
		ResumeLayout(true);
	}

	protected override bool ProcessDialogKey(Keys keyData)
	{
		if (keyData == Keys.Enter && this.address.Focused && ((IPendingEdit)this.address).IsEditing)
		{
			((IPendingEdit)this.address).CommitEdit();
			return true;
		}

		return base.ProcessDialogKey(keyData);
	}

	private static GroupBox CriteriaGroup(string text) => new()
	{
		Text = text, Location = new(252, 9), Size = new(214, 148)
	};

	private static ListBox Choices(string name) => new()
	{
		Name = name, Location = new(10, 22), Size = new(194, 115),
		BorderStyle = BorderStyle.FixedSingle
	};

	private GroupBox CreateTargets(TraceSearchKind initial)
	{
		var targets = new GroupBox { Text = "Find", Location = new(14, 9), Size = new(226, 148) };
		AddTarget(TraceSearchKind.Memory, "Change to a &memory word");
		AddTarget(TraceSearchKind.Register, "Change to a &register or indicator");
		AddTarget(TraceSearchKind.Execution, "E&xecution of an instruction");
		AddTarget(TraceSearchKind.Event, "&Event");
		AddTarget(TraceSearchKind.InputOutput, "&I/O action");
		return targets;

		void AddTarget(TraceSearchKind target, string label)
		{
			var option = new RadioButton
			{
				Name = "find" + target, Text = label, AutoSize = true,
				Location = new(8, 21 + targets.Controls.Count * 24), Checked = initial == target
			};
			option.CheckedChanged += (_, _) => { if (option.Checked) ShowCriteria(target); };
			targets.Controls.Add(option);
		}
	}

	private void InitializeMemory(TraceReader reader, TraceAddress initial)
	{
		this.space.SetBounds(12, 24, 188, 23);
		this.space.Items.Add("Main");
		if (reader.Module != null) this.space.Items.Add("Extensions");
		this.space.Enabled = reader.Module != null;
		this.space.SelectedIndexChanged += (_, _) =>
		{
			var selected = this.space.SelectedIndex == 1 ? reader.Module : reader.Main;
			this.address.MinValue = selected.MinWordIndex;
			this.address.MaxValue = selected.MaxWordIndex;
			this.address.MaxLength = 19;
			this.range.Text = $"Range: {selected.MinWordIndex} to {selected.MaxWordIndex}";
		};
		this.space.SelectedIndex = initial.Module ? 1 : 0;
		this.address.Text = initial.Address.ToString();
		this.address.SetBounds(88, 65, 112, 23);
		this.memory.Controls.AddRange([this.space, new Label { Text = "&Address:", AutoSize = true, Location = new(12, 68) },
			this.address, this.range]);
	}

	private void InitializeRegisters(int initial)
	{
		this.register = initial;
		// The recorded order follows the register file. Group A, X and J together for display.
		Add(0, 0, 0);
		Add(7, 0, 1);
		Add(8, 0, 2);
		for (int index = 1; index <= 6; index++)
			Add(index, 1 + (index - 1) / 3, (index - 1) % 3);
		Add(9, 3, 0, "Comparison indicator");
		Add(10, 4, 0, "Overflow toggle");

		void Add(int index, int row, int column, string label = null)
		{
			var name = TraceSearch.Registers[index];
			var option = new RadioButton
			{
				Name = "trace" + name, Text = label ?? name, AutoSize = true, Checked = initial == index,
				Location = new(10 + column * 65, 21 + row * 24)
			};
			option.CheckedChanged += (_, _) => { if (option.Checked) this.register = index; };
			this.registers.Controls.Add(option);
		}
	}

	private void ShowCriteria(TraceSearchKind target)
	{
		this.kind = target;
		this.memory.Visible = target is TraceSearchKind.Memory or TraceSearchKind.Execution;
		this.registers.Visible = target == TraceSearchKind.Register;
		this.events.Visible = target == TraceSearchKind.Event;
		this.devices.Visible = target == TraceSearchKind.InputOutput;
		this.explanation.Text = target switch
		{
			TraceSearchKind.Register => "Shows the state just after the register or indicator changed.",
			TraceSearchKind.Event => "Shows the state in which the selected event occurred.",
			TraceSearchKind.InputOutput => "Shows the I/O action and the data transferred so far this tick.",
			TraceSearchKind.Execution => "Enter the address of the instruction itself, not its operand.",
			_ => "Shows the state just after the value at this address changed."
		};
	}
}
