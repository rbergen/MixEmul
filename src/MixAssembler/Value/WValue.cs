using MixLib.Type;

namespace MixAssembler.Value
{
	/// <summary>
	/// This class represents a MIX W-value. 
	/// </summary>
	public static class WValue
	{
		public static IValue ParseValue(string text, int sectionCharIndex, ParsingStatus status)
		{
			var register = new FullWordRegister();
			var word = new FullWord(0);

			foreach (string part in text.Split(','))
			{
				int fieldStart = part.IndexOf(FPartValue.TagCharacter);
				if (fieldStart < 0)
					fieldStart = part.Length;

				var value = status.ParseOperand(part[..fieldStart], sectionCharIndex, "value", ExpressionValue.ParseValue);
				if (value == null)
					return null;

				long magnitude = value.GetMagnitude(status.LocationCounter);
				if (magnitude > register.MaxMagnitude)
				{
					status.ReportParsingError(sectionCharIndex, fieldStart, "W-value field value invalid");
					return null;
				}

				var field = FullWordRegister.DefaultFieldSpec;
				if (fieldStart < part.Length)
				{
					int offset = sectionCharIndex + fieldStart;
					var spec = status.ParseOperand(part[fieldStart..], offset, "field", FPartValue.ParseValue);
					if (spec == null)
						return null;

					field = new FieldSpec((int)spec.GetValue(status.LocationCounter));
					if (!field.IsValid)
					{
						status.ReportParsingError(offset, part.Length - fieldStart, "field must be a fieldspec");
						return null;
					}
				}

				// Components overwrite the selected bytes of the accumulated word in source order.
				register.MagnitudeLongValue = magnitude;
				register.Sign = value.GetSign(status.LocationCounter);
				WordField.LoadFromRegister(field, register).ApplyToFullWord(word);
				sectionCharIndex += part.Length + 1;
			}

			return new NumberValue(word.Sign, word.MagnitudeLongValue);
		}
	}
}
