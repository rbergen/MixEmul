using System.Collections.Generic;
using System.Windows.Forms;

namespace MixGui.Components;

internal interface IPendingEdit
{
	bool IsEditing { get; }
	void CommitEdit();
}

// Device rows are reused. Finish a draft while its controls still refer to the original record.
internal sealed class DeviceEditorFields(Button save, Button revert, CheckBox readOnly)
{
	private readonly List<IPendingEdit> fields = [];

	public void Register(Control row)
	{
		foreach (Control child in row.Controls)
		{
			if (child is IPendingEdit field)
				fields.Add(field);
			else if (child.HasChildren)
				Register(child);
		}
	}

	public bool ChangesPending
	{
		get => field || fields.Exists(input => input.IsEditing);
		set
		{
			field = value;
			save.Enabled = revert.Enabled = value;
			// Switching to read-only reverts the buffer. Require an explicit Save or Revert first.
			readOnly.Enabled = !value;
		}
	}

	public void Commit()
	{
		foreach (var field in fields)
			if (field.IsEditing)
				field.CommitEdit();
	}
}
