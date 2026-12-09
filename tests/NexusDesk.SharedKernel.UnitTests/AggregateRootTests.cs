using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.SharedKernel.UnitTests;

public class AggregateRootTests
{
    private sealed record SomethingHappened(DateTimeOffset OccurredAt) : IDomainEvent;

    private sealed class TestAggregate(Guid id) : AggregateRoot<Guid>(id)
    {
        public void DoSomething() => Raise(new SomethingHappened(DateTimeOffset.UtcNow));
    }

    private sealed class OtherAggregate(Guid id) : AggregateRoot<Guid>(id);

    [Fact]
    public void DequeueDomainEvents_ReturnsRaisedEventsAndClearsThem()
    {
        var aggregate = new TestAggregate(Guid.CreateVersion7());
        aggregate.DoSomething();
        aggregate.DoSomething();

        var events = aggregate.DequeueDomainEvents();

        Assert.Equal(2, events.Count);
        Assert.Empty(aggregate.DomainEvents);
    }

    [Fact]
    public void Entities_WithSameTypeAndId_AreEqual()
    {
        var id = Guid.CreateVersion7();

        Assert.Equal(new TestAggregate(id), new TestAggregate(id));
        Assert.True(new TestAggregate(id) == new TestAggregate(id));
    }

    [Fact]
    public void Entities_WithSameIdButDifferentType_AreNotEqual()
    {
        var id = Guid.CreateVersion7();

        Assert.False(new TestAggregate(id).Equals(new OtherAggregate(id)));
    }

    [Fact]
    public void TenantId_New_CreatesVersion7Guids()
    {
        Assert.Equal(7, TenantId.New().Value.Version);
    }
}
