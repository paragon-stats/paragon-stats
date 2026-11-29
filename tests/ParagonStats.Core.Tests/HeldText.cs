using System.Reflection;
using System.Text;

namespace ParagonStats.Core.Tests;

/// <summary>
/// Walks every object reachable from a root through its instance fields and
/// reports each place that holds one of the given payloads as text: a string, a
/// char array, a string builder, a char memory, or a byte array carrying the
/// payload in UTF-8 or UTF-16. A delegate is walked through its targets, so
/// text a closure captured is found; reflection metadata is not walked, as it
/// holds code, not data. Text held only by statics, on a stack or in memory no
/// object references any more is outside what this can see.
/// </summary>
internal static class HeldText
{
    internal static List<string> Find(object root, IReadOnlyList<string> payloads)
    {
        List<string> found = [];
        HashSet<object> seen = new(ReferenceEqualityComparer.Instance);
        Stack<object> pending = new([root]);
        while (pending.TryPop(out object? current))
        {
            Type type = current.GetType();
            if (type.IsPrimitive || type.IsEnum || current is MemberInfo or Assembly or Module || !seen.Add(current))
            {
                continue;
            }

            if (AsText(current) is { } text)
            {
                found.AddRange(payloads.Where(payload => text.Contains(payload, StringComparison.Ordinal)).Select(payload => $"{type.Name} holds \"{payload}\""));
            }

            foreach (object child in Children(current, type))
            {
                pending.Push(child);
            }
        }

        return found;
    }

    private static string? AsText(object value) => value switch
    {
        string text => text,
        char[] chars => new string(chars),
        StringBuilder builder => builder.ToString(),
        ReadOnlyMemory<char> memory => memory.ToString(),
        Memory<char> memory => memory.ToString(),
        byte[] bytes => Encoding.UTF8.GetString(bytes) + "\n" + Encoding.Unicode.GetString(bytes),
        _ => null,
    };

    private static IEnumerable<object> Children(object current, Type type)
    {
        if (current is string)
        {
            yield break;
        }

        if (current is Delegate method)
        {
            foreach (Delegate single in method.GetInvocationList())
            {
                if (single.Target is { } target)
                {
                    yield return target;
                }
            }

            yield break;
        }

        if (current is Array array)
        {
            // An array of numbers or chars was read whole above.
            if (!type.GetElementType()!.IsPrimitive)
            {
                foreach (object? item in array)
                {
                    if (item is not null)
                    {
                        yield return item;
                    }
                }
            }

            yield break;
        }

        for (Type? level = type; level is not null; level = level.BaseType)
        {
            foreach (FieldInfo field in level.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (!field.FieldType.IsPointer && !field.FieldType.IsByRefLike && field.GetValue(current) is { } value)
                {
                    yield return value;
                }
            }
        }
    }
}
