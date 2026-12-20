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

    internal void AppendIndented(string text, int indentLevel)
    {
        if (text.Length == 0)
        {
            return;
        }

        foreach (var line in text.Split('\n'))
        {
            _source.Append(' ', indentLevel * 4);
            AppendLine(line);
        }
    }

    internal void AppendTagFields(string fields)
    {
        if (fields.Length == 0)
        {
            return;
        }

        AppendIndented(fields, indentLevel: 2);
        AppendLine();
    }

    internal void AppendContextParameters(string receiver, string assistedParameters)
    {
        var separator = assistedParameters.Length == 0 ? "" : ",";

        AppendLine($"            {receiver}{separator}");
        AppendIndented(assistedParameters, indentLevel: 3);
        AppendLine("        )");
    }

    public override string ToString() => _source.ToString();
}
