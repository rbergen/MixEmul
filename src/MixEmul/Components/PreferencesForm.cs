using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using MixGui.Events;
using MixGui.Settings;
using MixGui.Utils;
using MixLib;
using MixLib.Device;
using MixLib.Device.Settings;
using MixLib.Modules.Settings;
using MixLib.Type;

namespace MixGui.Components
{
	public partial class PreferencesForm : Form
	{
		private ColorDialog colorDialog;
		private readonly Configuration configuration;
		private readonly string defaultDirectory;
		private string deviceFilesDirectory;
		private FolderBrowserDialog deviceFilesFolderBrowserDialog;
		private readonly Devices devices;
		private SaveFileDialog selectDeviceFileDialog;
		private MixByteCollectionCharTextBox[] loaderCardTextBoxes;
		private int deviceReloadInterval;
		private int? floatingPointMemoryWordCount;

		public PreferencesForm(Configuration configuration, Devices devices, string defaultDirectory)
		{
			InitializeComponent();
			this.showColorLabel.Font = GuiSettings.GetFont(GuiSettings.FixedWidth);

			FillDeviceReloadIntervalSelectionBox();

			this.configuration = configuration;
			this.devices = devices;
			this.defaultDirectory = defaultDirectory;
			this.deviceReloadInterval = DeviceSettings.UnsetDeviceReloadInterval;

			InitializeLoaderCardTextBoxes();
		}

		private string GetCurrentDeviceFilesDirectory()
			=> this.deviceFilesDirectory ?? DeviceSettings.DefaultDeviceFilesDirectory;

		public void UpdateLayout()
			=> this.tickCountBox.UpdateLayout();

		private void ColorSelectionBox_SelectionChangeCommited(object sender, EventArgs e)
			=> UpdateColorControls((ColorComboBoxItem)this.colorSelectionBox.SelectedItem);

		private void DeviceFileSelectionBox_SelectionChangeCommitted(object sender, EventArgs e)
			=> UpdateDeviceFileControls((DeviceFileComboBoxItem)this.deviceFileSelectionBox.SelectedItem);

		private void TickCountSelectionBox_SelectionChangeCommitted(object sender, EventArgs e)
			=> UpdateTickCountControls((TickCountComboBoxItem)this.tickCountSelectionBox.SelectedItem);

		private void TickCountSetButton_Click(object sender, EventArgs e)
			=> SetTickCountValue();

		private void LoaderCardsDefaultButton_Click(object sender, EventArgs e)
			=> LoadDefaultLoaderCards();

		private void InitializeLoaderCardTextBoxes()
		{
			this.loaderCardTextBoxes = [this.loaderCard1TextBox, this.loaderCard2TextBox, this.loaderCard3TextBox];

			for (int index = 0; index < this.loaderCardTextBoxes.Length; index++)
			{
				MixByteCollectionCharTextBox loaderCardTextBox = this.loaderCardTextBoxes[index];
				loaderCardTextBox.MixByteCollectionValue = new MixByteCollection(CardReaderDevice.BytesPerRecord);
				loaderCardTextBox.NavigationKeyDown += This_KeyDown;
				loaderCardTextBox.ValueChanged += LoaderCardTextBox_ValueChanged;
			}
		}

		private void LoaderCardTextBox_ValueChanged(IMixByteCollectionEditor sender, MixByteCollectionEditorValueChangedEventArgs args)
			=> this.loaderCardsDefaultButton.Enabled = true;

		private void This_KeyDown(object sender, KeyEventArgs e)
		{
			if (sender is not MixByteCollectionCharTextBox || e.Modifiers != Keys.None)
				return;

			var senderTextBox = (MixByteCollectionCharTextBox)sender;
			MixByteCollectionCharTextBox targetTextBox;
			int index;

			int? caretPos = e is IndexKeyEventArgs args ? args.Index : null;

			switch (e.KeyCode)
			{
				case Keys.Up:
					index = Array.IndexOf(this.loaderCardTextBoxes, senderTextBox);

					if (index <= 0)
						break;

					targetTextBox = this.loaderCardTextBoxes[index - 1];
					targetTextBox.Focus();

					if (caretPos.HasValue)
						targetTextBox.Select(caretPos.Value, 0);

					break;

				case Keys.Down:
					index = Array.IndexOf(this.loaderCardTextBoxes, senderTextBox);

					if (index >= this.loaderCardTextBoxes.Length - 1)
						break;

					targetTextBox = this.loaderCardTextBoxes[index + 1];
					targetTextBox.Focus();

					if (caretPos.HasValue)
						targetTextBox.Select(caretPos.Value, 0);

					break;
			}
		}

		private void FillDeviceReloadIntervalSelectionBox()
		{
			this.deviceReloadIntervalComboBox.Items.Add(new DeviceReloadIntervalComboBoxItem(250));
			this.deviceReloadIntervalComboBox.Items.Add(new DeviceReloadIntervalComboBoxItem(500));
			this.deviceReloadIntervalComboBox.Items.Add(new DeviceReloadIntervalComboBoxItem(750));
			this.deviceReloadIntervalComboBox.Items.Add(new DeviceReloadIntervalComboBoxItem(1000));
			this.deviceReloadIntervalComboBox.Items.Add(new DeviceReloadIntervalComboBoxItem(1500));
			this.deviceReloadIntervalComboBox.Items.Add(new DeviceReloadIntervalComboBoxItem(2000));
		}

		private void FillColorSelectionBox()
		{
			this.colorSelectionBox.Items.Clear();
			string[] knownColorNames = GuiSettings.KnownColorNames;

			var list = new List<ColorComboBoxItem>();
			foreach (string colorName in knownColorNames)
			{
				var comboBoxItem = new ColorComboBoxItem(colorName);

				if (this.configuration.Colors.TryGetValue(colorName, out var color))
					comboBoxItem.Color = color;

				list.Add(comboBoxItem);
			}

			this.colorSelectionBox.Items.AddRange([.. list]);

			if (this.colorSelectionBox.Items.Count > 0)
				this.colorSelectionBox.SelectedIndex = 0;

			UpdateColorControls((ColorComboBoxItem)this.colorSelectionBox.SelectedItem);
		}

		private void FillDeviceFileSelectionBox()
		{
			this.deviceFileSelectionBox.Items.Clear();
			var list = new List<DeviceFileComboBoxItem>();
			foreach (MixDevice device in this.devices)
			{
				if (device is not FileBasedDevice)
					continue;

				var item = new DeviceFileComboBoxItem((FileBasedDevice)device);

				if (this.configuration.DeviceFilePaths.TryGetValue(device.Id, out var path))
					item.FilePath = path;

				list.Add(item);
			}

			this.deviceFileSelectionBox.Items.AddRange([.. list]);

			if (this.deviceFileSelectionBox.Items.Count > 0)
				this.deviceFileSelectionBox.SelectedIndex = 0;

			UpdateDeviceFileControls((DeviceFileComboBoxItem)this.deviceFileSelectionBox.SelectedItem);
		}

		private void FillTickCountSelectionBox()
		{
			this.tickCountSelectionBox.Items.Clear();

			string[] knownTickCountNames = DeviceSettings.KnownTickCountNames;

			var list = new List<TickCountComboBoxItem>();
			foreach (string tickCountName in knownTickCountNames)
			{
				var item = new TickCountComboBoxItem(tickCountName);

				if (this.configuration.TickCounts.TryGetValue(tickCountName, out var tickCount))
					item.TickCount = tickCount;

				list.Add(item);
			}

			this.tickCountSelectionBox.Items.AddRange([.. list]);

			if (this.tickCountSelectionBox.Items.Count > 0)
				this.tickCountSelectionBox.SelectedIndex = 0;

			UpdateTickCountControls((TickCountComboBoxItem)this.tickCountSelectionBox.SelectedItem);
		}

		public Control GetFocusedControl()
		{
			ContainerControl container = this;
			Control control = null;

			while (container != null)
			{
				control = container.ActiveControl;
				container = control as ContainerControl;
			}

			return control;
		}

		private Color GetMatchingColor(string name, bool wantBackground)
		{
			string matchingColorName;
			if (wantBackground)
			{
				if (name.EndsWith("Text", StringComparison.Ordinal))
					matchingColorName = name[..^4];

				else
					matchingColorName = name;

				if (!GuiSettings.IsKnownColor(matchingColorName))
					matchingColorName += "Background";
			}
			else if (name.EndsWith("Background", StringComparison.Ordinal))
				matchingColorName = name[..^10] + "Text";

			else
				matchingColorName = name + "Text";

			if (!GuiSettings.IsKnownColor(matchingColorName))
				matchingColorName = wantBackground ? "EditorBackground" : "RenderedText";

			foreach (ColorComboBoxItem item in this.colorSelectionBox.Items)
			{
				if (item.Name == matchingColorName)
					return item.Color;
			}

			return GuiSettings.GetDefaultColor(name);
		}

		private void ColorDefaultButton_Click(object sender, EventArgs e)
		{
			var selectedItem = (ColorComboBoxItem)this.colorSelectionBox.SelectedItem;

			selectedItem.ResetDefault();
			UpdateColorControls(selectedItem);
			this.colorSelectionBox.Focus();
		}

		private void ColorSetButton_Click(object sender, EventArgs e)
		{
			this.colorDialog ??= new ColorDialog
			{
				AnyColor = true,
				SolidColorOnly = true,
				AllowFullOpen = true
			};

			var selectedItem = (ColorComboBoxItem)this.colorSelectionBox.SelectedItem;
			this.colorDialog.CustomColors = [selectedItem.Color.B << 16 | selectedItem.Color.G << 8 | selectedItem.Color.R];
			this.colorDialog.Color = selectedItem.Color;

			if (this.colorDialog.ShowDialog(this) == DialogResult.OK)
			{
				selectedItem.Color = this.colorDialog.Color;
				UpdateColorControls(selectedItem);
			}
		}

		private void DefaultsButton_Click(object sender, EventArgs e)
		{
			foreach (ColorComboBoxItem colorItem in this.colorSelectionBox.Items)
				colorItem.ResetDefault();

			this.colorProfilingCountsCheckBox.Checked = true;

			foreach (DeviceFileComboBoxItem deviceFileItem in this.deviceFileSelectionBox.Items)
				deviceFileItem.ResetDefault();

			foreach (TickCountComboBoxItem tickCountItem in this.tickCountSelectionBox.Items)
				tickCountItem.ResetDefault();

			this.deviceFilesDirectory = null;
			this.deviceReloadInterval = DeviceSettings.UnsetDeviceReloadInterval;

			UpdateColorControls((ColorComboBoxItem)this.colorSelectionBox.SelectedItem);
			UpdateDeviceDirectoryControls();
			UpdateDeviceFileControls((DeviceFileComboBoxItem)this.deviceFileSelectionBox.SelectedItem);
			UpdateTickCountControls((TickCountComboBoxItem)this.tickCountSelectionBox.SelectedItem);
			UpdateDeviceReloadIntervalControls();
			this.floatingPointMemoryWordCount = null;
			UpdateFloatingPointControls();

			LoadDefaultLoaderCards();
		}

		private void UpdateFloatingPointControls()
		{
			this.floatingPointMemoryWordCountBox.LongValue = this.floatingPointMemoryWordCount ?? ModuleSettings.FloatingPointMemoryWordCountDefault;
			this.floatingPointMemoryWordCountDefaultButton.Enabled = this.floatingPointMemoryWordCount != null;
		}

		private void DeviceDirectoryDefaultButton_Click(object sender, EventArgs e)
		{
			this.deviceFilesDirectory = null;
			UpdateDeviceDirectoryControls();
			UpdateDeviceFileControls((DeviceFileComboBoxItem)this.deviceFileSelectionBox.SelectedItem);
			this.deviceDirectoryBox.Focus();
		}

		private void DeviceDirectorySetButton_Click(object sender, EventArgs e)
		{
			this.deviceFilesFolderBrowserDialog ??= new FolderBrowserDialog
			{
				Description = "Please select the default directory for device files."
			};

			this.deviceFilesFolderBrowserDialog.SelectedPath = GetCurrentDeviceFilesDirectory();

			if (this.deviceFilesFolderBrowserDialog.ShowDialog(this) == DialogResult.OK)
			{
				this.deviceFilesDirectory = this.deviceFilesFolderBrowserDialog.SelectedPath;
				UpdateDeviceDirectoryControls();
				UpdateDeviceFileControls((DeviceFileComboBoxItem)this.deviceFileSelectionBox.SelectedItem);
			}
		}

		private void DeviceFileDefaultButton_Click(object sender, EventArgs e)
		{
			var selectedItem = (DeviceFileComboBoxItem)this.deviceFileSelectionBox.SelectedItem;
			selectedItem.ResetDefault();
			UpdateDeviceFileControls(selectedItem);
			this.deviceFileSelectionBox.Focus();
		}

		private void DeviceFileSetButton_Click(object sender, EventArgs e)
		{
			this.selectDeviceFileDialog ??= new SaveFileDialog
			{
				CreatePrompt = true,
				DefaultExt = "mixdev",
				Filter = "MIX device files|*.mixdev|All files|*.*",
				OverwritePrompt = false
			};

			var selectedItem = (DeviceFileComboBoxItem)this.deviceFileSelectionBox.SelectedItem;
			this.selectDeviceFileDialog.FileName = Path.Combine(GetCurrentDeviceFilesDirectory(), selectedItem.FilePath);

			if (this.selectDeviceFileDialog.ShowDialog(this) == DialogResult.OK)
			{
				selectedItem.FilePath = this.selectDeviceFileDialog.FileName;
				UpdateDeviceFileControls(selectedItem);
			}
		}

		private void OkButton_Click(object sender, EventArgs e)
		{
			this.configuration.Colors.Clear();
			foreach (ColorComboBoxItem colorItem in this.colorSelectionBox.Items)
			{
				if (!colorItem.IsDefault)
					this.configuration.Colors.Add(colorItem.Name, colorItem.Color);
			}

			this.configuration.ColorProfilingCounts = this.colorProfilingCountsCheckBox.Checked;

			this.configuration.DeviceFilePaths.Clear();
			foreach (DeviceFileComboBoxItem deviceFileItem in this.deviceFileSelectionBox.Items)
			{
				if (!deviceFileItem.IsDefault)
					this.configuration.DeviceFilePaths.Add(deviceFileItem.Id, deviceFileItem.FilePath);
			}

			this.configuration.TickCounts.Clear();
			foreach (TickCountComboBoxItem tickCountItem in this.tickCountSelectionBox.Items)
			{
				if (!tickCountItem.IsDefault)
					this.configuration.TickCounts.Add(tickCountItem.Name, tickCountItem.TickCount);
			}

			this.configuration.DeviceFilesDirectory = this.deviceFilesDirectory;
			this.configuration.DeviceReloadInterval = this.deviceReloadInterval;

			this.configuration.FloatingPointMemoryWordCount = this.floatingPointMemoryWordCount;

			this.configuration.LoaderCards = this.loaderCardsDefaultButton.Enabled ? [.. this.loaderCardTextBoxes.Select(box => box.MixByteCollectionValue.ToString(true))] : null;

			try
			{
				this.configuration.Save(this.defaultDirectory);
			}
			catch (Exception exception)
			{
				MessageBox.Show(this, "Unable to save preferences: " + exception.Message, "Error saving preferences", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}

			DialogResult = DialogResult.OK;
		}

		private void TickCountBox_ValueChanged(LongValueTextBox source, LongValueTextBox.ValueChangedEventArgs args)
			=> SetTickCountValue();

		private void TickCountDefaultButton_Click(object sender, EventArgs e)
		{
			var selectedItem = (TickCountComboBoxItem)this.tickCountSelectionBox.SelectedItem;
			selectedItem.ResetDefault();
			UpdateTickCountControls(selectedItem);
			this.tickCountSelectionBox.Focus();
		}

		private void SetTickCountValue()
		{
			var selectedItem = (TickCountComboBoxItem)this.tickCountSelectionBox.SelectedItem;
			selectedItem.TickCount = (int)this.tickCountBox.LongValue;
			UpdateTickCountControls(selectedItem);
		}

		private void This_KeyPress(object sender, KeyPressEventArgs e)
		{
			if (e.KeyChar == (char)Keys.Escape && GetFocusedControl() is not IEscapeConsumer)
			{
				DialogResult = DialogResult.Cancel;
				Hide();
			}
		}

		private void This_VisibleChanged(object sender, EventArgs e)
		{
			if (!Visible)
				return;

			FillColorSelectionBox();
			this.colorProfilingCountsCheckBox.Checked = this.configuration.ColorProfilingCounts;
			this.deviceFilesDirectory = this.configuration.DeviceFilesDirectory;
			UpdateDeviceDirectoryControls();
			FillDeviceFileSelectionBox();
			FillTickCountSelectionBox();
			this.deviceReloadInterval = this.configuration.DeviceReloadInterval;
			UpdateDeviceReloadIntervalControls();
			this.floatingPointMemoryWordCount = this.configuration.FloatingPointMemoryWordCount;
			UpdateFloatingPointControls();
			LoadLoaderCards();
		}

		private void LoadLoaderCards()
		{
			string[] loaderCards = this.configuration.LoaderCards ?? CardDeckExporter.DefaultLoaderCards;

			for (int index = 0; index < this.loaderCardTextBoxes.Length; index++)
			{
				MixByteCollectionCharTextBox loaderCardTextBox = this.loaderCardTextBoxes[index];
				loaderCardTextBox.MixByteCollectionValue = new MixByteCollection(CardReaderDevice.BytesPerRecord);
				loaderCardTextBox.MixByteCollectionValue.Load(index < loaderCards.Length ? loaderCards[index] : string.Empty);
				loaderCardTextBox.Update();
			}

			this.loaderCardsDefaultButton.Enabled = this.configuration.LoaderCards != null;
		}

		private void UpdateColorControls(ColorComboBoxItem item)
		{
			if (item == null)
			{
				this.showColorLabel.ForeColor = Color.Black;
				this.showColorLabel.BackColor = Color.White;

				this.colorSetButton.Enabled = false;
				this.colorDefaultButton.Enabled = false;
			}
			else
			{
				if (item.IsBackground)
				{
					this.showColorLabel.ForeColor = GetMatchingColor(item.Name, false);
					this.showColorLabel.BackColor = item.Color;
				}
				else
				{
					this.showColorLabel.ForeColor = item.Color;
					this.showColorLabel.BackColor = GetMatchingColor(item.Name, true);
				}

				this.colorSetButton.Enabled = true;
				this.colorDefaultButton.Enabled = !item.IsDefault;
			}
		}

		private void UpdateDeviceReloadIntervalControls()
		{
			if (this.deviceReloadInterval == DeviceSettings.UnsetDeviceReloadInterval)
			{
				SelectDeviceReloadInterval(DeviceSettings.DefaultDeviceReloadInterval);
				this.deviceReloadIntervalDefaultButton.Enabled = false;
			}
			else
			{
				SelectDeviceReloadInterval(this.deviceReloadInterval);
				this.deviceReloadIntervalDefaultButton.Enabled = true;
			}
		}

		private void SelectDeviceReloadInterval(int interval)
		{
			foreach (DeviceReloadIntervalComboBoxItem item in this.deviceReloadIntervalComboBox.Items)
			{
				if (item.MilliSeconds >= interval)
				{
					this.deviceReloadIntervalComboBox.SelectedItem = item;
					return;
				}
			}
		}

		private void UpdateDeviceDirectoryControls()
		{
			if (this.deviceFilesDirectory == null)
			{
				this.deviceDirectoryBox.Text = DeviceSettings.DefaultDeviceFilesDirectory;
				this.deviceDirectoryDefaultButton.Enabled = false;
			}
			else
			{
				this.deviceDirectoryBox.Text = this.deviceFilesDirectory;
				this.deviceDirectoryDefaultButton.Enabled = true;
			}
		}

		private void UpdateDeviceFileControls(DeviceFileComboBoxItem item)
		{
			if (item == null)
			{
				this.deviceFileBox.Text = string.Empty;
				this.deviceFileSetButton.Enabled = false;
				this.deviceFileDefaultButton.Enabled = false;
			}
			else
			{
				this.deviceFileBox.Text = Path.Combine(GetCurrentDeviceFilesDirectory(), item.FilePath);
				this.deviceFileSetButton.Enabled = true;
				this.deviceFileDefaultButton.Enabled = !item.IsDefault;
			}
		}

		private void UpdateTickCountControls(TickCountComboBoxItem item)
		{
			if (item == null)
			{
				this.tickCountBox.LongValue = 1L;
				this.tickCountSetButton.Enabled = false;
				this.tickCountDefaultButton.Enabled = false;
			}
			else
			{
				this.tickCountBox.LongValue = item.TickCount;
				this.tickCountSetButton.Enabled = true;
				this.tickCountDefaultButton.Enabled = !item.IsDefault;
			}
		}

		private void DeviceReloadIntervalDefaultButton_Click(object sender, EventArgs e)
		{
			this.deviceReloadInterval = DeviceSettings.UnsetDeviceReloadInterval;
			UpdateDeviceReloadIntervalControls();
		}

		private void DeviceReloadIntervalComboBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			this.deviceReloadInterval = ((DeviceReloadIntervalComboBoxItem)this.deviceReloadIntervalComboBox.SelectedItem).MilliSeconds;
			this.deviceReloadIntervalDefaultButton.Enabled = true;
		}

		private void LoadDefaultLoaderCards()
		{
			string[] defaultLoaderCards = CardDeckExporter.DefaultLoaderCards;

			for (int index = 0; index < this.loaderCardTextBoxes.Length; index++)
			{
				this.loaderCardTextBoxes[index].MixByteCollectionValue.Load(index < defaultLoaderCards.Length ? defaultLoaderCards[index] : string.Empty);
				this.loaderCardTextBoxes[index].Update();
			}

			this.loaderCardsDefaultButton.Enabled = false;
		}

		private void FloatingPointMemoryWordCountDefaultButton_Click(object sender, EventArgs e)
		{
			this.floatingPointMemoryWordCount = null;
			UpdateFloatingPointControls();
		}

		private void FloatingPointMemoryWordCountBox_ValueChanged(LongValueTextBox source, LongValueTextBox.ValueChangedEventArgs args)
		{
			this.floatingPointMemoryWordCount = (int)this.floatingPointMemoryWordCountBox.LongValue;
			UpdateFloatingPointControls();
		}

		/// <summary>
		/// Instances of this class are used to store the color settings 
		/// </summary>
		private class ColorComboBoxItem(string name)
		{
			private readonly string mDisplayName = GetDisplayName(name);
			public bool IsDefault { get; private set; } = true;
			public string Name { get; private set; } = name;

			private Color mSetColor;

			public bool IsBackground => !Name.EndsWith("Text", StringComparison.Ordinal);

			public override string ToString() => mDisplayName;

			private static string GetDisplayName(string name)
			{
				var builder = new StringBuilder(name[0].ToString());

				for (int i = 1; i < name.Length; i++)
				{
					if (char.IsUpper(name, i))
					{
						builder.Append(' ');
						builder.Append(char.ToLower(name[i]));
					}
					else
						builder.Append(name[i]);
				}

				return builder.ToString();
			}

			public void ResetDefault() => IsDefault = true;

			public Color Color
			{
				get => !IsDefault ? mSetColor : GuiSettings.GetDefaultColor(Name);
				set
				{
					mSetColor = value;
					IsDefault = false;
				}
			}
		}

		/// <summary>
		/// Instances of this class are used to store the device file settings 
		/// </summary>
		private class DeviceFileComboBoxItem(FileBasedDevice device)
		{
			private readonly FileBasedDevice mDevice = device;
			private string mFilePath;

			public int Id => mDevice.Id;

			public bool IsDefault => mFilePath == null;

			public override string ToString() => mDevice.Id.ToString("D2") + ": " + mDevice.ShortName;

			public void ResetDefault() => mFilePath = null;

			public string FilePath
			{
				get => mFilePath ?? mDevice.DefaultFileName;
				set => mFilePath = value;
			}
		}

		/// <summary>
		/// Instances of this class are used to store the tick count settings 
		/// </summary>
		private class TickCountComboBoxItem(string name)
		{
			private readonly string mDisplayName = GetDisplayName(name);
			private bool mIsDefault = true;
			private readonly string mName = name;
			private int mSetTickCount;

			public bool IsDefault => mIsDefault;

			public string Name => mName;

			public override string ToString() => mDisplayName;

			private static string GetDisplayName(string name)
			{
				var builder = new StringBuilder(name[0].ToString());

				for (int i = 1; i < name.Length; i++)
				{
					if (char.IsUpper(name, i))
					{
						builder.Append(' ');
						builder.Append(char.ToLower(name[i]));
					}
					else
						builder.Append(name[i]);
				}

				return builder.ToString();
			}

			public void ResetDefault() => mIsDefault = true;

			public int TickCount
			{
				get => !mIsDefault ? mSetTickCount : DeviceSettings.GetDefaultTickCount(mName);
				set
				{
					mSetTickCount = value;
					mIsDefault = false;
				}
			}
		}

		private class DeviceReloadIntervalComboBoxItem(int milliSeconds)
		{
			public int MilliSeconds { get; set; } = milliSeconds;

			public override string ToString()
			{
				if (MilliSeconds < 1000)
					return MilliSeconds.ToString("##0 ms");

				float seconds = MilliSeconds / 1000f;
				return seconds.ToString("0.## s");
			}
		}
	}
}
