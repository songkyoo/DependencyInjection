#nullable enable

using System.ComponentModel;

namespace Macaron.DependencyInjection
{
    // 소비자 어셈블리에서 생성한 Instantiate가 복제 단계를 제어한다.
    [EditorBrowsable(EditorBrowsableState.Never)]
    public interface IInstantiationContext<T> where T : UnityEngine.Component
    {
        IDependencyResolver Prepare();

        PendingInstantiation<T> BeginInstantiation();
    }
}
