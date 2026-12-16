using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using static Macaron.DependencyInjection.Testing.CompilationTestHelper;

namespace Macaron.DependencyInjection.Unity.Tests;

internal static class UnityCompilation
{
    // 실제 Unity의 생명주기는 플레이어에서 검증한다. 여기서는 공개 타입과 생성 코드의 바인딩만 확인한다.
    private const string EngineSource = """
        namespace UnityEngine
        {
            public static class Application
            {
                public static event System.Action quitting;
            }

            public class Object
            {
                public static T Instantiate<T>(T original, Transform parent, bool worldPositionStays) => original;
                public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation, Transform parent) => original;
                public static void Destroy(Object target) { }
                public static void DontDestroyOnLoad(Object target) { }
            }

            public class Component : Object
            {
                public GameObject gameObject => null;
                public Transform transform => null;
            }

            public class MonoBehaviour : Component { }
            public class ScriptableObject : Object { }
            public struct Vector3 { }
            public struct Quaternion { }
            public enum HideFlags { HideAndDontSave }
            public struct Scene
            {
                public bool IsValid() => true;
            }

            public class GameObject : Object
            {
                public GameObject(string name) { }
                public Transform transform => null;
                public Scene scene => default;
                public HideFlags hideFlags;
                public bool activeSelf;
                public bool activeInHierarchy;
                public void SetActive(bool value) { }
            }

            public class Transform : Component
            {
                public void SetParent(Transform parent, bool worldPositionStays) { }
                public bool IsChildOf(Transform parent) => false;
                public void SetPositionAndRotation(Vector3 position, Quaternion rotation) { }
            }
        }
        """;

    internal static readonly MetadataReference Engine = MetadataReference.CreateFromImage(
        EmitAssembly(CreateCompilation(EngineSource, "UnityEngine.CoreModule"))
    );
    private static readonly MetadataReference Runtime = CompileRuntime();

    internal static CSharpCompilation Consumer(string source, params MetadataReference[] references)
    {
        return CreateCompilation(source, "Consumer", [Engine, Runtime, .. references]);
    }

    private static MetadataReference CompileRuntime()
    {
        var assembly = typeof(UnityCompilation).Assembly;
        var sources = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("Runtime.", StringComparison.Ordinal))
            .Select(name =>
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);

                return CSharpSyntaxTree.ParseText(reader.ReadToEnd(), InputParseOptions, name);
            });
        var compilation = CreateCompilation("", "Macaron.DependencyInjection.Unity", Engine)
            .RemoveAllSyntaxTrees()
            .AddSyntaxTrees(sources);

        return MetadataReference.CreateFromImage(EmitAssembly(compilation));
    }
}
