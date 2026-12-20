using System;
using System.IO;
using System.Text;
using MixLib.IO;

namespace MixGui;

internal sealed class MixalSource
{
	private byte[] original;
	private readonly Encoding encoding;
	private readonly string newline;

	public string Path { get; private set; }
	public string Text { get; private set; }

	public MixalSource()
	{
		this.encoding = new UTF8Encoding(false, true);
		this.newline = Environment.NewLine;
		Text = string.Empty;
	}

	public MixalSource(string path)
	{
		Path = System.IO.Path.GetFullPath(path);
		this.original = File.ReadAllBytes(Path);
		using var reader = new StreamReader(new MemoryStream(this.original), new UTF8Encoding(false, true), true);
		string text = reader.ReadToEnd();
		this.encoding = reader.CurrentEncoding;
		int first = text.IndexOfAny(['\r', '\n']);
		this.newline = first < 0 ? Environment.NewLine :
			text.AsSpan(first).StartsWith("\r\n") ? "\r\n" : text[first].ToString();
		Text = Normalize(text, Environment.NewLine);
	}

	private static string Normalize(string text, string newline)
		=> text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", newline);

	public void Save(string path, string draft)
	{
		byte[] updated = [.. this.encoding.GetPreamble(), .. this.encoding.GetBytes(Normalize(draft, this.newline))];
		string destination = System.IO.Path.GetFullPath(path);
		FileReplacement.Write(destination, stream =>
		{
			stream.Write(updated);
			if (string.Equals(destination, Path, StringComparison.OrdinalIgnoreCase)
				&& !this.original.AsSpan().SequenceEqual(File.ReadAllBytes(destination)))
				throw new IOException("The source file changed outside MixEmul. Your edits are still in the dialog.");
		});
		Path = destination;
		this.original = updated;
		Text = draft;
	}
}
