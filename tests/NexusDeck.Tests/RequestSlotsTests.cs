public class RequestSlotsTests
{
    [Fact]
    public void StartingInSlotCancelsPreviousLease()
    {
        var slots = new RequestSlots();
        var first = slots.Start("1", "s", TimeSpan.FromMinutes(1));
        var second = slots.Start("2", "s", TimeSpan.FromMinutes(1));
        Assert.True(first.Cancelled);
        Assert.True(first.Token.IsCancellationRequested);
        Assert.False(second.Cancelled);
    }

    [Fact]
    public void TimeoutCancelsTokenButIsNotMarkedCancelled()
    {
        var slots = new RequestSlots();
        var lease = slots.Start("1", null, TimeSpan.FromMilliseconds(20));
        Assert.True(lease.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(5)));
        Assert.False(lease.Cancelled);
    }

    [Fact]
    public void EndingAReplacedLeaveKeepsTheNewOwner()
    {
        var slots = new RequestSlots();
        var first = slots.Start("1", "s", TimeSpan.FromMinutes(1));
        var second = slots.Start("2", "s", TimeSpan.FromMinutes(1));
        slots.End(first);
        slots.CancelSlot("s");
        Assert.True(second.Cancelled);
    }

    [Fact]
    public void DuplicateIdCancelsTheEarlierRequest()
    {
        var slots = new RequestSlots();
        var first = slots.Start("1", null, TimeSpan.FromMinutes(1));
        var again = slots.Start("1", null, TimeSpan.FromMinutes(1));
        Assert.True(first.Cancelled);
        slots.CancelRequest("1");
        Assert.True(again.Cancelled);
    }

    [Fact]
    public void CancellingUnknownSlotOrIdDoesNothing()
    {
        var slots = new RequestSlots();
        slots.CancelSlot("none");
        slots.CancelRequest("none");
    }
}
