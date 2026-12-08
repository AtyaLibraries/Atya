using System.Text;

namespace Atya.Application.Idempotency.PostgreSql.Internal;

/// <summary>
/// Formats a type as a namespace-qualified name with generic arguments and no assembly name. The text is compared
/// ordinally and never resolved to a <see cref="Type"/>.
/// </summary>
internal static class ValueTypeName
{
    internal static string Of(Type type)
    {
        var builder = new StringBuilder();
        Append(builder, type);
        return builder.ToString();
    }

    private static void Append(StringBuilder builder, Type type)
    {
        if (type.IsArray)
        {
            Append(builder, type.GetElementType()!);
            builder.Append('[').Append(',', type.GetArrayRank() - 1).Append(']');
            return;
        }

        if (type.IsNested && type.DeclaringType is { } declaring)
        {
            Append(builder, declaring);
            builder.Append('+');
        }
        else if (!string.IsNullOrEmpty(type.Namespace))
        {
            builder.Append(type.Namespace).Append('.');
        }

        string name = type.Name;
        int tick = name.IndexOf('`', StringComparison.Ordinal);
        builder.Append(tick >= 0 ? name[..tick] : name);

        if (type.IsGenericType)
        {
            Type[] arguments = type.GetGenericArguments();
            int own = type.IsNested && type.DeclaringType is { IsGenericType: true } outer
                ? arguments.Length - outer.GetGenericArguments().Length
                : arguments.Length;
            if (own > 0)
            {
                builder.Append('<');
                for (int index = arguments.Length - own; index < arguments.Length; index++)
                {
                    if (index > arguments.Length - own)
                    {
                        builder.Append(',');
                    }

                    Append(builder, arguments[index]);
                }

                builder.Append('>');
            }
        }
    }
}
