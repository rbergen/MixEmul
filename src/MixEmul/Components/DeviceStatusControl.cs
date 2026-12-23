using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using MixGui.Settings;
using MixLib.Device;

namespace MixGui.Components
{
	public class DeviceStatusControl : UserControl
	{
		private readonly ContextMenuStrip contextMenuStrip;
		private readonly ToolStripSeparator contextSeparator;
		private MixDevice device;
		private readonly Label indexLabel;
		private readonly ToolStripMenuItem inputMenuItem;
		private readonly ToolStripMenuItem outputMenuItem;
		private readonly ToolStripMenuItem resetMenuItem;
		private readonly Label statusLabel;

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public ToolTip ToolTip { get; set; }

		public DeviceStatusControl() : this(null) { }

		public DeviceStatusControl(MixDevice device)
		{
			this.device = device;

			this.indexLabel = new Label();
			this.statusLabel = new Label();
			this.contextMenuStrip = new ContextMenuStrip();
			this.inputMenuItem = new ToolStripMenuItem();
			this.outputMenuItem = new ToolStripMenuItem();
			this.contextSeparator = new ToolStripSeparator();
			this.resetMenuItem = new ToolStripMenuItem();

			SuspendLayout();

			this.indexLabel.Location = new Point(0, 0);
			this.indexLabel.Name = "mIndexLabel";
			this.indexLabel.Size = new Size(20, 16);
			this.indexLabel.TabIndex = 0;
			this.indexLabel.Text = "00:";
			this.indexLabel.TextAlign = ContentAlignment.MiddleRight;
			this.indexLabel.DoubleClick += Control_DoubleClick;

			this.statusLabel.BorderStyle = BorderStyle.FixedSingle;
			this.statusLabel.Location = new Point(20, 0);
			this.statusLabel.Name = "mStatusLabel";
			this.statusLabel.Size = new Size(32, 16);
			this.statusLabel.TabIndex = 1;
			this.statusLabel.Text = string.Empty;
			this.statusLabel.TextAlign = ContentAlignment.MiddleCenter;
			this.statusLabel.DoubleClick += Control_DoubleClick;

			this.inputMenuItem.Text = "Input device";

			this.outputMenuItem.Text = "Output device";

			this.resetMenuItem.Text = "Reset";
			this.resetMenuItem.Click += ResetMenuItem_Click;

			this.contextMenuStrip.Items.AddRange([this.inputMenuItem, this.outputMenuItem, this.contextSeparator, this.resetMenuItem]);
			ContextMenuStrip = this.contextMenuStrip;

			Controls.Add(this.indexLabel);
			Controls.Add(this.statusLabel);
			Name = "DeviceStatusControl";
			Size = new Size(this.indexLabel.Width + this.statusLabel.Width, 16);
			ResumeLayout(false);

			UpdateLayout();
		}

		internal void ShowActivity(MixLib.Tracing.DeviceIndicator indicator, string activity)
		{
			ContextMenuStrip = null;
			this.statusLabel.Text = indicator.Name;
			this.statusLabel.BackColor = GuiSettings.GetColor(indicator.Busy ? GuiSettings.DeviceBusy : GuiSettings.DeviceIdle);
			this.statusLabel.BorderStyle = activity.Length == 0 ? BorderStyle.FixedSingle : BorderStyle.Fixed3D;
			this.indexLabel.BackColor = activity.Length == 0 ? Color.Transparent : SystemColors.Highlight;
			this.indexLabel.ForeColor = activity.Length == 0 ? SystemColors.ControlText : SystemColors.HighlightText;
			string description = $"{indicator.Name} — {(indicator.Busy ? "Busy" : "Idle")} · {indicator.Status} {activity}";
			AccessibleName = description;
			ToolTip?.SetToolTip(this.statusLabel, description);
			ToolTip?.SetToolTip(this.indexLabel, description);
		}

		internal void RestoreLive()
		{
			ContextMenuStrip = this.contextMenuStrip;
			this.statusLabel.BorderStyle = BorderStyle.FixedSingle;
			this.indexLabel.BackColor = Color.Transparent;
			this.indexLabel.ForeColor = SystemColors.ControlText;
			ToolTip?.SetToolTip(this.indexLabel, null);
			AccessibleName = null;
			Update();
		}

		protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
		{
			if (ContextMenuStrip == null && keyData is Keys.Enter or Keys.Space)
			{
				OnDoubleClick(EventArgs.Empty);
				return true;
			}
			return base.ProcessCmdKey(ref msg, keyData);
		}

		private void Control_DoubleClick(object sender, EventArgs e)
			=> OnDoubleClick(e);

		private void ResetMenuItem_Click(object sender, EventArgs e)
		{
			if (this.device != null)
			{
				this.device.Reset();
				Update();
			}
		}

		public new void Update()
		{
			if (Device == null)
			{
				SuspendLayout();

				this.indexLabel.Text = string.Empty;
				this.statusLabel.BackColor = Color.Gray;
				this.statusLabel.Text = string.Empty;
				ToolTip?.SetToolTip(this.statusLabel, "No device connected");

				this.inputMenuItem.Checked = false;
				this.outputMenuItem.Checked = false;

				ResumeLayout();
			}
			else
			{
				SuspendLayout();

				this.indexLabel.Text = Device.Id + ":";
				this.statusLabel.BackColor = GuiSettings.GetColor(Device.Busy ? GuiSettings.DeviceBusy : GuiSettings.DeviceIdle);
				this.statusLabel.Text = Device.ShortName;
				ToolTip?.SetToolTip(this.statusLabel, Device.StatusDescription);
				this.inputMenuItem.Checked = Device.SupportsInput;
				this.outputMenuItem.Checked = Device.SupportsOutput;

				ResumeLayout();
			}
		}

		public void UpdateLayout()
		{
			this.statusLabel.Font = GuiSettings.GetFont(GuiSettings.FixedWidth);
			Update();
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public MixDevice Device
		{
			get => this.device;
			set
			{
				if (this.device == null)
				{
					this.device = value;
					Update();
				}
			}
		}
	}
}
