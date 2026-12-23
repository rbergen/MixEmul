using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MixGui.Components;
using MixLib.Modules;
using MixLib.Tracing;

namespace MixGui;

public partial class MixForm
{
	private sealed partial class Inspection
	{
		private enum Target { State, Event, Tick, Step, Breakpoint, Change, Execution, InputOutput }
		private static readonly string[] registerNames = ["rA", "rI1", "rI2", "rI3", "rI4", "rI5", "rI6", "rX", "rJ", "CI", "OV"];
		private readonly ToolStripComboBox field = new() { Name = "traceField", AutoSize = false, Width = 85, DropDownStyle = ComboBoxStyle.DropDownList };
		private readonly ToolStripComboBox filter = new() { Name = "traceFilter", DropDownStyle = ComboBoxStyle.DropDownList };
		private readonly ToolStripTextBox address = new() { Name = "traceAddress", AutoSize = false, Width = 56 };
		private readonly List<(ToolStripItem Item, Target Target, int Direction)> directions = [];
		private readonly ToolStripButton cancel = new("Stop search") { Available = false };
		private bool closed;
		private int search;
		private int? unit;

		private readonly LongValueTextBox pcBox = new() { Name = "tracePC", Width = 44, ReadOnly = true, ClearZero = false };
		private readonly LongValueTextBox tickBox = new() { Name = "traceTick", Width = 90, ClearZero = false, ClampOnCommit = true };
		private readonly Dictionary<TraceAddress, (int First, int Last)> executions = [];
		private readonly Dictionary<Target, (int First, int Last)> limits = [];

		private static Bitmap Arrow(int direction, Color color)
		{
			var icon = new Bitmap(16, 16);
			using var graphics = Graphics.FromImage(icon);
			using var brush = new SolidBrush(color);
			graphics.FillPolygon(brush, new Point[] { new(1, 8), new(8, 1), new(8, 5),
				new(15, 5), new(15, 11), new(8, 11), new(8, 15) });
			if (direction > 0) icon.RotateFlip(RotateFlipType.RotateNoneFlipX);
			return icon;
		}

		private void IndexTargets()
		{
			for (int i = 0; i < this.reader.Count; i++)
			{
				var entry = this.reader[i];
				if (entry.EndOfTick) Include(this.limits, Target.Tick, i);
				if (entry.StepBoundary) Include(this.limits, Target.Step, i);
				if (i > 0 && entry.Started is { } pc) Include(this.executions, pc, i - 1);
			}

			this.limits.TryAdd(Target.Tick, (this.reader.Count, -1));
			this.limits.TryAdd(Target.Step, (this.reader.Count, -1));

			static void Include<T>(Dictionary<T, (int First, int Last)> ranges, T key, int index)
				=> ranges[key] = (ranges.TryGetValue(key, out var range) ? range.First : index, index);
		}

		private void RefreshDirections()
		{
			int first = this.reader.Count, last = -1;
			IncludeBreakpoints(this.main, false);
			if (this.module != null) IncludeBreakpoints(this.module, true);
			this.limits[Target.Breakpoint] = (first, last);
			foreach (var (item, target, direction) in this.directions)
			{
				var range = this.limits.GetValueOrDefault(target, (First: 0, Last: this.reader.Count - 1));
				item.Enabled = direction < 0 ? this.reader.Position > range.First : this.reader.Position < range.Last;
			}

			void IncludeBreakpoints(MemoryEditor editor, bool module)
			{
				foreach (int address in editor.Breakpoints)
					if (this.executions.TryGetValue(new(module, address), out var range))
					{
						first = Math.Min(first, range.First);
						last = Math.Max(last, range.Last);
					}
			}
		}

		private void UpdateEventLimits()
		{
			int first = 0, last = this.reader.Count - 1;
			while (first <= last && !EventMatches(this.reader[first], first)) first++;
			while (last >= first && !EventMatches(this.reader[last], last)) last--;
			this.limits[Target.Event] = (first, last);
			RefreshDirections();
		}

		// Lower and upper bounds in the retained recording, including module advances at a shared tick.
		private int TickBoundary(long tick, bool after)
		{
			int low = 0, high = this.reader.Count;
			while (low < high)
			{
				int mid = low + (high - low) / 2;
				long value = this.reader[mid].Ticks;
				if (value < tick || after && value == tick) low = mid + 1;
				else high = mid;
			}
			return low;
		}

		private void BuildCommands()
		{
			IndexTargets();
			this.main.BreakpointsChanged += (_, _) => RefreshDirections();
			if (this.module != null) this.module.BreakpointsChanged += (_, _) => RefreshDirections();
			this.tickBox.MinValue = this.reader[0].Ticks;
			this.tickBox.MaxValue = this.history.LatestTick;
			this.tickBox.MaxLength = 19;
			this.tickBox.LongValue = this.reader.Current.Ticks;
			this.tickBox.ValueChanged += (_, args) => Move(TickBoundary(args.NewValue, after: true) - 1);
			this.commands.Add(new ToolStripLabel("Ticks:"));
			this.commands.Add(new LongValueToolStripTextBox(this.tickBox) { Name = "traceTickHost" });
			this.commands.Add(new ToolStripLabel($"/{this.history.LatestTick}"));
			this.commands.Add(new ToolStripSeparator());
			this.pcBox.BackColor = this.form.ticksToolStripTextBox.TextBox.BackColor;
			this.commands.Add(new ToolStripLabel("PC:"));
			this.commands.Add(new LongValueToolStripTextBox(this.pcBox) { Name = "tracePCHost" });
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
			foreach (var target in new[] { Target.State, Target.Tick, Target.Step, Target.Breakpoint })
			{
				this.commands.Add(new ToolStripSeparator());
				this.commands.Add(new ToolStripLabel(target + ":"));
				var color = target switch
				{
					Target.State => Color.Gold,
					Target.Tick => Color.RoyalBlue,
					Target.Step => Color.ForestGreen,
					_ => Color.Firebrick
				};
				foreach (int direction in new[] { -1, 1 })
				{
					string full = (direction < 0 ? "Previous " : "Next ") + target;
					var image = Arrow(direction, color);
					var button = new ToolStripButton(full, image, (_, _) => Find(target, direction))
					{
						DisplayStyle = ToolStripItemDisplayStyle.Image,
						ToolTipText = full, Name = target + (direction < 0 ? "Back" : "Next")
					};
					button.Disposed += (_, _) => image.Dispose();
					this.commands.Add(button);
					this.directions.Add((button, target, direction));
				}
			}

			Target[] menuTargets = [Target.Event, Target.Tick, Target.Step, Target.Breakpoint, Target.Change, Target.Execution, Target.InputOutput];
			foreach (var target in menuTargets)
			{
				if (target == Target.Event)
				{
					this.filter.Items.AddRange(["All events", "Interrupts", "Module", "I/O", "Faults", "Mode changes"]);
					this.filter.SelectedIndexChanged += (_, _) => UpdateEventLimits();
					this.filter.SelectedIndex = 0;
					this.navigation.DropDownItems.Add(this.filter);
				}
				string label = target == Target.InputOutput ? "I/O action" : target.ToString();
				foreach (int direction in new[] { -1, 1 })
				{
					string full = (direction < 0 ? "Previous " : "Next ") + label;
					void Navigate(object sender, EventArgs args) => Find(target, direction);
					var menuItem = this.navigation.DropDownItems.Add(full, null, Navigate);
					this.directions.Add((menuItem, target, direction));
					if (target is Target.Change or Target.Execution)
						this.directions.Add((this.addressMenu.Items.Add(full, null, Navigate), target, direction));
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
					this.navigation.DropDownItems.Add(new ToolStripSeparator());
					this.navigation.DropDownItems.Add(this.field);
					this.navigation.DropDownItems.Add(this.address);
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
			if (target == Target.State)
			{
				Move(this.reader.Position + direction);
				return;
			}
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

		private string DescribePosition(TraceEntry entry)
		{
			bool inModule = entry.Mode == ModuleBase.RunMode.Module && entry.ModulePC.HasValue;
			var memory = inModule ? this.reader.Module : this.reader.Main;
			int pc = inModule ? entry.ModulePC.Value : entry.PC;
			string location = inModule ? $"Module PC {pc}" : $"PC {pc}";
			string instruction = pc >= memory.MinWordIndex && pc <= memory.MaxWordIndex
				? memory.Instructions.Decode(memory[pc])?.ToString() ?? "Invalid instruction"
				: "Outside memory";

			// A tick's description names the instruction that produced this state, which may have advanced the PC.
			string detail = entry.Kind switch
			{
				TraceEvent.Tick or TraceEvent.ModuleInstruction => null,
				_ => entry.Description
			};
			if (entry.Status is ModuleBase.RunStatus.Halted or ModuleBase.RunStatus.BreakpointReached)
				detail = entry.Status.ToString();
			return $"{location} · {instruction}" + (detail == null ? "" : $" · {detail}");
		}

		private void Render()
		{
			var e = this.reader.Current;
			this.tickBox.LongValue = e.Ticks;
			this.pcBox.LongValue = e.PC;
			int first = TickBoundary(e.Ticks, after: false);
			int count = TickBoundary(e.Ticks, after: true) - first;
			string position = count > 1 ? $" ({this.reader.Position - first + 1}/{count})" : "";
			this.form.ShowTraceTick(e.Ticks, this.history.Truncated, position);
			RefreshDirections();
			this.form.modeCycleButton.Text = e.Mode.ToString();
			this.form.toolStripStatusLabel.Text = DescribePosition(e);
			this.main.UpdateProgramCounter(e.PC, trackChange: false);
			this.main.Update();
			if (this.module != null)
			{
				this.module.UpdateProgramCounter(e.ModulePC.Value, trackChange: false);
				this.module.Update();
			}
			this.registers.Update();
			RenderDetails();
		}
	}
}
