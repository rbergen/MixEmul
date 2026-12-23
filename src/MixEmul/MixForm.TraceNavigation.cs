using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MixGui.Components;
using MixLib.Tracing;

namespace MixGui;

public partial class MixForm
{
	private sealed partial class Inspection
	{
		private enum Target { Tick, Step, Breakpoint, Change, Execution, Event, InputOutput }
		private static readonly string[] registerNames = ["rA", "rI1", "rI2", "rI3", "rI4", "rI5", "rI6", "rX", "rJ", "CI", "OV"];
		private readonly ToolStripComboBox field = new() { Name = "traceField", AutoSize = false, Width = 85, DropDownStyle = ComboBoxStyle.DropDownList };
		private readonly ToolStripComboBox filter = new() { Name = "traceFilter", DropDownStyle = ComboBoxStyle.DropDownList };
		private readonly ToolStripTextBox address = new() { Name = "traceAddress", AutoSize = false, Width = 56 };
		private readonly List<(ToolStripItem Item, int Direction)> directions = [];
		private readonly ToolStripButton cancel = new("Stop search") { Available = false };
		private bool closed;
		private int search;
		private int? unit;

		private void BuildCommands()
		{
			var back = new ToolStripButton("Return to &MIX", null, (_, _) => this.form.LeaveTrace())
			{
				Name = "returnToMix", Overflow = ToolStripItemOverflow.Never
			};
			this.commands.Add(back);
			this.commands.Add(this.banner);
			this.addressMenu.Opening += (_, args) =>
			{
				for (Control control = this.addressMenu.SourceControl; control != null; control = control.Parent)
					if (control is MemoryWordEditor word)
					{
						SelectAddress(word.Address);
						return;
					}
				args.Cancel = true;
			};
			this.navigation.DropDownItems.Add("First", null, (_, _) => Move(0));
			this.navigation.DropDownItems.Add("Last", null, (_, _) => Move(this.reader.Count - 1));
			foreach (var target in Enum.GetValues<Target>())
			{
				if (target == Target.Event)
				{
					this.filter.Items.AddRange(["All events", "Interrupts", "Module", "I/O", "Faults", "Mode changes"]);
					this.filter.SelectedIndex = 0;
					this.navigation.DropDownItems.Add(this.filter);
				}
				string label = target == Target.InputOutput ? "I/O action" : target.ToString();
				foreach (int direction in new[] { -1, 1 })
				{
					string full = (direction < 0 ? "Previous " : "Next ") + label;
					void Navigate(object sender, EventArgs args) => Find(target, direction);
					var menuItem = this.navigation.DropDownItems.Add(full, null, Navigate);
					this.directions.Add((menuItem, direction));
					if (target is Target.Change or Target.Execution)
						this.directions.Add((this.addressMenu.Items.Add(full, null, Navigate), direction));
					if (target is Target.Tick or Target.Step or Target.Breakpoint or Target.Change)
					{
						string shortLabel = target == Target.Breakpoint ? "Break" : label;
						var button = new ToolStripButton(direction < 0 ? "‹ " + shortLabel : shortLabel + " ›", null, Navigate)
						{
							ToolTipText = full, Name = target + (direction < 0 ? "Back" : "Next")
						};
						this.commands.Add(button);
						this.directions.Add((button, direction));
					}
				}
				if (target == Target.Breakpoint)
				{
					this.field.Items.Add("Memory");
					this.field.Items.AddRange(registerNames);
					this.field.SelectedIndex = 0;
					this.field.SelectedIndexChanged += (_, _) => this.address.Enabled = this.field.SelectedIndex == 0;
					this.address.Text = this.form.ActiveMemoryEditor.SelectedAddress.ToString();
					this.tabs.SelectedIndexChanged += (_, _) => this.address.Text = ActiveEditor.SelectedAddress.ToString();
					this.address.ToolTipText = "Address in the selected tab. Double-click an address to select it.";
					this.commands.Add(this.field);
					this.commands.Add(this.address);
				}
			}
			this.commands.Add(this.cancel);
			this.navigation.DropDownItems.Add("Stop search", null, (_, _) => { this.search++; this.cancel.Available = false; });
			this.cancel.Click += (_, _) => { this.search++; this.cancel.Available = false; };
			this.navigation.DropDownItems.Add("Return to MIX", null, (_, _) => this.form.LeaveTrace());
		}

		private void SelectAddress(int value)
		{
			this.field.SelectedIndex = 0;
			this.address.Text = value.ToString();
			ActiveEditor.MakeAddressVisible(value);
		}

		private string Register(TraceEntry entry, int index) => index switch
		{
			9 => entry.Registers.Comparison.ToString(),
			10 => entry.Registers.Overflow ? "On" : "Off",
			_ => entry.Registers.Words[index].ToString()
		};

		private bool EventMatches(TraceEntry entry, int index) => this.filter.SelectedIndex switch
		{
			1 => entry.Kind == TraceEvent.Interrupt,
			2 => entry.Kind is TraceEvent.ModuleEntry or TraceEvent.ModuleReturn or TraceEvent.ModuleInstruction,
			3 => !entry.Actions.IsEmpty,
			4 => entry.Kind == TraceEvent.Fault || entry.Actions.Any(a => a.Failed),
			5 => index > 0 && this.reader[index - 1].Mode != entry.Mode,
			_ => entry.IsEvent
		};

		private async void Find(Target target, int direction)
		{
			var token = ++this.search;
			this.cancel.Available = false;
			int register = this.field.SelectedIndex - 1;
			if (!int.TryParse(this.address.Text, out int number) &&
				(target == Target.Execution || target == Target.Change && register < 0))
			{
				this.form.toolStripStatusLabel.Text = "Select a memory address.";
				return;
			}
			var location = new TraceAddress(ActiveEditor == this.module, number);
			bool before = target is Target.Breakpoint or Target.Execution;
			int start = this.reader.Position + direction + (before ? 1 : 0);
			for (int i = start; i >= 0 && i < this.reader.Count; i += direction)
			{
				if (Math.Abs(i - start) % 4096 == 4095)
				{
					this.cancel.Available = true;
					await System.Threading.Tasks.Task.Delay(1);
					if (this.closed || token != this.search) return;
				}
				var e = this.reader[i];
				string change = null;
				bool found;
				switch (target)
				{
					case Target.Tick: found = e.EndOfTick; break;
					case Target.Step: found = e.StepBoundary; break;
					case Target.Breakpoint:
						found = i > 0 && e.Started is { } pc && (pc.Module ? this.module : this.main).IsBreakpointSet(pc.Address);
						break;
					case Target.Execution: found = i > 0 && e.Started == location; break;
					case Target.Event: found = EventMatches(e, i); break;
					case Target.InputOutput: found = e.Actions.Any(a => this.unit == null || a.Unit == this.unit); break;
					default:
						if (register >= 0)
						{
							if (i == 0) continue;
							string old = Register(this.reader[i - 1], register);
							string value = Register(e, register);
							found = old != value;
							change = $"{registerNames[register]} {old} → {value}";
						}
						else
						{
							var delta = e.Changes.FirstOrDefault(c => c.Location == location && c.ValueChanged);
							found = delta.ValueChanged;
							change = $"{location} {delta.Before.GetValueOrDefault().Value} → {delta.After.GetValueOrDefault().Value}";
						}
						break;
				}
				if (!found) continue;
				Move(before ? i - 1 : i);
				if (before && e.Started is { } hit)
				{
					this.tabs.SelectedIndex = hit.Module ? 1 : 0;
					SelectAddress(hit.Address);
				}
				if (change != null)
				{
					if (register < 0) ActiveEditor.MakeAddressVisible(number);
					string source = !e.Actions.IsEmpty ? $"unit {e.Actions[0].Unit}" : e.Executing?.ToString();
					this.form.toolStripStatusLabel.Text = source == null ? change : $"{change} · {source} · {e.Description}";
				}
				return;
			}
			this.cancel.Available = false;
			this.form.toolStripStatusLabel.Text = direction < 0 ? "No earlier match in retained trace." : "No later match in retained trace.";
		}

		private void Move(int index)
		{
			this.search++;
			this.cancel.Available = false;
			this.reader.Seek(index);
			Render();
		}

		private void Render()
		{
			var e = this.reader.Current;
			this.banner.Text = this.history.Truncated
				? $"Inspecting trace · {e.Sequence} ({this.history.First}–{this.history.Last})"
				: $"Inspecting trace · {e.Sequence} of {this.history.Last}";
			this.banner.ToolTipText = this.history.Truncated ? $"Earlier entries discarded. First retained entry {this.history.First}." : "Read-only history";
			foreach (var (item, direction) in this.directions)
				item.Enabled = direction < 0 ? this.reader.Position > 0 : this.reader.Position < this.reader.Count - 1;
			this.form.modeCycleButton.Text = e.Mode.ToString();
			string modulePC = e.ModulePC is int pc ? $" · Module PC {pc}" : "";
			string state = e.Status is MixLib.Modules.ModuleBase.RunStatus.Running or MixLib.Modules.ModuleBase.RunStatus.Stepping
				? "" : $" · {e.Status}";
			string activity = e.Description == e.Status.ToString() ? "" : $" · {e.Description}";
			this.form.toolStripStatusLabel.Text = $"PC {e.PC}{modulePC} · Ticks {e.Ticks}{activity}{state}";
			this.main.MarkedAddress = e.PC;
			this.main.Update();
			if (this.module != null)
			{
				this.module.MarkedAddress = e.ModulePC.Value;
				this.module.Update();
			}
			this.registers.Update();
			RenderDetails();
		}
	}
}
