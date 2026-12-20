using System;
using System.IO;
using System.Text;
using MixLib.IO;

namespace MixGui;

internal sealed class SourceDocument
{
	private byte[] original;
	private readonly Encoding encoding;
	private readonly string newline;

	public string Path { get; private set; }
	public string Text { get; private set; }

	public SourceDocument()
	{
		this.encoding = new UTF8Encoding(false, true);
		this.newline = Environment.NewLine;
		Text = string.Empty;
	}

	public SourceDocument(string path)
	{
		Path = System.IO.Path.GetFullPath(path);
		this.original = File.ReadAllBytes(Path);
		using var reader = new StreamReader(new MemoryStream(this.original), new UTF8Encoding(false, true), true);
		string text = reader.ReadToEnd();
		if (text.Contains('\0'))
			throw new IOException("The selected file contains a NUL character.");
		this.encoding = reader.CurrentEncoding;
		int first = text.IndexOfAny(['\r', '\n']);
		this.newline = first < 0 ? Environment.NewLine :
			text.AsSpan(first).StartsWith("\r\n") ? "\r\n" : text[first].ToString();
		Text = Normalize(text, "\n");
	}

	private static string Normalize(string text, string newline)
		=> text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", newline);

	public void Save(string path, string draft, bool overwriteConfirmed = false)
	{
		byte[] updated = [.. this.encoding.GetPreamble(), .. this.encoding.GetBytes(Normalize(draft, this.newline))];
		string destination = System.IO.Path.GetFullPath(path);
		bool sameFile = string.Equals(destination, Path, StringComparison.OrdinalIgnoreCase);
		if (!sameFile && overwriteConfirmed && File.Exists(destination))
			FileReplacement.WriteIfUnchanged(destination, File.ReadAllBytes(destination), updated);
		else
			FileReplacement.WriteIfUnchanged(destination, sameFile ? this.original : null, updated);
		Path = destination;
		this.original = updated;
		Text = draft;
	}
}
