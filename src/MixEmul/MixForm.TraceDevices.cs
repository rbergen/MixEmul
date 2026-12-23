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
		private readonly ReportListView transfers = new()
		{
			Name = "traceTransfers", View = View.Details, BorderStyle = BorderStyle.FixedSingle,
			GridLines = true, FullRowSelect = true, MultiSelect = false, HideSelection = false,
			HeaderStyle = ColumnHeaderStyle.Nonclickable, ShowItemToolTips = true
		};
		private readonly ToolStripComboBox unitFilter = new() { Name = "traceUnit", DropDownStyle = ComboBoxStyle.DropDownList };

		private void SetupDetails()
		{
			this.form.logListGroup.Text = "I/O details";
			Cover(this.form.logListView, this.transfers);
			this.transfers.Columns.Add("Unit", 80);
			this.transfers.Columns.Add("Action", 162);
			this.transfers.Columns.Add("Address", 70);
			this.transfers.Columns.Add("Word", 78);
			this.transfers.Columns.Add("Bytes", 144);
			this.transfers.Columns.Add("Text", 76);
			this.transfers.Columns.Add("Started at", 74);
			this.transfers.StretchColumn(1);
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
		}

		internal void ShowUnit(int id)
		{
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

				this.transfers.Items.Add(new ListViewItem([name, action.Description, action.Address?.ToString() ?? "",
					progress, action.Bytes ?? "", action.Characters ?? "", action.Origin?.ToString() ?? ""])
					{ Tag = action, ToolTipText = label });
			}
			string empty = first == 0 && this.history.Truncated ? "Earlier activity unavailable" :
				e.Kind == TraceEvent.Initial ? "No tick selected" :
				first > 0 && e.Kind != TraceEvent.Loader && this.reader[first - 1].Ticks == e.Ticks ? "Device clock unchanged" : "No I/O this tick";
			if (actions.Count == 0) this.transfers.Items.Add(new ListViewItem(["", empty]));
			this.transfers.EndUpdate();
		}
	}
}
