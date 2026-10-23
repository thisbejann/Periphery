namespace Periphery.Core.Tests;

public class WriteRollbackTests
{
    readonly WriteRollback _rollback = new();
    int _shown = 1;

    (int Write, int Old) Change(int value)
    {
        int old = _shown;
        _shown = value;
        return (_rollback.Begin("stage"), old);
    }

    void Fail((int Write, int Old) change) => _rollback.Failed("stage", change.Write, () => _shown = change.Old)?.Invoke();
    void Succeed((int Write, int Old) change) => _rollback.Succeeded("stage", change.Write)?.Invoke();

    [Fact]
    public void A_failed_write_shows_the_previous_value()
    {
        Fail(Change(2));

        Assert.Equal(1, _shown);
    }

    [Fact]
    public void Two_failed_writes_show_the_value_from_before_both()
    {
        var first = Change(2);
        var second = Change(3);
        Fail(first);
        Assert.Equal(3, _shown);
        Fail(second);

        Assert.Equal(1, _shown);
    }

    [Fact]
    public void A_newer_write_that_succeeds_keeps_its_value()
    {
        var first = Change(2);
        var second = Change(3);
        Fail(first);
        Succeed(second);

        Assert.Equal(3, _shown);
    }

    [Fact]
    public void A_failed_write_after_a_successful_one_shows_the_written_value()
    {
        var first = Change(2);
        var second = Change(3);
        Succeed(first);
        Fail(second);

        Assert.Equal(2, _shown);
    }

    [Fact]
    public void An_older_write_that_fails_last_does_not_undo_a_newer_success()
    {
        var first = Change(2);
        var second = Change(3);
        Succeed(second);
        Fail(first);

        Assert.Equal(3, _shown);
    }

    [Fact]
    public void A_newer_write_that_fails_first_waits_for_the_older_one()
    {
        var first = Change(2);
        var second = Change(3);
        Fail(second);
        Assert.Equal(3, _shown);
        Succeed(first);

        Assert.Equal(2, _shown);
    }

    [Fact]
    public void Keys_roll_back_independently()
    {
        var stage = Change(2);
        int polling = 4000;
        int pollingWrite = _rollback.Begin("polling");
        Fail(stage);
        _rollback.Failed("polling", pollingWrite, () => polling = 1000)?.Invoke();

        Assert.Equal((1, 1000), (_shown, polling));
    }
}
