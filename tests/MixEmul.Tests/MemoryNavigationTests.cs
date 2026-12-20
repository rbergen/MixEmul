using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using MixLib;
using MixLib.Type;
using Xunit;

namespace MixEmul.Tests;

public class MemoryNavigationTests
{
	private static WordEditorList Rows(MemoryEditor editor) => Assert.Single(editor.Controls.OfType<WordEditorList>());

	[Fact]
	public Task ScrollUsesTheRequestedPosition() => UiThread.Run(() =>
	{
		using var editor = new MemoryEditor(new Memory(-10, 100));
		var bar = Assert.Single(Rows(editor).Controls.OfType<VScrollBar>());
		typeof(ScrollBar).GetMethod("OnScroll", BindingFlags.Instance | BindingFlags.NonPublic)
			.Invoke(bar, [new ScrollEventArgs(ScrollEventType.ThumbTrack, 40)]);
		Assert.Equal(40, editor.FirstVisibleAddress);
	});

	[Fact]
	public Task OffsetBreakpointsFollowLogicalAddressesAcrossScrollAndRefresh() => UiThread.Run(() =>
	{
		var view = new MemoryView(new Memory(0, 200), 0, 99, 50);
		using var editor = new MemoryEditor(view);
		var row = (MemoryWordEditor)Rows(editor)[0];
		row.BreakPointChecked = true;
		Assert.True(editor.IsBreakpointSet(0));
		Assert.False(editor.IsBreakpointSet(50));
		editor.FirstVisibleAddress = 10;
		Assert.False(row.BreakPointChecked);
		editor.Update();
		editor.FirstVisibleAddress = 0;
		Assert.True(row.BreakPointChecked);
		editor.ClearBreakpoints();
		Assert.False(row.BreakPointChecked);
		Assert.Empty(editor.Breakpoints);
	});

	[Fact]
	public Task LastPageKeepsAddressEntrySynchronizedWhenClampedTwice() => UiThread.Run(() =>
	{
		using var editor = new MemoryEditor(new Memory(0, 99));
		var address = Assert.IsType<LongValueTextBox>(Assert.Single(editor.Controls.Find("mFirstAddressTextBox", true)));
		editor.FirstVisibleAddress = 99;
		Assert.True(editor.FirstVisibleAddress < 99);
		address.Text = "99";
		Assert.Equal(editor.FirstVisibleAddress, address.LongValue);
	});

	[Fact]
	public Task ExtremeScrollRequestsClampToTheLastPage() => UiThread.Run(() =>
	{
		using var editor = new MemoryEditor(new Memory(-10, 99));
		editor.FirstVisibleAddress = int.MaxValue;
		Assert.Equal(100 - Rows(editor).VisibleEditorCount, editor.FirstVisibleAddress);
	});

	[Fact]
	public Task HistoryNavigationAfterResizeKeepsTheRequestedAddressVisible() => UiThread.Run(() =>
	{
		using var editor = new MemoryEditor(new Memory(0, 99));
		var history = Assert.Single(editor.Controls.Find("mAddressHistorySelector", true));
		editor.MakeAddressVisible(99);
		editor.MakeAddressVisible(30);
		Rows(editor).Height *= 2;
		((Button)history.Controls["mNavigateBackwards"]).PerformClick();
		Assert.True(editor.IsAddressVisible(99));
		((Button)history.Controls["mNavigateForwards"]).PerformClick();
		Assert.True(editor.IsAddressVisible(30));
	});

	[Fact]
	public Task NewSearchWithoutAnActiveRowStartsAtTheVisiblePage() => UiThread.Run(() =>
	{
		var memory = new Memory(-20, 100);
		memory[-5].LongValue = memory[65].LongValue = 42;
		using var editor = new MemoryEditor(memory) { FirstVisibleAddress = 30 };
		var options = new SearchParameters { SearchText = "42", SearchFields = FieldTypes.Value };
		editor.FindMatch(options);
		Assert.True(editor.IsAddressVisible(65));
		Assert.False(editor.IsAddressVisible(-5));
	});

	[Fact]
	public Task BranchingFromHistoryDropsForwardEntriesAndClearDisablesBothButtons() => UiThread.Run(() =>
	{
		using var editor = new MemoryEditor(new Memory(0, 100));
		var history = Assert.Single(editor.Controls.Find("mAddressHistorySelector", true));
		var back = (Button)history.Controls["mNavigateBackwards"];
		var forward = (Button)history.Controls["mNavigateForwards"];
		editor.MakeAddressVisible(20);
		editor.MakeAddressVisible(40);
		back.PerformClick();
		Assert.Equal(20, editor.FirstVisibleAddress);
		Assert.True(forward.Enabled);
		editor.MakeAddressVisible(60);
		Assert.False(forward.Enabled);
		back.PerformClick();
		Assert.Equal(20, editor.FirstVisibleAddress);
		editor.ClearHistory();
		Assert.False(back.Enabled);
		Assert.False(forward.Enabled);
	});

	[Fact]
	public Task ForwardRestoresTheManuallyScrolledPage() => UiThread.Run(() =>
	{
		using var editor = new MemoryEditor(new Memory(0, 100));
		var history = Assert.Single(editor.Controls.Find("mAddressHistorySelector", true));
		editor.MakeAddressVisible(20);
		editor.MakeAddressVisible(40);
		editor.FirstVisibleAddress = 60;
		((Button)history.Controls["mNavigateBackwards"]).PerformClick();
		Assert.NotEqual(60, editor.FirstVisibleAddress);
		((Button)history.Controls["mNavigateForwards"]).PerformClick();
		Assert.Equal(60, editor.FirstVisibleAddress);
	});

	[Fact]
	public Task FailedLoadsRestoreEventHandling() => UiThread.Run(() =>
	{
		using var list = new WordEditorList(0, 100, i => new MemoryWordEditor(new MemoryFullWord(i)),
			(_, _) => throw new System.InvalidOperationException());
		Assert.Throws<System.InvalidOperationException>(() => list.FirstVisibleIndex = 20);
		Assert.False(list.IsReloading);
		Assert.Throws<System.InvalidOperationException>(list.Update);
		Assert.False(list.IsReloading);
	});
}
