using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MixLib.Events;
using MixLib.Misc;
using MixLib.Type;

namespace MixLib.Device.Step
{
	public class TextReadStep(int recordWordCount) : StreamStep
	{
		// With no detected byte-order mark the first record starts at byte zero.
		private static readonly Encoding DefaultEncoding = new UTF8Encoding(false, true);
		private const string MyStatusDescription = "Reading textual data";

		public override string StatusDescription
			=> MyStatusDescription;

		public override StreamStep.Instance CreateStreamInstance(StreamStatus streamStatus)
			=> new Instance(streamStatus, recordWordCount);

		public static List<IMixByteCollection> ReadBytes(Stream stream, int bytesPerRecord)
		{
			using var reader = new StreamReader(stream, DefaultEncoding, leaveOpen: true);

			string readText;
			var readBytes = new List<IMixByteCollection>();

			while ((readText = reader.ReadLine()) != null)
				readBytes.Add(new MixByteCollection(ProcessReadText(readText, bytesPerRecord)));

			return readBytes;
		}

		private static string ReadRecord(StreamStatus status)
		{
			// A byte-order mark belongs to the file, not to each reopened record.
			bool atStart = status.Position == 0;
			using var reader = new StreamReader(status.Stream, atStart ? DefaultEncoding : status.TextEncoding ?? DefaultEncoding,
				detectEncodingFromByteOrderMarks: atStart, leaveOpen: true);

			var line = new StringBuilder();
			int ch;
			while ((ch = reader.Read()) >= 0)
			{
				if (ch is '\r' or '\n')
					break;

				line.Append((char)ch);
			}

			string ending = ch switch
			{
				'\r' when reader.Peek() == '\n' => "\r\n",
				'\r' => "\r",
				'\n' => "\n",
				_ => string.Empty
			};

			// StreamReader reads ahead. Resume at the exact byte after this record.
			string text = line.ToString();
			var encoding = reader.CurrentEncoding;
			status.TextEncoding = encoding;
			long start = atStart ? encoding.Preamble.Length : status.Position;
			status.Position = start + encoding.GetByteCount(text) + encoding.GetByteCount(ending);
			return text;
		}

		internal static MixByte[] ProcessReadText(string text, int width)
		{
			var bytes = new MixByte[width];
			for (int i = 0; i < width; i++)
				bytes[i] = i < text.Length ? text[i] : ' ';

			return bytes;
		}

		private new class Instance(StreamStatus streamStatus, int recordWordCount) : StreamStep.Instance(streamStatus)
		{
			private MixByte[] readBytes;

			public override object OutputForNextStep
				=> this.readBytes;

			public override bool Tick()
			{
				if (StreamStatus.Stream == null)
					return true;

				try
				{
					this.readBytes = ProcessReadText(ReadRecord(StreamStatus), recordWordCount * FullWord.ByteCount);
				}
				catch (Exception exception)
				{
					OnReportingEvent(new ReportingEventArgs(Severity.Error, "exception while reading file " + StreamStatus.FileName + ": " + exception.Message));
				}

				return true;
			}
		}
	}
}
