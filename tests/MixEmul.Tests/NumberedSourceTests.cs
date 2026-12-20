using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MixGui.Components;
using Xunit;

namespace MixEmul.Tests;

[Collection("Runtime settings")]
public class NumberedSourceTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task NumbersFollowTheViewportWithoutChangingTheText(bool preview) => UiThread.Run(() =>
	{
		using var form = new Form { ShowInTaskbar = false, Opacity = 0, ClientSize = new Size(310, 245) };
		var editor = preview ? new NumberedSource(new RichTextBox { ReadOnly = true }) : NumberedSource.CreateDraft("draft", SourceLanguage.Mixal);
		editor.Visible = true;
		form.Controls.Add(editor);
		form.Show();
		var input = editor.Input;
		var gutter = editor.Controls["lineNumbers"];
		input.Text = "first";
		int width = gutter.Width;
		input.Lines = Enumerable.Range(1, 105).Select(n => $"* source {n}").ToArray();
		Assert.True(gutter.Width > width);
		using var top = CaptureNumbers();
		input.Select(input.TextLength, 0);
		input.ScrollToCaret();
		Application.DoEvents();
		Assert.True(input.GetPositionFromCharIndex(0).Y < 0);
		using var bottom = CaptureNumbers();
		Assert.Contains(Enumerable.Range(0, top.Width), x =>
			Enumerable.Range(0, top.Height).Any(y => top.GetPixel(x, y) != bottom.GetPixel(x, y)));
		input.SelectAll();
		Assert.Equal(input.Text, input.SelectedText);
		Assert.StartsWith("* source 1", input.SelectedText);
		input.Text = "one\r\n\r\nthree\r\n";
		Assert.Equal(width, gutter.Width);

		Bitmap CaptureNumbers()
		{
			var image = new Bitmap(gutter.Width, gutter.Height);
			gutter.DrawToBitmap(image, gutter.ClientRectangle);
			return image;
		}
	});
}
