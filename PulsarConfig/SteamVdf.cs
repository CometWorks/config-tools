using System.Text;

namespace Pulsar.Config;

// Edit one KeyValues entry by source span: unrelated Steam settings and comments stay byte-for-byte intact.
internal sealed class SteamVdf
{
    internal sealed record Node(string Key, string? Value, int Start, int End, int Close, List<Node> Children);
    private readonly string text;
    internal List<Node> Roots { get; }
    private int position;
    public SteamVdf(string text) { this.text = text; Roots = Parse(false, 0); }
    internal static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    private void White()
    {
        while (position < text.Length)
        {
            if (char.IsWhiteSpace(text[position]) || text[position] == '\ufeff') { position++; continue; }
            if (text.AsSpan(position).StartsWith("//", StringComparison.Ordinal))
            { while (position < text.Length && text[position] != '\n') position++; continue; }
            break;
        }
    }
    private string Token()
    {
        White();
        if (position >= text.Length || text[position] is '{' or '}') throw new SetupError("Malformed Steam VDF; it was not changed.");
        var result = new StringBuilder();
        if (text[position] == '"')
        {
            position++;
            while (position < text.Length)
            {
                char c = text[position++];
                if (c == '"') return result.ToString();
                if (c == '\\' && position < text.Length && text[position] is '\\' or '"') c = text[position++];
                result.Append(c);
            }
            throw new SetupError("Unterminated Steam VDF string; it was not changed.");
        }
        while (position < text.Length && !char.IsWhiteSpace(text[position]) && text[position] is not ('{' or '}')) result.Append(text[position++]);
        if (result.ToString().StartsWith('[')) throw new SetupError("Conditional Steam VDF is not supported; it was not changed.");
        return result.ToString();
    }
    private List<Node> Parse(bool nested, int depth)
    {
        if (depth > 64) throw new SetupError("Steam VDF is nested too deeply.");
        var nodes = new List<Node>();
        while (true)
        {
            White();
            if (position == text.Length)
            { if (nested) throw new SetupError("Unclosed Steam VDF object; it was not changed."); return nodes; }
            if (text[position] == '}')
            { if (!nested) throw new SetupError("Unexpected Steam VDF brace."); return nodes; }
            int start = position;
            string key = Token();
            White();
            if (position < text.Length && text[position] == '{')
            {
                position++;
                var children = Parse(true, depth + 1);
                int close = position++;
                nodes.Add(new(key, null, start, position, close, children));
            }
            else nodes.Add(new(key, Token(), start, position, -1, []));
        }
    }
    internal Node? Find(params string[] path)
    {
        List<Node> nodes = Roots;
        Node? result = null;
        foreach (string key in path)
        {
            var matching = nodes.Where(n => n.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matching.Length > 1) throw new SetupError("Ambiguous duplicate Steam setting; it was not changed.");
            result = matching.SingleOrDefault();
            if (result is null) return null;
            nodes = result.Children;
        }
        return result;
    }
    internal string Set(string[] path, string value, bool remove = false)
    {
        string entry = Quote(path[^1]) + "\n{\n" + value + "\n}";
        return Edit(path, entry, remove);
    }
    internal string Body(Node node) => node.Close < 0 ? throw new SetupError("Expected a Steam VDF object.") : text[(text.IndexOf('{', node.Start) + 1)..node.Close];
    internal string SetValue(string[] path, string value) => Edit(path, Quote(path[^1]) + " " + Quote(value), false);
    private string Edit(string[] path, string entry, bool remove)
    {
        if (Find(path) is { } existing) return text[..existing.Start] + (remove ? "" : entry) + text[existing.End..];
        if (remove) return text;
        for (int i = path.Length - 1; i >= 0; i--)
        {
            Node? parent = i == 0 ? null : Find(path[..i]);
            if (i == 0 || parent is not null)
            {
                if (parent is { Value: not null }) throw new SetupError("Steam setting is not an object; it was not changed.");
                int at = parent?.Close ?? text.Length;
                return text[..at] + "\n" + entry + "\n" + text[at..];
            }
            entry = Quote(path[i - 1]) + "\n{\n" + entry + "\n}";
        }
        throw new InvalidOperationException();
    }
}
