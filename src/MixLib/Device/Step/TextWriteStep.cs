using System;
using System.Collections.Generic;
using System.IO;
using MixLib.Events;
using MixLib.Misc;
using MixLib.Type;

namespace MixLib.Device.Step
{
	public class TextWriteStep(int recordWordCount) : StreamStep
	{
		private const string MyStatusDescription = "Writing textual data";

		public override string StatusDescription
			=> MyStatusDescription;

		public override StreamStep.Instance CreateStreamInstance(StreamStatus streamStatus)
			=> new Instance(streamStatus, recordWordCount);

		public static void WriteBytes(Stream stream, int bytesPerRecord, List<IMixByteCollection> bytes)
		{
			using var writer = new StreamWriter(stream, leaveOpen: true);
			foreach (var collection in bytes)
				WriteRecord(writer, collection.ToArray(), bytesPerRecord);
		}

		private static void WriteRecord(TextWriter writer, MixByte[] bytes, int width)
		{
			int length = Math.Min(width, bytes.Length);
			while (length > 0 && bytes[length - 1].ByteValue == 0)
				length--;

			for (int i = 0; i < length; i++)
				writer.Write(bytes[i].CharValue);

			writer.WriteLine();
		}

		private new class Instance(StreamStatus streamStatus, int recordWordCount) : StreamStep.Instance(streamStatus)
		{
			private MixByte[] writeBytes;

			public override bool Tick()
			{
				if (StreamStatus.Stream == null || this.writeBytes == null)
					return true;

				try
				{
					using (var writer = new StreamWriter(StreamStatus.Stream, leaveOpen: true))
						WriteRecord(writer, this.writeBytes, recordWordCount * FullWord.ByteCount);

					StreamStatus.UpdatePosition();
				}
				catch (Exception exception)
				{
					OnReportingEvent(new ReportingEventArgs(Severity.Error, "exception while writing file " + StreamStatus.FileName + ": " + exception.Message));
				}

				return true;
			}

			public override object InputFromPreviousStep
			{
				set => this.writeBytes = (MixByte[])value;
			}
		}
	}
}
