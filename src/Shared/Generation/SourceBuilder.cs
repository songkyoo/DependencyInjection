using System.Text;

namespace Macaron.DependencyInjection.Generator;

internal sealed class SourceBuilder
{
    private readonly StringBuilder _source = new();

    // StringBuilder.AppendLine은 제네레이터를 실행하는 운영체제의 줄 끝 문자를 사용한다.
    internal void AppendLine(string line = "") => _source.Append(line).Append('\n');

    internal void AppendLines(params string[] lines)
    {
        foreach (var line in lines)
        {
            AppendLine(line);
        }
    }

    public override string ToString() => _source.ToString();
}
