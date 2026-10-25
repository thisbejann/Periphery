namespace Periphery.Core.Tests;

public class WriteRollbackTests
{
    readonly WriteRollback _rollback;
    readonly Dictionary<string, int> _shown = [];
    string? _error;

    public WriteRollbackTests() =>
        _rollback = new((what, ex) => _error = $"{what}: {ex.Message}", () => _error = null);

    sealed record Write(TaskCompletionSource Device, Task Run);

    Write Change(int value, string target = "stage", string? what = null)
    {
        int old = _shown.GetValueOrDefault(target, 1);
        _shown[target] = value;
        var device = new TaskCompletionSource();
        return new(device, _rollback.RunAsync(target, what ?? target, () => device.Task, () => _shown[target] = old));
    }

    int Shown(string target = "stage") => _shown.GetValueOrDefault(target, 1);

    static Task Fail(Write write)
    {
        write.Device.SetException(new TimeoutException("asleep"));
        return write.Run;
    }

    static Task Succeed(Write write)
    {
        write.Device.SetResult();
        return write.Run;
    }

    [Fact]
    public async Task A_failed_write_shows_the_previous_value()
    {
        await Fail(Change(2));

        Assert.Equal(1, Shown());
    }

    [Fact]
    public async Task Two_failed_writes_show_the_value_from_before_both()
    {
        var first = Change(2);
        var second = Change(3);
        await Fail(first);
        Assert.Equal(3, Shown());
        await Fail(second);

        Assert.Equal(1, Shown());
    }

    [Fact]
    public async Task A_newer_write_that_succeeds_keeps_its_value()
    {
        var first = Change(2);
        var second = Change(3);
        await Fail(first);
        await Succeed(second);

        Assert.Equal(3, Shown());
    }

    [Fact]
    public async Task A_failed_write_after_a_successful_one_shows_the_written_value()
    {
        var first = Change(2);
        var second = Change(3);
        await Succeed(first);
        await Fail(second);

        Assert.Equal(2, Shown());
    }

    [Fact]
    public async Task An_older_write_that_fails_last_does_not_undo_a_newer_success()
    {
        var first = Change(2);
        var second = Change(3);
        await Succeed(second);
        await Fail(first);

        Assert.Equal(3, Shown());
    }

    [Fact]
    public async Task A_newer_write_that_fails_first_waits_for_the_older_one()
    {
        var first = Change(2);
        var second = Change(3);
        await Fail(second);
        Assert.Equal(3, Shown());
        await Succeed(first);

        Assert.Equal(2, Shown());
    }

    [Fact]
    public async Task Targets_roll_back_independently()
    {
        var stage = Change(2);
        var polling = Change(4000, "polling");
        await Fail(stage);
        await Fail(polling);

        Assert.Equal((1, 1), (Shown(), Shown("polling")));
    }

    [Fact]
    public async Task Targets_that_share_a_label_roll_back_independently()
    {
        var low = Change(5, "eq0", "EQ band");
        var high = Change(3, "eq3", "EQ band");
        await Fail(low);
        await Succeed(high);

        Assert.Equal((1, 3), (Shown("eq0"), Shown("eq3")));
    }

    [Fact]
    public async Task An_undone_failure_keeps_its_error()
    {
        await Fail(Change(2));

        Assert.Equal("stage: asleep", _error);
    }

    [Fact]
    public async Task A_failure_that_a_newer_success_overwrote_clears_its_error()
    {
        var first = Change(2);
        var second = Change(3);
        await Fail(first);
        Assert.NotNull(_error);
        await Succeed(second);

        Assert.Null(_error);
    }

    [Fact]
    public async Task An_older_failure_that_settles_after_a_newer_success_clears_its_error()
    {
        var first = Change(30);
        var second = Change(40);
        await Succeed(second);
        await Fail(first);

        Assert.Null(_error);
    }

    [Fact]
    public async Task A_success_does_not_clear_the_error_of_another_target()
    {
        await Fail(Change(2, "mute"));
        await Succeed(Change(40, "volume"));

        Assert.Equal("mute: asleep", _error);
    }
}
