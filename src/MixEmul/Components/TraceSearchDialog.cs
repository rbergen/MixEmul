using System;
using System.Collections.Generic;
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
	private readonly TraceReader reader;
	private readonly ComboBox memory = List("traceMemory");
	private readonly ComboBox register = List("traceRegister");
	private readonly ComboBox filter = List("traceFilter");
	private readonly ComboBox unit = List("traceUnit");
	private readonly Label criterion = new() { AutoSize = true, Location = new(14, 162) };
	private readonly Label addressLabel = new() { AutoSize = true, Location = new(14, 195), Text = "&Address:" };
	private readonly TextBox address = new() { Name = "traceAddress", Location = new(91, 192), Width = 60 };
	private readonly Label range = new() { AutoSize = true, Location = new(158, 195) };
	private readonly Label explanation = new() { Location = new(14, 224), Size = new(326, 35) };
	private readonly RadioButton backwards = new() { Name = "traceBackwards", Text = "&Backwards", AutoSize = true, Location = new(8, 21) };
	private readonly Button find = new() { Name = "traceFindButton", Text = "&Find", DialogResult = DialogResult.OK };
	private TraceSearchKind kind;
	private TraceAddress location;

	internal int Direction => this.backwards.Checked ? -1 : 1;
	internal TraceSearch Criteria => new(this.kind, this.location, this.register.SelectedIndex,
		(TraceEventFilter)this.filter.SelectedIndex, this.unit.SelectedIndex == 0 ? null : this.unit.SelectedIndex - 1);

	internal TraceSearchDialog(TraceReader reader, TraceSearch initial, int direction)
	{
		this.reader = reader;
		this.location = initial.Location;
		SuspendLayout();
		Text = "Find in trace";
		StartPosition = FormStartPosition.CenterParent;
		ShowInTaskbar = false;
		MinimizeBox = MaximizeBox = false;
		FormBorderStyle = FormBorderStyle.FixedDialog;
		AutoScaleDimensions = new SizeF(7, 15);
		AutoScaleMode = AutoScaleMode.Font;
		ClientSize = new Size(352, 319);
		var targets = new GroupBox { Text = "Find", Location = new(14, 9), Size = new(236, 142) };
		Controls.Add(targets);
		AddTarget(TraceSearchKind.Memory, "Change to a &memory word");
		AddTarget(TraceSearchKind.Register, "Change to a &register or indicator");
		AddTarget(TraceSearchKind.Execution, "E&xecution of an instruction");
		AddTarget(TraceSearchKind.Event, "&Event");
		AddTarget(TraceSearchKind.InputOutput, "&I/O action");

		this.memory.Items.Add("Main");
		if (reader.Module != null) this.memory.Items.Add("Extensions");
		this.memory.SelectedIndex = initial.Location.Module ? 1 : 0;
		this.memory.Enabled = reader.Module != null;
		this.address.Text = initial.Location.Address.ToString();
		this.register.Items.AddRange(TraceSearch.Registers);
		this.register.SelectedIndex = initial.Register;
		this.filter.Items.AddRange(["All events", "Interrupts", "Module", "I/O", "Faults", "Mode changes"]);
		this.filter.SelectedIndex = (int)initial.Filter;
		this.unit.Items.Add("All units");
		foreach (var device in reader.Current.Devices)
			this.unit.Items.Add($"{this.unit.Items.Count - 1} {device.Name}");
		this.unit.SelectedIndex = (initial.Unit ?? -1) + 1;
		this.address.TextChanged += (_, _) => ValidateAddress();
		this.memory.SelectedIndexChanged += (_, _) => ValidateAddress();
		Controls.AddRange([this.criterion, this.memory, this.register, this.filter, this.unit,
			this.addressLabel, this.address, this.range, this.explanation]);

		var directions = new GroupBox { Text = "Direction", Location = new(14, 259), Size = new(236, 49) };
		directions.Controls.Add(this.backwards);
		directions.Controls.Add(new RadioButton { Name = "traceForwards", Text = "F&orwards", AutoSize = true, Location = new(120, 21), Checked = direction > 0 });
		this.backwards.Checked = direction < 0;
		Controls.Add(directions);
		var cancel = new Button { Text = "&Cancel", DialogResult = DialogResult.Cancel };
		foreach (var button in new[] { this.find, cancel })
		{
			button.FlatStyle = FlatStyle.Flat;
			button.Size = new(75, 26);
			button.Location = new(263, button == this.find ? 29 : 62);
			Controls.Add(button);
		}
		AcceptButton = this.find;
		CancelButton = cancel;
		ShowCriteria(initial.Kind);
		ResumeLayout(true);

		void AddTarget(TraceSearchKind target, string label)
		{
			var option = new RadioButton
			{
				Name = "find" + target, Text = label, AutoSize = true,
				Location = new(7, 20 + targets.Controls.Count * 24), Checked = initial.Kind == target
			};
			option.CheckedChanged += (_, _) => { if (option.Checked) ShowCriteria(target); };
			targets.Controls.Add(option);
		}
	}

	private static ComboBox List(string name) => new()
	{
		Name = name, Location = new(91, 159), Width = 159, DropDownStyle = ComboBoxStyle.DropDownList
	};

	private void ShowCriteria(TraceSearchKind target)
	{
		this.kind = target;
		bool usesAddress = target is TraceSearchKind.Memory or TraceSearchKind.Execution;
		this.memory.Visible = this.address.Visible = this.addressLabel.Visible = this.range.Visible = usesAddress;
		this.register.Visible = target == TraceSearchKind.Register;
		this.filter.Visible = target == TraceSearchKind.Event;
		this.unit.Visible = target == TraceSearchKind.InputOutput;
		(this.criterion.Text, this.explanation.Text) = target switch
		{
			TraceSearchKind.Register => ("Register:", "Shows the state just after the register or indicator changed."),
			TraceSearchKind.Event => ("Event:", "Shows the state in which the selected event occurred."),
			TraceSearchKind.InputOutput => ("Unit:", "Shows the I/O action and any words transferred so far in that tick."),
			TraceSearchKind.Execution => ("Memory:", "Shows the state just before MIX executed the instruction at this address."),
			_ => ("Memory:", "Shows the state just after the value at this address changed.")
		};
		ValidateAddress();
	}

	private void ValidateAddress()
	{
		if (this.kind is not (TraceSearchKind.Memory or TraceSearchKind.Execution))
		{
			this.find.Enabled = true;
			return;
		}
		bool module = this.memory.SelectedIndex == 1;
		var space = module ? this.reader.Module : this.reader.Main;
		this.range.Text = $"{space.MinWordIndex} to {space.MaxWordIndex}";
		this.find.Enabled = int.TryParse(this.address.Text, out int value) &&
			value >= space.MinWordIndex && value <= space.MaxWordIndex;
		if (this.find.Enabled) this.location = new(module, value);
	}
}
