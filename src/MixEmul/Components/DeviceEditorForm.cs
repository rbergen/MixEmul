using System;
using System.ComponentModel;
using System.Windows.Forms;
using MixGui.Settings;
using MixLib;
using MixLib.Device;
using MixLib.Device.Step;
using MixLib.Misc;

namespace MixGui.Components
{
	public partial class DeviceEditorForm : Form
	{
		private const int TapesTabIndex = 0;
		private const int DisksTabIndex = 1;
		private const int CardReaderTabIndex = 2;
		private const int CardWriterTabIndex = 3;
		private const int PrinterTabIndex = 4;
		private const int PaperTapeTabIndex = 5;

		private Devices devices;
		private int lastSelectedDisk;
		private int lastSelectedTape;

		public DeviceEditorForm(Devices devices = null) : this(devices, null) { }

		internal DeviceEditorForm(Devices devices, Action<LogLine> log)
		{
			InitializeComponent();

			this.diskEditor.Initialize(DiskDevice.SectorCount, DiskDevice.WordsPerSector, DiskDevice.OpenStream, DiskDevice.CalculateBytePosition, BinaryReadStep.ReadWords, BinaryWriteStep.WriteWords);
			this.tapeEditor.Initialize(TapeDevice.CalculateRecordCount, TapeDevice.WordsPerRecord, FileBasedDevice.OpenStream, TapeDevice.CalculateBytePosition, BinaryReadStep.ReadWords, BinaryWriteStep.WriteWords);
			this.cardReaderEditor.Initialize(CardReaderDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
			this.cardWriterEditor.Initialize(CardWriterDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
			this.printerEditor.Initialize(PrinterDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);
			this.paperTapeEditor.Initialize(PaperTapeDevice.BytesPerRecord, FileBasedDevice.OpenStream, TextReadStep.ReadBytes, TextWriteStep.WriteBytes);

			this.diskEditor.Monitor.Log = this.tapeEditor.Monitor.Log = log;
			this.cardReaderEditor.Monitor.Log = this.cardWriterEditor.Monitor.Log = log;
			this.printerEditor.Monitor.Log = this.paperTapeEditor.Monitor.Log = log;
			Devices = devices;
		}

		private void CloseButton_Click(object sender, EventArgs e)
			=> Hide();

		private void TapeDeleteButton_Click(object sender, EventArgs e)
			=> DeleteBinaryDeviceFile(this.tapeSelectorComboBox.SelectedItem.ToString(), this.tapeEditor);

		private void DiskDeleteButton_Click(object sender, EventArgs e)
			=> DeleteBinaryDeviceFile(this.diskSelectorComboBox.SelectedItem.ToString(), this.diskEditor);

		private void CardReaderDeleteButton_Click(object sender, EventArgs e)
			=> DeleteTextDeviceFile("card reader", this.cardReaderEditor);

		private void CardPunchDeleteButton_Click(object sender, EventArgs e)
			=> DeleteTextDeviceFile("card punch", this.cardWriterEditor);

		private void PrinterDeleteButton_Click(object sender, EventArgs e)
			=> DeleteTextDeviceFile("printer", this.printerEditor);

		private void PaperTapeDeleteButton_Click(object sender, EventArgs e)
			=> DeleteTextDeviceFile("paper tape", this.paperTapeEditor);

		private void DiskSelectorComboBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (this.lastSelectedDisk == this.diskSelectorComboBox.SelectedIndex)
				return;

			if (UpdateDiskControls())
				this.lastSelectedDisk = this.diskSelectorComboBox.SelectedIndex;

			else
				this.diskSelectorComboBox.SelectedIndex = this.lastSelectedDisk;
		}

		private void TapeSelectorComboBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (this.lastSelectedTape == this.tapeSelectorComboBox.SelectedIndex)
				return;

			if (UpdateTapeControls())
				this.lastSelectedTape = this.tapeSelectorComboBox.SelectedIndex;

			else
				this.tapeSelectorComboBox.SelectedIndex = this.lastSelectedTape;
		}

		internal void ObserveChanges(Action changed)
		{
			foreach (var monitor in new[] { this.diskEditor.Monitor, this.tapeEditor.Monitor,
				this.cardReaderEditor.Monitor, this.cardWriterEditor.Monitor, this.printerEditor.Monitor, this.paperTapeEditor.Monitor })
				monitor.ContentsChanged += changed;
		}

		public new void Hide()
		{
			if (SavePendingChanges())
				base.Hide();
		}

		public void ShowDevice(MixDevice device)
		{
			switch (device)
			{
				case DiskDevice:
					this.deviceTypeTabs.SelectedIndex = DisksTabIndex;
					this.diskSelectorComboBox.SelectedItem = device;
					break;

				case TapeDevice:
					this.deviceTypeTabs.SelectedIndex = TapesTabIndex;
					this.tapeSelectorComboBox.SelectedItem = device;
					break;

				case CardReaderDevice:
					this.deviceTypeTabs.SelectedIndex = CardReaderTabIndex;
					break;

				case CardWriterDevice:
					this.deviceTypeTabs.SelectedIndex = CardWriterTabIndex;
					break;

				case PrinterDevice:
					this.deviceTypeTabs.SelectedIndex = PrinterTabIndex;
					break;

				case PaperTapeDevice:
					this.deviceTypeTabs.SelectedIndex = PaperTapeTabIndex;
					break;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public Devices Devices
		{
			get => this.devices;
			set
			{
				if (value == null)
					return;

				if (this.devices != null)
					throw new InvalidOperationException("value may only be set once");

				this.devices = value;
				FileBasedDevice fileDevice;

				foreach (MixDevice device in this.devices)
				{
					switch (device)
					{
						case DiskDevice:
							this.diskSelectorComboBox.Items.Add(device);
							break;

						case TapeDevice:
							this.tapeSelectorComboBox.Items.Add(device);
							break;

						case CardReaderDevice:
							fileDevice = (FileBasedDevice)device;
							this.cardReaderEditor.SetDevice(fileDevice);
							this.cardReaderPathBox.Text = fileDevice.FilePath;
							break;

						case CardWriterDevice:
							fileDevice = (FileBasedDevice)device;
							this.cardWriterEditor.SetDevice(fileDevice);
							this.cardWriterPathBox.Text = fileDevice.FilePath;
							break;

						case PrinterDevice:
							fileDevice = (FileBasedDevice)device;
							this.printerEditor.SetDevice(fileDevice);
							this.printerPathBox.Text = fileDevice.FilePath;
							break;

						case PaperTapeDevice:
							fileDevice = (FileBasedDevice)device;
							this.paperTapeEditor.SetDevice(fileDevice);
							this.paperTapePathBox.Text = fileDevice.FilePath;
							break;
					}
				}

				this.lastSelectedDisk = 0;

				if (this.diskSelectorComboBox.Items.Count > 0)
					this.diskSelectorComboBox.SelectedIndex = 0;

				UpdateDiskControls();

				this.lastSelectedTape = 0;

				if (this.tapeSelectorComboBox.Items.Count > 0)
					this.tapeSelectorComboBox.SelectedIndex = 0;

				UpdateTapeControls();
			}
		}

		public void UpdateSettings()
		{
			this.tapeEditor.UpdateSettings();
			this.diskEditor.UpdateSettings();
			this.cardReaderEditor.UpdateSettings();
			this.cardWriterEditor.UpdateSettings();
			this.printerEditor.UpdateSettings();
			this.paperTapeEditor.UpdateSettings();

			UpdateTapeControls();
			UpdateDiskControls();
			this.cardReaderPathBox.Text = this.cardReaderEditor.Device.FilePath;
			this.cardWriterPathBox.Text = this.cardWriterEditor.Device.FilePath;
			this.printerPathBox.Text = this.printerEditor.Device.FilePath;
			this.paperTapePathBox.Text = this.paperTapeEditor.Device.FilePath;
		}

		private bool UpdateDiskControls()
		{
			var selected = (DiskDevice)this.diskSelectorComboBox.SelectedItem;
			if (!this.diskEditor.SetDevice(selected))
				return false;

			this.diskPathBox.Text = selected.FilePath;
			return true;
		}

		public void UpdateLayout()
		{
			this.tapeEditor.UpdateLayout();
			this.diskEditor.UpdateLayout();
			this.cardReaderEditor.UpdateLayout();
			this.cardWriterEditor.UpdateLayout();
			this.printerEditor.UpdateLayout();
			this.paperTapeEditor.UpdateLayout();
		}

		private bool UpdateTapeControls()
		{
			var selected = (TapeDevice)this.tapeSelectorComboBox.SelectedItem;
			if (!this.tapeEditor.SetDevice(selected))
				return false;

			this.tapePathBox.Text = selected.FilePath;
			return true;
		}

		private void DeviceEditorForm_ResizeBegin(object sender, EventArgs e)
		{
			this.diskEditor.ResizeInProgress = true;
			this.tapeEditor.ResizeInProgress = true;
			this.cardReaderEditor.ResizeInProgress = true;
			this.cardWriterEditor.ResizeInProgress = true;
			this.printerEditor.ResizeInProgress = true;
			this.paperTapeEditor.ResizeInProgress = true;
		}

		private void DeviceEditorForm_ResizeEnd(object sender, EventArgs e)
		{
			this.diskEditor.ResizeInProgress = false;
			this.tapeEditor.ResizeInProgress = false;
			this.cardReaderEditor.ResizeInProgress = false;
			this.cardWriterEditor.ResizeInProgress = false;
			this.printerEditor.ResizeInProgress = false;
			this.paperTapeEditor.ResizeInProgress = false;
		}

		private void DeviceEditorForm_FormClosing(object sender, FormClosingEventArgs e)
		{
			e.Cancel = true;

			Hide();
		}

		private void DeviceTypeTabs_Deselecting(object sender, TabControlCancelEventArgs e)
		{
			if (!SavePendingChanges())
				e.Cancel = true;
		}

		internal bool SavePendingChanges(Configuration pending = null)
		{
			// Preferences must flush edits to the old file before redirecting a device.
			bool Save(FileBasedDevice device, Func<bool> save)
				=> device == null || (pending != null && !RuntimeSettings.DevicePathChanged(pending, device)) || save();

			return Save(this.tapeEditor.Device, this.tapeEditor.SaveCurrentSector)
				&& Save(this.diskEditor.Device, this.diskEditor.SaveCurrentSector)
				&& Save(this.cardReaderEditor.Device, this.cardReaderEditor.Save)
				&& Save(this.cardWriterEditor.Device, this.cardWriterEditor.Save)
				&& Save(this.printerEditor.Device, this.printerEditor.Save)
				&& Save(this.paperTapeEditor.Device, this.paperTapeEditor.Save);
		}

		private void DeleteBinaryDeviceFile(string deviceName, BinaryFileDeviceEditor editor)
		{
			if (MessageBox.Show(this, "Are you sure you want to delete the file for device " + deviceName + "?", "Confirm delete", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
				editor.DeleteDeviceFile();
		}

		private void DeleteTextDeviceFile(string deviceName, TextFileDeviceEditor editor)
		{
			if (MessageBox.Show(this, "Are you sure you want to delete the device file for the " + deviceName + "?", "Confirm delete", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
				editor.DeleteDeviceFile();
		}

		private void CardReaderLoadButton_Click(object sender, EventArgs e)
		{
			if (this.cardReaderLoadFileDialog.ShowDialog(this) != DialogResult.OK)
				return;

			try
			{
				this.cardReaderEditor.LoadDeviceFile(this.cardReaderLoadFileDialog.FileName);
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "Unable to load device file: " + ex.Message, "Error loading file", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
		}
	}
}
