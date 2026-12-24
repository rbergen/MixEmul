using System;
using System.Threading;
using System.Threading.Tasks;

namespace MixEmul.Tests;

internal static class UiThread
{
	internal static void WaitFor(Func<bool> condition)
	{
		if (!SpinWait.SpinUntil(() =>
		{
			System.Windows.Forms.Application.DoEvents();
			return condition();
		}, TimeSpan.FromSeconds(3)))
			throw new TimeoutException("Timed out waiting for the dialog to update.");
	}

	internal static Task Run(Action test, int timeoutSeconds = 10)
	{
		var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var thread = new Thread(() =>
		{
			try
			{
				test();
				completion.SetResult();
			}
			catch (Exception exception)
			{
				completion.SetException(exception);
			}
		}) { IsBackground = true };
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		return completion.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
	}
}
