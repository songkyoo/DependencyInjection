namespace Macaron.DependencyInjection.Tests;

public class InjectionContextTests
{
    [Test]
    public void DefaultContext_ShouldRejectResolverAccess()
    {
        Assert.Throws<InvalidOperationException>(() => _ = default(InjectionContext<object>).Resolver);
    }

    [Test]
    public void DefaultCreationContext_ShouldRejectResolverAccess()
    {
        Assert.Throws<InvalidOperationException>(() => _ = default(CreationContext<object>).Resolver);
    }

    [Test]
    public void Of_ShouldPreserveSelectedResolver()
    {
        using var container = DependencyContainerFactory.Create(_ => { });
        using var scope = container.CreateLocalScope();
        using var child = container.CreateChild();

        Assert.That(container.Of<object>().Resolver, Is.SameAs(container));
        Assert.That(child.Of<object>().Resolver, Is.SameAs(child));
        Assert.That(scope.Of<object>().Resolver, Is.SameAs(scope));
    }

    [Test]
    public void On_ShouldPreserveResolverAndInstance()
    {
        using var container = DependencyContainerFactory.Create(_ => { });
        using var scope = container.CreateLocalScope();
        var instance = new object();

        var context = scope.On(instance);

        Assert.That(context.Resolver, Is.SameAs(scope));
        Assert.That(context.Instance, Is.SameAs(instance));
    }
}
