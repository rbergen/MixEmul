using System;
using System.ComponentModel;
using System.Windows.Forms;
using MixAssembler.Symbol;
using MixGui.Events;
using MixLib.Type;

namespace MixGui.Components
{
	public partial class SymbolListView : UserControl
	{
		private SymbolCollection symbols;

		private const int ValueFieldIndex = 1;

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public int MemoryMinIndex { get; set; } = 0;
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public int MemoryMaxIndex { get; set; } = 0;

		public event AddressSelectedHandler AddressSelected;
		internal event EventHandler SymbolsEdited;

		public SymbolListView()
		{
			this.symbols = null;

			InitializeComponent();

			this.symbolValueTextBox.MinValue = ValueSymbol.MinValue;
			this.symbolValueTextBox.MaxValue = ValueSymbol.MaxValue;
			this.symbolNameTextBox.MaxLength = ValueSymbol.MaxNameLength;

			this.symbolNameTextBox.TextChanged += SymbolNameTextBox_TextChanged;
			this.symbolValueTextBox.TextChanged += SymbolValueTextBox_TextChanged;
			this.listView.SelectedIndexChanged += ListView_SelectedIndexChanged;
		}

		private void SymbolValueTextBox_TextChanged(object sender, EventArgs e)
			=> SetEnabledStates();

		private void SymbolNameTextBox_TextChanged(object sender, EventArgs e)
			=> SetEnabledStates();

		private void SetEnabledStates()
			=> SetEnabledStates(true);

		private void ListView_DoubleClick(object sender, EventArgs e)
			=> ValueSelected();

		protected virtual void OnAddressSelected(AddressSelectedEventArgs args)
			=> AddressSelected?.Invoke(this, args);

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal bool ReadOnly
		{
			get => !this.symbolNameTextBox.Enabled;
			set
			{
				this.symbolNameTextBox.Enabled = !value;
				this.symbolValueTextBox.Enabled = !value;
				SetEnabledStates(false);
			}
		}

		private void SetEnabledStates(bool updateSelectedItem)
		{
			string symbolName = this.symbolNameTextBox.Text;
			this.setButton.Enabled = !ReadOnly && ValueSymbol.IsValueSymbolName(symbolName) && this.symbolValueTextBox.TextLength > 0;
			this.unsetButton.Enabled = !ReadOnly && this.symbols != null && this.symbols.Contains(symbolName);

			if (!updateSelectedItem || ReadOnly)
				return;

			if (this.unsetButton.Enabled)
			{
				ListViewItem symbolItem = this.listView.Items[symbolName];
				symbolItem.Selected = true;
				symbolItem.EnsureVisible();
			}
			else
			{
				foreach (ListViewItem item in this.listView.Items)
					item.Selected = false;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public SymbolCollection Symbols
		{
			get => this.symbols;

			set
			{
				if (this.symbols == value)
					return;

				this.symbols = value;

				this.listView.BeginUpdate();
				this.listView.Items.Clear();
				this.symbolNameTextBox.Text = string.Empty;
				this.symbolValueTextBox.Text = string.Empty;

				if (this.symbols != null)
				{
					SuspendLayout();

					foreach (SymbolBase symbol in this.symbols)
						ShowSymbol(symbol);

					ResumeLayout();
				}

				this.listView.EndUpdate();
			}
		}

		public void AddSymbol(SymbolBase symbol)
		{
			this.symbols ??= [];
			this.symbols.Add(symbol);

			ShowSymbol(symbol);
			SymbolsEdited?.Invoke(this, EventArgs.Empty);
		}

		private void ShowSymbol(SymbolBase symbol)
		{
			if (symbol is ValueSymbol valueSymbol)
			{
				var valueText = valueSymbol.Magnitude.ToString();
				if (valueSymbol.Sign.IsNegative())
					valueText = '-' + valueText;

				var viewItem = new ListViewItem([valueSymbol.Name, valueText])
				{
					Name = valueSymbol.Name,
					Tag = valueSymbol
				};

				this.listView.Items.Add(viewItem);
			}
		}

		public void Reset()
		{
			this.symbols = null;

			SuspendLayout();

			this.listView.Items.Clear();

			ResumeLayout();
		}

		private ValueSymbol SelectedSymbol => this.listView.SelectedItems.Count == 0
			? null : this.listView.SelectedItems[0].Tag as ValueSymbol;

		public long SelectedValue => SelectedSymbol?.Value ?? long.MinValue;

		private void ValueSelected()
		{
			long selectedValue = SelectedValue;
			if (selectedValue >= MemoryMinIndex && selectedValue <= MemoryMaxIndex)
				OnAddressSelected(new AddressSelectedEventArgs((int)selectedValue));
		}

		private void ListView_KeyPress(object sender, KeyPressEventArgs e)
		{
			if (e.KeyChar == (char)Keys.Enter)
			{
				e.Handled = true;
				ValueSelected();
			}
		}

		private void SetButton_Click(object sender, EventArgs e)
		{
			this.symbols ??= [];

			string symbolName = this.symbolNameTextBox.Text;
			long symbolMagnitude = this.symbolValueTextBox.Magnitude;
			Word.Signs symbolSign = this.symbolValueTextBox.Sign;
			SymbolBase symbol = this.symbols[symbolName];

			if (symbol != null)
			{
				if (symbol is not ValueSymbol valueSymbol)
					return;

				valueSymbol.SetValue(symbolSign, symbolMagnitude);
				var valueText = symbolMagnitude.ToString();

				if (symbolSign.IsNegative())
					valueText = '-' + valueText;

				this.listView.Items[symbolName].SubItems[ValueFieldIndex].Text = valueText;
			}
			else
			{
				if (ValueSymbol.ParseDefinition(symbolName) is not ValueSymbol valueSymbol)
					return;

				valueSymbol.SetValue(symbolSign, symbolMagnitude);

				this.symbols.Add(valueSymbol);
				ShowSymbol(valueSymbol);
			}

			SymbolsEdited?.Invoke(this, EventArgs.Empty);
			SetEnabledStates();
		}

		private void UnsetButton_Click(object sender, EventArgs e)
		{
			if (this.symbols == null)
				return;

			string symbolName = this.symbolNameTextBox.Text;
			this.symbols.Remove(symbolName);
			this.listView.Items.RemoveByKey(symbolName);

			SymbolsEdited?.Invoke(this, EventArgs.Empty);
			SetEnabledStates();
		}

		private void ListView_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (SelectedSymbol is not { } symbol)
				return;

			this.symbolNameTextBox.Text = symbol.Name;
			this.symbolValueTextBox.Magnitude = symbol.Magnitude;
			this.symbolValueTextBox.Sign = symbol.Sign;
			SetEnabledStates(false);
		}
	}
}
