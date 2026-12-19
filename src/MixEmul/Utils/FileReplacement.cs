using System;
using System.IO;

namespace MixGui.Utils;

internal static class FileReplacement
{
	// Keep the temporary file on the same volume and close it before publishing.
	public static void Write(string path, Action<Stream> write, Func<string, FileStream> create = null, bool createOnly = false, FileStream original = null)
	{
		string destination = Path.GetFullPath(path);
		string temporary = Path.Combine(Path.GetDirectoryName(destination), Path.GetRandomFileName());
		var stream = create == null
			? new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)
			: create(temporary);
		try
		{
			using (stream)
				write(stream);

			// Windows requires releasing the no-delete handle immediately before replacement.
			original?.Dispose();
			if (original != null || (!createOnly && File.Exists(destination)))
				File.Replace(temporary, destination, null);
			else
				File.Move(temporary, destination);
		}
		catch
		{
			File.Delete(temporary);
			throw;
		}
	}
}
