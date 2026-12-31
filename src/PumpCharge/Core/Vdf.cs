using System.IO;
using System.Text.RegularExpressions;

namespace PumpCharge.Core;

public sealed partial class VdfNode
{
    public string? Value { get; private init; }
    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    public VdfNode? this[string key] => Children.GetValueOrDefault(key);

    [GeneratedRegex(@"""((?:\\.|[^""\\])*)""|[{}]")]
    private static partial Regex Tokens();

    public static VdfNode Parse(string text)
    {
        var root = new VdfNode();
        var stack = new Stack<VdfNode>([root]);
        string? key = null;

        foreach (Match m in Tokens().Matches(text))
        {
            if (m.Value == "{")
            {
                if (key is null) throw new InvalidDataException("Unexpected '{' in Steam file.");
                var child = new VdfNode();
                stack.Peek().Children[key] = child;
                stack.Push(child);
                key = null;
            }
            else if (m.Value == "}")
            {
                if (stack.Count == 1) throw new InvalidDataException("Unexpected '}' in Steam file.");
                stack.Pop();
            }
            else
            {
                var s = Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1");
                if (key is null)
                {
                    key = s;
                }
                else
                {
                    stack.Peek().Children[key] = new VdfNode { Value = s };
                    key = null;
                }
            }
        }
        return root;
    }
}
