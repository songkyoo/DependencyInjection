namespace Macaron.DependencyInjection;

public readonly struct CreationContext<T>
{
    internal CreationContext(IDependencyResolver resolver)
    {
        Resolver = resolver;
    }

    public IDependencyResolver Resolver =>
        field ?? throw new InvalidOperationException("The creation context has not been initialized.");
}
