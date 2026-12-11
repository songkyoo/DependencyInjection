namespace Macaron.DependencyInjection;

public readonly struct InjectionContext<T>
    where T : class
{
    internal InjectionContext(IDependencyResolver resolver, T instance)
    {
        Resolver = resolver;
        Instance = instance;
    }

    public IDependencyResolver Resolver =>
        field ?? throw new InvalidOperationException("The injection context has not been initialized.");

    public T Instance { get; }
}
