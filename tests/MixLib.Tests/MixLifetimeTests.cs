using System.Collections;
using System.Threading;
using System.Threading.Tasks;

using MixLib.Instruction;
using MixLib.Misc;

namespace MixLib.Tests;

public class MixLifetimeTests
{
	[Fact]
	public async Task DisposeWhileWaitingStopsTheWorker()
	{
		using var machine = new Mix();
		var stepped = new TaskCompletionSource<Thread>(TaskCreationOptions.RunContinuationsAsynchronously);
		machine.StepPerformed += (_, _) => stepped.TrySetResult(Thread.CurrentThread);
		machine.StartStep();
		var worker = await stepped.Task.WaitAsync(TimeSpan.FromSeconds(5));

		machine.Dispose();

		worker.IsAlive.Should().BeFalse();
		Assert.Throws<ObjectDisposedException>(() => machine.StartRun());
		Assert.Throws<ObjectDisposedException>(() => machine.StartStep());
		Assert.Throws<ObjectDisposedException>(() => machine.ContinueRun());
	}

	[Fact]
	public async Task DisposalFromWorkerCallbackAllowsConcurrentDisposalToComplete()
	{
		using var machine = new Mix();
		var started = new TaskCompletionSource<Thread>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var releaseCallback = new ManualResetEventSlim();
		machine.StepPerformed += (_, _) =>
		{
			started.SetResult(Thread.CurrentThread);
			releaseCallback.Wait(TimeSpan.FromSeconds(5));
			machine.Dispose();
		};

		machine.StartStep();
		var worker = await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
		var shutdown = Task.Run(machine.Dispose);
		releaseCallback.Set();
		await shutdown.WaitAsync(TimeSpan.FromSeconds(5));

		worker.IsAlive.Should().BeFalse();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DisposeStopsAProgramThatJumpsToItself(bool tracing)
	{
		var observer = new ExecutionObserver();
		using var machine = new Mix { BreakpointManager = observer, RunDetached = true };
		machine.Trace.Enabled = tracing;
		machine.Memory[0][MixInstruction.OpcodeByte] = 39; // JMP 0
		machine.StartRun();
		var worker = await observer.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

		await Task.Run(machine.Dispose).WaitAsync(TimeSpan.FromSeconds(5));

		worker.IsAlive.Should().BeFalse();
	}

	private sealed class ExecutionObserver : IBreakpointManager
	{
		public TaskCompletionSource<Thread> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public ICollection Breakpoints => Array.Empty<int>();

		public bool IsBreakpointSet(int address)
		{
			Started.TrySetResult(Thread.CurrentThread);
			return false;
		}
	}
}
