using MixLib.Events;

namespace MixLib.Device.Step
{
	public abstract class DeviceStep
	{
		public DeviceStep NextStep { get; set; }

		internal static DeviceStep Sequence(DeviceStep first, params DeviceStep[] remaining)
		{
			var current = first;
			foreach (var step in remaining)
			{
				current.NextStep = step;
				current = step;
			}

			current.NextStep = null;
			return first;
		}

		protected DeviceStep() { }

		public abstract Instance CreateInstance();

		public abstract string StatusDescription { get; }

		public abstract class Instance
		{
			private object passthrough;

			internal virtual string Progress => null;

			public InOutputOperands Operands { get; set; }

			public event ReportingEventHandler ReportingEvent;

			public virtual object OutputForNextStep
				=> this.passthrough;

			protected virtual void OnReportingEvent(ReportingEventArgs args)
				=> ReportingEvent?.Invoke(this, args);

			protected Instance() { }

			public abstract bool Tick();

			public virtual object InputFromPreviousStep
			{
				set => this.passthrough = value;
			}
		}
	}
}
