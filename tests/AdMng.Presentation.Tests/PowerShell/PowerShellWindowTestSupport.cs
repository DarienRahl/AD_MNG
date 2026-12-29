using System.Collections.Specialized;
using System.ComponentModel;
using AdMng.Core.PowerShell;
using AdMng.Presentation.PowerShell;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Tests.PowerShell;

/// <summary>Helpers of the window tests: waiting for a state without a sleep, and scripted runs that need a thread of their own.</summary>
internal static class PowerShellWindowTestSupport
{
    /// <summary>The longest a test waits for something that happens by itself.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>Completes when <paramref name="condition"/> is true, checked at every change of the view model (also at once).</summary>
    public static async Task UntilAsync(ObservableObject source, Func<bool> condition)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? sender, PropertyChangedEventArgs e)
        {
            if (condition())
            {
                done.TrySetResult();
            }
        }

        source.PropertyChanged += Check;
        try
        {
            Check(null, new PropertyChangedEventArgs(string.Empty));
            await done.Task.WaitAsync(Limit);
        }
        finally
        {
            source.PropertyChanged -= Check;
        }
    }

    /// <summary>
    /// Completes when <paramref name="condition"/> holds for the scrollback of <paramref name="output"/>, and the step of the stream that
    /// made it hold has ended. The window's pump hands the engine's output over through <paramref name="dispatcher"/> – the UI thread
    /// in the program; in the tests (<see cref="TestDoubles.SynchronousUiDispatcher"/>) the pump's own pool thread, under the
    /// dispatcher's lock. So the condition is checked only where no step can add lines meanwhile: at once through the dispatcher, then
    /// in the scrollback's change events (raised inside a step); and before it completes the dispatcher is passed once more, which
    /// waits until that step has ended. Reading <c>Output.Lines</c> on the test thread while a step was being handed over failed with
    /// "Collection was modified".
    /// </summary>
    public static async Task UntilShownAsync(IUiDispatcher dispatcher, PowerShellOutputDocument output, Func<IReadOnlyList<PowerShellOutputLine>, bool> condition)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (condition(output.Lines))
            {
                done.TrySetResult();
            }
        }

        output.Lines.CollectionChanged += Check;
        try
        {
            await dispatcher.InvokeAsync(() => Check(null, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)));
            await done.Task.WaitAsync(Limit);
            await dispatcher.InvokeAsync(() => { });
        }
        finally
        {
            output.Lines.CollectionChanged -= Check;
        }
    }

    /// <summary>A run that asks <paramref name="prompt"/>, waits for the answer on its own thread, and writes what it got.</summary>
    public static async IAsyncEnumerable<PowerShellOutputItem> Ask(FakeRun run, PowerShellPromptItem prompt, Action<object?> answered, Func<object?, string> reply)
    {
        yield return prompt;
        var answer = prompt.Wait(run.Token);
        answered(answer);
        yield return FakePowerShellSession.Text(reply(answer) + "\n");
        yield return FakePowerShellSession.End();
        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <summary>A run that takes <paramref name="time"/> on the clock of the test, then writes <paramref name="items"/> and ends like the engine, with its end item.</summary>
    public static async IAsyncEnumerable<PowerShellOutputItem> TakesTime(AdMng.Testing.ManualTimeProvider clock, TimeSpan time, params PowerShellOutputItem[] items)
    {
        clock.Advance(time);
        foreach (var item in items)
        {
            yield return item;
        }

        if (items.Length == 0 || items[^1] is not PowerShellRunEndItem)
        {
            yield return FakePowerShellSession.End();
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }
}
