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
		private TraceSearch lastSearch;
		private int lastDirection = -1;
		private TraceAddress? selectedAddress;
		private readonly ToolStripMenuItem previous = new("Find previous") { Name = "tracePrevious", ShortcutKeys = Keys.Control | Keys.Shift | Keys.F3 };
		private readonly ToolStripMenuItem next = new("Find next") { Name = "traceNext", ShortcutKeys = Keys.Control | Keys.F3 };
		private readonly List<(ToolStripItem Item, Target Target, int Direction)> directions = [];
		private readonly ToolStripButton cancel = new("Stop search") { Available = false };
		private bool closed;
		private int search;
		private int? selectedUnit;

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

			this.navigation.DropDownItems["traceFirst"].Enabled = this.reader.Position > 0;
			this.navigation.DropDownItems["traceLast"].Enabled = this.reader.Position < this.reader.Count - 1;
			this.previous.Enabled = this.lastSearch != null && this.reader.Position > 0;
			this.next.Enabled = this.lastSearch != null && this.reader.Position < this.reader.Count - 1;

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

		private void OpenSearch()
		{
			StopSearch();
			var initial = this.lastSearch ?? new TraceSearch(TraceSearchKind.Memory,
				new(ActiveEditor == this.module, ActiveEditor.SelectedAddress));
			if (this.selectedAddress is { } location)
				initial = initial with { Location = location };
			if (this.selectedUnit.HasValue)
				initial = initial with { Unit = this.selectedUnit };
			using var dialog = new TraceSearchDialog(this.reader, initial, this.lastDirection);
			if (dialog.ShowDialog(this.form) == DialogResult.OK)
				Search(dialog.Criteria, dialog.Direction);
		}

		private void StopSearch()
		{
			this.search++;
			this.cancel.Available = false;
		}

		private void Search(TraceSearch criteria, int direction)
		{
			this.lastSearch = criteria;
			this.lastDirection = direction;
			this.selectedAddress = null;
			this.selectedUnit = null;
			RefreshDirections();
			var target = criteria.Kind switch
			{
				TraceSearchKind.Execution => Target.Execution,
				TraceSearchKind.Event => Target.Event,
				TraceSearchKind.InputOutput => Target.InputOutput,
				_ => Target.Change
			};
			Find(target, direction, criteria);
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
			this.tickBox.ValueChanged += (_, args) => Move(this.reader.TickRange(args.NewValue).Last);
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
			this.navigation.DropDownItems.Add("First", null, (_, _) => Move(0)).Name = "traceFirst";
			this.navigation.DropDownItems.Add("Last", null, (_, _) => Move(this.reader.Count - 1)).Name = "traceLast";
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

			var find = new ToolStripMenuItem("Find...", null, (_, _) => OpenSearch(), Keys.Control | Keys.Shift | Keys.F)
				{ Name = "traceFind" };
			this.previous.Click += (_, _) => Search(this.lastSearch, -1);
			this.next.Click += (_, _) => Search(this.lastSearch, 1);
			this.navigation.DropDownItems.AddRange(new ToolStripItem[]
			{
				new ToolStripSeparator(), find, this.previous, this.next, new ToolStripSeparator(),
				new ToolStripMenuItem("Emulate", null, (_, _) => this.form.LeaveTrace())
			});
			this.cancel.Click += (_, _) => StopSearch();
			foreach (var target in new[] { Target.Change, Target.Execution })
			{
				foreach (int direction in new[] { -1, 1 })
				{
					string label = (direction < 0 ? "Previous " : "Next ") + target;
					var kind = target == Target.Change ? TraceSearchKind.Memory : TraceSearchKind.Execution;
					var item = this.addressMenu.Items.Add(label, null, (_, _) =>
						Search(new TraceSearch(kind, this.selectedAddress.Value), direction));
					this.directions.Add((item, target, direction));
				}
			}
		}

		private void SelectAddress(int value)
		{
			this.selectedAddress = new(ActiveEditor == this.module, value);
			ActiveEditor.MakeAddressVisible(value);
		}

		private static bool RegisterChanged(TraceRegisters previous, TraceRegisters current, int index) => index switch
		{
			9 => previous.Comparison != current.Comparison,
			10 => previous.Overflow != current.Overflow,
			_ => previous.Words[index] != current.Words[index]
		};

		private static string Register(TraceEntry entry, int index) => index switch
		{
			9 => entry.Registers.Comparison.ToString(),
			10 => entry.Registers.Overflow ? "On" : "Off",
			_ => entry.Registers.Words[index].ToString()
		};

		private bool EventMatches(TraceEntry entry, int index, TraceEventFilter filter) => filter switch
		{
			TraceEventFilter.Interrupts => entry.Kind == TraceEvent.Interrupt,
			TraceEventFilter.Module => entry.Kind is TraceEvent.ModuleEntry or TraceEvent.ModuleReturn or TraceEvent.ModuleInstruction,
			TraceEventFilter.InputOutput => !entry.Actions.IsEmpty,
			TraceEventFilter.Faults => entry.Kind == TraceEvent.Fault || entry.Actions.Any(a => a.Failed),
			TraceEventFilter.ModeChanges => index > 0 && this.reader[index - 1].Mode != entry.Mode,
			_ => entry.IsEvent
		};

		private async void Find(Target target, int direction, TraceSearch criteria = null)
		{
			if (target == Target.State)
			{
				Move(this.reader.Position + direction);
				return;
			}
			var token = ++this.search;
			this.cancel.Available = false;
			int register = criteria?.Kind == TraceSearchKind.Register ? criteria.Register : -1;
			var location = criteria?.Location ?? default;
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
					case Target.Event: found = EventMatches(e, i, criteria.Filter); break;
					case Target.InputOutput: found = e.Actions.Any(a => criteria.Unit == null || a.Unit == criteria.Unit); break;
					default:
						if (register >= 0)
						{
							if (i == 0 || !RegisterChanged(this.reader[i - 1].Registers, e.Registers, register)) continue;
							string old = Register(this.reader[i - 1], register);
							string value = Register(e, register);
							found = true;
							change = $"{TraceSearch.Registers[register]} {old} → {value}";
						}
						else
						{
							found = false;
							foreach (var delta in e.Changes)
							{
								if (delta.Location != location || !delta.ValueChanged) continue;
								change = $"{location} {delta.Before.GetValueOrDefault().Value} → {delta.After.GetValueOrDefault().Value}";
								found = true;
								break;
							}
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
					if (register < 0)
					{
						this.tabs.SelectedIndex = location.Module ? 1 : 0;
						ActiveEditor.MakeAddressVisible(location.Address);
					}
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
			StopSearch();
			this.reader.Seek(index);
			Render();
		}

		private static string DescribeTransition(TraceEntry entry)
		{
			string change = entry.PCChanged ? "PC changed" :
				entry.Mode == ModuleBase.RunMode.Module && entry.ModulePCChanged ? "Module PC changed" : null;
			if (entry.Status is ModuleBase.RunStatus.Halted or ModuleBase.RunStatus.BreakpointReached)
				return entry.Status == ModuleBase.RunStatus.Halted ? "Halted" : "Breakpoint reached";
			if (change == null) return entry.Description;
			return entry.Kind is TraceEvent.Tick or TraceEvent.ModuleInstruction
				? change : $"{entry.Description} · {change}";
		}

		private void Render()
		{
			var e = this.reader.Current;
			this.tickBox.LongValue = e.Ticks;
			this.pcBox.LongValue = e.PC;
			var (first, last) = this.reader.TickRange(e.Ticks);
			int count = last - first + 1;
			string position = count > 1 ? $" ({this.reader.Position - first + 1}/{count})" : "";
			this.form.ShowTraceTick(e.Ticks, this.history.Truncated, position);
			RefreshDirections();
			this.form.modeCycleButton.Text = e.Mode.ToString();
			this.form.toolStripStatusLabel.Text = DescribeTransition(e);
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
