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
		private readonly HorizontalSplitContainer details = new()
		{
			Dock = DockStyle.Fill, Name = "traceDetails", Panel1Collapsed = true
		};
		private readonly ListView transfers = List("traceTransfers");
		private readonly ListView messages = List("traceMessages");
		private readonly List<(int Position, string Message)> diagnostics = [];
		private readonly ToolStripComboBox unitFilter = new() { Name = "traceUnit", DropDownStyle = ComboBoxStyle.DropDownList };

		private static ListView List(string name) => new()
		{
			Name = name, View = View.Details, Dock = DockStyle.Fill, FullRowSelect = true,
			MultiSelect = false, HideSelection = false, ShowItemToolTips = true
		};

		private void SetupDetails()
		{
			this.form.logListGroup.Visible = false;
			this.form.splitContainer.Panel2.Controls.Add(this.details);
			this.details.Panel1.Controls.Add(this.transfers);
			this.details.Panel2.Controls.Add(this.messages);
			this.transfers.Columns.Add("Unit", 80);
			this.transfers.Columns.Add("Action", 174);
			this.transfers.Columns.Add("Address", 70);
			this.transfers.Columns.Add("Word", 78);
			this.transfers.Columns.Add("Bytes", 154);
			this.transfers.Columns.Add("Text", 76);
			this.transfers.Columns.Add("Started at", 92);
			this.messages.Columns.Add("Entry", 78);
			this.messages.Columns.Add("Recorded messages", 680);
			for (int i = 0; i < this.reader.Count; i++)
				foreach (var message in this.reader[i].Messages)
					this.diagnostics.Add((i, $"{message.ModuleName} · {message.Severity} · {message.Title} {message.Message}"));
			this.transfers.ItemActivate += (_, _) =>
			{
				if (this.transfers.SelectedItems.Count == 0 || this.transfers.SelectedItems[0].Tag is not DeviceAction action) return;
				this.unitFilter.SelectedIndex = action.Unit + 1;
				if (action.Address is int address)
				{
					this.tabs.SelectedIndex = 0;
					SelectAddress(address);
				}
			};
			this.unitFilter.Items.Add("All units");
			foreach (var status in this.reader.Current.Devices)
				this.unitFilter.Items.Add($"{this.unitFilter.Items.Count - 1} {status.Name}");
			this.unitFilter.SelectedIndexChanged += (_, _) =>
				this.unit = this.unitFilter.SelectedIndex == 0 ? null : this.unitFilter.SelectedIndex - 1;
			this.unitFilter.SelectedIndex = 0;
			this.navigation.DropDownItems.Add(this.unitFilter);
			this.navigation.DropDownItems.Add("I/O details", null, (_, _) => ToggleDetails());
		}

		internal void ToggleDetails()
		{
			this.details.Panel1Collapsed = !this.details.Panel1Collapsed;
			if (!this.details.Panel1Collapsed)
			{
				int available = this.form.splitContainer.Height - this.form.splitContainer.Panel1MinSize - this.form.splitContainer.SplitterWidth;
				this.form.splitContainer.SplitterDistance -= Math.Max(0, Math.Min(190, available) - this.details.Height);
				this.details.SplitterDistance = Math.Max(30, this.details.Height * 2 / 3);
			}
		}

		internal void ShowUnit(int id)
		{
			if (this.details.Panel1Collapsed) ToggleDetails();
			this.unitFilter.SelectedIndex = id + 1;
			foreach (ListViewItem item in this.transfers.Items)
				if (item.Tag is DeviceAction action && action.Unit == id)
				{
					item.Selected = true;
					item.EnsureVisible();
					this.transfers.Focus();
					break;
				}
		}

		private void RenderDetails()
		{
			var e = this.reader.Current;
			int first = this.reader.Position;
			while (first > 0 && this.reader[first - 1].Advance == e.Advance) first--;
			var actions = new List<DeviceAction>();
			for (int i = first; i <= this.reader.Position; i++)
				actions.AddRange(this.reader[i].Actions);
			var units = e.Devices;
			for (int id = 0; id < units.Length; id++)
				this.form.devicesControl.ShowActivity(id, units[id], string.Join(" · ", actions.Where(a => a.Unit == id).Select(a => a.Description)));
			this.transfers.BeginUpdate();
			this.transfers.Items.Clear();
			var labels = new List<string>();
			foreach (var action in actions)
			{
				string name = $"{action.Unit} {units[action.Unit].Name}";
				string progress = action.Length > 0 ? $"{action.Position} of {action.Length}" : "";
				string label = action.Description switch
				{
					"Wrote to memory" => $"{name} → {action.Address}",
					"Read from memory" => $"{action.Address} → {name}",
					_ => $"{name} {action.Description}"
				};
				labels.Add(label);
				this.transfers.Items.Add(new ListViewItem([name, action.Description, action.Address?.ToString() ?? "",
					progress, action.Bytes ?? "", action.Characters ?? "", action.Origin?.ToString() ?? ""])
					{ Tag = action, ToolTipText = label });
			}
			string empty = first == 0 && this.history.Truncated ? "Earlier activity unavailable" :
				e.Kind == TraceEvent.Initial ? "No tick selected" :
				first > 0 && e.Kind != TraceEvent.Loader && this.reader[first - 1].Ticks == e.Ticks ? "Device clock unchanged" : "No I/O this tick";
			if (actions.Count == 0) this.transfers.Items.Add(new ListViewItem(["", empty]));
			this.transfers.EndUpdate();
			string caption = e.EndOfTick ? "Devices" : "Devices · So far this tick";
			if (actions.Count == 0) caption += " · " + empty;
			if (actions.Any(a => a.Failed)) caption += " · I/O failure";
			for (int i = 0; i < labels.Count; i++)
			{
				string label = labels[i];
				if (TextRenderer.MeasureText(caption + " · " + label, this.form.Font).Width > this.form.devicesGroup.Width - 92)
				{
					caption += $" · +{labels.Count - i} more";
					break;
				}
				caption += " · " + label;
			}
			this.form.devicesGroup.Text = caption;
			this.messages.BeginUpdate();
			this.messages.Items.Clear();
			for (int i = this.diagnostics.Count - 1; i >= 0; i--)
			{
				var (position, message) = this.diagnostics[i];
				if (position <= this.reader.Position)
					this.messages.Items.Add(new ListViewItem([this.reader[position].Sequence.ToString(), message]) { ToolTipText = message });
			}
			this.messages.EndUpdate();
		}
	}
}
