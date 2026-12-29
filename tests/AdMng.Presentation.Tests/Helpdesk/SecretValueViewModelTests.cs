using AdMng.Presentation.Helpdesk;

namespace AdMng.Presentation.Tests.Helpdesk;

/// <summary>"Show" and "Copy" of one secret while its read runs.</summary>
public class SecretValueViewModelTests
{
    private const string Value = "Zażółć-gęślą#42";

    private readonly List<TaskCompletionSource<string?>> _reads = [];
    private readonly List<string> _copied = [];

    private SecretValueViewModel Create() => new(
        _ =>
        {
            var read = new TaskCompletionSource<string?>();
            _reads.Add(read);
            return read.Task;
        },
        value =>
        {
            _copied.Add(value);
            return true;
        });

    // A button whose command is off is disabled and loses the keyboard focus: Enter would press the default button.
    [Fact]
    public async Task WhileTheValueIsRead_ShowStaysOn_AndASecondPressReadsNothingMore()
    {
        var secret = Create();

        var show = secret.ShowCommand.ExecuteAsync(null);

        Assert.True(secret.ShowCommand.CanExecute(null));
        await secret.ShowCommand.ExecuteAsync(null);
        Assert.Single(_reads);
        _reads[0].SetResult(Value);
        await show;
        Assert.Equal(Value, secret.Text);
    }

    [Fact]
    public async Task WhileTheValueIsRead_CopyStaysOn_AndASecondPressCopiesNothingMore()
    {
        var secret = Create();

        var copy = secret.CopyCommand.ExecuteAsync(null);

        Assert.True(secret.CopyCommand.CanExecute(null));
        await secret.CopyCommand.ExecuteAsync(null);
        Assert.Single(_reads);
        _reads[0].SetResult(Value);
        await copy;
        Assert.Equal([Value], _copied);

        // The next press reads again: the value was not kept.
        var again = secret.CopyCommand.ExecuteAsync(null);
        Assert.Equal(2, _reads.Count);
        _reads[1].SetResult(Value);
        await again;
        Assert.Equal([Value, Value], _copied);
        Assert.False(secret.IsRevealed);
    }

    [Fact]
    public async Task AReadThatWasDropped_DoesNotHoldBackTheNextOne()
    {
        var secret = Create();
        var dropped = secret.ShowCommand.ExecuteAsync(null);

        secret.Clear();
        var show = secret.ShowCommand.ExecuteAsync(null);

        Assert.Equal(2, _reads.Count);
        _reads[0].SetResult("Stare!Hasło-7");
        await dropped;
        Assert.False(secret.IsRevealed);

        // The dropped read ended; the newer one still runs and is not started again.
        await secret.ShowCommand.ExecuteAsync(null);
        Assert.Equal(2, _reads.Count);
        _reads[1].SetResult(Value);
        await show;
        Assert.Equal(Value, secret.Text);
    }
}
